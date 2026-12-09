using Avalonia.Controls;
using Avalonia.Interactivity;
using MmdAssetMethods.Pmm;
using MmdAssetMethods.Pmm.ElementState;
using MmdAssetMethods.Pmm.Frame;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;

namespace PmmFileManager;

public partial class MainWindow
{
    private sealed class VmpParentData
    {
        public int ChildBone { get; set; }
        public int ParentModel { get; set; }
        public int? ParentBone { get; set; }
    }

    private sealed class VmpFrameData
    {
        public int Frame { get; set; }
        public int Visible { get; set; }
        public bool VisibleSet { get; set; }
        public List<(int Bone, int Enabled)> Ik { get; set; } = [];
        public List<VmpParentData> Parents { get; set; } = [];
    }

    private readonly Dictionary<int, List<VmpFrameData>> _vmpFrames = [];
    private int _vmpCurrentModel = -1;
    private bool _loadingParents;
    private bool _vcpDirty;
    private bool _vmpDirty;

    private void LoadParents()
    {
        _loadingParents = true;
        _vcpDirty = false;
        _vmpDirty = false;
        VcpRows.Clear(); VmpRows.Clear(); _vmpFrames.Clear();
        VcpBulkModel.ItemsSource = null; VmpBulkModel.ItemsSource = null; VmpModel.ItemsSource = null;
        if (Project == null)
        {
            AddParentPlaceholders(VcpRows);
            AddParentPlaceholders(VmpRows);
            _loadingParents = false;
            return;
        }

        var models = new List<string> { "-1: null" };
        models.AddRange(Enumerable.Range(0, Project.Models.Count).Select(ModelText));
        VcpBulkModel.ItemsSource = models;
        VmpBulkModel.ItemsSource = new[] { "-2 : 地面" }.Concat(models).ToArray();
        VcpBulkModel.SelectedIndex = 0; VmpBulkModel.SelectedIndex = 0;
        VmpModel.ItemsSource = Enumerable.Range(0, Project.Models.Count).Select(i => $"{i} : {Project.Models[i].Name}").ToArray();

        foreach (var frame in Project.Camera.Frames.OrderBy(x => x.Frame))
        {
            var model = FindModel(frame.FollowingModel);
            var bone = model >= 0 ? FindBone(model, frame.FollowingBone) : 0;
            var row = new ParentRow { Frame = frame.Frame, ModelIndex = model, BoneIndex = bone, ParentModel = ModelText(model), ParentBone = BoneText(model, bone) }; VcpRows.Add(row);
        }

        for (var modelIndex = 0; modelIndex < Project.Models.Count; modelIndex++)
        {
            var model = Project.Models[modelIndex];
            var frames = new List<VmpFrameData>();
            foreach (var frame in model.ConfigFrames.OrderBy(x => x.Frame))
            {
                var data = new VmpFrameData { Frame = frame.Frame, Visible = frame.Visible ? 1 : 0 };
                for (var boneIndex = 0; boneIndex < model.Bones.Count; boneIndex++)
                {
                    var bone = model.Bones[boneIndex];
                    if (bone.IsIK && frame.EnableIK.TryGetValue(bone, out var enabled)) data.Ik.Add((boneIndex, enabled ? 1 : 0));
                    if (!bone.CanSetOutsideParent || !frame.OutsideParent.TryGetValue(bone, out var state) || state.ParentModel == null) continue;
                    if (state.ParentModel is PmmGroundAsParent) data.Parents.Add(new VmpParentData { ChildBone = boneIndex, ParentModel = -2 });
                    else
                    {
                        var parentModel = FindModel(state.ParentModel); if (parentModel < 0 || state.ParentBone == null) continue;
                        var parentBone = FindBone(parentModel, state.ParentBone); if (parentBone >= 0) data.Parents.Add(new VmpParentData { ChildBone = boneIndex, ParentModel = parentModel, ParentBone = parentBone });
                    }
                }
                frames.Add(data);
            }
            _vmpFrames[modelIndex] = frames;
        }

        RefreshVcpText();
        _vmpCurrentModel = -1;
        if (Project.Models.Count > 0) VmpModel.SelectedIndex = 0;
        _loadingParents = false;
        ShowVmpModel(0);
    }

    private static void AddParentPlaceholders(ObservableCollection<ParentRow> rows)
    {
        for (var index = 0; index < PlaceholderRowCount; index++) rows.Add(new ParentRow { IsPlaceholder = true });
    }

    private int FindModel(PmmModel? model)
    {
        if (Project == null || model == null) return -1;
        for (var i = 0; i < Project.Models.Count; i++) if (ReferenceEquals(Project.Models[i], model)) return i;
        return -1;
    }

    private int FindBone(int modelIndex, PmmBone? bone)
    {
        if (Project == null || modelIndex < 0 || modelIndex >= Project.Models.Count || bone == null) return -1;
        for (var i = 0; i < Project.Models[modelIndex].Bones.Count; i++) if (ReferenceEquals(Project.Models[modelIndex].Bones[i], bone)) return i;
        return -1;
    }

    private string ModelText(int index) => Project != null && index >= 0 && index < Project.Models.Count ? $"{index}: {Project.Models[index].Name}" : "-1: null";
    private string BoneText(int model, int bone) => Project != null && model >= 0 && model < Project.Models.Count && bone >= 0 && bone < Project.Models[model].Bones.Count ? $"{bone}: {Project.Models[model].Bones[bone].Name}" : "";
    private static int ParseLeadingInt(string? text, int fallback = -1) => int.TryParse((text ?? "").Split(':', ',', ' ')[0], out var value) ? value : fallback;

    private string BuildModelList()
    {
        if (Project == null) return "";
        var lines = new List<string>();
        for (var modelIndex = 0; modelIndex < Project.Models.Count; modelIndex++)
        {
            var model = Project.Models[modelIndex];
            lines.Add($"[ModelID: {modelIndex}] {model.Name}");
            for (var boneIndex = 0; boneIndex < model.Bones.Count; boneIndex++)
                lines.Add($"  bone_idx={boneIndex}, bone_name={model.Bones[boneIndex].Name}");
            lines.Add("");
        }
        return string.Join('\n', lines);
    }}
