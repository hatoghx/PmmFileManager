using Avalonia.Controls;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PmmFileManager;

internal sealed class ValidationModelData
{
    public string Name { get; init; } = "";
    public List<ValidationRow> Rows { get; } = [];
    public string Worst { get; set; } = "Normal";
    /// <summary>
    /// 行の背景。通常時も null ではなく Transparent を返す。
    /// null にすると Avalonia がヒットテスト対象から外し、文字の上でしかクリックできなくなるため。
    /// </summary>
    public IBrush SeverityBackground => Worst switch
    {
        "Warning" => Brush.Parse("#5A461C"),
        _ => Brushes.Transparent
    };
    public override string ToString() => Name;
}

public partial class MainWindow
{
    private sealed record ValidationSourceModel(string Name, string NameEn, string[] Bones, string[] Morphs, int NodeCount);
    private readonly List<ValidationModelData> _validationModels = [];
    private ValidationSourceModel[] _validationSourceModels = [];
    private int _validationSourceAccessoryCount;

    private void CaptureValidationSource()
    {
        if (Project == null) { ClearValidationSource(); return; }
        _validationSourceModels = Project.Models.Select(model => new ValidationSourceModel(
            model.Name ?? "",
            model.NameEn ?? "",
            model.Bones.Select(bone => bone.Name ?? "").ToArray(),
            model.Morphs.Select(morph => morph.Name ?? "").ToArray(),
            model.Nodes.Count)).ToArray();
        _validationSourceAccessoryCount = Project.Accessories.Count;
    }

    private void ClearValidationSource()
    {
        _validationSourceModels = [];
        _validationSourceAccessoryCount = 0;
    }

    internal void RunValidation()
    {
        ClearValidationData();
        if (Project == null) return;
        Validation.Clear();
        var encoding = EncodingFor(CurrentCodePage);
        foreach (var model in _validationSourceModels)
        {
            var data = new ValidationModelData { Name = string.IsNullOrEmpty(model.Name) ? $"Model{_validationModels.Count}" : model.Name };
            AddValidation(data, "Name JP", model.Name, encoding, 49, NameLevel);
            AddValidation(data, "Name EN", model.NameEn, encoding, 49, NameLevel);
            foreach (var bone in model.Bones) AddValidation(data, "Bone", bone, encoding, 19, BoneLevel);
            foreach (var morph in model.Morphs) AddValidation(data, "Morph", morph, encoding, 19, BoneLevel);
            data.Worst = data.Rows.Any(x => x.Status == "Warning") ? "Warning" : "Normal";
            _validationModels.Add(data);
        }
        if (_validationModels.Count > 0)
        {
            ValidateModels.ItemsSource = _validationModels.ToArray();
            ValidateModels.SelectedIndex = 0;
        }
        else
        {
            ValidateModels.ItemsSource = Enumerable.Range(0, PlaceholderRowCount).Select(_ => new ValidationModelData()).ToArray();
            for (var index = 0; index < PlaceholderRowCount; index++) Validation.Add(new ValidationRow());
        }

        var countRows = new List<(string Type, string Name, string Count, string Limit, string Status)>
        {
            (Tr("モデル数", "Model Count", "模型数"), "", _validationSourceModels.Length.ToString(), "255", CountLevel(_validationSourceModels.Length)),
            (Tr("アクセサリ数", "Accessory Count", "配件数"), "", _validationSourceAccessoryCount.ToString(), "255", CountLevel(_validationSourceAccessoryCount))
        };
        countRows.AddRange(_validationSourceModels.Select(x => (Tr("表示枠数", "Display Node Count", "显示框数"), x.Name, x.NodeCount.ToString(), "255", CountLevel(x.NodeCount))));
        ValidateCounts.ItemsSource = countRows.Select(x => new CountRow { Type = x.Type, Name = x.Name, Count = x.Count, Limit = x.Limit, Status = x.Status }).ToArray();

    }

    private void ClearValidationData()
    {
        ValidateModels.SelectedIndex = -1;
        ValidateModels.ItemsSource = Enumerable.Range(0, PlaceholderRowCount).Select(_ => new ValidationModelData()).ToArray();
        Validation.Clear();
        for (var index = 0; index < PlaceholderRowCount; index++) Validation.Add(new ValidationRow());
        _validationModels.Clear();
        ValidateCounts.ItemsSource = Enumerable.Range(0, PlaceholderRowCount).Select(_ => new CountRow()).ToArray();
    }

    private static string NameLevel(int bytes) => bytes > 49 ? "Warning" : "Normal";
    private static string BoneLevel(int bytes) => bytes > 19 ? "Warning" : "Normal";
    private static string CountLevel(int count) => count > 255 ? "Warning" : "Normal";

    private static void AddValidation(ValidationModelData data, string type, string name, Encoding encoding, int limit, Func<int, string> level)
    {
        var bytes = encoding.GetByteCount(name); data.Rows.Add(new ValidationRow { Type = type, Name = name, Bytes = bytes.ToString(), Limit = limit.ToString(), Status = level(bytes) });
    }

    private void ValidationModelSelected(object? sender, SelectionChangedEventArgs e)
    {
        Validation.Clear();
        if (ValidateModels.SelectedItem is ValidationModelData data) foreach (var row in data.Rows) Validation.Add(row);
    }
}
