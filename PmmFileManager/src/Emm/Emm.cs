using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    private sealed class EmmSectionData
    {
        public string Header { get; init; } = "";
        public string Name { get; init; } = "";
        public List<string> Lines { get; } = [];
        public List<string> Hidden { get; } = [];
        public List<(string Key, string Value)> Skipped { get; } = [];
    }

    private readonly List<EmmSectionData> _emmSections = [];
    private readonly List<(string Key, string Path)> _emmPmdObjects = [];
    private readonly List<(string Key, string Path)> _emmAcsObjects = [];
    private string _emmSourceText = "";
    private static readonly Regex EmmObjectKey = new(@"^(Pmd|Acs)\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private void LoadMatchingEmm()
    {
        if (string.IsNullOrEmpty(PmmPath)) return;
        var path = Path.ChangeExtension(PmmPath, ".emm");
        if (File.Exists(path)) LoadEmmFile(path);
        else { EmmPath = ""; _emmSourceText = ""; _emmSections.Clear(); EmmTabsData.Clear(); _emmPmdObjects.Clear(); _emmAcsObjects.Clear(); ApplyEmmObjectKeys(); }
    }

    private void LoadEmmObjects(string text)
    {
        _emmPmdObjects.Clear(); _emmAcsObjects.Clear();
        var effectAt = text.IndexOf("[Effect]", StringComparison.Ordinal);
        var objectText = effectAt >= 0 ? text[..effectAt] : "";
        foreach (var raw in objectText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var at = raw.IndexOf('='); if (at < 0) continue;
            var key = raw[..at].Trim(); var path = raw[(at + 1)..].Trim();
            if (key.StartsWith("Pmd", StringComparison.Ordinal) && key.Length > 3) _emmPmdObjects.Add((key, path));
            else if (key.StartsWith("Acs", StringComparison.Ordinal) && key.Length > 3) _emmAcsObjects.Add((key, path));
        }
        ApplyEmmObjectKeys();
    }

    private void ApplyEmmObjectKeys()
    {
        foreach (var row in Models) row.EmmKey = "";
        foreach (var row in Accessories) row.EmmKey = "";
        var pmdKeys = _emmPmdObjects.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var acsKeys = _emmAcsObjects.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var row in Models)
        {
            var key = $"Pmd{row.Key}";
            if (pmdKeys.Contains(key)) row.EmmKey = key;
        }
        foreach (var row in Accessories)
        {
            var key = $"Acs{row.Key}";
            if (acsKeys.Contains(key)) row.EmmKey = key;
        }
    }
    private static bool IsEffectSection(string name) => Regex.IsMatch(name.Trim(), @"^Effect\s*@?", RegexOptions.IgnoreCase);

    private static string EmmTabName(string name)
    {
        var value = name.Trim();
        var match = Regex.Match(value, @"^Effect\s*@\s*(.+)$", RegexOptions.IgnoreCase);
        if (match.Success) return match.Groups[1].Value.Trim();
        if (value.Equals("Effect", StringComparison.OrdinalIgnoreCase)) return "Main";
        match = Regex.Match(value, @"^Effect\s*(.+)$", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim() : value;
    }

    private static (string? Base, string Suffix) SplitEmmKey(string key)
    {
        var match = EmmObjectKey.Match(key.Trim());
        return match.Success ? (match.Value, key.Trim()[match.Length..]) : (null, key.Trim());
    }

    private static bool SkipEmmRow(string key, string value)
    {
        if (Regex.IsMatch(key.Trim(), @"^(Pmd|Acs)", RegexOptions.IgnoreCase) &&
            (value.Equals("false", StringComparison.OrdinalIgnoreCase) || value.Equals("none", StringComparison.OrdinalIgnoreCase) || value.Length == 0)) return true;
        return !IsEmmFilePath(value);
    }

    private static bool IsEmmFilePath(string value)
    {
        var extension = Path.GetExtension(value.Trim());
        return extension.Length is > 1 and <= 16 && extension.Skip(1).All(char.IsLetterOrDigit);
    }

    private string DisplayEmmKey(string key, bool child)
    {
        var (baseKey, suffix) = SplitEmmKey(key);
        var display = key;
        if (baseKey != null)
        {
            var row = Models.Concat(Accessories).FirstOrDefault(x => x.EmmKey.Equals(baseKey, StringComparison.OrdinalIgnoreCase));
            display = (row?.Name ?? baseKey) + suffix;
        }
        return child ? "    " + display : display;
    }

    private void AddEmmRow(EmmTab tab, string key, string value, bool child)
    {
        var shown = string.IsNullOrEmpty(value) ? "none" : value.Replace('\\', '/');
        tab.Rows.Add(new EmmRow { Section = tab.Section, Key = DisplayEmmKey(key, child), OriginalKey = key, Value = shown, OriginalValue = shown, KeyWidth = _emmColumnWidth });
    }

    private void PopulateEmmTab(EmmTab tab, List<(string Key, string Value)> pairs)
    {
        var groups = new Dictionary<string, (List<(string Key, string Value)> Rows, string? BaseValue)>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var pair in pairs)
        {
            var (baseKey, suffix) = SplitEmmKey(pair.Key);
            var groupKey = baseKey ?? pair.Key.Trim();
            if (!groups.TryGetValue(groupKey, out var group)) { group = ([], null); groups[groupKey] = group; order.Add(groupKey); }
            if (baseKey != null && suffix.Equals(".show", StringComparison.OrdinalIgnoreCase)) continue;
            if (baseKey != null && suffix.Length == 0 && group.BaseValue == null) { groups[groupKey] = (group.Rows, pair.Value); continue; }
            group.Rows.Add(pair); groups[groupKey] = group;
        }
        foreach (var groupKey in order)
        {
            var group = groups[groupKey];
            var baseValue = group.BaseValue ?? "";
            var isBase = Regex.IsMatch(groupKey, @"^(Pmd|Acs)\d+$", RegexOptions.IgnoreCase);
            if (isBase)
            {
                if (SkipEmmRow(groupKey, baseValue)) continue;
                AddEmmRow(tab, groupKey, baseValue, false);
                foreach (var row in group.Rows.Where(x => !SkipEmmRow(x.Key, x.Value))) AddEmmRow(tab, row.Key, row.Value, true);
            }
            else if (group.Rows.Count == 0)
            {
                if (!SkipEmmRow(groupKey, baseValue)) AddEmmRow(tab, groupKey, baseValue, false);
            }
            else if (group.Rows.Count == 1 && group.BaseValue == null)
            {
                var row = group.Rows[0]; if (!SkipEmmRow(row.Key, row.Value)) AddEmmRow(tab, row.Key, row.Value, false);
            }
            else
            {
                var visible = group.Rows.Where(x => !SkipEmmRow(x.Key, x.Value)).ToList();
                if (visible.Count == 0 && SkipEmmRow(groupKey, baseValue)) continue;
                AddEmmRow(tab, groupKey, baseValue, false);
                foreach (var row in visible) AddEmmRow(tab, row.Key, row.Value, true);
            }
        }
    }

    private void LoadEmmFile(string path)
    {
        try
        {
            LoadEmmText(File.ReadAllText(path, EncodingFor(CurrentCodePage)), path);
        }
        catch (Exception ex)
        {
            EmmPath = ""; _emmSourceText = ""; _emmSections.Clear(); EmmTabsData.Clear(); _emmPmdObjects.Clear(); _emmAcsObjects.Clear(); ApplyEmmObjectKeys();
            AddLog(ex.ToString());
        }
    }

    private void LoadEmmText(string text, string path)
    {
        _emmSourceText = text;
        _emmSections.Clear(); EmmTabsData.Clear();
        LoadEmmObjects(text);
        EmmSectionData? current = null;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var trimmed = raw.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length >= 2)
            {
                current = new EmmSectionData { Header = raw, Name = trimmed[1..^1].Trim() };
                _emmSections.Add(current); continue;
            }
            if (current != null && trimmed.Length != 0) current.Lines.Add(raw);
        }
        foreach (var section in _emmSections.Where(x => IsEffectSection(x.Name)))
        {
            var tab = new EmmTab { Header = EmmTabName(section.Name), Section = section.Name };
            var pairs = new List<(string Key, string Value)>();
            foreach (var raw in section.Lines)
            {
                var at = raw.IndexOf('='); if (at < 0) continue;
                var key = raw[..at].Trim(); var value = raw[(at + 1)..].Trim();
                if (key.Equals("owner", StringComparison.OrdinalIgnoreCase) || key.Equals("default", StringComparison.OrdinalIgnoreCase)) section.Hidden.Add(raw);
                else if (SkipEmmRow(key, value)) section.Skipped.Add((key, value));
                else pairs.Add((key, value));
            }
            PopulateEmmTab(tab, pairs); EmmTabsData.Add(tab);
        }
        EmmPath = Path.GetFullPath(path);
        if (EmmTabsData.Count > 0) EmmTabs.SelectedIndex = 0;
        AddLog($"EMM loaded: {Path.GetFileName(path)}"); UpdatePathChecks();
    }

    private string BuildEmmText()
    {
        if (_emmSourceText.Length == 0) return "";
        var objectMap = Models.Concat(Accessories)
            .Where(x => !string.IsNullOrEmpty(x.EmmKey) && !x.Path.Equals(x.OriginalPath, StringComparison.Ordinal))
            .ToDictionary(x => x.EmmKey, x => x.Path.Replace('/', (char)92), StringComparer.Ordinal);
        var effectMap = EmmTabsData.SelectMany(x => x.Rows)
            .Where(x => !x.Value.Equals(x.OriginalValue, StringComparison.Ordinal))
            .ToDictionary(x => (x.Section, x.OriginalKey), x => x.Value.Replace('/', (char)92));
        var lines = _emmSourceText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var section = "";
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length >= 2)
            {
                section = trimmed[1..^1].Trim();
                continue;
            }

            var at = raw.IndexOf('=');
            if (at < 0) continue;
            var key = raw[..at].Trim();
            if (section.Equals("Object", StringComparison.Ordinal) && objectMap.TryGetValue(key, out var objectPath))
            {
                lines[i] = ReplaceEmmValue(raw, at, objectPath);
            }
            else if (IsEffectSection(section) && effectMap.TryGetValue((section, key), out var effectPath))
            {
                lines[i] = ReplaceEmmValue(raw, at, effectPath);
            }
        }
        return EmmIO.EmmDocument.Parse(string.Join("\r\n", lines)).ToText();
    }

    private static string ReplaceEmmValue(string line, int equalsIndex, string value)
    {
        var valueStart = equalsIndex + 1;
        while (valueStart < line.Length && char.IsWhiteSpace(line[valueStart])) valueStart++;
        return line[..valueStart] + value;
    }

private async Task<bool> SaveMatchingEmm(string pmmOutput)
    {
        if (string.IsNullOrEmpty(EmmPath) || _emmSections.Count == 0) return false;
        return await SaveEmmFile(Path.ChangeExtension(pmmOutput, ".emm"));
    }

    private async Task<bool> SaveEmmFile(string path)
    {
        try
        {
            if (!path.EndsWith(".emm", StringComparison.OrdinalIgnoreCase)) path += ".emm";
            File.WriteAllText(path, BuildEmmText(), EncodingFor(CurrentCodePage));
            EmmPath = Path.GetFullPath(path);
            UpdateEmmObjectPaths(_emmPmdObjects, Models);
            UpdateEmmObjectPaths(_emmAcsObjects, Accessories);
            UpdatePathChecks(); AddLog($"EMM saved: {path}"); return true;
        }
        catch (Exception ex) { AddLog(ex.ToString()); await ShowMessage(Tr("EMM保存エラー", "EMM Save Error", "EMM保存错误"), ex.Message); return false; }
    }

    private static void UpdateEmmObjectPaths(List<(string Key, string Path)> objects, IEnumerable<PathRow> rows)
    {
        var paths = rows.Where(x => !string.IsNullOrEmpty(x.EmmKey))
            .GroupBy(x => x.EmmKey, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.First().Path.Replace('/', (char)92), StringComparer.Ordinal);
        for (var i = 0; i < objects.Count; i++)
            if (paths.TryGetValue(objects[i].Key, out var path)) objects[i] = (objects[i].Key, path);
    }

    private ListBox CurrentEmmList() => EmmRowsList;
    private void EmmTabChanged(object? sender, SelectionChangedEventArgs e) =>
        EmmRowsList.ItemsSource = EmmTabs.SelectedItem is EmmTab tab ? tab.Rows : null;
    private IEnumerable<EmmRow> SelectedEmmRows() => (CurrentEmmList().SelectedItems ?? Array.Empty<object>()).OfType<EmmRow>();

    private void SearchEmm(object? sender, RoutedEventArgs e)
    {
        var text = SearchText.Text ?? "";
        ClearSearchHighlights();
        if (text.Length == 0 || EmmTabs.SelectedItem is not EmmTab tab) return;
        var matches = tab.Rows.Where(row => row.Key.Contains(text, StringComparison.OrdinalIgnoreCase) || row.Value.Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        var list = CurrentEmmList();
        list.SelectedItems?.Clear();
        foreach (var row in matches)
        {
            SetEmmHighlight(row, text);
            list.SelectedItems?.Add(row);
        }
        if (matches.Length > 0) list.ScrollIntoView(matches[0]);
    }

    private void ReplaceEmm(object? sender, RoutedEventArgs e)
    {
        var from = SearchText.Text ?? ""; if (from.Length == 0) return;
        foreach (var row in SelectedEmmRows()) row.Value = row.Value.Replace(from, ReplaceText.Text ?? "", StringComparison.OrdinalIgnoreCase);
        UpdatePathChecks();
    }

    private void ClearEmmSelection(object? sender, RoutedEventArgs e) { foreach (var row in SelectedEmmRows()) row.Value = "none"; }
    private void ResetEmm(object? sender, RoutedEventArgs e) { foreach (var row in SelectedEmmRows()) row.Value = row.OriginalValue; }
private void EmmDragOver(object? sender, DragEventArgs e)
    {
        var path = DroppedFilePath(e);
        var extension = Path.GetExtension(path ?? "");
        var valid = extension.Equals(".fx", StringComparison.OrdinalIgnoreCase) || extension.Equals(".fxsub", StringComparison.OrdinalIgnoreCase);
        e.DragEffects = valid ? DragDropEffects.Copy : DragDropEffects.None;
        SetDropHover(sender as Control, valid); e.Handled = true;
    }

    private void EmmDragLeave(object? sender, DragEventArgs e)
    {
        SetDropHover(sender as Control, false); e.Handled = true;
    }

    private void EmmDrop(object? sender, DragEventArgs e)
    {
        SetDropHover(sender as Control, false);
        if (sender is Control { Tag: EmmRow row })
        {
            var path = DroppedFilePath(e);
            var extension = Path.GetExtension(path ?? "");
            if (path != null && (extension.Equals(".fx", StringComparison.OrdinalIgnoreCase) || extension.Equals(".fxsub", StringComparison.OrdinalIgnoreCase))) row.Value = path.Replace((char)92, '/');
        }
        e.Handled = true;
    }
}
