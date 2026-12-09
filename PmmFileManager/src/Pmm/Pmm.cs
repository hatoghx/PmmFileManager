using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using MmdAssetMethods.Pmm;
using MmdAssetMethods.Pmm.ElementState;
using MmdAssetMethods.Pmm.Frame;
using MmdAssetMethods.Pmm.IO;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PmmFileManager;

public partial class MainWindow
{
    private const int PlaceholderRowCount = 3;
    private sealed record OrderHistoryState(string Kind, int[] Before, int[] After, int[] Selection);
    private sealed record DuplicateHistoryState(string Kind, object[] CollectionBefore, object[] CollectionAfter, object[] RenderBefore, object[] RenderAfter, object[] CalculateBefore, object[] CalculateAfter, object[] Sources, object[] Clones, int SplitBefore, int SplitAfter, string EmmBefore, string EmmAfter);
    private readonly Stack<OrderHistoryState> _orderUndo = [];
    private readonly Stack<OrderHistoryState> _orderRedo = [];
    private readonly Stack<DuplicateHistoryState> _duplicateUndo = [];
    private readonly Stack<DuplicateHistoryState> _duplicateRedo = [];
    private readonly Dictionary<object, string> _itemOrigins = new(ReferenceEqualityComparer.Instance);
    private readonly List<CheckRow> _sourcePathChecks = [];
    private bool _sourcePathChecksCaptured;

    private string ItemOrigin(object item) => _itemOrigins.GetValueOrDefault(item, "Original");

    private void ResetItemOrigins(PolygonMovieMaker project)
    {
        _itemOrigins.Clear();
        foreach (var item in project.Models.Cast<object>().Concat(project.Accessories)) _itemOrigins[item] = "Original";
    }

    private void ClearEditHistory()
    {
        _orderUndo.Clear(); _orderRedo.Clear(); _duplicateUndo.Clear(); _duplicateRedo.Clear();
    }

    private void LoadSampleData()
    {
        if (Models.Count > 0 || Accessories.Count > 0) return;
        for (var i = 0; i < PlaceholderRowCount; i++)
        {
            Models.Add(new PathRow { Key = "", Type = "Model", Name = "", Path = "", OriginalPath = "", SourceIndex = i });
            Accessories.Add(new PathRow { Key = "", Type = "Accessory", Name = "", Path = "", OriginalPath = "", SourceIndex = i });
        }
        Media.Add(new PathRow { Key = "Audio", Name = Tr("音源", "Audio", "音频"), Path = "", OriginalPath = "", Enabled = false, SourceIndex = 0 });
        Media.Add(new PathRow { Key = "Video", Name = Tr("背景動画", "BG video", "背景视频"), Path = "", OriginalPath = "", Enabled = false, SourceIndex = 1 });
        Media.Add(new PathRow { Key = "Image", Name = Tr("背景画像", "BG image", "背景图像"), Path = "", OriginalPath = "", Enabled = false, SourceIndex = 2 });
        RefreshOrderRows();
        ModelList.SelectedIndex = -1; OperationList.SelectedIndex = -1; AccessoryList.SelectedIndex = -1;
        LoadPlaceholderEmm(); UpdatePathChecks(); ResetCollectRows();
    }

    private void LoadPlaceholderEmm()
    {
        EmmTabsData.Clear();
        var tab = new EmmTab();
        for (var i = 0; i < PlaceholderRowCount; i++) tab.Rows.Add(new EmmRow { KeyWidth = _emmColumnWidth });
        EmmTabsData.Add(tab);
        EmmTabs.SelectedIndex = 0;
    }
    private static void ReadPmm(string path, PolygonMovieMaker pmm, int code)
    {
        PmmEncoding.Read(path, pmm, code);
    }

    private static void WritePmm(string path, PolygonMovieMaker pmm, int code)
    {
        PmmEncoding.Write(path, pmm, code);
    }

    private static void WritePmm(string path, PolygonMovieMaker pmm, int code, bool truncateOverlongText)
    {
        var temporaryPath = path + ".tmp";
        try
        {
            PmmEncoding.Write(temporaryPath, pmm, code, truncateOverlongText);
            File.Move(temporaryPath, path, true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    internal async Task LoadPmmAsync(string path)
    {
        if (LoadingOverlay.IsVisible) return;
        await BeginLoadingAsync();
        var replaced = false;
        try
        {
            Progress.Value = 20;
            var codePage = CurrentCodePage;
            var project = await Task.Run(() =>
            {
                var loadedProject = new PolygonMovieMaker();
                ReadPmm(path, loadedProject, codePage);
                return loadedProject;
            });
            Project = project;
            replaced = true;
            ClearEditHistory();
            ResetItemOrigins(project);
            ResetSourcePathChecks();
            CaptureValidationSource();
            PmmPath = Path.GetFullPath(path);
            Title = $"[{PmmPath}] - Pmm File Manager 3.4.2";
            Models.Clear(); Accessories.Clear(); Media.Clear(); ResetCollectRows();

            var modelOrder = Enumerable.Range(0, project.Models.Count)
                .OrderBy(i => ReadRenderOrder(project, project.Models[i]) ?? int.MaxValue)
                .ToArray();
            var accessoryOrder = Enumerable.Range(0, project.Accessories.Count)
                .OrderBy(i => ReadRenderOrder(project, project.Accessories[i]) ?? int.MaxValue)
                .ToArray();
            var postAccessoryStart = Math.Clamp(project.RenderConfig.PostDrawingAccessoryStartIndex, 0, accessoryOrder.Length);
            var renderOrder = accessoryOrder.Take(postAccessoryStart)
                .Select(i => new { Kind = 1, Index = i })
                .Concat(modelOrder.Select(i => new { Kind = 0, Index = i }))
                .Concat(accessoryOrder.Skip(postAccessoryStart).Select(i => new { Kind = 1, Index = i }))
                .Select((x, position) => new { x.Kind, x.Index, Id = position + 1 })
                .ToArray();
            foreach (var item in renderOrder.Where(x => x.Kind == 0))
            {
                var i = item.Index;
                var model = project.Models[i];
                Models.Add(new PathRow { Key = item.Id.ToString(), Type = "Model", Origin = ItemOrigin(model), Name = model.Name ?? "", Path = NormalizePath(model.Path), OriginalPath = NormalizePath(model.Path), SourceIndex = i });
            }
            foreach (var item in renderOrder.Where(x => x.Kind == 1))
            {
                var i = item.Index;
                var accessory = project.Accessories[i];
                Accessories.Add(new PathRow { Key = item.Id.ToString(), Type = "Accessory", Origin = ItemOrigin(accessory), Name = accessory.Name ?? "", Path = NormalizePath(accessory.Path), OriginalPath = NormalizePath(accessory.Path), SourceIndex = i });
            }
            Media.Add(new PathRow { Key = "Audio", Name = Tr("音源", "Audio", "音频"), Path = NormalizePath(project.BackGround.Audio), OriginalPath = NormalizePath(project.BackGround.Audio), Enabled = !string.IsNullOrEmpty(project.BackGround.Audio), SourceIndex = 0 });
            Media.Add(new PathRow { Key = "Video", Name = Tr("背景動画", "BG video", "背景视频"), Path = NormalizePath(project.BackGround.Video), OriginalPath = NormalizePath(project.BackGround.Video), Enabled = !string.IsNullOrEmpty(project.BackGround.Video), SourceIndex = 1 });
            Media.Add(new PathRow { Key = "Image", Name = Tr("背景画像", "BG image", "背景图像"), Path = NormalizePath(project.BackGround.Image), OriginalPath = NormalizePath(project.BackGround.Image), Enabled = !string.IsNullOrEmpty(project.BackGround.Image), SourceIndex = 2 });
            if (Models.Count > 0) ModelList.SelectedIndex = 0;
            if (Accessories.Count > 0) AccessoryList.SelectedIndex = 0;
            RefreshOrderRows();
            if (OperationRows.Count > 0) OperationList.SelectedIndex = 0;
            Progress.Value = 70;
            LoadParents();
            RunValidation();
            RefreshPathCheck();
            LoadMatchingEmm();
            AutoDetectReplaceSourceFolder();
            RefreshRelinkPreview();
            CaptureSourcePathChecks();
            await SyncVmdProjectAsync(project, PmmPath);
            UpdatePathChecks();
            Progress.Value = 100;
            AddLog($"PMM loaded: {Path.GetFileName(path)} / Model {Models.Count} / Accessory {Accessories.Count}");
        }
        catch (Exception ex)
        {
            if (replaced) FileNew(null, new RoutedEventArgs());
            AddLog($"PMM load failed: {path}");
            AddLog(ex.ToString());
            await ShowMessage(Tr("PMM読込エラー", "PMM Load Error", "PMM加载错误"), ex.Message);
        }
        finally
        {
            Progress.Value = 0;
            EndLoading();
        }
    }

    private static int? ReadRenderOrder(PolygonMovieMaker pmm, object item)
    {
        try
        {
            return item switch
            {
                PmmModel m => pmm.GetRenderOrder(m),
                PmmAccessory a => pmm.GetRenderOrder(a),
                _ => null
            };
        }
        catch { return null; }
    }

    private static string NormalizePath(string? path) => (path ?? "").Replace('/', (char)92);

    private void FileNew(object? sender, RoutedEventArgs e)
    {
        Project = null;
        ClearEditHistory();
        _itemOrigins.Clear();
        ResetSourcePathChecks();
        ClearValidationSource();
        PmmPath = "";
        EmmPath = "";
        _emmSourceText = "";
        Title = "Pmm File Manager 3.4.2";

        ModelList.SelectedIndex = -1;
        OperationList.SelectedIndex = -1;
        AccessoryList.SelectedIndex = -1;
        MediaList.SelectedIndex = -1;
        Models.Clear();
        Accessories.Clear();
        Media.Clear();
        Checks.Clear();
        ResetCollectRows();
        RelinkPreviewRows.Clear();
        RelinkPreviewDestRows.Clear();
        AccessoryOrderRows.Clear(); RenderOrderRows.Clear(); OperationRows.Clear();

        EmmTabs.SelectedIndex = -1;
        EmmRowsList.ItemsSource = null;
        _emmSections.Clear();
        _emmPmdObjects.Clear();
        _emmAcsObjects.Clear();
        EmmTabsData.Clear();

        LoadParents();
        VcpPreview.Text = "";
        VcpText.Text = "";
        VmpPreview.Text = "";
        VmpText.Text = "";
        ClearValidationData();
        RefreshPathCheck();
        ClearVmdProject();
        ClearSceneImportSource();

        SearchText.Text = "";
        ReplaceText.Text = "";
        Progress.Value = 0;
        LoadSampleData();
        AddLog("New workspace");
    }
    private async void FileOpen(object? sender, RoutedEventArgs e)
    {

        var path = await PickOpen(Tr("PMMファイルを選択", "Select a PMM file", "选择PMM文件"), "*.pmm", "PMM Files");
        if (path != null) await LoadPmmAsync(path);
    }

    private async void SavePmm(object? sender, RoutedEventArgs e) => await SaveCombinedAsync();

    private async Task SaveCombinedAsync()
    {
        // 全保存経路の合流点。どのメニューから保存しても外部親の編集が入るようにする。
        FlushVcpToProject(); FlushVmpToProject();
        await SaveCombinedAsAsync();
    }

    private async Task SaveCombinedAsAsync()
    {
        // プリセット保存の有無はダイアログのファイル名欄の初期値を決めるだけ。保存先は常にダイアログで選ぶ。
        string suggested;
        try
        {
            suggested = SuggestedSaveName();
        }
        catch (Exception ex)
        {
            await ShowMessage(Tr("保存できません", "Cannot Save", "无法保存"), ex.Message);
            return;
        }
        var path = await PickSave(Tr("PMMファイルを保存", "Save PMM file", "保存PMM文件"), "pmm", "*.pmm", "PMM Files", suggested, _saveSameFolder ? Path.GetDirectoryName(PmmPath) : null);
        if (path == null) return;
        if (!path.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase)) path += ".pmm";
        if (!await SavePmmAsAsync(path)) return;
        var saveEmm = !string.IsNullOrEmpty(EmmPath) && _emmSections.Count > 0;
        if (saveEmm && !await SaveMatchingEmm(path)) return;
        await ShowCombinedComplete(saveEmm);
    }

    private string SuggestedSaveName()
    {
        if (!_presetSaveEnabled) return Path.GetFileNameWithoutExtension(PmmPath);
        var template = (Preset.Text ?? "").Trim();
        if (template.Length == 0) throw new InvalidDataException(Tr("プリセットが設定されていません。", "No preset is configured.", "未设置预设。"));
        var name = ExpandPreset(template).Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidDataException(Tr("プリセット名に使用できない文字が含まれています。", "The preset contains characters that cannot be used in a file name.", "预设包含不能用于文件名的字符。"));
        return name;
    }

    private async Task ShowCombinedComplete(bool emmSaved) => await ShowMessage(
        Tr("完了", "Complete", "完成"),
        emmSaved
            ? Tr("PMMおよびEMMファイルの書き込みが完了しました。", "PMM and EMM files saved successfully.", "PMM和EMM文件保存成功。")
            : Tr("PMMファイルの書き込みが完了しました。", "PMM file saved successfully.", "PMM文件保存成功。"));

    private async Task<bool> SavePmmAsAsync(string? path = null)
    {
        if (Project == null || string.IsNullOrEmpty(PmmPath)) { await ShowMessage(Tr("警告", "Warning", "警告"), Tr("PMMが読み込まれていません。", "PMM file is not loaded.", "PMM文件未加载。")); return false; }
        path ??= await PickSave(Tr("PMMファイルを保存", "Save PMM file", "保存PMM文件"), "pmm", "*.pmm", "PMM Files", Path.GetFileNameWithoutExtension(PmmPath));
        if (path == null) return false;
        if (!path.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase)) path += ".pmm";
        try
        {
            ApplyPathRows();
            var outputProject = _removeRedundantKeys || _repairOverflow || _disablePhysics ? Project.DeepCopy() : Project;
            if (_removeRedundantKeys) { RemoveRedundantBoneFrames(outputProject); RemoveRedundantMorphFrames(outputProject); }
            if (_repairOverflow) RepairOverflowValues(outputProject);
            // 物理演算モードを「演算しない」に落とす。MMD 側の物理設定そのものを書き換えるだけの単純なスイッチ。
            if (_disablePhysics) outputProject.Physics.CalculationMode = PmmPhysics.PhysicsMode.Disable;
            WritePmm(path, outputProject, CurrentCodePage, true);
            AddLog($"PMM saved: {path}");
            return true;
        }
        catch (Exception ex) { AddLog(ex.ToString()); await ShowMessage(Tr("PMM保存エラー", "PMM Save Error", "PMM保存错误"), ex.Message); return false; }
    }

    private const float OverflowThreshold = 3.40282e+38f;
    private const float OverflowReplacement = 0.001f;

    /// <summary>
    /// ボーンの冗長キー削除。前後キーと値が完全に一致する中間キーを落とす。
    /// 補間曲線は判定に使わない。前後の値が同一なら区間の値は曲線の形に関わらず一定で、
    /// 中間キーを外しても再生結果が変わらないため。
    /// 値が動くキーは一切触らないので、間引きによるモーションの変化は起きない。
    /// </summary>
    private static void RemoveRedundantBoneFrames(PolygonMovieMaker project)
    {
        foreach (var bone in project.Models.SelectMany(model => model.Bones))
        {
            if (bone.Frames.Count <= 1) continue;
            var frames = bone.Frames.OrderBy(frame => frame.Frame).ToList();
            var keep = new bool[frames.Count];
            // 先頭キーは PMM がボーンごとに 1 本必ず持つ初期キーなので、常に残す。
            keep[0] = true;
            keep[^1] = true;
            for (var index = 1; index < frames.Count - 1; index++)
                keep[index] = !(SameBoneValue(frames[index - 1], frames[index]) && SameBoneValue(frames[index], frames[index + 1]));

            // 初期位置・初期回転のまま動かず、物理の有効/無効も切り替わらないボーンは
            // トラック全体が意味を持たない。初期キー 1 本だけ残して残りを削除する。
            // 逆にアニメーション中の初期姿勢キーは戻り位置として意味があるので削除しない。
            if (frames.All(IsInitialBonePose) && frames.All(frame => frame.EnablePhysic == frames[0].EnablePhysic))
                for (var index = 1; index < frames.Count; index++) keep[index] = false;

            if (Array.TrueForAll(keep, value => value)) continue;
            bone.Frames.Clear();
            bone.Frames.AddRange(frames.Where((_, index) => keep[index]));
        }
    }

    private static bool SameBoneValue(PmmBoneFrame left, PmmBoneFrame right) =>
        left.Movement == right.Movement && left.Rotation == right.Rotation && left.EnablePhysic == right.EnablePhysic;

    private static bool IsInitialBonePose(PmmBoneFrame frame) =>
        frame.Movement == Vector3.Zero && frame.Rotation == Quaternion.Identity;

    /// <summary>
    /// モーフの冗長キー削除。モーフキーは補間曲線を持たず区間が常に線形なので、
    /// 前後キーと重みが完全に一致する中間キーだけを落とす。重みは書き換えない。
    /// </summary>
    private static void RemoveRedundantMorphFrames(PolygonMovieMaker project)
    {
        foreach (var morph in project.Models.SelectMany(model => model.Morphs))
        {
            if (morph.Frames.Count <= 2) continue;
            var frames = morph.Frames.OrderBy(frame => frame.Frame).ToList();
            var keep = new bool[frames.Count];
            keep[0] = true;
            keep[^1] = true;
            for (var index = 1; index < frames.Count - 1; index++)
                keep[index] = !(frames[index - 1].Weight == frames[index].Weight && frames[index].Weight == frames[index + 1].Weight);

            if (Array.TrueForAll(keep, value => value)) continue;
            morph.Frames.Clear();
            morph.Frames.AddRange(frames.Where((_, index) => keep[index]));
        }
    }

    /// <summary>
    /// オーバーフロー修正。NaN / 無限大 / float の上限級の値を微小値へ置き換える。
    /// オーバーフロー自体が物理演算の発散に由来する既知バグなので、物理と接点を持つ値だけを対象にする。
    ///   ボーン    : 物理演算が直接書き込む値。発生源そのもの。
    ///   アクセサリ: 外部親で物理ボーンに追従するため、物理と無関係とは言い切れない。
    ///   カメラ    : 追従先が物理ボーンになり得るため同上。
    ///   重力      : 物理演算そのもののパラメータ。
    /// 対象外は物理と全く関係しないと断定できるもの。照明の色と位置、モーフの重み、エッジ幅、
    /// アクセサリの透明度とスケール、カメラの視野角 (整数のためオーバーフローしない)。
    /// </summary>
    private static void RepairOverflowValues(PolygonMovieMaker project)
    {
        foreach (var bone in project.Models.SelectMany(model => model.Bones))
        {
            foreach (var frame in bone.Frames) RepairBoneState(frame);
            RepairBoneState(bone.Current);
        }

        foreach (var accessory in project.Accessories)
        {
            foreach (var frame in accessory.Frames) RepairAccessoryState(frame);
            RepairAccessoryState(accessory.Current);
        }

        foreach (var frame in project.Camera.Frames)
        {
            RepairCameraState(frame);
            var distance = frame.Distance;
            RepairComponent(ref distance);
            frame.Distance = distance;
        }
        RepairCameraState(project.Camera.Current);

        foreach (var frame in project.Physics.GravityFrames) RepairGravityState(frame);
        RepairGravityState(project.Physics.CurrentGravity);
    }

    private static void RepairBoneState(PmmBoneState state)
    {
        var movement = state.Movement;
        RepairVector(ref movement);
        state.Movement = movement;

        var rotation = state.Rotation;
        RepairComponent(ref rotation.X); RepairComponent(ref rotation.Y);
        RepairComponent(ref rotation.Z); RepairComponent(ref rotation.W);
        state.Rotation = rotation;
    }

    private static void RepairAccessoryState(PmmAccessoryState state)
    {
        var position = state.Position;
        RepairVector(ref position);
        state.Position = position;

        var rotation = state.Rotation;
        RepairVector(ref rotation);
        state.Rotation = rotation;
    }

    private static void RepairCameraState(PmmCameraState state)
    {
        var eye = state.EyePosition;
        RepairVector(ref eye);
        state.EyePosition = eye;

        var target = state.TargetPosition;
        RepairVector(ref target);
        state.TargetPosition = target;

        var rotation = state.Rotation;
        RepairVector(ref rotation);
        state.Rotation = rotation;
    }

    private static void RepairGravityState(PmmGravityState state)
    {
        var acceleration = state.Acceleration;
        RepairComponent(ref acceleration);
        state.Acceleration = acceleration;

        var direction = state.Direction;
        RepairVector(ref direction);
        state.Direction = direction;
    }

    private static void RepairVector(ref Vector3 value)
    {
        RepairComponent(ref value.X);
        RepairComponent(ref value.Y);
        RepairComponent(ref value.Z);
    }

    private static void RepairComponent(ref float value)
    {
        if (!float.IsFinite(value) || MathF.Abs(value) >= OverflowThreshold)
            value = OverflowReplacement;
    }

    private void ApplyPathRows()
    {
        if (Project == null) return;
        foreach (var row in Models) Project.Models[row.SourceIndex].Path = row.Path.Replace('/', (char)92);
        foreach (var row in Accessories) Project.Accessories[row.SourceIndex].Path = row.Path.Replace('/', (char)92);
        if (Media.Count >= 3)
        {
            Project.BackGround.Audio = Media[0].Enabled ? Media[0].Path.Replace('/', (char)92) : null;
            Project.BackGround.Video = Media[1].Enabled ? Media[1].Path.Replace('/', (char)92) : null;
            Project.BackGround.Image = Media[2].Enabled ? Media[2].Path.Replace('/', (char)92) : null;
        }
    }

    private IEnumerable SelectedRows()
    {
        return PmmTabs.SelectedIndex switch
        {
            0 => ModelList.SelectedItems ?? Array.Empty<object>(),
            1 => AccessoryList.SelectedItems ?? Array.Empty<object>(),
            2 => MediaList.SelectedItems ?? Array.Empty<object>(),
            _ => Array.Empty<object>()
        };
    }

    private void SearchRows(object? sender, RoutedEventArgs e)
    {
        if (PmmTabs.SelectedIndex == 3) { SearchEmm(sender, e); return; }
        var text = SearchText.Text ?? "";
        ClearSearchHighlights();
        if (text.Length == 0) return;
        var list = PmmTabs.SelectedIndex == 0 ? ModelList : PmmTabs.SelectedIndex == 1 ? AccessoryList : MediaList;
        var rows = PmmTabs.SelectedIndex == 0 ? Models : PmmTabs.SelectedIndex == 1 ? Accessories : Media;
        var matches = rows.Where(row => row.Path.Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
        list.SelectedItems?.Clear();
        foreach (var row in matches)
        {
            SetPathHighlight(row, text);
            list.SelectedItems?.Add(row);
        }
        if (matches.Length > 0) list.ScrollIntoView(matches[0]);
    }

    private void ReplaceRows(object? sender, RoutedEventArgs e)
    {
        if (PmmTabs.SelectedIndex == 3) { ReplaceEmm(sender, e); return; }
        var from = SearchText.Text ?? ""; if (from.Length == 0) return;
        foreach (var row in SelectedRows().OfType<PathRow>()) row.Path = row.Path.Replace(from, ReplaceText.Text ?? "", StringComparison.OrdinalIgnoreCase);
        UpdatePathChecks();
    }

    private void ResetRows(object? sender, RoutedEventArgs e)
    {
        if (PmmTabs.SelectedIndex == 3) { ResetEmm(sender, e); return; }
        foreach (var row in SelectedRows().OfType<PathRow>()) row.Path = row.OriginalPath;
        UpdatePathChecks();
    }

    private void ClearRows(object? sender, RoutedEventArgs e)
    {
        if (PmmTabs.SelectedIndex == 3) { ClearEmmSelection(sender, e); return; }
        foreach (var row in SelectedRows().OfType<PathRow>()) row.Path = "";
        UpdatePathChecks();
    }

    private void OpenSelectedRows(object? sender, RoutedEventArgs e)
    {
        var paths = PmmTabs.SelectedIndex == 3
            ? SelectedEmmRows().Select(row => row.Value)
            : SelectedRows().OfType<PathRow>().Select(row => row.Path);
        foreach (var path in paths) OpenPathLocation(path);
    }

    private void RefreshOrderRows()
    {
        var selectedTarget = Project != null && RenderOrderList.SelectedItem is PathRow { SourceIndex: >= 0 } selectedRow && selectedRow.SourceIndex < Project.Models.Count
            ? Project.Models[selectedRow.SourceIndex]
            : null;
        AccessoryOrderRows.Clear(); RenderOrderRows.Clear();
        RefreshOperationRows();
        if (Project == null)
        {
            for (var index = 0; index < PlaceholderRowCount; index++) RenderOrderRows.Add(new PathRow { SourceIndex = -1 });
            return;
        }

        foreach (var accessory in Project.Accessories.OrderBy(accessory => Project.GetRenderOrder(accessory) ?? byte.MaxValue))
        {
            var index = Project.Accessories.IndexOf(accessory);
            AccessoryOrderRows.Add(new PathRow { Key = index.ToString(), Name = accessory.Name ?? "", SourceIndex = index });
        }
        foreach (var pair in Project.Models.OrderBy(model => Project.GetRenderOrder(model) ?? byte.MaxValue).Select((model, order) => (model, order)))
        {
            var index = Project.Models.IndexOf(pair.model);
            RenderOrderRows.Add(new PathRow { Key = (pair.order + 1).ToString(), Type = "Model", Origin = ItemOrigin(pair.model), Name = pair.model.Name ?? "", SourceIndex = index });
        }
        if (RenderOrderRows.Count == 0)
            for (var index = 0; index < PlaceholderRowCount; index++) RenderOrderRows.Add(new PathRow { SourceIndex = -1 });
        else
            RenderOrderList.SelectedItem = selectedTarget == null
                ? RenderOrderRows[^1]
                : RenderOrderRows.FirstOrDefault(row => ReferenceEquals(Project!.Models[row.SourceIndex], selectedTarget)) ?? RenderOrderRows[^1];
    }

    private void RefreshOperationRows()
    {
        OperationRows.Clear();
        if (Project == null || Models.Count + Accessories.Count == 0)
        {
            for (var index = 0; index < PlaceholderRowCount; index++) OperationRows.Add(new PathRow { SourceIndex = index });
            return;
        }
        foreach (var row in Models)
        {
            row.Type = "Model";
            OperationRows.Add(row);
        }
        foreach (var row in Accessories)
        {
            row.Type = "Accessory";
            OperationRows.Add(row);
        }
        var ordered = OperationRows.OrderBy(row => int.TryParse(row.Key, out var id) ? id : int.MaxValue).ThenBy(row => row.Type).ToArray();
        for (var index = 0; index < ordered.Length; index++)
        {
            var current = OperationRows.IndexOf(ordered[index]);
            if (current != index) OperationRows.Move(current, index);
        }
    }

    private string? _orderDragKind;
    private int[] _orderDragIds = [];
    private bool _orderDropCommitted;
    private Control? _pendingOrderRow;
    private ListBox? _pendingOrderList;
    private PathRow? _pendingOrderItem;
    private PointerPressedEventArgs? _pendingOrderPress;
    private Point _pendingOrderStart;
    private bool _pendingOrderRemoveOnClick;
    private bool _pendingOrderCollapseOnClick;

    private void OrderRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Project == null || sender is not Control { Tag: string kind, DataContext: PathRow row }) return;
        if (!e.GetCurrentPoint((Control)sender).Properties.IsLeftButtonPressed) return;
        var list = kind switch
        {
            "accessory" => AccessoryOrderList,
            "render" => RenderOrderList,
            _ => null
        };
        if (list == null) return;
        var wasSelected = list.SelectedItems?.Contains(row) ?? false;
        var controlPressed = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shiftPressed = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (shiftPressed)
        {
            var targetIndex = list.Items.IndexOf(row);
            var anchorIndex = list.SelectedIndex >= 0 ? list.SelectedIndex : targetIndex;
            list.SelectedItems?.Clear();
            for (var index = Math.Min(anchorIndex, targetIndex); index <= Math.Max(anchorIndex, targetIndex); index++)
                list.SelectedItems?.Add(list.Items[index]);
        }
        else if (controlPressed)
        {
            if (!wasSelected) list.SelectedItems?.Add(row);
        }
        else if (!wasSelected)
        {
            list.SelectedItems?.Clear();
            list.SelectedItems?.Add(row);
        }
        _pendingOrderRow = (Control)sender;
        _pendingOrderList = list;
        _pendingOrderItem = row;
        _pendingOrderPress = e;
        _pendingOrderStart = e.GetPosition(this);
        _pendingOrderRemoveOnClick = controlPressed && wasSelected;
        _pendingOrderCollapseOnClick = !controlPressed && !shiftPressed && wasSelected && (list.SelectedItems?.Count ?? 0) > 1;
        e.Pointer.Capture((Control)sender);
        e.Handled = true;
    }

    private async void OrderRowMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control control || _pendingOrderRow != control || _pendingOrderList == null || _pendingOrderPress == null || _orderDragKind != null) return;
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed) return;
        var current = e.GetPosition(this);
        var delta = current - _pendingOrderStart;
        if (delta.X * delta.X + delta.Y * delta.Y < 25) return;
        var list = _pendingOrderList;
        var press = _pendingOrderPress;
        e.Pointer.Capture(null);
        ClearPendingOrderRow();
        e.Handled = true;
        await BeginOrderDrag(control, list, press);
    }

    private void OrderRowReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Control control || _pendingOrderRow != control || _pendingOrderList == null || _pendingOrderItem == null) return;
        if (_pendingOrderRemoveOnClick) _pendingOrderList.SelectedItems?.Remove(_pendingOrderItem);
        else if (_pendingOrderCollapseOnClick)
        {
            _pendingOrderList.SelectedItems?.Clear();
            _pendingOrderList.SelectedItems?.Add(_pendingOrderItem);
        }
        e.Pointer.Capture(null);
        ClearPendingOrderRow();
        e.Handled = true;
    }

    private void ClearPendingOrderRow()
    {
        _pendingOrderRow = null;
        _pendingOrderList = null;
        _pendingOrderItem = null;
        _pendingOrderPress = null;
        _pendingOrderRemoveOnClick = false;
        _pendingOrderCollapseOnClick = false;
    }

    private async Task BeginOrderDrag(Control source, ListBox list, PointerPressedEventArgs e)
    {
        if (source.Tag is not string kind) return;
        _orderDragKind = kind;
        _orderDropCommitted = false;
        _orderDragIds = (list.SelectedItems ?? Array.Empty<object>()).OfType<PathRow>().Select(item => item.SourceIndex).ToArray();
        if (_orderDragIds.Length == 0) return;
        SetOrderDraggingRows(list, true);
        var selectedNames = list.Items.OfType<PathRow>().Where(item => _orderDragIds.Contains(item.SourceIndex)).Select(item => item.Name).ToArray();
        OrderDragPreviewText.Text = selectedNames.Length == 1
            ? selectedNames[0]
            : $"{selectedNames[0]}  +{selectedNames.Length - 1}";
        OrderDragPreview.IsVisible = true;
        e.Handled = true;
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText($"pmm-order:{kind}"));
        try
        {
            await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
        }
        finally
        {
            SetOrderDraggingRows(list, false);
            OrderDropIndicator.IsVisible = false;
            OrderDragPreview.IsVisible = false;
            if (!_orderDropCommitted)
            {
                RefreshOrderRows();
                SelectOrderRows(kind, _orderDragIds);
            }
            _orderDragKind = null;
            _orderDragIds = [];
        }
    }

    private void OrderDragOver(object? sender, DragEventArgs e)
    {
        var list = sender as ListBox;
        var valid = list?.Tag is string kind && _orderDragKind == kind;
        e.DragEffects = valid ? DragDropEffects.Move : DragDropEffects.None;
        if (valid && list != null)
        {
            PreviewOrderMove(list, GetOrderInsertionIndex(list, e));
            UpdateOrderDragFeedback(list, e, GetOrderInsertionIndex(list, e));
        }
        e.Handled = true;
    }

    private void OrderDragLeave(object? sender, DragEventArgs e)
    {
        OrderDropIndicator.IsVisible = false;
        e.Handled = true;
    }

    private void OrderDrop(object? sender, DragEventArgs e)
    {
        if (sender is not ListBox { Tag: string kind } list || _orderDragKind != kind || _orderDragIds.Length == 0)
        {
            e.DragEffects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        PreviewOrderMove(list, GetOrderInsertionIndex(list, e));
        var desiredOrder = list.Items.OfType<PathRow>().Select(row => row.SourceIndex).ToArray();
        _orderDropCommitted = CommitOrder(kind, desiredOrder, _orderDragIds);
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }

    private static int GetOrderInsertionIndex(ListBox list, DragEventArgs e)
    {
        var insertionIndex = list.ItemCount;
        for (var index = 0; index < list.ItemCount; index++)
        {
            if (list.ContainerFromIndex(index) is not Control container) continue;
            var position = e.GetPosition(container);
            if (position.Y < container.Bounds.Height / 2)
            {
                insertionIndex = index;
                break;
            }
            if (position.Y <= container.Bounds.Height)
            {
                insertionIndex = index + 1;
                break;
            }
        }
        return insertionIndex;
    }

    private void UpdateOrderDragFeedback(ListBox list, DragEventArgs e, int insertionIndex)
    {
        var pointer = e.GetPosition(OrderDragLayer);
        var previewWidth = OrderDragPreview.Width;
        Canvas.SetLeft(OrderDragPreview, Math.Clamp(pointer.X + 14, 0, Math.Max(0, OrderDragLayer.Bounds.Width - previewWidth)));
        Canvas.SetTop(OrderDragPreview, Math.Clamp(pointer.Y + 14, 0, Math.Max(0, OrderDragLayer.Bounds.Height - 42)));
        OrderDragPreview.IsVisible = true;

        var listOrigin = list.TranslatePoint(new Avalonia.Point(0, 0), OrderDragLayer) ?? default;
        var indicatorY = listOrigin.Y;
        if (list.ItemCount > 0)
        {
            var containerIndex = Math.Min(insertionIndex, list.ItemCount - 1);
            if (list.ContainerFromIndex(containerIndex) is Control container)
            {
                var containerOrigin = container.TranslatePoint(new Avalonia.Point(0, 0), OrderDragLayer) ?? listOrigin;
                indicatorY = containerOrigin.Y + (insertionIndex >= list.ItemCount ? container.Bounds.Height : 0);
            }
        }
        Canvas.SetLeft(OrderDropIndicator, listOrigin.X);
        OrderDropIndicator.Width = list.Bounds.Width;
        if (!OrderDropIndicator.IsVisible)
        {
            var transitions = _orderIndicatorTransform.Transitions;
            _orderIndicatorTransform.Transitions = null;
            _orderIndicatorTransform.Y = indicatorY;
            _orderIndicatorTransform.Transitions = transitions;
        }
        else _orderIndicatorTransform.Y = indicatorY;
        OrderDropIndicator.IsVisible = true;
    }

    private void PreviewOrderMove(ListBox list, int insertionIndex)
    {
        var rows = list.Tag switch
        {
            "accessory" => AccessoryOrderRows,
            "render" => RenderOrderRows,
            _ => null
        };
        if (rows == null) return;
        var selected = rows.Where(row => _orderDragIds.Contains(row.SourceIndex)).ToHashSet();
        var desired = rows.ToList();
        if (!MoveSelectedItemsTo(desired, selected, insertionIndex)) return;

        var oldPositions = new Dictionary<PathRow, double>();
        for (var index = 0; index < list.ItemCount; index++)
            if (list.Items[index] is PathRow item && list.ContainerFromIndex(index) is Control container)
                oldPositions[item] = (container.TranslatePoint(new Point(0, 0), list) ?? default).Y;

        for (var targetIndex = 0; targetIndex < desired.Count; targetIndex++)
        {
            var currentIndex = rows.IndexOf(desired[targetIndex]);
            if (currentIndex != targetIndex) rows.Move(currentIndex, targetIndex);
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            for (var index = 0; index < list.ItemCount; index++)
            {
                if (list.Items[index] is not PathRow item || !oldPositions.TryGetValue(item, out var oldY) || list.ContainerFromIndex(index) is not ListBoxItem container) continue;
                var newY = (container.TranslatePoint(new Point(0, 0), list) ?? default).Y;
                var delta = oldY - newY;
                if (Math.Abs(delta) < 0.5) continue;
                var transform = new Avalonia.Media.TranslateTransform(0, delta)
                {
                    Transitions = new Avalonia.Animation.Transitions
                    {
                        new Avalonia.Animation.DoubleTransition
                        {
                            Property = Avalonia.Media.TranslateTransform.YProperty,
                            Duration = TimeSpan.FromMilliseconds(150),
                            Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                        }
                    }
                };
                container.RenderTransform = transform;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => transform.Y = 0, Avalonia.Threading.DispatcherPriority.Render);
            }
            SetOrderDraggingRows(list, true);
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void SetOrderDraggingRows(ListBox list, bool dragging)
    {
        for (var index = 0; index < list.ItemCount; index++)
        {
            if (list.Items[index] is PathRow row && _orderDragIds.Contains(row.SourceIndex)) row.IsDragging = dragging;
        }
    }

    private bool CommitOrder(string kind, IReadOnlyList<int> desiredSourceIds, IReadOnlyCollection<int> selectedSourceIds)
    {
        if (Project == null) return false;

        var affectsEmmOrder = kind is "accessory" or "render";
        if (affectsEmmOrder) ApplyPathRows();
        var emmText = affectsEmmOrder && _emmSourceText.Length != 0 ? BuildEmmText() : "";
        var oldKeys = affectsEmmOrder ? CaptureEmmObjectKeys() : new Dictionary<object, string>();
        int[] selectedIds;
        int[] previousOrder;

        switch (kind)
        {
            case "accessory":
            {
                previousOrder = Project.Accessories.OrderBy(accessory => Project.GetRenderOrder(accessory) ?? byte.MaxValue).Select(Project.Accessories.IndexOf).ToArray();
                if (desiredSourceIds.Count != Project.Accessories.Count || desiredSourceIds.Distinct().Count() != Project.Accessories.Count || desiredSourceIds.Any(index => index < 0 || index >= Project.Accessories.Count) || previousOrder.SequenceEqual(desiredSourceIds)) return false;
                var order = desiredSourceIds.Select(index => Project.Accessories[index]).ToList();
                for (var index = 0; index < order.Count; index++) Project.SetRenderOrder(order[index], (byte)index);
                selectedIds = selectedSourceIds.ToArray();
                break;
            }
            case "render":
            {
                previousOrder = Project.Models.OrderBy(model => Project.GetRenderOrder(model) ?? byte.MaxValue).Select(Project.Models.IndexOf).ToArray();
                if (desiredSourceIds.Count != Project.Models.Count || desiredSourceIds.Distinct().Count() != Project.Models.Count || desiredSourceIds.Any(index => index < 0 || index >= Project.Models.Count) || previousOrder.SequenceEqual(desiredSourceIds)) return false;
                var order = desiredSourceIds.Select(index => Project.Models[index]).ToList();
                for (var index = 0; index < order.Count; index++) Project.SetRenderOrder(order[index], (byte)index);
                selectedIds = selectedSourceIds.ToArray();
                break;
            }
            default:
                return false;
        }
        _orderUndo.Push(new OrderHistoryState(kind, previousOrder, desiredSourceIds.ToArray(), selectedIds));
        _orderRedo.Clear();

        if (affectsEmmOrder)
        {
            var newKeys = BuildEmmObjectKeys();
            var rewrittenEmm = emmText.Length == 0 ? "" : RewriteEmmObjectKeys(emmText, oldKeys, newKeys, new Dictionary<object, object>(), new HashSet<object>());
            RefreshProjectRows([]);
            if (rewrittenEmm.Length != 0) LoadEmmText(rewrittenEmm, EmmPath);
            UpdatePathChecks();
        }
        else
        {
            RefreshOrderRows();
        }

        SelectOrderRows(kind, selectedIds);
        return true;
    }

    private void SelectOrderRows(string kind, IReadOnlyCollection<int> selectedIds)
    {
        var updatedList = kind switch
        {
            "accessory" => AccessoryOrderList,
            _ => RenderOrderList
        };
        updatedList.SelectedItems?.Clear();
        foreach (var row in updatedList.Items.OfType<PathRow>().Where(row => selectedIds.Contains(row.SourceIndex))) updatedList.SelectedItems?.Add(row);
        if (updatedList.SelectedItems?.Count > 0) updatedList.ScrollIntoView(updatedList.SelectedItems[^1]!);
    }

    private bool UndoOrder()
    {
        if (Project == null || _orderUndo.Count == 0) return false;
        var state = _orderUndo.Pop();
        if (!ApplyOrderHistory(state, state.Before)) { _orderUndo.Push(state); return false; }
        _orderRedo.Push(state);
        AddLog($"Order undo: {state.Kind}");
        return true;
    }

    private bool RedoOrder()
    {
        if (Project == null || _orderRedo.Count == 0) return false;
        var state = _orderRedo.Pop();
        if (!ApplyOrderHistory(state, state.After)) { _orderRedo.Push(state); return false; }
        _orderUndo.Push(state);
        AddLog($"Order redo: {state.Kind}");
        return true;
    }

    private bool ApplyOrderHistory(OrderHistoryState state, IReadOnlyList<int> order)
    {
        if (Project == null) return false;
        var affectsEmmOrder = state.Kind is "accessory" or "render";
        if (affectsEmmOrder) ApplyPathRows();
        var emmText = affectsEmmOrder && _emmSourceText.Length != 0 ? BuildEmmText() : "";
        var oldKeys = affectsEmmOrder ? CaptureEmmObjectKeys() : new Dictionary<object, string>();

        if (state.Kind == "accessory")
        {
            if (order.Count != Project.Accessories.Count || order.Any(index => index < 0 || index >= Project.Accessories.Count)) return false;
            for (var index = 0; index < order.Count; index++) Project.SetRenderOrder(Project.Accessories[order[index]], (byte)index);
        }
        else if (state.Kind == "render")
        {
            if (order.Count != Project.Models.Count || order.Any(index => index < 0 || index >= Project.Models.Count)) return false;
            for (var index = 0; index < order.Count; index++) Project.SetRenderOrder(Project.Models[order[index]], (byte)index);
        }
        else return false;

        if (affectsEmmOrder)
        {
            var newKeys = BuildEmmObjectKeys();
            var rewrittenEmm = emmText.Length == 0 ? "" : RewriteEmmObjectKeys(emmText, oldKeys, newKeys, new Dictionary<object, object>(), new HashSet<object>());
            RefreshProjectRows([]);
            if (rewrittenEmm.Length != 0) LoadEmmText(rewrittenEmm, EmmPath);
            UpdatePathChecks();
        }
        else RefreshOrderRows();

        var list = state.Kind switch
        {
            "accessory" => AccessoryOrderList,
            _ => RenderOrderList
        };
        list.SelectedItems?.Clear();
        foreach (var row in list.Items.OfType<PathRow>().Where(row => state.Selection.Contains(row.SourceIndex))) list.SelectedItems?.Add(row);
        if (list.SelectedItems?.Count > 0) list.ScrollIntoView(list.SelectedItems[^1]!);
        return true;
    }

    private static bool MoveSelectedItemsTo<T>(IList<T> order, IReadOnlySet<T> selected, int insertionIndex) where T : class
    {
        var original = order.ToList();
        insertionIndex = Math.Clamp(insertionIndex, 0, original.Count);
        var moving = original.Where(selected.Contains).ToList();
        if (moving.Count == 0) return false;
        var removedBeforeInsertion = original.Take(insertionIndex).Count(selected.Contains);
        var remaining = original.Where(item => !selected.Contains(item)).ToList();
        var adjustedInsertion = Math.Clamp(insertionIndex - removedBeforeInsertion, 0, remaining.Count);
        remaining.InsertRange(adjustedInsertion, moving);
        if (original.SequenceEqual(remaining)) return false;
        order.Clear();
        foreach (var item in remaining) order.Add(item);
        return true;
    }

    private async void DuplicateModels(object? sender, RoutedEventArgs e)
    {
        if (Project == null) return;
        var rows = (OperationList.SelectedItems ?? Array.Empty<object>()).OfType<PathRow>().ToArray();
        var models = rows.Where(row => row.Type == "Model").Select(row => row.SourceIndex).Distinct().OrderBy(index => index).ToArray();
        var accessories = rows.Where(row => row.Type == "Accessory").Select(row => row.SourceIndex).Distinct().OrderBy(index => index).ToArray();
        if (models.Length + accessories.Length == 0) { await ShowMessage(Tr("警告", "Warning", "警告"), Tr("複製する項目を選択してください。", "Select one or more items to duplicate.", "请选择要复制的项目。")); return; }
        if (Project.Models.Count + models.Length > byte.MaxValue)
        {
            await ShowMessage(Tr("複製できません", "Cannot Duplicate", "无法复制"), Tr("モデル数がPMMの上限255を超えます。", "The model count would exceed the PMM limit of 255.", "模型数量将超过PMM的255个上限。"));
            return;
        }
        if (Project.Accessories.Count + accessories.Length > byte.MaxValue)
        {
            await ShowMessage(Tr("複製できません", "Cannot Duplicate", "无法复制"), Tr("アクセサリ数がPMMの上限255を超えます。", "The accessory count would exceed the PMM limit of 255.", "配件数量将超过PMM的255个上限。"));
            return;
        }
        if (models.Length > 0) await DuplicateModelSelection(models);
        if (accessories.Length > 0) await DuplicateAccessories(accessories);
    }

    private async Task DuplicateModelSelection(int[] selected)
    {
        if (Project == null) return;
        try
        {
            _orderUndo.Clear(); _orderRedo.Clear();
            ApplyPathRows();
            var emmText = _emmSourceText.Length == 0 ? "" : BuildEmmText();
            var oldKeys = CaptureEmmObjectKeys();
            var collectionBefore = Project.Models.Cast<object>().ToArray();
            var sourceModels = selected.Select(index => Project.Models[index]).ToArray();
            var renderOrder = Project.Models.OrderBy(model => Project.GetRenderOrder(model) ?? byte.MaxValue).ToArray();
            var calculateOrder = Project.Models.OrderBy(model => Project.GetCalculateOrder(model) ?? byte.MaxValue).ToArray();
            var duplicateSources = new Dictionary<PmmModel, PmmModel>();
            var sourceToClone = new Dictionary<PmmModel, PmmModel>();
            var sourceBoneMaps = new Dictionary<PmmModel, Dictionary<PmmBone, PmmBone>>();
            var clones = new List<PmmModel>();
            foreach (var source in sourceModels)
            {
                var clone = DeepCopyModel(source, out var boneMap);
                duplicateSources.Add(clone, source);
                sourceToClone.Add(source, clone);
                sourceBoneMaps.Add(source, boneMap);
                clones.Add(clone);
                _itemOrigins[clone] = "Duplicated";
            }
            RemapDuplicatedOutsideParents(sourceToClone, sourceBoneMaps);
            var modelInsertIndex = sourceModels.Max(Project.Models.IndexOf) + 1;
            for (var index = 0; index < clones.Count; index++) Project.Models.Insert(modelInsertIndex + index, clones[index]);
            PlaceCloneGroup(Project, renderOrder, calculateOrder, duplicateSources);

            var newKeys = BuildEmmObjectKeys();
            var duplicateObjects = duplicateSources.ToDictionary(pair => (object)pair.Key, pair => (object)pair.Value);
            var rewrittenEmm = emmText.Length == 0 ? "" : RewriteEmmObjectKeys(emmText, oldKeys, newKeys, duplicateObjects, new HashSet<object>());
            var history = new DuplicateHistoryState(
                "model", collectionBefore, Project.Models.Cast<object>().ToArray(),
                renderOrder.Cast<object>().ToArray(), Project.Models.OrderBy(model => Project.GetRenderOrder(model) ?? byte.MaxValue).Cast<object>().ToArray(),
                calculateOrder.Cast<object>().ToArray(), Project.Models.OrderBy(model => Project.GetCalculateOrder(model) ?? byte.MaxValue).Cast<object>().ToArray(),
                sourceModels.Cast<object>().ToArray(), clones.Cast<object>().ToArray(), -1, -1, emmText, rewrittenEmm);
            RefreshProjectRows(clones);
            if (rewrittenEmm.Length != 0) LoadEmmText(rewrittenEmm, EmmPath);
            await RefreshAfterModelOperation();
            _duplicateUndo.Push(history); _duplicateRedo.Clear();
            AddLog($"Model duplicated: {clones.Count}");
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("複製エラー", "Duplicate Error", "复制错误"), ex.Message);
        }
    }

    private async Task DuplicateAccessories(int[] selected)
    {
        if (Project == null) return;
        try
        {
            _orderUndo.Clear(); _orderRedo.Clear();
            ApplyPathRows();
            var emmText = _emmSourceText.Length == 0 ? "" : BuildEmmText();
            var oldKeys = CaptureEmmObjectKeys();
            var collectionBefore = Project.Accessories.Cast<object>().ToArray();
            var sourceAccessories = selected.Select(index => Project.Accessories[index]).ToArray();
            var renderOrder = Project.Accessories.OrderBy(accessory => Project.GetRenderOrder(accessory) ?? byte.MaxValue).ToArray();
            var oldSplit = Math.Clamp(Project.RenderConfig.PostDrawingAccessoryStartIndex, 0, renderOrder.Length);
            var modelMap = Project.Models.ToDictionary(model => model, model => model);
            var boneMap = Project.Models.SelectMany(model => model.Bones).ToDictionary(bone => bone, bone => bone);
            var duplicateSources = new Dictionary<PmmAccessory, PmmAccessory>();
            var clones = new List<PmmAccessory>();
            foreach (var source in sourceAccessories)
            {
                var clone = source.DeepCopy(modelMap, boneMap);
                clone.EnableAlphaBlend = source.EnableAlphaBlend;
                duplicateSources.Add(clone, source);
                clones.Add(clone);
                _itemOrigins[clone] = "Duplicated";
            }
            var accessoryInsertIndex = sourceAccessories.Max(Project.Accessories.IndexOf) + 1;
            for (var index = 0; index < clones.Count; index++) Project.Accessories.Insert(accessoryInsertIndex + index, clones[index]);
            var cloneGroupBeforeModels = PlaceAccessoryCloneGroup(Project, renderOrder, duplicateSources, oldSplit);
            Project.RenderConfig.PostDrawingAccessoryStartIndex = oldSplit + (cloneGroupBeforeModels ? clones.Count : 0);

            var newKeys = BuildEmmObjectKeys();
            var duplicateObjects = duplicateSources.ToDictionary(pair => (object)pair.Key, pair => (object)pair.Value);
            var rewrittenEmm = emmText.Length == 0 ? "" : RewriteEmmObjectKeys(emmText, oldKeys, newKeys, duplicateObjects, new HashSet<object>());
            var history = new DuplicateHistoryState(
                "accessory", collectionBefore, Project.Accessories.Cast<object>().ToArray(),
                renderOrder.Cast<object>().ToArray(), Project.Accessories.OrderBy(accessory => Project.GetRenderOrder(accessory) ?? byte.MaxValue).Cast<object>().ToArray(),
                [], [], sourceAccessories.Cast<object>().ToArray(), clones.Cast<object>().ToArray(), oldSplit, Project.RenderConfig.PostDrawingAccessoryStartIndex, emmText, rewrittenEmm);
            RefreshProjectRows([], clones);
            if (rewrittenEmm.Length != 0) LoadEmmText(rewrittenEmm, EmmPath);
            await RefreshAfterModelOperation();
            _duplicateUndo.Push(history); _duplicateRedo.Clear();
            AddLog($"Accessory duplicated: {clones.Count}");
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("複製エラー", "Duplicate Error", "复制错误"), ex.Message);
        }
    }

    private static bool PlaceAccessoryCloneGroup(PolygonMovieMaker project, IReadOnlyList<PmmAccessory> renderOrder, IReadOnlyDictionary<PmmAccessory, PmmAccessory> duplicateSources, int splitIndex)
    {
        var cloneBySource = duplicateSources.ToDictionary(pair => pair.Value, pair => pair.Key);
        var lastSourceIndex = renderOrder.Select((accessory, index) => (accessory, index)).Where(pair => cloneBySource.ContainsKey(pair.accessory)).Max(pair => pair.index);
        var cloneGroup = renderOrder.Where(cloneBySource.ContainsKey).Select(source => cloneBySource[source]).ToArray();
        var desiredOrder = renderOrder.Take(lastSourceIndex + 1).Concat(cloneGroup).Concat(renderOrder.Skip(lastSourceIndex + 1)).ToArray();
        for (var index = 0; index < desiredOrder.Length; index++) project.SetRenderOrder(desiredOrder[index], (byte)index);
        return lastSourceIndex < splitIndex;
    }

    private static void PlaceCloneGroup(PolygonMovieMaker project, IReadOnlyList<PmmModel> renderOrder, IReadOnlyList<PmmModel> calculateOrder, IReadOnlyDictionary<PmmModel, PmmModel> duplicateSources)
    {
        var cloneBySource = duplicateSources.ToDictionary(pair => pair.Value, pair => pair.Key);

        static List<PmmModel> expand(IReadOnlyList<PmmModel> order, IReadOnlyDictionary<PmmModel, PmmModel> clones)
        {
            var lastSourceIndex = order.Select((model, index) => (model, index)).Where(pair => clones.ContainsKey(pair.model)).Max(pair => pair.index);
            var cloneGroup = order.Where(clones.ContainsKey).Select(source => clones[source]);
            return order.Take(lastSourceIndex + 1).Concat(cloneGroup).Concat(order.Skip(lastSourceIndex + 1)).ToList();
        }

        var desiredRenderOrder = expand(renderOrder, cloneBySource);
        for (var index = 0; index < desiredRenderOrder.Count; index++) project.SetRenderOrder(desiredRenderOrder[index], (byte)index);

        var desiredCalculateOrder = expand(calculateOrder, cloneBySource);
        for (var index = 0; index < desiredCalculateOrder.Count; index++) project.SetCalculateOrder(desiredCalculateOrder[index], (byte)index);
    }

    private async Task<bool> UndoDuplicate()
    {
        if (_duplicateUndo.Count == 0) return false;
        var state = _duplicateUndo.Pop();
        if (!await ApplyDuplicateHistory(state, false)) { _duplicateUndo.Push(state); return false; }
        _duplicateRedo.Push(state);
        AddLog($"Duplicate undo: {state.Kind}");
        return true;
    }

    private async Task<bool> RedoDuplicate()
    {
        if (_duplicateRedo.Count == 0) return false;
        var state = _duplicateRedo.Pop();
        if (!await ApplyDuplicateHistory(state, true)) { _duplicateRedo.Push(state); return false; }
        _duplicateUndo.Push(state);
        AddLog($"Duplicate redo: {state.Kind}");
        return true;
    }

    private async Task<bool> ApplyDuplicateHistory(DuplicateHistoryState state, bool useAfter)
    {
        if (Project == null) return false;
        try
        {
            ApplyPathRows();
            var targetCollection = useAfter ? state.CollectionAfter : state.CollectionBefore;
            var targetRender = useAfter ? state.RenderAfter : state.RenderBefore;
            var targetCalculate = useAfter ? state.CalculateAfter : state.CalculateBefore;
            var targetSelection = useAfter ? state.Clones : state.Sources;

            if (state.Kind == "model")
            {
                var expectedCount = useAfter ? state.CollectionBefore.Length : state.CollectionAfter.Length;
                if (Project.Models.Count != expectedCount) return false;
                Project.Models.Clear();
                foreach (var model in targetCollection.Cast<PmmModel>()) Project.Models.Add(model);
                for (var index = 0; index < targetRender.Length; index++) Project.SetRenderOrder((PmmModel)targetRender[index], (byte)index);
                for (var index = 0; index < targetCalculate.Length; index++) Project.SetCalculateOrder((PmmModel)targetCalculate[index], (byte)index);
                RefreshProjectRows(targetSelection.Cast<PmmModel>().ToArray());
            }
            else if (state.Kind == "accessory")
            {
                var expectedCount = useAfter ? state.CollectionBefore.Length : state.CollectionAfter.Length;
                if (Project.Accessories.Count != expectedCount) return false;
                Project.Accessories.Clear();
                foreach (var accessory in targetCollection.Cast<PmmAccessory>()) Project.Accessories.Add(accessory);
                for (var index = 0; index < targetRender.Length; index++) Project.SetRenderOrder((PmmAccessory)targetRender[index], (byte)index);
                Project.RenderConfig.PostDrawingAccessoryStartIndex = useAfter ? state.SplitAfter : state.SplitBefore;
                RefreshProjectRows([], targetSelection.Cast<PmmAccessory>().ToArray());
            }
            else return false;

            var targetEmm = useAfter ? state.EmmAfter : state.EmmBefore;
            if (targetEmm.Length != 0 && EmmPath.Length != 0) LoadEmmText(targetEmm, EmmPath);
            await RefreshAfterModelOperation();
            return true;
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("履歴エラー", "History Error", "历史记录错误"), ex.Message);
            return false;
        }
    }

    private async void DeleteModels(object? sender, RoutedEventArgs e)
    {
        if (Project == null) return;
        var sourceList = sender is Button { Tag: "render" } ? RenderOrderList : OperationList;
        var selectedRows = (sourceList.SelectedItems ?? Array.Empty<object>()).OfType<PathRow>().ToArray();
        var rows = selectedRows
            .Where(row => row.Origin is "Duplicated" or "Transplanted").ToArray();
        var modelIds = rows.Where(row => row.Type == "Model").Select(row => row.SourceIndex).Distinct().OrderByDescending(index => index).ToArray();
        var accessoryIds = rows.Where(row => row.Type == "Accessory").Select(row => row.SourceIndex).Distinct().OrderByDescending(index => index).ToArray();
        var count = modelIds.Length + accessoryIds.Length;
        if (count == 0)
        {
            var message = selectedRows.Length == 0
                ? Tr("削除する項目を選択してください。", "Select one or more items to delete.", "请选择要删除的项目。")
                : Tr("Originalは削除できません。DuplicatedまたはTransplantedを選択してください。", "Original items cannot be deleted. Select Duplicated or Transplanted items.", "Original项目无法删除。请选择Duplicated或Transplanted项目。");
            await ShowMessage(Tr("警告", "Warning", "警告"), message);
            return;
        }
        if (!await ShowConfirmation(Tr("項目削除", "Delete Items", "删除项目"), Tr($"選択した{count}件を削除します。\nこの操作は保存前でも元に戻せません。", $"Delete {count} selected item(s)?\nThis operation cannot be undone in the current session.", $"删除选中的{count}个项目吗？\n当前会话中无法撤销此操作。"))) return;

        try
        {
            ClearEditHistory();
            ApplyPathRows();
            var emmText = _emmSourceText.Length == 0 ? "" : BuildEmmText();
            var oldKeys = CaptureEmmObjectKeys();
            var deletedModels = modelIds.Select(index => Project.Models[index]).ToHashSet();
            var deletedAccessories = accessoryIds.Select(index => Project.Accessories[index]).ToHashSet();
            var oldSplit = Math.Clamp(Project.RenderConfig.PostDrawingAccessoryStartIndex, 0, Project.Accessories.Count);
            var removedBeforeModels = deletedAccessories.Count(accessory => (Project.GetRenderOrder(accessory) ?? byte.MaxValue) < oldSplit);
            RemoveReferencesToModels(Project, deletedModels);
            if (Project.EditorState.SelectedAccessory != null && deletedAccessories.Contains(Project.EditorState.SelectedAccessory)) Project.EditorState.SelectedAccessory = null;
            foreach (var index in modelIds) Project.Models.RemoveAt(index);
            foreach (var index in accessoryIds) Project.Accessories.RemoveAt(index);
            foreach (var item in deletedModels.Cast<object>().Concat(deletedAccessories)) _itemOrigins.Remove(item);
            Project.RenderConfig.PostDrawingAccessoryStartIndex = Math.Max(0, oldSplit - removedBeforeModels);

            var newKeys = BuildEmmObjectKeys();
            var deleted = deletedModels.Cast<object>().Concat(deletedAccessories).ToHashSet();
            var rewrittenEmm = emmText.Length == 0 ? "" : RewriteEmmObjectKeys(emmText, oldKeys, newKeys, new Dictionary<object, object>(), deleted);
            RefreshProjectRows([]);
            if (rewrittenEmm.Length != 0) LoadEmmText(rewrittenEmm, EmmPath);
            await RefreshAfterModelOperation();
            AddLog($"Items deleted: Model {deletedModels.Count} / Accessory {deletedAccessories.Count}");
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("削除エラー", "Delete Error", "删除错误"), ex.Message);
        }
    }

    /// <summary>
    /// 複製バッチ内で完結する外部親参照だけをクローン同士に貼り替える。
    /// バッチ外（選択されなかったモデル）への参照は、複製後もそのモデルが実在し続けるため一切変更しない。
    /// 移植側 <see cref="RemapImportedOutsideParents"/> と異なり、バッチ外をnull化すると
    /// まだ有効な参照を壊すことになるため、そちらとは挙動を変えている。
    /// </summary>
    private static int RemapDuplicatedOutsideParents(IReadOnlyDictionary<PmmModel, PmmModel> sourceToClone, IReadOnlyDictionary<PmmModel, Dictionary<PmmBone, PmmBone>> sourceBoneMaps)
    {
        var remapped = 0;
        foreach (var clone in sourceToClone.Values)
        {
            var states = clone.CurrentConfig.OutsideParent.Values.Concat(clone.ConfigFrames.SelectMany(frame => frame.OutsideParent.Values));
            foreach (var state in states)
            {
                if (state.ParentModel == null || state.ParentModel is PmmGroundAsParent) continue;
                if (!sourceToClone.TryGetValue(state.ParentModel, out var parentClone)) continue;
                var parentSource = state.ParentModel;
                state.ParentModel = parentClone;
                state.ParentBone = state.ParentBone != null && sourceBoneMaps[parentSource].TryGetValue(state.ParentBone, out var parentBone) ? parentBone : null;
                remapped++;
            }
        }
        return remapped;
    }

    private static PmmModel DeepCopyModel(PmmModel source, out Dictionary<PmmBone, PmmBone> boneMap)
    {
        var elementsProperty = typeof(PmmNode).GetProperty(nameof(PmmNode.Elements))!;
        foreach (var node in source.Nodes.Where(node => node.Elements.IsDefault))
            elementsProperty.SetValue(node, ImmutableArray<IPmmModelElement>.Empty);
        return source.DeepCopy(out boneMap);
    }

    private static void RemoveReferencesToModels(PolygonMovieMaker project, IReadOnlySet<PmmModel> deleted)
    {
        if (project.EditorState.SelectedModel != null && deleted.Contains(project.EditorState.SelectedModel)) project.EditorState.SelectedModel = null;
        if (project.Camera.Current.FollowingModel != null && deleted.Contains(project.Camera.Current.FollowingModel))
        {
            project.Camera.Current.FollowingModel = null; project.Camera.Current.FollowingBone = null;
        }
        foreach (var frame in project.Camera.Frames.Where(frame => frame.FollowingModel != null && deleted.Contains(frame.FollowingModel)))
        {
            frame.FollowingModel = null; frame.FollowingBone = null;
        }
        foreach (var accessory in project.Accessories)
        {
            if (accessory.Current.ParentModel != null && deleted.Contains(accessory.Current.ParentModel)) { accessory.Current.ParentModel = null; accessory.Current.ParentBone = null; }
            foreach (var frame in accessory.Frames.Where(frame => frame.ParentModel != null && deleted.Contains(frame.ParentModel))) { frame.ParentModel = null; frame.ParentBone = null; }
        }
        foreach (var model in project.Models)
        {
            ClearDeletedOutsideParents(model.CurrentConfig.OutsideParent.Values, deleted);
            foreach (var frame in model.ConfigFrames) ClearDeletedOutsideParents(frame.OutsideParent.Values, deleted);
        }
    }

    private static void ClearDeletedOutsideParents(IEnumerable<MmdAssetMethods.Pmm.ElementState.PmmOutsideParentState> states, IReadOnlySet<PmmModel> deleted)
    {
        foreach (var state in states.Where(state => state.ParentModel != null && deleted.Contains(state.ParentModel)))
        {
            state.ParentModel = null; state.ParentBone = null;
        }
    }

    private Dictionary<object, string> CaptureEmmObjectKeys()
    {
        var result = new Dictionary<object, string>();
        if (Project == null) return result;
        foreach (var row in Models.Where(row => row.SourceIndex >= 0 && row.SourceIndex < Project.Models.Count)) result[Project.Models[row.SourceIndex]] = $"Pmd{row.Key}";
        foreach (var row in Accessories.Where(row => row.SourceIndex >= 0 && row.SourceIndex < Project.Accessories.Count)) result[Project.Accessories[row.SourceIndex]] = $"Acs{row.Key}";
        return result;
    }

    private Dictionary<object, string> BuildEmmObjectKeys()
    {
        return Project == null ? new Dictionary<object, string>() : BuildEmmObjectKeys(Project);
    }

    private static Dictionary<object, string> BuildEmmObjectKeys(PolygonMovieMaker project)
    {
        var result = new Dictionary<object, string>();
        var modelOrder = Enumerable.Range(0, project.Models.Count).OrderBy(i => ReadRenderOrder(project, project.Models[i]) ?? int.MaxValue);
        var accessoryOrder = Enumerable.Range(0, project.Accessories.Count).OrderBy(i => ReadRenderOrder(project, project.Accessories[i]) ?? int.MaxValue).ToArray();
        var split = Math.Clamp(project.RenderConfig.PostDrawingAccessoryStartIndex, 0, accessoryOrder.Length);
        var objects = accessoryOrder.Take(split).Select(i => (Item: (object)project.Accessories[i], Prefix: "Acs"))
            .Concat(modelOrder.Select(i => (Item: (object)project.Models[i], Prefix: "Pmd")))
            .Concat(accessoryOrder.Skip(split).Select(i => (Item: (object)project.Accessories[i], Prefix: "Acs")));
        foreach (var entry in objects.Select((entry, index) => (entry.Item, entry.Prefix, Id: index + 1))) result[entry.Item] = entry.Prefix + entry.Id;
        return result;
    }

    /// <summary>
    /// 並べ替え・複製・削除に合わせて EMM のオブジェクト番号を振り直す。
    /// PMM 側のオブジェクト参照をキー名に落として <see cref="EmmIO.EmmRenumber"/> へ渡すだけの繋ぎ。
    /// </summary>
    private static string RewriteEmmObjectKeys(string text, IReadOnlyDictionary<object, string> oldKeys, IReadOnlyDictionary<object, string> newKeys, IReadOnlyDictionary<object, object> duplicateSources, IReadOnlySet<object> deleted)
    {
        var renames = oldKeys.Where(pair => newKeys.ContainsKey(pair.Key) && !deleted.Contains(pair.Key))
            .ToDictionary(pair => pair.Value, pair => newKeys[pair.Key], StringComparer.OrdinalIgnoreCase);
        var duplicates = duplicateSources
            .Where(pair => oldKeys.ContainsKey(pair.Value) && newKeys.ContainsKey(pair.Key))
            .Select(pair => (Source: oldKeys[pair.Value], Clone: newKeys[pair.Key])).ToArray();
        var removed = deleted.Where(oldKeys.ContainsKey).Select(item => oldKeys[item]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return EmmIO.EmmRenumber.Apply(text, renames, duplicates, removed);
    }

    private void RefreshProjectRows(IReadOnlyCollection<PmmModel> selectedModels, IReadOnlyCollection<PmmAccessory>? selectedAccessories = null)
    {
        if (Project == null) return;
        Models.Clear(); Accessories.Clear();
        var keys = BuildEmmObjectKeys();
        foreach (var model in Project.Models.Select((model, index) => (model, index)).OrderBy(pair => int.Parse(keys[pair.model][3..])))
            Models.Add(new PathRow { Key = keys[model.model][3..], Type = "Model", Origin = ItemOrigin(model.model), Name = model.model.Name ?? "", Path = NormalizePath(model.model.Path), OriginalPath = NormalizePath(model.model.Path), SourceIndex = model.index, NameWidth = _pathColumnWidth });
        foreach (var accessory in Project.Accessories.Select((accessory, index) => (accessory, index)).OrderBy(pair => int.Parse(keys[pair.accessory][3..])))
            Accessories.Add(new PathRow { Key = keys[accessory.accessory][3..], Type = "Accessory", Origin = ItemOrigin(accessory.accessory), Name = accessory.accessory.Name ?? "", Path = NormalizePath(accessory.accessory.Path), OriginalPath = NormalizePath(accessory.accessory.Path), SourceIndex = accessory.index, NameWidth = _pathColumnWidth });
        RefreshOrderRows();
        if (Models.Count > 0) ModelList.SelectedIndex = 0;
        OperationList.SelectedItems?.Clear();
        foreach (var row in Models.Where(row => selectedModels.Contains(Project.Models[row.SourceIndex]))) OperationList.SelectedItems?.Add(row);
        if (selectedAccessories != null)
            foreach (var row in Accessories.Where(row => selectedAccessories.Contains(Project.Accessories[row.SourceIndex]))) OperationList.SelectedItems?.Add(row);
    }

    private async Task RefreshAfterModelOperation()
    {
        if (Project == null) return;
        LoadParents(); RunValidation(); RefreshPathCheck(); UpdatePathChecks();
        await SyncVmdProjectAsync(Project, PmmPath);
    }

    private static void OpenPathLocation(string? value)
    {
        var path = (value ?? "").Replace('/', Path.DirectorySeparatorChar);
        if (!File.Exists(path) && !Directory.Exists(path)) return;
        if (OperatingSystem.IsWindows()) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        else if (OperatingSystem.IsMacOS()) System.Diagnostics.Process.Start("open", $"-R \"{path}\"");
        else System.Diagnostics.Process.Start("xdg-open", Directory.Exists(path) ? path : Path.GetDirectoryName(path)!);
    }

    /// <summary>
    /// ドロップ先セルのハイライト。解除側で不透明色を書き戻すと、それがローカル値として残り続けて
    /// 行選択の青がセルの下に隠れてしまう。解除時は明示値を捨ててスタイル (TextBox.cellB = 透明) に戻す。
    /// 枠の太さはセルの区切り線そのものなので触らない。
    /// </summary>
    private static void SetDropHover(Control? control, bool hover)
    {
        if (control is not TextBox box) return;
        if (hover)
        {
            box.Background = Avalonia.Media.Brush.Parse("#3A4A5A");
            box.BorderBrush = Avalonia.Media.Brush.Parse("#2196F3");
            return;
        }
        box.ClearValue(TextBox.BackgroundProperty);
        box.ClearValue(TextBox.BorderBrushProperty);
    }

    /// <summary>
    /// pmm / emm はプロジェクトそのものを指すファイルで、テーブルの行が持つファイルパスとは無関係。
    /// テーブル側では扱わず、e.Handled を立てずにウィンドウ側のドロップ処理へ通す。
    /// </summary>
    private static bool IsProjectDrop(Avalonia.Input.DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.Any(x => x.TryGetLocalPath() is string p
            && (p.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".emm", StringComparison.OrdinalIgnoreCase))) == true;

    /// <summary>
    /// ドロップされた内容からファイルパスを取り出す。
    /// エクスプローラーからのファイル本体だけでなく、パス文字列そのものを落とした場合も受け付ける。
    /// 文字列側は前後の空白と引用符を落としてから実在チェックする。
    /// </summary>
    internal static string? DroppedFilePath(Avalonia.Input.DragEventArgs e)
    {
        var file = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(file) && File.Exists(file)) return file;
        var text = e.DataTransfer.TryGetText()?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(text)) return null;
        text = text.Replace('/', (char)92);
        return File.Exists(text) ? text : null;
    }

    private void PathDragOver(object? sender, Avalonia.Input.DragEventArgs e)
    {
        if (IsProjectDrop(e)) { SetDropHover(sender as Control, false); return; }
        var valid = DroppedFilePath(e) != null;
        e.DragEffects = valid ? Avalonia.Input.DragDropEffects.Copy : Avalonia.Input.DragDropEffects.None;
        SetDropHover(sender as Control, valid); e.Handled = true;
    }

    private void PathDragLeave(object? sender, Avalonia.Input.DragEventArgs e)
    {
        SetDropHover(sender as Control, false); e.Handled = true;
    }

    private void PathDrop(object? sender, Avalonia.Input.DragEventArgs e)
    {
        SetDropHover(sender as Control, false);
        if (IsProjectDrop(e)) return;
        if (sender is Control { Tag: PathRow row })
        {
            var path = DroppedFilePath(e);
            if (path != null) row.Path = NormalizePath(path);
        }
        e.Handled = true;
    }
    private const double ColumnWidthMin = 80;
    private const double ColumnWidthMax = 220;

    private void ColumnGripDragDelta(object? sender, VectorEventArgs e)
    {
        var emm = (sender as Control)?.Tag as string == "emm";
        var current = emm ? _emmColumnWidth : _pathColumnWidth;
        var width = Math.Clamp(current + e.Vector.X, ColumnWidthMin, ColumnWidthMax);
        if (Math.Abs(width - current) < 0.5) return;
        if (emm) _emmColumnWidth = width; else _pathColumnWidth = width;
        ApplyColumnWidth();
    }

    private void ApplyColumnWidth()
    {
        ModelNameHeader.Width = _pathColumnWidth; AccessoryNameHeader.Width = _pathColumnWidth; EmmKeyHeader.Width = _emmColumnWidth;
        foreach (var row in Models.Concat(Accessories)) row.NameWidth = _pathColumnWidth;
        foreach (var row in EmmTabsData.SelectMany(x => x.Rows)) row.KeyWidth = _emmColumnWidth;
    }

    private async void CodePageMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_initializingSettings || sender is not MenuItem { Tag: int code }) return;
        SetCodePageControl(code);
        if (code == _codePage) { SaveSettings(); return; }
        _codePage = code;
        SaveSettings();
        if (Project != null && !string.IsNullOrEmpty(PmmPath) && File.Exists(PmmPath)) await LoadPmmAsync(PmmPath);
    }

    private List<CheckRow> BuildPathChecks()
    {
        var result = new List<CheckRow>();
        var rows = Models.Where(x => !string.IsNullOrEmpty(x.EmmKey)).Select(row => (Row: row, Objects: _emmPmdObjects))
            .Concat(Accessories.Where(x => !string.IsNullOrEmpty(x.EmmKey)).Select(row => (Row: row, Objects: _emmAcsObjects)))
            .OrderBy(item => int.TryParse(item.Row.Key, out var id) ? id : int.MaxValue);
        foreach (var item in rows)
        {
            var pair = item.Objects.FirstOrDefault(x => x.Key == item.Row.EmmKey);
            var pmmPath = NormalizePath(item.Row.Path); var emmPath = NormalizePath(pair.Path);
            var mismatch = !string.IsNullOrEmpty(emmPath) && !pmmPath.Contains(emmPath, StringComparison.OrdinalIgnoreCase);
            result.Add(new CheckRow { Key = item.Row.Key, PmmPath = pmmPath, EmmPath = emmPath, IsMismatch = mismatch });
        }
        return result;
    }

    private void ResetSourcePathChecks()
    {
        _sourcePathChecks.Clear();
        _sourcePathChecksCaptured = false;
    }

    private void CaptureSourcePathChecks()
    {
        _sourcePathChecks.Clear();
        _sourcePathChecks.AddRange(BuildPathChecks());
        _sourcePathChecksCaptured = true;
    }

    private void UpdatePathChecks()
    {
        Checks.Clear();
        foreach (var row in _sourcePathChecksCaptured ? _sourcePathChecks : BuildPathChecks()) Checks.Add(row);
        if (Project == null && Checks.Count == 0)
            for (var i = 0; i < PlaceholderRowCount; i++) Checks.Add(new CheckRow());
        UpdatePackageActionState();
    }
}
