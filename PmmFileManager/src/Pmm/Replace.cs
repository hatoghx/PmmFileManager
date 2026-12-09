using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MmdAssetMethods.Pmm;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace PmmFileManager;

public partial class MainWindow
{
    private sealed record RootPathTarget(string Type, string Name, string Path, Action<string> Apply);

    private async void SelectReplaceSourceFolder(object? sender, RoutedEventArgs e) =>
        await SelectReplaceFolder(ReplaceSourceFolderBox, Tr("置換元フォルダを選択", "Select the source folder", "选择源文件夹"));

    private async void SelectReplaceDestinationFolder(object? sender, RoutedEventArgs e) =>
        await SelectReplaceFolder(ReplaceDestinationFolderBox, Tr("置換先フォルダを選択", "Select the destination folder", "选择目标文件夹"));

    private async Task SelectReplaceFolder(TextBox target, string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });
        if (folders.Count > 0) target.Text = folders[0].TryGetLocalPath() ?? "";
    }

    /// <summary>
    /// 置換元フォルダを、現在のPMM/EMMが参照する絶対パス群の最長共通フォルダから自動検出して埋める。
    /// config.jsonには記憶しない（プロジェクトが変わるたびに検出し直すため）。手動編集は上書き可能。
    /// </summary>
    private void AutoDetectReplaceSourceFolder()
    {
        if (Project == null) return;
        var folders = new List<string> { Path.GetDirectoryName(PmmPath) ?? "" };
        var files = new List<string>();
        files.AddRange(Project.Models.Select(m => m.Path).Where(p => !string.IsNullOrWhiteSpace(p))!);
        files.AddRange(Project.Accessories.Select(a => a.Path).Where(p => !string.IsNullOrWhiteSpace(p))!);
        if (!string.IsNullOrWhiteSpace(Project.BackGround.Audio)) files.Add(Project.BackGround.Audio!);
        if (!string.IsNullOrWhiteSpace(Project.BackGround.Video)) files.Add(Project.BackGround.Video!);
        if (!string.IsNullOrWhiteSpace(Project.BackGround.Image)) files.Add(Project.BackGround.Image!);
        files.AddRange(_emmPmdObjects.Select(x => x.Path).Where(p => !IsUserFileRelative(p)));
        files.AddRange(_emmAcsObjects.Select(x => x.Path).Where(p => !IsUserFileRelative(p)));
        files.AddRange(EmmTabsData.SelectMany(t => t.Rows).Where(r => IsEmmFilePath(r.Value) && !IsUserFileRelative(r.Value)).Select(r => r.Value));

        ReplaceSourceFolderBox.Text = CommonRootFolder(folders, files) ?? "";
    }

    private void ReplaceSourceFolderChanged(object? sender, RoutedEventArgs e)
    {
        SettingsChanged(sender, e);
        RefreshRelinkPreview();
    }

    private void ReplaceDestinationFolderChanged(object? sender, RoutedEventArgs e)
    {
        SettingsChanged(sender, e);
        RefreshRelinkPreview();
    }

    /// <summary>置換先はタイプ中にリアルタイムでプレビューへ反映する。設定の保存はLostFocus側でのみ行う。</summary>
    private void ReplaceDestinationTextChanged(object? sender, RoutedEventArgs e) => RefreshRelinkPreview();

    /// <summary>
    /// 置換元フォルダの自動検出に使う項目（モデル・アクセサリ・メディア・非UserFile相対のEMM参照）を
    /// 「置換元」「置換先」の2タブで一覧表示する。「置換先」タブは<see cref="TryReplaceFolder"/>で
    /// 実際に置換した結果のパスを表示する。実際の置換対象決定（UserFile解決込み）は
    /// <see cref="BuildRootPathTargets"/>が別途行う。
    /// </summary>
    private void RefreshRelinkPreview()
    {
        RelinkPreviewRows.Clear();
        RelinkPreviewDestRows.Clear();
        if (Project == null) return;
        var sourceRoot = (ReplaceSourceFolderBox.Text ?? "").Trim();
        var destinationRoot = (ReplaceDestinationFolderBox.Text ?? "").Trim();

        var entries = new List<(string Type, string Path)>();
        entries.AddRange(Project.Models.Where(m => !string.IsNullOrWhiteSpace(m.Path)).Select(m => ("PMM", m.Path!)));
        entries.AddRange(Project.Accessories.Where(a => !string.IsNullOrWhiteSpace(a.Path)).Select(a => ("PMM", a.Path!)));
        if (!string.IsNullOrWhiteSpace(Project.BackGround.Audio)) entries.Add(("PMM", Project.BackGround.Audio!));
        if (!string.IsNullOrWhiteSpace(Project.BackGround.Video)) entries.Add(("PMM", Project.BackGround.Video!));
        if (!string.IsNullOrWhiteSpace(Project.BackGround.Image)) entries.Add(("PMM", Project.BackGround.Image!));
        entries.AddRange(_emmPmdObjects.Where(x => !IsUserFileRelative(x.Path)).Select(x => ("EMM", x.Path)));
        entries.AddRange(_emmAcsObjects.Where(x => !IsUserFileRelative(x.Path)).Select(x => ("EMM", x.Path)));
        entries.AddRange(EmmTabsData.SelectMany(t => t.Rows).Where(r => IsEmmFilePath(r.Value) && !IsUserFileRelative(r.Value)).Select(r => ("EMM", r.Value)));

        var id = 1;
        foreach (var (type, path) in entries)
        {
            var idText = (id++).ToString();
            var normalized = NormalizePath(path);
            RelinkPreviewRows.Add(new RelinkRow { Id = idText, Type = type, Path = normalized });

            var replaced = "";
            var changed = sourceRoot.Length > 0 && destinationRoot.Length > 0 && TryReplaceFolder(normalized, sourceRoot, destinationRoot, out replaced);
            var destPath = changed ? NormalizePath(replaced) : normalized;
            RelinkPreviewDestRows.Add(new RelinkRow { Id = idText, Type = type, Path = destPath });
        }
    }

    /// <summary>
    /// フォルダ群とファイル群（ファイルは親フォルダに落としてから比較する）の最長共通フォルダ。
    /// 共通接頭辞が候補のどれかとちょうど一致するならそれが答え。一致しない＝名前の途中で
    /// 切れているということなので、最後の区切り文字まで切り詰める。
    /// </summary>
    private static string? CommonRootFolder(IEnumerable<string> folders, IEnumerable<string> files)
    {
        var dirs = new List<string>();
        foreach (var raw in folders)
        {
            try
            {
                var local = raw.Trim().Replace('/', Path.DirectorySeparatorChar);
                if (!Path.IsPathRooted(local)) continue;
                dirs.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(local)));
            }
            catch { }
        }
        foreach (var raw in files)
        {
            try
            {
                var local = raw.Trim().Replace('/', Path.DirectorySeparatorChar);
                if (!Path.IsPathRooted(local)) continue;
                var dir = Path.GetDirectoryName(Path.GetFullPath(local));
                if (!string.IsNullOrEmpty(dir)) dirs.Add(dir);
            }
            catch { }
        }
        if (dirs.Count == 0) return null;

        var common = dirs[0];
        foreach (var dir in dirs.Skip(1))
        {
            var length = 0;
            var max = Math.Min(common.Length, dir.Length);
            while (length < max && char.ToUpperInvariant(common[length]) == char.ToUpperInvariant(dir[length])) length++;
            common = common[..length];
            if (common.Length == 0) return null;
        }

        if (!dirs.All(dir => dir.Equals(common, StringComparison.OrdinalIgnoreCase) || dir.StartsWith(common + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
        {
            var separatorIndex = common.LastIndexOf(Path.DirectorySeparatorChar);
            common = separatorIndex < 0 ? "" : common[..separatorIndex];
        }
        return common.Length <= 2 || common.EndsWith(':') ? null : common;
    }

    /// <summary>
    /// パス再リンクは収集と同じく、開いている編集セッション（Project／ファイルパスページの行）
    /// とは無関係な独立処理。プロジェクトとEMMのクローンの上だけで置換し、
    /// 結果を新しいPMM/EMMとして直接書き出す。現在編集中の内容は一切変更しない。
    /// </summary>
    private async void ReplaceFolderPaths(object? sender, RoutedEventArgs e)
    {
        if (Project == null)
        {
            await ShowMessage(Tr("警告", "Warning", "警告"), Tr("PMMが読み込まれていません。", "PMM file is not loaded.", "PMM文件未加载。"));
            return;
        }
        if (string.IsNullOrWhiteSpace(EmmPath) || _emmSections.Count == 0)
        {
            await ShowMessage(Tr("警告", "Warning", "警告"), Tr("EMMが読み込まれていません。", "EMM file is not loaded.", "EMM文件未加载。"));
            return;
        }

        if (!TryNormalizeFolder(ReplaceSourceFolderBox.Text, out var sourceRoot) ||
            !TryNormalizeFolder(ReplaceDestinationFolderBox.Text, out var destinationRoot))
        {
            await ShowMessage(
                Tr("フォルダ置換", "Replace Folder", "替换文件夹"),
                Tr("置換元と置換先には絶対フォルダパスを指定してください。", "Specify absolute folder paths for both source and destination.", "请为源文件夹和目标文件夹指定绝对路径。"));
            return;
        }
        if (sourceRoot.Equals(destinationRoot, StringComparison.OrdinalIgnoreCase))
        {
            await ShowMessage(
                Tr("フォルダ置換", "Replace Folder", "替换文件夹"),
                Tr("置換元と置換先が同じです。", "The source and destination folders are the same.", "源文件夹和目标文件夹相同。"));
            return;
        }

        PolygonMovieMaker clone;
        EmmIO.EmmDocument doc;
        try
        {
            clone = CloneProject(Project, CurrentCodePage);
            doc = EmmIO.EmmDocument.Parse(BuildEmmText());
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("フォルダ置換", "Replace Folder", "替换文件夹"), ex.Message);
            return;
        }
        var mmdExecutablePath = (RelinkMmdExecutablePathBox.Text ?? "").Trim();
        var bundledUserFileFolder = FindUserFileFolder(sourceRoot);

        var targets = BuildRootPathTargets(clone, doc, sourceRoot, bundledUserFileFolder, mmdExecutablePath,
            out var externalUserFile, out var unresolvedUserFile);

        var replacements = new List<(RootPathTarget Target, string Path)>();
        var mismatches = new List<RootPathTarget>();
        foreach (var target in targets)
        {
            if (TryReplaceFolder(target.Path, sourceRoot, destinationRoot, out var replacement))
                replacements.Add((target, NormalizePath(replacement)));
            else
                mismatches.Add(target);
        }

        if (mismatches.Count > 0 || unresolvedUserFile.Count > 0)
        {
            var lines = mismatches.Select(x => $"{x.Type} [{x.Name}]: {x.Path}")
                .Concat(unresolvedUserFile.Select(x => $"EMM UserFile (not found) [{x.Name}]: {x.Path}"))
                .ToArray();
            var details = string.Join("\n", lines.Take(12));
            if (lines.Length > 12) details += $"\n... +{lines.Length - 12}";
            await ShowMessage(
                Tr("置換を中止しました", "Replacement Cancelled", "已取消替换"),
                Tr(
                    $"置換元フォルダと一致しない、またはUserFile参照の実体が見つからない項目が{lines.Length}件あります。変更は行われていません。",
                    $"{lines.Length} item(s) either do not match the source folder or are UserFile references whose target could not be located. No changes were made.",
                    $"有{lines.Length}项与源文件夹不匹配，或UserFile引用的实体未找到。未进行任何更改。") + "\n\n" + details);
            return;
        }

        foreach (var replacement in replacements) replacement.Target.Apply(replacement.Path);

        var pathEncoding = EncodingFor(CurrentCodePage);
        var tooLong = clone.Models.Select(x => x.Path)
            .Concat(clone.Accessories.Select(x => x.Path))
            .Concat([clone.BackGround.Audio ?? "", clone.BackGround.Video ?? "", clone.BackGround.Image ?? ""])
            .FirstOrDefault(x => !string.IsNullOrEmpty(x) && pathEncoding.GetByteCount(x) > 255);
        if (tooLong != null)
        {
            await ShowMessage(
                Tr("置換を中止しました", "Replacement Cancelled", "已取消替换"),
                Tr("置換後のパスが255バイトを超えます。変更は行われていません。", "A replaced path exceeds 255 bytes. No changes were made.", "替换后的路径超过255字节。未进行任何更改。") + "\n\n" + tooLong);
            return;
        }

        // 出力先は保存設定（前回位置／同階層）に従う。他のページと同じ管理施設を使うだけで、
        // このページ専用の出力フォルダピッカーは持たない。
        var suggested = Path.GetFileNameWithoutExtension(PmmPath);
        var outputPath = await PickSave(
            Tr("再リンク後のPMMを保存", "Save relinked PMM", "保存重新链接后的PMM"),
            "pmm", "*.pmm", "PMM Files", suggested, _saveSameFolder ? Path.GetDirectoryName(PmmPath) : null);
        if (outputPath == null) return;
        if (!outputPath.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase)) outputPath += ".pmm";
        var emmOutputPath = Path.ChangeExtension(outputPath, ".emm");

        try
        {
            WritePmm(outputPath, clone, CurrentCodePage, true);
            doc.WriteFile(emmOutputPath, EncodingFor(CurrentCodePage));
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("フォルダ置換", "Replace Folder", "替换文件夹"), ex.Message);
            return;
        }

        // 詳細な内訳はログへ。完了ダイアログは行き先が分かれば十分。
        AddLog($"Folder paths replaced: {sourceRoot} -> {destinationRoot} / {replacements.Count} -> {outputPath}");
        if (externalUserFile.Count > 0)
            AddLog($"UserFile references outside the source folder, left unchanged: {externalUserFile.Count}\n" +
                   string.Join("\n", externalUserFile.Select(x => $"{x.Name}: {x.Path}")));

        await ShowMessage(
            Tr("フォルダ置換", "Replace Folder", "替换文件夹"),
            Tr(
                $"置換が完了しました。\n{outputPath}",
                $"Replacement complete.\n{outputPath}",
                $"替换完成。\n{outputPath}"));
    }

    /// <summary>
    /// MMEの仕様上、パス中に "UserFile" フォルダが現れると、EMMはそこから手前を切り捨てて相対化して保存する。
    /// このアプリはこれを一般的な相対パスとして識別する。
    /// </summary>
    private static bool IsUserFileRelative(string value)
    {
        var local = value.Trim().Replace('/', '\\');
        return local.Equals("UserFile", StringComparison.OrdinalIgnoreCase) ||
               local.StartsWith("UserFile\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>置換元フォルダの配下に実在する "UserFile" という名前のフォルダを探す。複数あれば最も浅いものを使う。</summary>
    private static string? FindUserFileFolder(string sourceRoot)
    {
        if (!Directory.Exists(sourceRoot)) return null;
        try
        {
            return Directory.EnumerateDirectories(sourceRoot, "UserFile", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                .OrderBy(path => path.Count(c => c == Path.DirectorySeparatorChar))
                .FirstOrDefault();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// UserFile相対パスを絶対パスへ復元する。
    /// 1. まず置換元フォルダ配下に実在するUserFileフォルダ（収集済みプロジェクト同梱ケース）を試す。
    /// 2. 無ければMMD実行ファイルの隣のUserFile（一般的なMME規約）を試す。
    /// どちらも見つからなければ復元失敗。
    /// </summary>
    private static bool TryResolveUserFileAbsolute(string relativeValue, string? bundledUserFileFolder, string mmdExecutablePath, out string absolutePath, out bool isBundled)
    {
        absolutePath = "";
        isBundled = false;
        var suffix = relativeValue.Trim().Replace('/', '\\');
        suffix = suffix.Equals("UserFile", StringComparison.OrdinalIgnoreCase) ? "" : suffix["UserFile\\".Length..];

        if (bundledUserFileFolder != null)
        {
            var candidate = Path.GetFullPath(Path.Combine(bundledUserFileFolder, suffix));
            if (File.Exists(candidate)) { absolutePath = candidate; isBundled = true; return true; }
        }
        if (File.Exists(mmdExecutablePath))
        {
            var mmdRoot = Path.GetDirectoryName(mmdExecutablePath) ?? "";
            var candidate = Path.GetFullPath(Path.Combine(mmdRoot, "UserFile", suffix));
            if (File.Exists(candidate)) { absolutePath = candidate; isBundled = false; return true; }
        }
        return false;
    }

    /// <summary>
    /// クローンしたプロジェクトとEMM文書だけを見る。開いている編集セッション（Project本体や
    /// ファイルパスページの行、EmmTabsDataなど）には一切触れない。
    /// UserFile相対のEMM参照は、置換元フォルダに同梱されている実体だけを絶対パスへ復元して置換対象にする。
    /// 置換元フォルダの外（MMD実行ファイル隣の共有置き場）で見つかったものはプロジェクトの移動と無関係なので変更せず、
    /// どちらでも見つからなかったものは安全側に倒して置換を中止する対象として報告する。
    /// </summary>
    private static List<RootPathTarget> BuildRootPathTargets(
        PolygonMovieMaker clone, EmmIO.EmmDocument doc, string sourceRoot, string? bundledUserFileFolder, string mmdExecutablePath,
        out List<(string Name, string Path)> externalUserFile, out List<(string Name, string Path)> unresolvedUserFile)
    {
        var result = new List<RootPathTarget>();
        var external = new List<(string Name, string Path)>();
        var unresolved = new List<(string Name, string Path)>();

        void AddPathTarget(string type, string name, string? path, Action<string> apply)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (!IsUserFileRelative(path)) { result.Add(new RootPathTarget(type, name, NormalizePath(path), apply)); return; }
            if (!TryResolveUserFileAbsolute(path, bundledUserFileFolder, mmdExecutablePath, out var absolute, out var isBundled))
            {
                unresolved.Add((name, path));
                return;
            }
            if (!isBundled) { external.Add((name, path)); return; }
            result.Add(new RootPathTarget(type, name, absolute, apply));
        }

        foreach (var model in clone.Models) AddPathTarget("PMM Model", model.Name ?? "", model.Path, value => model.Path = value.Replace('/', '\\'));
        foreach (var accessory in clone.Accessories) AddPathTarget("PMM Accessory", accessory.Name ?? "", accessory.Path, value => accessory.Path = value.Replace('/', '\\'));
        AddPathTarget("PMM Media", "Audio", clone.BackGround.Audio, value => clone.BackGround.Audio = value.Replace('/', '\\'));
        AddPathTarget("PMM Media", "Video", clone.BackGround.Video, value => clone.BackGround.Video = value.Replace('/', '\\'));
        AddPathTarget("PMM Media", "Image", clone.BackGround.Image, value => clone.BackGround.Image = value.Replace('/', '\\'));

        foreach (var obj in doc.Objects)
        {
            var target = obj;
            AddPathTarget(obj is EmmIO.EmmModel ? "EMM Model" : "EMM Accessory", obj.Name, obj.Path, value => target.Path = value.Replace('/', '\\'));
        }
        foreach (var effect in doc.EffectSettings)
        {
            if (effect.Default != null) AddMaterialTarget(effect.Default, effect.Name, AddPathTarget);
            foreach (var setting in effect.ObjectSettings)
            {
                AddMaterialTarget(setting.Material, setting.Object.Name, AddPathTarget);
                foreach (var subset in setting.Subsets) AddMaterialTarget(subset, setting.Object.Name, AddPathTarget);
            }
        }

        externalUserFile = external;
        unresolvedUserFile = unresolved;
        return result;
    }

    /// <summary>
    /// "none" はEMMの正当な値（明示的に未割り当て）で、ファイルパスではない（EmmMaterial.Path参照）。
    /// 拡張子を持たない値は同様にパスとして扱わない。
    /// </summary>
    private static void AddMaterialTarget(EmmIO.EmmMaterial material, string name, Action<string, string, string?, Action<string>> addPathTarget)
    {
        if (material.Path == null || !IsEmmFilePath(material.Path)) return;
        addPathTarget("EMM Effect", name, material.Path, value => material.Path = value.Replace('/', '\\'));
    }

    private static bool TryNormalizeFolder(string? value, out string folder)
    {
        folder = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            var local = value.Trim().Trim('"').Replace('/', Path.DirectorySeparatorChar);
            if (!Path.IsPathRooted(local)) return false;
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(local));
            return folder.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryReplaceFolder(string value, string sourceRoot, string destinationRoot, out string replacement)
    {
        replacement = "";
        try
        {
            var local = value.Trim().Replace('/', Path.DirectorySeparatorChar);
            if (!Path.IsPathRooted(local)) return false;
            var fullPath = Path.GetFullPath(local);
            var sourcePrefix = sourceRoot.EndsWith(Path.DirectorySeparatorChar) ? sourceRoot : sourceRoot + Path.DirectorySeparatorChar;
            string relative;
            if (fullPath.Equals(sourceRoot, StringComparison.OrdinalIgnoreCase)) relative = "";
            else if (fullPath.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase)) relative = fullPath[sourcePrefix.Length..];
            else return false;
            replacement = Path.GetFullPath(Path.Combine(destinationRoot, relative));
            return true;
        }
        catch
        {
            return false;
        }
    }
}
