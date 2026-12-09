using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Threading;

namespace PmmFileManager;

public partial class MainWindow
{
    private readonly HashSet<PathRow> _trackedPathRows = [];
    private bool _pathCheckRefreshQueued;

    private void InitializePathCheckTracking()
    {
        TrackPathCollection(Models);
        TrackPathCollection(Accessories);
        TrackPathCollection(Media);
        SynchronizePathTracking();
    }

    private void TrackPathCollection(ObservableCollection<PathRow> rows) =>
        rows.CollectionChanged += (_, _) => SynchronizePathTracking();

    private void SynchronizePathTracking()
    {
        var current = Models.Concat(Accessories).Concat(Media).ToHashSet();
        foreach (var row in _trackedPathRows.Where(row => !current.Contains(row)).ToArray())
        {
            row.PropertyChanged -= PathRowChanged;
            _trackedPathRows.Remove(row);
        }
        foreach (var row in current.Where(row => !_trackedPathRows.Contains(row)))
        {
            row.PropertyChanged += PathRowChanged;
            _trackedPathRows.Add(row);
        }
        QueuePathCheckRefresh();
    }

    private void PathRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PathRow.Path) or nameof(PathRow.Enabled) or nameof(PathRow.Name) or nameof(PathRow.Key)) QueuePathCheckRefresh();
    }

    private void QueuePathCheckRefresh()
    {
        if (_pathCheckRefreshQueued) return;
        _pathCheckRefreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _pathCheckRefreshQueued = false;
            RefreshPathCheck();
        });
    }

    private List<PathCheckRow> CheckOutputPaths()
    {
        if (Project == null) return [];

        var rows = Models.Select(row => (Row: row, Type: "Model"))
            .Concat(Accessories.Select(row => (Row: row, Type: "Accessory")))
            .OrderBy(item => int.TryParse(item.Row.Key, out var id) ? id : int.MaxValue);
        var encoding = EncodingFor(CurrentCodePage);
        var strictEncoding = Encoding.GetEncoding(CurrentCodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

        var mediaRows = Media.OrderBy(row => row.SourceIndex).Take(3).Select(row =>
        {
            var value = (row.Path ?? "").Trim();
            var localPath = value.Replace('/', Path.DirectorySeparatorChar);
            return new PathCheckRow
            {
                IsValid = !row.Enabled || File.Exists(localPath),
                IsEncodingValid = IsEncodable(strictEncoding, value),
                Id = "-",
                Type = row.SourceIndex switch { 0 => "BGM", 1 => "BGV", _ => "BGI" },
                Name = Path.GetFileName(localPath),
                Path = value,
                Bytes = encoding.GetByteCount(value),
                MaxBytes = 255
            };
        });

        var objectRows = rows.Select(item =>
        {
            var value = (item.Row.Path ?? "").Trim();
            var localPath = value.Replace('/', Path.DirectorySeparatorChar);
            return new PathCheckRow
            {
                IsValid = File.Exists(localPath),
                IsEncodingValid = IsEncodable(strictEncoding, value),
                Id = item.Row.Key,
                Type = item.Type,
                Name = item.Row.Name,
                Path = value,
                Bytes = encoding.GetByteCount(value),
                MaxBytes = 255
            };
        });
        return mediaRows.Concat(objectRows).ToList();
    }

    private static bool IsEncodable(Encoding encoding, string value)
    {
        try { encoding.GetByteCount(value); return true; }
        catch (EncoderFallbackException) { return false; }
    }

    /// <summary>検証ページのファイルパスタブを更新する。</summary>
    internal void RefreshPathCheck()
    {
        var rows = CheckOutputPaths();
        PathChecks.Clear();
        if (rows.Count == 0)
            for (var index = 0; index < PlaceholderRowCount; index++) PathChecks.Add(new PathCheckRow());
        else
            foreach (var row in rows) PathChecks.Add(row);
        UpdatePackageActionState();
    }

    /// <summary>
    /// 収集とパス再リンクは無関係な機能なので、それぞれ個別に有効化する。
    /// パス再リンクは壊れたパスを直す機能そのものなので、パスの妥当性を前提条件にしない。
    /// </summary>
    internal void UpdatePackageActionState()
    {
        if (CollectFilesRunButton == null || CollectAnalyzeButton == null || ReplaceFolderRunButton == null || MmdExecutablePathBox == null) return;
        var rows = CheckOutputPaths();
        var pathsValid = Project != null && rows.Count > 0 && rows.All(x => x.IsValid);
        var collectEnabled = pathsValid && File.Exists((MmdExecutablePathBox.Text ?? "").Trim());
        CollectFilesRunButton.IsEnabled = collectEnabled;
        CollectAnalyzeButton.IsEnabled = collectEnabled;
        ReplaceFolderRunButton.IsEnabled = Project != null;
    }
}
