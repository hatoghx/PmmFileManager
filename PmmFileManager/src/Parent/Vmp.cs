using Avalonia.Controls;
using Avalonia.Interactivity;
using MmdAssetMethods.Pmm;
using MmdAssetMethods.Pmm.ElementState;
using MmdAssetMethods.Pmm.Frame;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PmmFileManager;

public partial class MainWindow
{    private void VmpBulkModelChanged(object? sender, SelectionChangedEventArgs e) { var model = ParseLeadingInt(VmpBulkModel.SelectedItem?.ToString(), -1); FillBoneCombo(VmpBulkBone, model, model < 0); }

    private void FillBoneCombo(ComboBox combo, int model, bool includeNone)
    {
        var values = new List<string>(); if (includeNone) values.Add("-1: null");
        if (Project != null && model >= 0 && model < Project.Models.Count) values.AddRange(Enumerable.Range(0, Project.Models[model].Bones.Count).Select(i => BoneText(model, i)));
        combo.ItemsSource = values; if (values.Count > 0) combo.SelectedIndex = 0;
    }

    private void VmpModelChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loadingParents) return;
        SyncVmpRows(); ShowVmpModel(VmpModel.SelectedIndex);
    }

    private void ShowVmpModel(int modelIndex)
    {
        VmpRows.Clear(); _vmpCurrentModel = modelIndex;
        if (Project == null)
        {
            AddParentPlaceholders(VmpRows);
            RefreshVmpText();
            return;
        }
        if (modelIndex >= 0 && _vmpFrames.TryGetValue(modelIndex, out var frames))
        {
            foreach (var frame in frames.OrderBy(x => x.Frame))
            {
                foreach (var parent in frame.Parents)
                {
                    var row = new ParentRow { Frame = frame.Frame, ChildBoneIndex = parent.ChildBone, ChildBone = BoneText(modelIndex, parent.ChildBone), ModelIndex = parent.ParentModel, BoneIndex = parent.ParentBone ?? -1, ParentModel = parent.ParentModel == -2 ? $"-2 : {Tr("地面", "Ground", "地面")}" : ModelText(parent.ParentModel), ParentBone = BoneText(parent.ParentModel, parent.ParentBone ?? -1) }; VmpRows.Add(row);
                }
            }
        }
        RefreshVmpText();
    }

    private void SyncVmpRows()
    {
        if (_vmpCurrentModel < 0 || !_vmpFrames.TryGetValue(_vmpCurrentModel, out var frames)) return;
        foreach (var frame in frames) frame.Parents.Clear();
        foreach (var row in VmpRows)
        {
            var frame = frames.FirstOrDefault(x => x.Frame == row.Frame); if (frame == null) continue;
            row.ModelIndex = ParseLeadingInt(row.ParentModel, row.ModelIndex); row.BoneIndex = ParseLeadingInt(row.ParentBone, row.BoneIndex);
            frame.Parents.Add(new VmpParentData { ChildBone = row.ChildBoneIndex, ParentModel = row.ModelIndex, ParentBone = row.ModelIndex >= 0 ? row.BoneIndex : null });
        }
    }

    private void RefreshVmpText()
    {
        if (Project == null || _vmpCurrentModel < 0 || !_vmpFrames.TryGetValue(_vmpCurrentModel, out var frames)) { VmpPreview.Text = ""; VmpText.Text = BuildModelList(); return; }
        var reference = VmpReference.SelectedIndex == 1 ? "name" : "idx";
        var lines = new List<string> { "[meta]", "version = 1.0", "encoding = utf-8", $"reference = {reference}", "" };
        foreach (var frame in frames.OrderBy(x => x.Frame))
        {
            lines.Add($"[idx.{frame.Frame}]"); lines.Add($"visible = {frame.Visible}");
            lines.AddRange(frame.Ik.Select(x => $"ik.{x.Bone} = {x.Enabled}"));
            foreach (var parent in frame.Parents) lines.Add(parent.ParentModel == -2 ? $"parent.{parent.ChildBone} = -2" : $"parent.{parent.ChildBone} = {parent.ParentModel}, {parent.ParentBone ?? 0}");
            lines.Add("");
        }
        var childBones = Project.Models[_vmpCurrentModel].Bones;
        foreach (var frame in frames.OrderBy(x => x.Frame))
        {
            lines.Add($"[name.{frame.Frame}]"); lines.Add($"visible = {frame.Visible}");
            foreach (var ik in frame.Ik) lines.Add($"ik.{(ik.Bone >= 0 && ik.Bone < childBones.Count ? childBones[ik.Bone].Name : ik.Bone.ToString())} = {ik.Enabled}");
            foreach (var parent in frame.Parents)
            {
                var childName = parent.ChildBone >= 0 && parent.ChildBone < childBones.Count ? childBones[parent.ChildBone].Name : parent.ChildBone.ToString();
                if (parent.ParentModel == -2) lines.Add($"parent.{childName} = {Tr("地面", "Ground", "地面")}");
                else if (parent.ParentModel >= 0 && parent.ParentModel < Project.Models.Count)
                {
                    var parentModel = Project.Models[parent.ParentModel]; var parentBone = parent.ParentBone is int bi && bi >= 0 && bi < parentModel.Bones.Count ? parentModel.Bones[bi].Name : (parent.ParentBone ?? 0).ToString();
                    lines.Add($"parent.{childName} = {parentModel.Name}, {parentBone}");
                }
            }
            lines.Add("");
        }
        VmpPreview.Text = string.Join('\n', lines).TrimEnd() + "\n"; VmpText.Text = BuildModelList();
    }

    private async void LoadVmp(object? sender, RoutedEventArgs e)
    {
        if (Project == null || _vmpCurrentModel < 0 || !_vmpFrames.TryGetValue(_vmpCurrentModel, out var existing)) return;
        var path = await PickOpen(Tr("VMPファイルを選択", "Select a VMP file", "选择VMP文件"), "*.vmp", "VMP Files"); if (path == null) return;
        var reference = "idx"; var type = ""; var frameNo = -1;
        var idx = new Dictionary<int, VmpFrameData>(); var names = new Dictionary<int, VmpFrameData>();
        string[] fileLines;
        try { fileLines = File.ReadAllLines(path, Encoding.UTF8); }
        catch (Exception ex) { AddLog(ex.ToString()); await ShowMessage(Tr("VMP読込エラー", "VMP Load Error", "VMP加载错误"), ex.Message); return; }
        foreach (var raw in fileLines)
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var tag = line[1..^1].Trim(); var lower = tag.ToLowerInvariant(); frameNo = -1;
                if (lower == "meta") type = "meta";
                else if (lower.StartsWith("idx.") && int.TryParse(tag[4..], out frameNo)) { type = "idx"; idx[frameNo] = new VmpFrameData { Frame = frameNo }; }
                else if (lower.StartsWith("name.") && int.TryParse(tag[5..], out frameNo)) { type = "name"; names[frameNo] = new VmpFrameData { Frame = frameNo }; }
                else type = "";
                continue;
            }
            var at = line.IndexOf('='); if (at < 0) continue; var left = line[..at].Trim(); var right = line[(at + 1)..].Trim();
            if (type == "meta" && left == "reference") { reference = right; continue; }
            var data = type == "idx" && idx.TryGetValue(frameNo, out var i) ? i : type == "name" && names.TryGetValue(frameNo, out var n) ? n : null; if (data == null) continue;
            if (left == "visible" && int.TryParse(right, out var visible)) { data.Visible = visible; data.VisibleSet = true; }
            else if (left.StartsWith("ik."))
            {
                var bone = type == "idx" ? ParseLeadingInt(left[3..]) : Project.Models[_vmpCurrentModel].Bones.FindIndex(x => x.Name == left[3..]);
                if (bone >= 0 && int.TryParse(right, out var enabled)) data.Ik.Add((bone, enabled));
            }
            else if (left.StartsWith("parent."))
            {
                var child = type == "idx" ? ParseLeadingInt(left[7..]) : Project.Models[_vmpCurrentModel].Bones.FindIndex(x => x.Name == left[7..]); if (child < 0) continue;
                if ((type == "idx" && right == "-2") || (type == "name" && (right == "地面" || right.Equals("Ground", StringComparison.OrdinalIgnoreCase)))) data.Parents.Add(new VmpParentData { ChildBone = child, ParentModel = -2 });
                else if (type == "idx") { var parts = right.Split(','); if (int.TryParse(parts[0].Trim(), out var model)) data.Parents.Add(new VmpParentData { ChildBone = child, ParentModel = model, ParentBone = parts.Length > 1 && int.TryParse(parts[1].Trim(), out var bone) ? bone : 0 }); }
                else
                {
                    var parts = right.Split(',', 2); if (parts.Length < 2) continue;
                    var model = Enumerable.Range(0, Project.Models.Count).FirstOrDefault(x => Project.Models[x].Name == parts[0].Trim(), -1); if (model < 0) continue;
                    var bone = Project.Models[model].Bones.FindIndex(x => x.Name == parts[1].Trim()); if (bone >= 0) data.Parents.Add(new VmpParentData { ChildBone = child, ParentModel = model, ParentBone = bone });
                }
            }
        }
        var active = reference == "name" ? names : idx;
        foreach (var frame in existing)
        {
            if (!active.TryGetValue(frame.Frame, out var loaded)) continue;
            if (loaded.VisibleSet) frame.Visible = loaded.Visible;
            if (loaded.Ik.Count > 0) frame.Ik = loaded.Ik;
            frame.Parents = loaded.Parents;
        }
        _vmpDirty = true;
        ShowVmpModel(_vmpCurrentModel); AddLog($"VMP loaded: {path}");
    }

    private async void SaveVmp(object? sender, RoutedEventArgs e)
    {
        SyncVmpRows(); RefreshVmpText(); var path = await PickSave(Tr("VMPファイルを保存", "Save VMP file", "保存VMP文件"), "vmp", "*.vmp", "VMP Files", "parent");
        if (path == null) return;
        try { File.WriteAllText(path, VmpPreview.Text ?? "", new UTF8Encoding(false)); AddLog($"VMP saved: {path}"); }
        catch (Exception ex) { AddLog(ex.ToString()); await ShowMessage(Tr("VMP保存エラー", "VMP Save Error", "VMP保存错误"), ex.Message); }
    }

    /// <summary>
    /// モデル外部親の編集内容を Project に書き戻す。
    /// 保存ボタンに紐付けず、保存経路とページ切替の両方から呼ぶ。
    /// </summary>
    private void FlushVmpToProject()
    {
        if (Project == null || !_vmpDirty) return; SyncVmpRows();
        foreach (var modelPair in _vmpFrames)
        {
            var model = Project.Models[modelPair.Key]; var frameMap = model.ConfigFrames.ToDictionary(x => x.Frame);
            foreach (var data in modelPair.Value)
            {
                if (!frameMap.TryGetValue(data.Frame, out var frame))
                {
                    frame = new PmmModelConfigFrame { Frame = data.Frame, Visible = true };
                    foreach (var bone in model.Bones) { if (bone.IsIK) frame.EnableIK[bone] = true; if (bone.CanSetOutsideParent) frame.OutsideParent[bone] = new PmmOutsideParentState(); }
                    model.ConfigFrames.Add(frame); frameMap[data.Frame] = frame;
                }
                frame.Visible = data.Visible != 0;
                foreach (var ik in data.Ik) if (ik.Bone >= 0 && ik.Bone < model.Bones.Count) frame.EnableIK[model.Bones[ik.Bone]] = ik.Enabled != 0;
                foreach (var bone in model.Bones.Where(x => x.CanSetOutsideParent)) if (frame.OutsideParent.ContainsKey(bone)) { frame.OutsideParent[bone].ParentModel = null; frame.OutsideParent[bone].ParentBone = null; }
                foreach (var parent in data.Parents)
                {
                    if (parent.ChildBone < 0 || parent.ChildBone >= model.Bones.Count) continue; var bone = model.Bones[parent.ChildBone];
                    if (!frame.OutsideParent.TryGetValue(bone, out var state)) { state = new PmmOutsideParentState(); frame.OutsideParent[bone] = state; }
                    if (parent.ParentModel == -2) { state.ParentModel = new PmmGroundAsParent(); state.ParentBone = null; }
                    else if (parent.ParentModel >= 0 && parent.ParentModel < Project.Models.Count) { state.ParentModel = Project.Models[parent.ParentModel]; state.ParentBone = parent.ParentBone is int bi && bi >= 0 && bi < state.ParentModel.Bones.Count ? state.ParentModel.Bones[bi] : null; }
                }
            }
        }
        _vmpDirty = false;
    }

    private void ApplyVmpBulk(object? sender, RoutedEventArgs e)
    {
        var model = ParseLeadingInt(VmpBulkModel.SelectedItem?.ToString(), -1); var selectedBone = ParseLeadingInt(VmpBulkBone.SelectedItem?.ToString(), -1);
        foreach (var row in (VmpList.SelectedItems ?? Array.Empty<object>()).OfType<ParentRow>())
        {
            row.ModelIndex = model; row.ParentModel = model == -2 ? $"-2 : {Tr("地面", "Ground", "地面")}" : ModelText(model);
            if (selectedBone >= 0) { row.BoneIndex = selectedBone; row.ParentBone = BoneText(model, selectedBone); }
            else if (model < 0) { row.BoneIndex = -1; row.ParentBone = ""; }
        }
        _vmpDirty = true;
        SyncVmpRows(); RefreshVmpText();
    }

    private void GetVmpBulk(object? sender, RoutedEventArgs e)
    {
        if (VmpList.SelectedItem is not ParentRow row) return;
        VmpBulkModel.SelectedItem = VmpBulkModel.Items.Cast<object>().FirstOrDefault(x => ParseLeadingInt(x.ToString()) == row.ModelIndex);
        FillBoneCombo(VmpBulkBone, row.ModelIndex, row.ModelIndex < 0); VmpBulkBone.SelectedItem = VmpBulkBone.Items.Cast<object>().FirstOrDefault(x => ParseLeadingInt(x.ToString()) == row.BoneIndex);
    }

    private void VmpReferenceChanged(object? sender, SelectionChangedEventArgs e) { if (VmpPreview == null) return; SyncVmpRows(); RefreshVmpText(); }
}
