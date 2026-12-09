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
{    private void RefreshVcpText()
    {
        if (Project == null) { VcpPreview.Text = VcpText.Text = ""; return; }
        var reference = VcpReference.SelectedIndex == 1 ? "name" : "idx";
        var meta = new List<string> { "[meta]", "version = 1.0", "encoding = utf-8", $"reference = {reference}" };
        var idx = new List<string> { "[idx]" };
        var name = new List<string> { "[name]" };
        foreach (var row in VcpRows.OrderBy(x => x.Frame))
        {
            if (row.ModelIndex < 0)
            {
                idx.Add($"{row.Frame} = -1"); name.Add($"{row.Frame} = none"); continue;
            }
            idx.Add($"{row.Frame} = {row.ModelIndex}, {row.BoneIndex}");
            var modelName = row.ModelIndex < Project.Models.Count ? Project.Models[row.ModelIndex].Name : $"model_{row.ModelIndex}";
            var boneName = row.ModelIndex < Project.Models.Count && row.BoneIndex >= 0 && row.BoneIndex < Project.Models[row.ModelIndex].Bones.Count ? Project.Models[row.ModelIndex].Bones[row.BoneIndex].Name : $"bone_{row.BoneIndex}";
            name.Add($"{row.Frame} = {modelName}, {boneName}");
        }
        VcpPreview.Text = string.Join("\n\n", string.Join('\n', meta), string.Join('\n', idx), string.Join('\n', name)) + "\n";
        VcpText.Text = BuildModelList();
    }

    private async void LoadVcp(object? sender, RoutedEventArgs e)
    {
        var path = await PickOpen(Tr("VCPファイルを選択", "Select a VCP file", "选择VCP文件"), "*.vcp", "VCP Files"); if (path == null || Project == null || VcpRows.Count == 0) return;
        var reference = "idx"; var section = "";
        var idx = new Dictionary<int, (int Model, int Bone)>();
        var names = new Dictionary<int, (string? Model, string? Bone)>();
        string[] fileLines;
        try { fileLines = File.ReadAllLines(path, Encoding.UTF8); }
        catch (Exception ex) { AddLog(ex.ToString()); await ShowMessage(Tr("VCP読込エラー", "VCP Load Error", "VCP加载错误"), ex.Message); return; }
        foreach (var raw in fileLines)
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim().ToLowerInvariant(); continue; }
            var at = line.IndexOf('='); if (at < 0) continue;
            var left = line[..at].Trim(); var right = line[(at + 1)..].Trim();
            if (section == "meta" && left == "reference") reference = right;
            else if (section == "idx" && int.TryParse(left, out var frame))
            {
                if (right == "-1") idx[frame] = (-1, 0);
                else { var parts = right.Split(','); if (int.TryParse(parts[0].Trim(), out var model)) idx[frame] = (model, parts.Length > 1 && int.TryParse(parts[1].Trim(), out var bone) ? bone : 0); }
            }
            else if (section == "name" && int.TryParse(left, out frame))
            {
                if (right == "none") names[frame] = (null, null);
                else { var parts = right.Split(',', 2); names[frame] = (parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : ""); }
            }
        }
        foreach (var row in VcpRows)
        {
            var model = -1; var bone = 0;
            if (reference == "name" && names.TryGetValue(row.Frame, out var named) && named.Model != null)
            {
                model = Enumerable.Range(0, Project.Models.Count).FirstOrDefault(i => Project.Models[i].Name == named.Model, -1);
                if (model >= 0) { bone = Project.Models[model].Bones.FindIndex(x => x.Name == named.Bone); if (bone < 0) model = -1; }
            }
            else if (reference == "idx" && idx.TryGetValue(row.Frame, out var indexed)) { model = indexed.Model; bone = indexed.Bone; }
            row.ModelIndex = model; row.BoneIndex = bone; row.ParentModel = ModelText(model); row.ParentBone = BoneText(model, bone);
        }
        _vcpDirty = true;
        RefreshVcpText(); AddLog($"VCP loaded: {path}");
    }

    private async void SaveVcp(object? sender, RoutedEventArgs e)
    {
        RefreshVcpText(); var path = await PickSave(Tr("VCPファイルを保存", "Save VCP file", "保存VCP文件"), "vcp", "*.vcp", "VCP Files", "camera"); if (path == null) return;
        try { File.WriteAllText(path, VcpPreview.Text ?? "", new UTF8Encoding(false)); AddLog($"VCP saved: {path}"); }
        catch (Exception ex) { AddLog(ex.ToString()); await ShowMessage(Tr("VCP保存エラー", "VCP Save Error", "VCP保存错误"), ex.Message); }
    }

    /// <summary>
    /// カメラ外部親の編集内容を Project に書き戻す。
    /// 保存ボタンに紐付けず、保存経路とページ切替の両方から呼ぶ。
    /// </summary>
    private void FlushVcpToProject()
    {
        if (Project == null || !_vcpDirty) return;
        var map = VcpRows.ToDictionary(x => x.Frame);
        foreach (var frame in Project.Camera.Frames)
        {
            if (!map.TryGetValue(frame.Frame, out var row)) continue;
            row.ModelIndex = ParseLeadingInt(row.ParentModel, row.ModelIndex); row.BoneIndex = ParseLeadingInt(row.ParentBone, row.BoneIndex);
            if (row.ModelIndex < 0 || row.ModelIndex >= Project.Models.Count) { frame.FollowingModel = null; frame.FollowingBone = null; }
            else { frame.FollowingModel = Project.Models[row.ModelIndex]; frame.FollowingBone = row.BoneIndex >= 0 && row.BoneIndex < frame.FollowingModel.Bones.Count ? frame.FollowingModel.Bones[row.BoneIndex] : null; }
        }
        _vcpDirty = false;
    }

    private void ApplyVcpBulk(object? sender, RoutedEventArgs e)
    {
        var model = ParseLeadingInt(VcpBulkModel.SelectedItem?.ToString(), -1); var bone = ParseLeadingInt(VcpBulkBone.SelectedItem?.ToString(), -1);
        foreach (var row in (VcpList.SelectedItems ?? Array.Empty<object>()).OfType<ParentRow>()) { row.ModelIndex = model; row.BoneIndex = bone; row.ParentModel = ModelText(model); row.ParentBone = BoneText(model, bone); }
        _vcpDirty = true;
        RefreshVcpText();
    }

    private void GetVcpBulk(object? sender, RoutedEventArgs e)
    {
        if (VcpList.SelectedItem is not ParentRow row) return;
        VcpBulkModel.SelectedItem = VcpBulkModel.Items.Cast<object>().FirstOrDefault(x => ParseLeadingInt(x.ToString()) == row.ModelIndex);
        FillBoneCombo(VcpBulkBone, row.ModelIndex, row.ModelIndex < 0); VcpBulkBone.SelectedItem = VcpBulkBone.Items.Cast<object>().FirstOrDefault(x => ParseLeadingInt(x.ToString()) == row.BoneIndex);
    }

    private void VcpReferenceChanged(object? sender, SelectionChangedEventArgs e) { if (VcpPreview != null) RefreshVcpText(); }
    private void VcpBulkModelChanged(object? sender, SelectionChangedEventArgs e) { var model = ParseLeadingInt(VcpBulkModel.SelectedItem?.ToString(), -1); FillBoneCombo(VcpBulkBone, model, model < 0); }
}
