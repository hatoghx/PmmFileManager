using Avalonia.Controls;
using Avalonia.Interactivity;
using MmdAssetMethods.Pmm;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PmmFileManager;

public partial class MainWindow
{
    internal readonly ObservableCollection<PathRow> SceneImportRows = [];
    private TextBox SceneSourcePathBox = null!;
    private ListBox SceneImportList = null!;
    private PolygonMovieMaker? _sceneSourceProject;
    private string _sceneSourcePmmPath = "";
    private string _sceneSourceEmmPath = "";
    private string _sceneSourceEmmText = "";

    private void InitializeSceneImport()
    {
        SceneSourcePathBox = this.FindControl<TextBox>("SceneSourcePathBox")!;
        SceneImportList = this.FindControl<ListBox>("SceneImportList")!;
        SceneImportList.ItemsSource = SceneImportRows;
        ResetSceneImportRows();
    }

    /// <summary>移植元PMMの読込状態を空にする。新規作成時とエラー時の両方から呼ぶ。</summary>
    private void ClearSceneImportSource()
    {
        _sceneSourceProject = null;
        _sceneSourcePmmPath = "";
        _sceneSourceEmmPath = "";
        _sceneSourceEmmText = "";
        SceneSourcePathBox.Text = "";
        ResetSceneImportRows();
    }

    private void ResetSceneImportRows()
    {
        SceneImportRows.Clear();
        for (var index = 0; index < PlaceholderRowCount; index++) SceneImportRows.Add(new PathRow { SourceIndex = -1 });
    }

    private void RenderOrderSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Project == null || Project.Models.Count == 0 || RenderOrderList.SelectedItem != null) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (RenderOrderList.SelectedItem == null && RenderOrderRows.Count > 0) RenderOrderList.SelectedItem = RenderOrderRows[^1];
        });
    }

    private async void SelectSceneSource(object? sender, RoutedEventArgs e)
    {
        var path = await PickOpen(Tr("移植元PMMを選択", "Select source PMM", "选择源PMM"), "*.pmm", "PMM Files");
        if (path == null || LoadingOverlay.IsVisible) return;

        await BeginLoadingAsync();
        try
        {
            var codePage = CurrentCodePage;
            var loaded = await Task.Run(() =>
            {
                var source = new PolygonMovieMaker();
                ReadPmm(path, source, codePage);
                var emmPath = Path.ChangeExtension(path, ".emm");
                var emmText = File.Exists(emmPath) ? File.ReadAllText(emmPath, EncodingFor(codePage)) : "";
                return (Project: source, EmmPath: emmPath, EmmText: emmText);
            });

            _sceneSourceProject = loaded.Project;
            _sceneSourcePmmPath = Path.GetFullPath(path);
            _sceneSourceEmmPath = loaded.EmmPath;
            _sceneSourceEmmText = loaded.EmmText;
            SceneSourcePathBox.Text = Path.GetFileName(_sceneSourcePmmPath);
            SceneImportRows.Clear();
            var sourceKeys = BuildEmmObjectKeys(loaded.Project);
            foreach (var model in loaded.Project.Models.OrderBy(model => loaded.Project.GetRenderOrder(model) ?? byte.MaxValue))
            {
                var index = loaded.Project.Models.IndexOf(model);
                SceneImportRows.Add(new PathRow { Key = sourceKeys[model][3..], Name = model.Name ?? "", Path = NormalizePath(model.Path), OriginalPath = NormalizePath(model.Path), SourceIndex = index });
            }
            if (SceneImportRows.Count == 0) ResetSceneImportRows();
            AddLog($"Scene source loaded: {Path.GetFileName(path)} / Model {SceneImportRows.Count} / EMM {(_sceneSourceEmmText.Length == 0 ? "missing" : "loaded")}");
        }
        catch (Exception ex)
        {
            ClearSceneImportSource();
            AddLog(ex.ToString());
            await ShowMessage(Tr("移植元読込エラー", "Source Load Error", "源文件加载错误"), ex.Message);
        }
        finally
        {
            EndLoading();
        }
    }

    /// <summary>
    /// 複製/移植ページの下部ボタン行は、VCP/VMPの一括適用バーと同じくタブの外（共通の場所）に置く。
    /// タブごとに操作が異なる（複製/削除 と 移植/削除）ため、選択中のタブに応じて表示を切り替える。
    /// </summary>
    private void OperationTabsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // TabControlはXAML初期化中（InitializeComponentがFindControlで他のフィールドを埋める前）に
        // 既定選択(index 0)を確定させるためこのイベントを1回発火させる。その時点ではDuplicateButtonBar/
        // ImportButtonBarがまだnullなのでガードする。
        if (DuplicateButtonBar == null || ImportButtonBar == null || OperationTabs == null) return;
        var isImport = OperationTabs.SelectedIndex == 1;
        DuplicateButtonBar.IsVisible = !isImport;
        ImportButtonBar.IsVisible = isImport;
    }

    private async void ImportSceneModels(object? sender, RoutedEventArgs e)
    {
        if (Project == null)
        {
            await ShowMessage(Tr("警告", "Warning", "警告"), Tr("移植先PMMが読み込まれていません。", "The destination PMM is not loaded.", "目标PMM未加载。"));
            return;
        }
        if (_sceneSourceProject == null)
        {
            await ShowMessage(Tr("警告", "Warning", "警告"), Tr("移植元PMMを選択してください。", "Select a source PMM.", "请选择源PMM。"));
            return;
        }
        if (string.IsNullOrEmpty(EmmPath) || _emmSourceText.Length == 0)
        {
            await ShowMessage(Tr("移植できません", "Cannot Import", "无法导入"), Tr("移植先PMMと同名のEMMが読み込まれていません。", "The EMM matching the destination PMM is not loaded.", "未加载与目标PMM同名的EMM。"));
            return;
        }
        if (_sceneSourceEmmText.Length == 0 || !File.Exists(_sceneSourceEmmPath))
        {
            await ShowMessage(Tr("移植できません", "Cannot Import", "无法导入"), Tr("移植元PMMと同名のEMMがありません。", "The EMM matching the source PMM is missing.", "缺少与源PMM同名的EMM。"));
            return;
        }

        var selectedIds = (SceneImportList.SelectedItems ?? Array.Empty<object>()).OfType<PathRow>()
            .Select(row => row.SourceIndex).Where(index => index >= 0 && index < _sceneSourceProject.Models.Count).Distinct().ToHashSet();
        if (selectedIds.Count == 0)
        {
            await ShowMessage(Tr("警告", "Warning", "警告"), Tr("移植するモデルを選択してください。", "Select one or more models to import.", "请选择要导入的模型。"));
            return;
        }
        if (Project.Models.Count + selectedIds.Count > byte.MaxValue)
        {
            await ShowMessage(Tr("移植できません", "Cannot Import", "无法导入"), Tr("モデル数がPMMの上限255を超えます。", "The model count would exceed the PMM limit of 255.", "模型数量将超过PMM的255个上限。"));
            return;
        }

        var destinationTarget = RenderOrderList.SelectedItem is PathRow { SourceIndex: >= 0 } targetRow && targetRow.SourceIndex < Project.Models.Count
            ? Project.Models[targetRow.SourceIndex]
            : Project.Models.OrderBy(model => Project.GetRenderOrder(model) ?? byte.MaxValue).LastOrDefault();

        ApplyPathRows();
        var destinationEmmBefore = BuildEmmText();
        var destinationModelsBefore = Project.Models.ToArray();
        var destinationRenderBefore = destinationModelsBefore.OrderBy(model => Project.GetRenderOrder(model) ?? byte.MaxValue).ToArray();
        var destinationCalculateBefore = destinationModelsBefore.OrderBy(model => Project.GetCalculateOrder(model) ?? byte.MaxValue).ToArray();
        var oldKeys = CaptureEmmObjectKeys();
        var changed = false;

        try
        {
            var sources = _sceneSourceProject.Models.Where(model => selectedIds.Contains(_sceneSourceProject.Models.IndexOf(model))).ToArray();
            var sourceToClone = new Dictionary<PmmModel, PmmModel>();
            var sourceBoneMaps = new Dictionary<PmmModel, Dictionary<PmmBone, PmmBone>>();
            foreach (var source in sources)
            {
                var clone = DeepCopyModel(source, out var boneMap);
                sourceToClone.Add(source, clone);
                sourceBoneMaps.Add(source, boneMap);
                _itemOrigins[clone] = "Transplanted";
            }

            var clearedParents = RemapImportedOutsideParents(sourceToClone, sourceBoneMaps);
            foreach (var source in sources) Project.Models.Add(sourceToClone[source]);
            changed = true;

            var importedRender = _sceneSourceProject.Models.OrderBy(model => _sceneSourceProject.GetRenderOrder(model) ?? byte.MaxValue)
                .Where(sourceToClone.ContainsKey).Select(model => sourceToClone[model]).ToArray();
            var importedCalculate = _sceneSourceProject.Models.OrderBy(model => _sceneSourceProject.GetCalculateOrder(model) ?? byte.MaxValue)
                .Where(sourceToClone.ContainsKey).Select(model => sourceToClone[model]).ToArray();
            var renderInsertIndex = destinationTarget == null ? destinationRenderBefore.Length : Array.IndexOf(destinationRenderBefore, destinationTarget) + 1;
            if (renderInsertIndex <= 0) renderInsertIndex = destinationRenderBefore.Length;
            var desiredRender = destinationRenderBefore.Take(renderInsertIndex).Concat(importedRender).Concat(destinationRenderBefore.Skip(renderInsertIndex)).ToArray();
            var desiredCalculate = destinationCalculateBefore.Concat(importedCalculate).ToArray();
            for (var index = 0; index < desiredRender.Length; index++) Project.SetRenderOrder(desiredRender[index], (byte)index);
            for (var index = 0; index < desiredCalculate.Length; index++) Project.SetCalculateOrder(desiredCalculate[index], (byte)index);

            var newKeys = BuildEmmObjectKeys();
            var rewrittenDestination = RewriteEmmObjectKeys(destinationEmmBefore, oldKeys, newKeys, new Dictionary<object, object>(), new HashSet<object>());
            var sourceKeys = BuildEmmObjectKeys(_sceneSourceProject);
            var importedKeyMap = sourceToClone.ToDictionary(pair => sourceKeys[pair.Key], pair => newKeys[pair.Value], StringComparer.OrdinalIgnoreCase);
            var mergedEmm = MergeImportedEmmRows(rewrittenDestination, _sceneSourceEmmText, importedKeyMap, out var importedEmmRows, out var skippedEmmRows);

            ClearEditHistory();
            RefreshProjectRows(sourceToClone.Values.ToArray());
            LoadEmmText(mergedEmm, EmmPath);
            await RefreshAfterModelOperation();
            AddLog($"Models transplanted: {sources.Length} / cleared outside parents {clearedParents} / EMM rows imported {importedEmmRows} skipped {skippedEmmRows}");
            // 取り込めなかった設定は黙って捨てず件数を出す。移植先に無いエフェクトタブの分。
            var skippedNote = skippedEmmRows == 0 ? "" : Tr(
                $"\n移植先に無いエフェクトタブの設定 {skippedEmmRows}件は取り込んでいません。",
                $"\n{skippedEmmRows} setting(s) belonging to effect tabs missing in the destination were not imported.",
                $"\n有 {skippedEmmRows} 项设置属于目标中不存在的效果标签，未被导入。");
            await ShowMessage(Tr("モデル移植", "Model Transplant", "模型移植"), Tr(
                $"モデル {sources.Length}件を移植しました。\n解除した未選択モデルへの外部親 {clearedParents}件",
                $"Transplanted {sources.Length} model(s).\nExternal-parent links to unselected models cleared: {clearedParents}",
                $"已移植 {sources.Length} 个模型。\n已清除指向未选模型的外部亲：{clearedParents}") + skippedNote);
        }
        catch (Exception ex)
        {
            if (changed)
            {
                Project.Models.Clear();
                foreach (var model in destinationModelsBefore) Project.Models.Add(model);
                for (var index = 0; index < destinationRenderBefore.Length; index++) Project.SetRenderOrder(destinationRenderBefore[index], (byte)index);
                for (var index = 0; index < destinationCalculateBefore.Length; index++) Project.SetCalculateOrder(destinationCalculateBefore[index], (byte)index);
                RefreshProjectRows([]);
                LoadEmmText(destinationEmmBefore, EmmPath);
            }
            AddLog(ex.ToString());
            await ShowMessage(Tr("モデル移植エラー", "Model Transplant Error", "模型移植错误"), ex.Message);
        }
    }

    private static int RemapImportedOutsideParents(IReadOnlyDictionary<PmmModel, PmmModel> sourceToClone, IReadOnlyDictionary<PmmModel, Dictionary<PmmBone, PmmBone>> sourceBoneMaps)
    {
        var cleared = 0;
        foreach (var pair in sourceToClone)
        {
            var clone = pair.Value;
            var states = clone.CurrentConfig.OutsideParent.Values.Concat(clone.ConfigFrames.SelectMany(frame => frame.OutsideParent.Values));
            foreach (var state in states)
            {
                if (state.ParentModel == null || state.ParentModel is PmmGroundAsParent) continue;
                if (sourceToClone.TryGetValue(state.ParentModel, out var parentClone))
                {
                    var parentSource = state.ParentModel;
                    state.ParentModel = parentClone;
                    state.ParentBone = state.ParentBone != null && sourceBoneMaps[parentSource].TryGetValue(state.ParentBone, out var parentBone) ? parentBone : null;
                }
                else
                {
                    state.ParentModel = null;
                    state.ParentBone = null;
                    cleared++;
                }
            }
        }
        return cleared;
    }

    /// <summary>
    /// 移植元 EMM から、移植したオブジェクトに紐づく設定を取り込む。
    /// キー名の対応付けだけ渡して <see cref="EmmIO.EmmMerge"/> に任せる。
    /// </summary>
    private static string MergeImportedEmmRows(string destinationText, string sourceText, IReadOnlyDictionary<string, string> keyMap, out int importedRows, out int skippedRows) =>
        EmmIO.EmmMerge.Import(
            EmmIO.EmmDocument.Parse(destinationText),
            EmmIO.EmmDocument.Parse(sourceText),
            keyMap, out importedRows, out skippedRows).ToText();
}
