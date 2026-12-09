using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MmdAssetMethods.Pmm;
using MmdAssetMethods.Pmx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PmmFileManager;

public partial class MainWindow
{
    private void ResetCollectRows()
    {
        CollectRows.Clear();
        for (var index = 0; index < PlaceholderRowCount; index++) CollectRows.Add(new CollectRow());
    }

    private static readonly Regex XTextureReference = new(
        "TextureFilename\\s*\\{\\s*\\\"(?<path>[^\\\"]+)\\\"\\s*;?\\s*\\}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private sealed record CollectInput(
        PolygonMovieMaker Project,
        string PmmPath,
        string EmmPath,
        string EmmText,
        string OutputRoot,
        string MmdRoot,
        int CodePage,
        IReadOnlyList<(int Index, string Path)> Models,
        IReadOnlyList<(int Index, string Path)> Accessories,
        IReadOnlyList<(int Index, string Path, bool Enabled)> Media,
        bool OverwriteExisting,
        bool CollapseRedundantFolders,
        bool CollectPmd,
        bool DryRun = false);

    private sealed record CollectResult(string Root, IReadOnlyList<CollectRow> Rows);

    private async void SelectMmdExecutable(object? sender, RoutedEventArgs e)
    {
        var path = await PickOpen("Select the MMD executable", "*.exe", "Executable Files");
        if (path != null)
        {
            if (sender is Avalonia.Controls.Button { Tag: "relink" }) RelinkMmdExecutablePathBox.Text = path;
            else MmdExecutablePathBox.Text = path;
            SaveSettings();
            UpdatePackageActionState();
        }
    }

    private void RelinkMmdPathChanged(object? sender, RoutedEventArgs e)
    {
        SettingsChanged(sender, e);
        UpdatePackageActionState();
    }

    private void CollectMmdPathChanged(object? sender, RoutedEventArgs e)
    {
        SettingsChanged(sender, e);
        UpdatePackageActionState();
    }

    private async void SelectCollectOutput(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the parent folder for Collect Files",
            AllowMultiple = false
        });
        if (folders.Count > 0)
        {
            CollectOutputPathBox.Text = folders[0].TryGetLocalPath() ?? "";
            SaveSettings();
        }
    }

    private async void CollectFiles(object? sender, RoutedEventArgs e) => await RunCollect(dryRun: false);

    private async void AnalyzeCollectFiles(object? sender, RoutedEventArgs e) => await RunCollect(dryRun: true);

    /// <summary>
    /// 解析（プレビュー）と実収集は同じ依存解決ロジックを共有する。実収集との差はCollectInput.DryRunのみで、
    /// ワーカー側がファイルコピー・フォルダ作成・PMM/EMM/manifestの書き込みを行うかどうかを切り替える。
    /// これにより解析結果と実収集結果が食い違うことがない。
    /// </summary>
    private async Task<CollectInput?> BuildCollectInput(bool dryRun)
    {
        if (Project == null || string.IsNullOrWhiteSpace(PmmPath))
        {
            await ShowMessage("Collect Files", "PMM file is not loaded.");
            return null;
        }

        var mmdExecutable = MmdExecutablePathBox.Text?.Trim() ?? "";
        if (!File.Exists(mmdExecutable))
        {
            await ShowMessage("Collect Files", "Select an existing MMD executable.");
            return null;
        }

        var parent = CollectOutputPathBox.Text?.Trim() ?? "";
        if (!Directory.Exists(parent))
        {
            await ShowMessage("Collect Files", "Select an existing output folder.");
            return null;
        }
        SaveSettings();

        var packageName = SafeName(Path.GetFileNameWithoutExtension(PmmPath)) + "_Collect";
        var outputRoot = Path.Combine(parent, packageName);

        var mmdRoot = Path.GetDirectoryName(Path.GetFullPath(mmdExecutable))
            ?? throw new InvalidDataException("The MMD executable path has no parent folder.");
        var packageProject = CloneProject(Project, CurrentCodePage);
        var modelRows = Models.Select(x => (x.SourceIndex, x.Path)).ToArray();
        var accessoryRows = Accessories.Select(x => (x.SourceIndex, x.Path)).ToArray();
        var mediaRows = Media.Select(x => (x.SourceIndex, x.Path, x.Enabled)).ToArray();
        var emmText = !string.IsNullOrWhiteSpace(EmmPath) && _emmSections.Count > 0 ? BuildEmmText() : "";
        return new CollectInput(packageProject, PmmPath, EmmPath, emmText, outputRoot, mmdRoot, CurrentCodePage, modelRows, accessoryRows, mediaRows,
            CollectOverwriteExisting.IsChecked == true, CollectCollapseRedundantFolders.IsChecked == true, CollectCollectPmd.IsChecked == true, dryRun);
    }

    private async Task RunCollect(bool dryRun)
    {
        CollectFilesRunButton.IsEnabled = false;
        CollectAnalyzeButton.IsEnabled = false;
        Progress.IsIndeterminate = true;
        Progress.Value = 1;
        CollectRows.Clear();
        try
        {
            var input = await BuildCollectInput(dryRun);
            if (input == null) return;
            var result = await Task.Run(() => CreateCollection(input));
            foreach (var row in result.Rows) CollectRows.Add(row);
            if (dryRun)
            {
                AddLog($"Collect Analyze: {result.Root}");
                await ShowMessage("Collect Files", $"Analysis completed (nothing was written).\n{result.Root}");
            }
            else
            {
                AddLog($"Collect Files: {result.Root}");
                await ShowMessage("Collect Files", $"Collection completed.\n{result.Root}");
            }
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage("Collect Files", ex.Message);
        }
        finally
        {
            if (CollectRows.Count == 0) ResetCollectRows();
            Progress.Value = 0;
            UpdatePackageActionState();
        }
    }

    private static PolygonMovieMaker CloneProject(PolygonMovieMaker source, int codePage)
    {
        var temporaryPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pmm");
        try
        {
            WritePmm(temporaryPath, source, codePage, true);
            var clone = new PolygonMovieMaker();
            ReadPmm(temporaryPath, clone, codePage);
            return clone;
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static CollectResult CreateCollection(CollectInput input) => new CollectionWorker(input).Run();

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return cleaned.Length == 0 ? "Project" : cleaned;
    }

    private sealed class DependencyGraph
    {
        internal Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> Expanded { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> Notices { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class CollectionWorker
    {
        private readonly CollectInput _input;
        private readonly Encoding _encoding;
        private readonly List<CollectRow> _rows = [];
        private readonly Dictionary<string, string> _primaryDestinations = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _destinationSources = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _pathReplacements = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _externalEmmRoots;
        private int _effectId;

        internal CollectionWorker(CollectInput input)
        {
            _input = input;
            _encoding = EncodingFor(input.CodePage);
            _externalEmmRoots = EmmFileValues(input.EmmText)
                .Where(IsEffectFile)
                .Select(x => x.Replace('/', Path.DirectorySeparatorChar))
                .Where(Path.IsPathRooted)
                .Select(Path.GetFullPath)
                .Where(File.Exists)
                .Where(x => !IsInDirectory(x, input.MmdRoot))
                .GroupBy(x => Path.GetPathRoot(x)!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => CommonDirectory(x), StringComparer.OrdinalIgnoreCase);
        }

        private string CollectedStatus => _input.DryRun ? "Found" : "Collected";

        private bool IsPmdSkipped(string source) =>
            !_input.CollectPmd && Path.GetExtension(source).Equals(".pmd", StringComparison.OrdinalIgnoreCase);

        internal CollectResult Run()
        {
            if (!_input.DryRun)
            {
                Directory.CreateDirectory(_input.OutputRoot);
                Directory.CreateDirectory(Path.Combine(_input.OutputRoot, "Files"));
            }
            CollectModels();
            CollectAccessories();
            CollectMedia();
            CollectEmm();
            WritePmmPackage();
            if (!_input.DryRun) WriteManifest();
            return new CollectResult(_input.OutputRoot, _rows);
        }

        private void CollectModels()
        {
            foreach (var row in _input.Models)
            {
                _input.Project.Models[row.Index].Path = row.Path.Replace('/', '\\');
                var source = ResolvePrimary(row.Path, _input.PmmPath);
                if (source == null)
                {
                    Add("Model", row.Path, "", "Missing");
                    continue;
                }
                if (IsPmdSkipped(source))
                {
                    Add("Model", source, "", "Skipped (PMD)");
                    continue;
                }

                var destination = CollectPrimary(source, "Models", row.Index, "Model");
                _input.Project.Models[row.Index].Path = destination;
                RegisterPath(row.Path, source, destination);
            }
        }

        private void CollectAccessories()
        {
            foreach (var row in _input.Accessories)
            {
                _input.Project.Accessories[row.Index].Path = row.Path.Replace('/', '\\');
                var source = ResolvePrimary(row.Path, _input.PmmPath);
                if (source == null)
                {
                    Add("Accessory", row.Path, "", "Missing");
                    continue;
                }
                if (IsPmdSkipped(source))
                {
                    Add("Accessory", source, "", "Skipped (PMD)");
                    continue;
                }

                var destination = CollectPrimary(source, "Accessories", row.Index, "Accessory");
                _input.Project.Accessories[row.Index].Path = destination;
                RegisterPath(row.Path, source, destination);
            }
        }

        private void CollectMedia()
        {
            _input.Project.BackGround.Audio = null;
            _input.Project.BackGround.Video = null;
            _input.Project.BackGround.Image = null;
            foreach (var row in _input.Media.Where(x => x.Enabled && !string.IsNullOrWhiteSpace(x.Path)))
            {
                var type = row.Index switch { 0 => "BGM", 1 => "BGV", _ => "BGI" };
                var source = ResolvePrimary(row.Path, _input.PmmPath);
                if (source == null)
                {
                    Add(type, row.Path, "", "Missing");
                    continue;
                }

                var destination = CollectPrimary(source, "Media", row.Index, type);
                switch (row.Index)
                {
                    case 0: _input.Project.BackGround.Audio = destination; break;
                    case 1: _input.Project.BackGround.Video = destination; break;
                    case 2: _input.Project.BackGround.Image = destination; break;
                }
            }
        }

        private void CollectEmm()
        {
            if (string.IsNullOrWhiteSpace(_input.EmmText)) return;
            var values = EmmFileValues(_input.EmmText)
                .Where(IsEffectFile)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (var value in values)
            {
                var source = ResolvePrimary(value, _input.EmmPath);
                if (source == null)
                {
                    Add("Effect", value, "", "Missing");
                    continue;
                }

                var destination = CollectPrimary(source, "Effects", _effectId++, "Effect", value);
                RegisterPath(value, source, destination);
            }

            var destinationEmm = Path.ChangeExtension(Path.Combine(_input.OutputRoot, Path.GetFileName(_input.PmmPath)), ".emm");
            if (!_input.DryRun) File.WriteAllText(destinationEmm, RewriteEmm(_input.EmmText), _encoding);
            Add("EMM", _input.EmmPath, destinationEmm, CollectedStatus);
        }

        private string CollectPrimary(string source, string group, int index, string type, string? emmPath = null)
        {
            var fullSource = Path.GetFullPath(source);
            if (_primaryDestinations.TryGetValue(fullSource, out var existing))
            {
                Add(type, fullSource, existing, CollectedStatus);
                return existing;
            }

            var graph = new DependencyGraph();
            DiscoverFile(fullSource, type, graph, fullSource);
            var preferredPrimaryDestination = emmPath == null ? null : EmmDestination(emmPath);
            var commonDirectory = preferredPrimaryDestination == null ? CommonDirectory(graph.Files.Keys) : null;
            var groupRoot = preferredPrimaryDestination == null
                ? Path.Combine(_input.OutputRoot, "Files", group, $"{index:D3}")
                : null;
            string? primaryDestination = null;

            Dictionary<string, string>? fileToRelative = null;
            if (preferredPrimaryDestination == null)
            {
                fileToRelative = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in graph.Files.Keys)
                {
                    var relative = Path.GetRelativePath(commonDirectory!, file);
                    if (Path.IsPathRooted(relative) || IsOutside(relative))
                        throw new InvalidDataException($"The dependency hierarchy cannot be preserved.\n{file}");
                    fileToRelative[file] = relative;
                }
                if (_input.CollapseRedundantFolders)
                {
                    var collapsed = CollapseRedundantDirectories(fileToRelative.Values);
                    foreach (var file in fileToRelative.Keys.ToArray()) fileToRelative[file] = collapsed[fileToRelative[file]];
                }
            }

            foreach (var file in graph.Files)
            {
                string destination;
                if (preferredPrimaryDestination != null)
                {
                    var sourceDirectory = Path.GetDirectoryName(fullSource)!;
                    var destinationDirectory = Path.GetDirectoryName(preferredPrimaryDestination)!;
                    var relative = Path.GetRelativePath(sourceDirectory, file.Key);
                    destination = Path.GetFullPath(Path.Combine(destinationDirectory, relative));
                    EnsureCollectionPath(destination, file.Key);
                }
                else
                {
                    destination = Path.Combine(groupRoot!, fileToRelative![file.Key]);
                }
                CopyFile(file.Key, destination);
                Add(file.Value, file.Key, destination, CollectedStatus);
                if (file.Key.Equals(fullSource, StringComparison.OrdinalIgnoreCase)) primaryDestination = destination;
            }

            if (primaryDestination == null)
                throw new InvalidDataException($"The primary file was not collected.\n{fullSource}");
            _primaryDestinations[fullSource] = primaryDestination;
            return primaryDestination;
        }

        private sealed class DirNode
        {
            internal Dictionary<string, DirNode> Dirs { get; } = new(StringComparer.OrdinalIgnoreCase);
            internal List<string> Files { get; } = [];
        }

        /// <summary>
        /// 相対パス群のうち、それ自身はファイルを持たずサブディレクトリを1つしか持たない
        /// （中身が空の素通しフォルダである）階層を畳み込む。ファイルを1つだけ持つフォルダや、
        /// 複数の子を持つ実質的な分岐点は畳み込まない。
        /// </summary>
        private static Dictionary<string, string> CollapseRedundantDirectories(IEnumerable<string> relativePaths)
        {
            var root = new DirNode();
            var parsed = new List<string[]>();
            foreach (var relative in relativePaths)
            {
                var segments = relative.Split(Path.DirectorySeparatorChar);
                parsed.Add(segments);
                var node = root;
                for (var i = 0; i < segments.Length - 1; i++)
                {
                    if (!node.Dirs.TryGetValue(segments[i], out var child)) node.Dirs[segments[i]] = child = new DirNode();
                    node = child;
                }
                node.Files.Add(relative);
            }

            var collapsedPrefixByOriginal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            (DirNode Node, string OriginalPath) ResolveEntry(DirNode node, string originalPath)
            {
                while (node.Files.Count == 0 && node.Dirs.Count == 1)
                {
                    var only = node.Dirs.First();
                    originalPath = $"{originalPath}{Path.DirectorySeparatorChar}{only.Key}";
                    node = only.Value;
                }
                return (node, originalPath);
            }

            void Walk(DirNode node, string originalPrefix, string collapsedPrefix)
            {
                collapsedPrefixByOriginal[originalPrefix] = collapsedPrefix;
                foreach (var (name, child) in node.Dirs)
                {
                    var originalPath = originalPrefix.Length == 0 ? name : $"{originalPrefix}{Path.DirectorySeparatorChar}{name}";
                    var (realNode, realOriginalPath) = ResolveEntry(child, originalPath);
                    var emittedName = realOriginalPath[(realOriginalPath.LastIndexOf(Path.DirectorySeparatorChar) + 1)..];
                    var childCollapsed = collapsedPrefix.Length == 0 ? emittedName : $"{collapsedPrefix}{Path.DirectorySeparatorChar}{emittedName}";
                    Walk(realNode, realOriginalPath, childCollapsed);
                }
            }
            Walk(root, "", "");

            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var segments in parsed)
            {
                var original = string.Join(Path.DirectorySeparatorChar, segments);
                var originalDirectory = segments.Length > 1 ? string.Join(Path.DirectorySeparatorChar, segments[..^1]) : "";
                var collapsedDirectory = collapsedPrefixByOriginal.GetValueOrDefault(originalDirectory, originalDirectory);
                result[original] = collapsedDirectory.Length == 0 ? segments[^1] : $"{collapsedDirectory}{Path.DirectorySeparatorChar}{segments[^1]}";
            }
            return result;
        }

        private string? EmmDestination(string value)
        {
            var local = value.Replace('/', Path.DirectorySeparatorChar);
            var filesRoot = Path.GetFullPath(Path.Combine(_input.OutputRoot, "Files"));
            string destination;
            if (!Path.IsPathRooted(local))
            {
                destination = Path.GetFullPath(Path.Combine(filesRoot, local));
            }
            else
            {
                var full = Path.GetFullPath(local);
                if (IsInDirectory(full, _input.MmdRoot))
                {
                    destination = Path.Combine(filesRoot, Path.GetRelativePath(_input.MmdRoot, full));
                }
                else
                {
                    var drive = Path.GetPathRoot(full)
                        ?? throw new InvalidDataException($"The EMM path has no root.\n{value}");
                    if (!_externalEmmRoots.TryGetValue(drive, out var sourceRoot)) return null;
                    destination = Path.Combine(filesRoot, "External", Path.GetRelativePath(sourceRoot, full));
                }
            }
            EnsureCollectionPath(destination, value);
            return destination;
        }

        private void EnsureCollectionPath(string destination, string source)
        {
            var filesRoot = Path.GetFullPath(Path.Combine(_input.OutputRoot, "Files"));
            if (!IsInDirectory(destination, filesRoot))
                throw new InvalidDataException($"The EMM hierarchy escapes the collection folder.\n{source}");
        }

        private void DiscoverFile(string source, string type, DependencyGraph graph, string effectRoot)
        {
            var fullSource = Path.GetFullPath(source);
            graph.Files.TryAdd(fullSource, type);
            if (!graph.Expanded.Add(fullSource)) return;

            var extension = Path.GetExtension(fullSource);
            try
            {
                if (extension.Equals(".pmx", StringComparison.OrdinalIgnoreCase)) DiscoverPmx(fullSource, graph, effectRoot);
                else if (extension.Equals(".x", StringComparison.OrdinalIgnoreCase)) DiscoverX(fullSource, graph, effectRoot);
                else if (IsEffectFile(fullSource)) DiscoverEffect(fullSource, graph, effectRoot);
                else if (extension.Equals(".pmd", StringComparison.OrdinalIgnoreCase)) DiscoverPmd(fullSource, graph, effectRoot);
            }
            catch (Exception ex)
            {
                Notice(graph, $"{type} dependencies", $"{fullSource}: {ex.Message}", "Unsupported");
            }
        }

        private void DiscoverPmx(string source, DependencyGraph graph, string effectRoot)
        {
            var model = new PmxModel(source);
            foreach (var material in model.Materials)
            {
                DiscoverPmxTexture(material.Texture, source, graph, effectRoot);
                DiscoverPmxTexture(material.SphereMap, source, graph, effectRoot);
                DiscoverPmxTexture(material.ToonMap, source, graph, effectRoot);
            }
        }

        private void DiscoverPmxTexture(PmxTexture? texture, string owner, DependencyGraph graph, string effectRoot)
        {
            if (texture == null || string.IsNullOrWhiteSpace(texture.Path)) return;
            if (texture.Path.Equals("screen.bmp", StringComparison.OrdinalIgnoreCase) || texture.ToonIndex.HasValue)
            {
                Notice(graph, "Runtime Texture", texture.Path, "Runtime");
                return;
            }

            var dependency = ResolveSecondary(texture.Path, owner, effectRoot);
            if (dependency == null)
            {
                Notice(graph, "Texture", texture.Path, "Missing");
                return;
            }
            DiscoverFile(dependency, "Texture", graph, effectRoot);
        }

        private void DiscoverPmd(string source, DependencyGraph graph, string effectRoot)
        {
            using var stream = File.OpenRead(source);
            using var reader = new BinaryReader(stream);
            if (Encoding.ASCII.GetString(ReadExact(reader, 3)) != "Pmd")
                throw new InvalidDataException("Invalid PMD signature.");

            SkipExact(stream, 4 + 20 + 256);
            SkipRecords(stream, reader.ReadUInt32(), 38);
            SkipRecords(stream, reader.ReadUInt32(), 2);

            var materialCount = reader.ReadUInt32();
            if (materialCount > (stream.Length - stream.Position) / 70)
                throw new InvalidDataException("Invalid PMD material count.");

            for (uint i = 0; i < materialCount; i++)
            {
                SkipExact(stream, 50);
                var field = _encoding.GetString(ReadExact(reader, 20));
                var terminator = field.IndexOf('\0');
                if (terminator >= 0) field = field[..terminator];

                foreach (var value in field.Split('*', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var dependency = ResolveSecondary(value, source, effectRoot);
                    if (dependency == null)
                    {
                        Notice(graph, "Texture", value, "Missing");
                        continue;
                    }
                    DiscoverFile(dependency, "Texture", graph, effectRoot);
                }
            }
        }

        private static byte[] ReadExact(BinaryReader reader, int count)
        {
            var bytes = reader.ReadBytes(count);
            if (bytes.Length != count) throw new EndOfStreamException();
            return bytes;
        }

        private static void SkipRecords(Stream stream, uint count, int recordSize)
        {
            var bytes = checked((long)count * recordSize);
            SkipExact(stream, bytes);
        }

        private static void SkipExact(Stream stream, long count)
        {
            if (count < 0 || count > stream.Length - stream.Position) throw new EndOfStreamException();
            stream.Seek(count, SeekOrigin.Current);
        }

        private void DiscoverX(string source, DependencyGraph graph, string effectRoot)
        {
            var automaticEffect = Path.ChangeExtension(source, ".fx");
            if (File.Exists(automaticEffect))
                DiscoverFile(automaticEffect, "Effect dependency", graph, automaticEffect);

            var bytes = File.ReadAllBytes(source);
            var header = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 16));
            if (header.Contains("bin", StringComparison.OrdinalIgnoreCase))
            {
                Notice(graph, "Binary X dependencies", source, "Unsupported");
                return;
            }

            var text = DecodeText(bytes);
            foreach (Match match in XTextureReference.Matches(text))
            {
                var value = match.Groups["path"].Value;
                var dependency = ResolveSecondary(value, source, effectRoot);
                if (dependency == null)
                {
                    Notice(graph, "Texture", value, "Missing");
                    continue;
                }
                DiscoverFile(dependency, "Texture", graph, effectRoot);
            }
        }

        private void DiscoverEffect(string source, DependencyGraph graph, string effectRoot)
        {
            var text = DecodeText(File.ReadAllBytes(source));
            var inBlockComment = false;
            var lineStart = 0;
            for (var i = 0; i < text.Length;)
            {
                if (inBlockComment)
                {
                    if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '/')
                    {
                        i += 2;
                        inBlockComment = false;
                        continue;
                    }
                    if (text[i] == '\n') lineStart = i + 1;
                    i++;
                    continue;
                }

                if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '/')
                {
                    var end = text.IndexOf('\n', i);
                    if (end < 0) break;
                    i = end + 1;
                    lineStart = i;
                    continue;
                }
                if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
                {
                    i += 2;
                    inBlockComment = true;
                    continue;
                }

                var delimiter = text[i];
                var angleInclude = delimiter == '<' && IsIncludePrefix(text, lineStart, i);
                if (delimiter == '"' || angleInclude)
                {
                    var close = delimiter == '"' ? '"' : '>';
                    var end = FindClosingDelimiter(text, i + 1, close);
                    if (end > i)
                    {
                        var value = text[(i + 1)..end];
                        DiscoverEffectValue(value, source, effectRoot, graph, IsIncludePrefix(text, lineStart, i));
                        i = end + 1;
                        continue;
                    }
                }

                if (text[i] == '\n') lineStart = i + 1;
                i++;
            }
        }

        private void DiscoverEffectValue(string value, string source, string effectRoot, DependencyGraph graph, bool isInclude)
        {
            if (LooksLikeFileReference(value))
            {
                DiscoverEffectReference(value, source, effectRoot, graph, isInclude, isInclude);
                return;
            }

            var equals = value.LastIndexOf('=');
            if (equals < 0) return;
            var start = equals + 1;
            while (start < value.Length && char.IsWhiteSpace(value[start])) start++;
            var end = value.Length;
            while (end > start && (char.IsWhiteSpace(value[end - 1]) || value[end - 1] == ';')) end--;
            var embedded = value[start..end];
            if (LooksLikeFileReference(embedded)) DiscoverEffectReference(embedded, source, effectRoot, graph, true, false);
        }

        private void DiscoverEffectReference(
            string value,
            string source,
            string effectRoot,
            DependencyGraph graph,
            bool required,
            bool include)
        {
            var dependency = ResolveSecondary(value, source, effectRoot);
            if (dependency == null)
            {
                if (required) Notice(graph, "Effect dependency", value, "Missing");
                return;
            }

            var type = IsEffectFile(dependency) ? "Effect dependency" : "Resource";
            var dependencyRoot = include || !IsEffectFile(dependency) ? effectRoot : dependency;
            DiscoverFile(dependency, type, graph, dependencyRoot);
        }

        private static int FindClosingDelimiter(string text, int start, char delimiter)
        {
            for (var i = start; i < text.Length; i++)
            {
                if (text[i] == '\n' || text[i] == '\r') return -1;
                if (text[i] == delimiter && (i == start || text[i - 1] != '\\')) return i;
            }
            return -1;
        }

        private static bool IsIncludePrefix(string text, int lineStart, int delimiterIndex)
        {
            var prefix = text[lineStart..delimiterIndex].Trim();
            return Regex.IsMatch(prefix, @"^#\s*include\s*$", RegexOptions.IgnoreCase);
        }

        /// <summary>
        /// 収集先へコピーしたファイルを指すよう EMM のパスを差し替える。
        /// パスを持つ項目だけを対象にする。行単位で舐めると Version や Owner の値まで
        /// 置換候補として引いてしまう。
        /// </summary>
        private string RewriteEmm(string text)
        {
            var document = EmmIO.EmmDocument.Parse(text);
            foreach (var item in document.Objects)
                if (TryReplacement(item.Path, out var replaced)) item.Path = replaced;
            foreach (var material in EmmMaterials(document))
                if (material.Path != null && TryReplacement(material.Path, out var replaced)) material.Path = replaced;
            return document.ToText();
        }

        /// <summary>エフェクトタブが持つ割り当てを、既定値もサブセットも含めて列挙する。</summary>
        private static IEnumerable<EmmIO.EmmMaterial> EmmMaterials(EmmIO.EmmDocument document)
        {
            foreach (var effect in document.EffectSettings)
            {
                if (effect.Default != null) yield return effect.Default;
                foreach (var setting in effect.ObjectSettings)
                {
                    yield return setting.Material;
                    foreach (var subset in setting.Subsets) yield return subset;
                }
            }
        }

        private bool TryReplacement(string value, out string replacement)
        {
            if (_pathReplacements.TryGetValue(value, out replacement!)) return true;
            if (_pathReplacements.TryGetValue(value.Replace('/', '\\'), out replacement!)) return true;
            var source = ResolvePrimary(value, _input.EmmPath);
            return source != null && _primaryDestinations.TryGetValue(Path.GetFullPath(source), out replacement!);
        }

        private string DecodeText(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Any(x => x >= 0x80))
            {
                try
                {
                    return new UTF8Encoding(false, true).GetString(bytes);
                }
                catch (DecoderFallbackException) { }
            }
            return _encoding.GetString(bytes);
        }

        private void RegisterPath(string raw, string source, string destination)
        {
            _pathReplacements[raw] = destination;
            _pathReplacements[raw.Replace('/', '\\')] = destination;
            _pathReplacements[raw.Replace('\\', '/')] = destination;
            _pathReplacements[Path.GetFullPath(source)] = destination;
        }

        /// <summary>EMM がファイルパスとして持つ値をすべて列挙する。</summary>
        private static IEnumerable<string> EmmFileValues(string text)
        {
            var document = EmmIO.EmmDocument.Parse(text);
            foreach (var item in document.Objects)
                if (item.Path.Length > 0) yield return item.Path;
            foreach (var material in EmmMaterials(document))
                if (!string.IsNullOrEmpty(material.Path)) yield return material.Path;
        }

        private string? ResolvePrimary(string value, string ownerFile)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Equals("none", StringComparison.OrdinalIgnoreCase)) return null;
            var local = value.Replace('/', Path.DirectorySeparatorChar);
            try
            {
                if (Path.IsPathRooted(local))
                {
                    var rooted = Path.GetFullPath(local);
                    return File.Exists(rooted) ? rooted : null;
                }

                var ownerDirectory = Path.GetDirectoryName(ownerFile);
                if (!string.IsNullOrWhiteSpace(ownerDirectory))
                {
                    var besideOwner = Path.GetFullPath(Path.Combine(ownerDirectory, local));
                    if (File.Exists(besideOwner)) return besideOwner;
                }

                var belowMmd = Path.GetFullPath(Path.Combine(_input.MmdRoot, local));
                return File.Exists(belowMmd) ? belowMmd : null;
            }
            catch
            {
                return null;
            }
        }

        private static string? ResolveSecondary(string value, string ownerFile, string rootOwner)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Equals("none", StringComparison.OrdinalIgnoreCase)) return null;
            var local = value.Replace('/', Path.DirectorySeparatorChar);
            try
            {
                if (Path.IsPathRooted(local))
                {
                    var rooted = Path.GetFullPath(local);
                    return File.Exists(rooted) ? rooted : null;
                }

                var ownerDirectory = Path.GetDirectoryName(ownerFile);
                if (!string.IsNullOrWhiteSpace(ownerDirectory))
                {
                    var besideOwner = Path.GetFullPath(Path.Combine(ownerDirectory, local));
                    if (File.Exists(besideOwner)) return besideOwner;
                }

                var rootDirectory = Path.GetDirectoryName(rootOwner);
                if (!string.IsNullOrWhiteSpace(rootDirectory))
                {
                    var besideRoot = Path.GetFullPath(Path.Combine(rootDirectory, local));
                    if (File.Exists(besideRoot)) return besideRoot;
                }

                var segments = local.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                var firstName = 0;
                while (firstName < segments.Length && (segments[firstName] == "." || segments[firstName] == "..")) firstName++;
                if (firstName < segments.Length)
                {
                    var commonRoot = CommonDirectory([ownerFile, rootOwner]);
                    var belowCommonRoot = Path.GetFullPath(Path.Combine(commonRoot, Path.Combine(segments[firstName..])));
                    if (IsInDirectory(belowCommonRoot, commonRoot) && File.Exists(belowCommonRoot)) return belowCommonRoot;
                }
            }
            catch { }
            return null;
        }

        private static string CommonDirectory(IEnumerable<string> files)
        {
            var directories = files.Select(x => Path.GetDirectoryName(Path.GetFullPath(x))!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (directories.Length == 0) throw new InvalidDataException("No files were found in the dependency graph.");

            var common = directories[0];
            var commonRoot = Path.GetPathRoot(common);
            foreach (var directory in directories.Skip(1))
            {
                if (!string.Equals(commonRoot, Path.GetPathRoot(directory), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Dependencies on different drives cannot preserve their relative hierarchy.");
                while (!IsInDirectory(directory, common))
                {
                    var parent = Directory.GetParent(common);
                    if (parent == null) throw new InvalidDataException("The dependency hierarchy has no common folder.");
                    common = parent.FullName;
                }
            }
            return common;
        }

        private static bool IsInDirectory(string path, string directory)
        {
            var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var fullDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            return fullPath.Equals(fullDirectory, StringComparison.OrdinalIgnoreCase)
                || fullPath.StartsWith(fullDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOutside(string relative) =>
            relative.Equals("..", StringComparison.Ordinal)
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);

        private static bool IsEffectFile(string value)
        {
            var extension = Path.GetExtension(value);
            return extension.Equals(".fx", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".fxsub", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LooksLikeFileReference(string value)
        {
            var trimmed = value.Trim();
            if (trimmed.Length == 0) return false;
            var extension = Path.GetExtension(trimmed);
            return extension.Length is > 1 and <= 16 && extension.Skip(1).All(char.IsLetterOrDigit);
        }

        private void Notice(DependencyGraph graph, string type, string source, string status)
        {
            var key = $"{type}\0{source}\0{status}";
            if (graph.Notices.Add(key)) Add(type, source, "", status);
        }

        private void WritePmmPackage()
        {
            var allPaths = _input.Project.Models.Select(x => x.Path)
                .Concat(_input.Project.Accessories.Select(x => x.Path))
                .Concat([_input.Project.BackGround.Audio ?? "", _input.Project.BackGround.Video ?? "", _input.Project.BackGround.Image ?? ""])
                .Where(x => x.Length > 0);
            var tooLong = allPaths.FirstOrDefault(x => _encoding.GetByteCount(x) > 255);
            if (tooLong != null) throw new InvalidDataException($"Collected PMM path exceeds 255 bytes.\n{tooLong}");

            var destinationPmm = Path.Combine(_input.OutputRoot, Path.GetFileName(_input.PmmPath));
            if (!_input.DryRun) WritePmm(destinationPmm, _input.Project, _input.CodePage, true);
            Add("PMM", _input.PmmPath, destinationPmm, CollectedStatus);
        }

        private void CopyFile(string source, string destination)
        {
            var fullSource = Path.GetFullPath(source);
            var fullDestination = Path.GetFullPath(destination);
            if (_destinationSources.TryGetValue(fullDestination, out var existing))
            {
                if (existing.Equals(fullSource, StringComparison.OrdinalIgnoreCase)) return;
                throw new InvalidDataException($"Different source files resolve to the same collected path.\n{existing}\n{fullSource}\n{fullDestination}");
            }
            if (!_input.DryRun)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (!File.Exists(destination) || _input.OverwriteExisting) File.Copy(source, destination, true);
            }
            _destinationSources[fullDestination] = fullSource;
        }

        private void Add(string type, string source, string destination, string status) =>
            _rows.Add(new CollectRow { Type = type, Source = source, Destination = destination, Status = status });

        private void WriteManifest()
        {
            var lines = new List<string> { "Type\tStatus\tSource\tCollected path" };
            lines.AddRange(_rows.Select(x => $"{x.Type}\t{x.Status}\t{x.Source}\t{x.Destination}"));
            File.WriteAllLines(Path.Combine(_input.OutputRoot, "manifest.txt"), lines, new UTF8Encoding(false));
        }
    }
}
