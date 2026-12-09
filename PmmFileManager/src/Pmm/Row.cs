using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;

namespace PmmFileManager;

public abstract class Notify : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

public sealed class PathRow : Notify
{
    private string _key = "";
    private string _name = "";
    private string _path = "";
    private bool _enabled = true;
    private bool _isDragging;
    private double _nameWidth = 150;
    private int _highlightStart;
    private int _highlightEnd;
    public string Key { get => _key; set => Set(ref _key, value); }
    public string EmmKey { get; set; } = "";
    public string Type { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    public string Path { get => _path; set => Set(ref _path, (value ?? "").Replace('/', '\\')); }
    public string OriginalPath { get; set; } = "";
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    public bool IsDragging { get => _isDragging; set => Set(ref _isDragging, value); }
    public double NameWidth { get => _nameWidth; set => Set(ref _nameWidth, value); }
    public int HighlightStart { get => _highlightStart; set => Set(ref _highlightStart, value); }
    public int HighlightEnd { get => _highlightEnd; set => Set(ref _highlightEnd, value); }
    public int SourceIndex { get; init; }
}

public sealed class VmdModelRow
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public int SourceIndex { get; init; } = -1;
    public int BoneKeys { get; init; }
    public int MorphKeys { get; init; }
    public string BoneKeysText => SourceIndex < 0 ? "" : BoneKeys.ToString();
    public string MorphKeysText => SourceIndex < 0 ? "" : MorphKeys.ToString();
}

public sealed class EmmRow : Notify
{
    private string _value = "";
    private double _keyWidth = 150;
    private int _keyHighlightStart;
    private int _keyHighlightEnd;
    private int _valueHighlightStart;
    private int _valueHighlightEnd;
    public string Section { get; init; } = "";
    public string Key { get; init; } = "";
    public string OriginalKey { get; init; } = "";
    public string Value { get => _value; set => Set(ref _value, value); }
    public string OriginalValue { get; init; } = "";
    public double KeyWidth { get => _keyWidth; set => Set(ref _keyWidth, value); }
    public int KeyHighlightStart { get => _keyHighlightStart; set => Set(ref _keyHighlightStart, value); }
    public int KeyHighlightEnd { get => _keyHighlightEnd; set => Set(ref _keyHighlightEnd, value); }
    public int ValueHighlightStart { get => _valueHighlightStart; set => Set(ref _valueHighlightStart, value); }
    public int ValueHighlightEnd { get => _valueHighlightEnd; set => Set(ref _valueHighlightEnd, value); }
}

public sealed class EmmTab
{
    public string Header { get; init; } = "";
    public string Section { get; init; } = "";
    public ObservableCollection<EmmRow> Rows { get; } = [];
}

public sealed class ParentRow : Notify
{
    private int _frame;
    private string _childBone = "";
    private string _parentModel = "";
    private string _parentBone = "";
    public int Frame { get => _frame; set => Set(ref _frame, value); }
    public bool IsPlaceholder { get; init; }
    public string FrameText => IsPlaceholder ? "" : Frame.ToString();
    public string ChildBone { get => _childBone; set => Set(ref _childBone, value); }
    public string ParentModel { get => _parentModel; set => Set(ref _parentModel, value); }
    public string ParentBone { get => _parentBone; set => Set(ref _parentBone, value); }
    public int ModelIndex { get; set; } = -1;
    public int BoneIndex { get; set; } = -1;
    public int ChildBoneIndex { get; set; } = -1;
}

public sealed class CheckRow
{
    public string Key { get; init; } = "";
    public string PmmPath { get; init; } = "";
    public string EmmPath { get; init; } = "";
    public bool IsMismatch { get; init; }
    public bool IsEmpty => Key.Length == 0 && PmmPath.Length == 0 && EmmPath.Length == 0;
    public Geometry? StatusGeometry => IsEmpty ? null : SvgIcon.Data(IsMismatch ? SvgIcon.Warning : SvgIcon.Check);
    public IBrush StatusBrush => SvgIcon.Fill(IsMismatch ? SvgIcon.Warning : SvgIcon.Check);
}
public sealed class PathCheckRow
{
    public bool IsValid { get; init; }
    public bool IsEncodingValid { get; init; } = true;
    public string Id { get; init; } = "";
    public string Type { get; init; } = "";
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public int Bytes { get; init; }
    public int MaxBytes { get; init; }
    public bool IsEmpty => Id.Length == 0 && Type.Length == 0 && Name.Length == 0 && Path.Length == 0 && MaxBytes == 0;
    public string BytesText => IsEmpty ? "" : Bytes.ToString();
    public string MaxBytesText => IsEmpty ? "" : MaxBytes.ToString();
    /// <summary>Exists 列。ファイルが実在するか。</summary>
    public Geometry? ExistsGeometry => IsEmpty ? null : SvgIcon.Data(IsValid ? SvgIcon.Check : SvgIcon.Warning);
    public IBrush ExistsBrush => SvgIcon.Fill(IsValid ? SvgIcon.Check : SvgIcon.Warning);
    public Geometry? EncodingGeometry => IsEmpty ? null : SvgIcon.Data(IsEncodingValid ? SvgIcon.Check : SvgIcon.Warning);
    public IBrush EncodingBrush => SvgIcon.Fill(IsEncodingValid ? SvgIcon.Check : SvgIcon.Warning);
    /// <summary>Status 列。バイト数が上限を超えていないか。</summary>
    public bool OverLimit => Bytes > MaxBytes;
    public Geometry? StatusGeometry => IsEmpty ? null : SvgIcon.Data(OverLimit ? SvgIcon.Warning : SvgIcon.Check);
    public IBrush StatusBrush => SvgIcon.Fill(OverLimit ? SvgIcon.Warning : SvgIcon.Check);
}

public sealed class ValidationRow
{
    public string Type { get; init; } = "";
    public string Name { get; init; } = "";
    public string Bytes { get; init; } = "";
    public string Limit { get; init; } = "";
    public string Status { get; init; } = "";
    public bool IsEmpty => Type.Length == 0 && Name.Length == 0 && Bytes.Length == 0 && Limit.Length == 0 && Status.Length == 0;
    public Geometry? StatusGeometry => IsEmpty ? null : SvgIcon.Data(Status == "Warning" ? SvgIcon.Warning : SvgIcon.Check);
    public IBrush StatusBrush => SvgIcon.Fill(Status == "Warning" ? SvgIcon.Warning : SvgIcon.Check);
}
public sealed class CountRow
{
    public string Type { get; init; } = "";
    public string Name { get; init; } = "";
    public string Count { get; init; } = "";
    public string Limit { get; init; } = "";
    public string Status { get; init; } = "";
    public bool IsEmpty => Type.Length == 0 && Name.Length == 0 && Count.Length == 0 && Limit.Length == 0 && Status.Length == 0;
    public Geometry? StatusGeometry => IsEmpty ? null : SvgIcon.Data(Status == "Warning" ? SvgIcon.Warning : SvgIcon.Check);
    public IBrush StatusBrush => SvgIcon.Fill(Status == "Warning" ? SvgIcon.Warning : SvgIcon.Check);
}

public sealed class RelinkRow
{
    public string Id { get; init; } = "";
    public string Type { get; init; } = "";
    public string Path { get; init; } = "";
}

public sealed class CollectRow
{
    public string Type { get; init; } = "";
    public string Source { get; init; } = "";
    public string Destination { get; init; } = "";
    public string Status { get; init; } = "";
    public bool IsEmpty => Type.Length == 0 && Source.Length == 0 && Destination.Length == 0 && Status.Length == 0;
    public bool HasWarning => !IsEmpty && Status != "Collected" && Status != "Found";
    public Geometry? StatusGeometry => IsEmpty ? null : SvgIcon.Data(HasWarning ? SvgIcon.Warning : SvgIcon.Check);
    public IBrush StatusBrush => SvgIcon.Fill(HasWarning ? SvgIcon.Warning : SvgIcon.Check);
    public IBrush SeverityBackground => HasWarning ? Brush.Parse("#5A461C") : Brush.Parse("#252525");
}
