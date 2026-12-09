using MmdAssetMethods.Pmm.ElementState;
using MmdAssetMethods.Pmm.Frame;

namespace MmdAssetMethods.Pmm;

/// <summary>
/// モーフ
/// </summary>
public class PmmMorph : IPmmModelElement
{
    private PmmText _name;

    /// <inheritdoc/>
    public string Name { get => _name.Value; set => _name.Value = value; }
    internal byte[] NameBytes => _name.Bytes;

    /// <summary>
    /// フレーム
    /// </summary>
    public List<PmmMorphFrame> Frames { get; private init; } = new();

    /// <summary>
    /// 現在の状態
    /// </summary>
    public PmmMorphState Current { get; private init; } = new();

    /// <inheritdoc/>
    public override string ToString() => Name;

    /// <summary>
    /// コンストラクタ
    /// </summary>
    /// <param name="name">名前</param>
    public PmmMorph(string name)
    {
        _name = new(name, MmdAssetMethods.Encoding.Get(932));
    }

    internal PmmMorph(byte[] nameBytes, System.Text.Encoding encoding)
    {
        _name = new(nameBytes, encoding);
    }

    internal void SetTextEncoding(System.Text.Encoding encoding) => _name.SetEncoding(encoding);

    /// <summary>
    /// ディープコピー
    /// </summary>
    /// <returns>複製</returns>
    public PmmMorph DeepCopy() => new(NameBytes, MmdAssetMethods.Encoding.Get(932))
    {
        _name = this._name.DeepCopy(),
        Frames = this.Frames.Select(f => f.DeepCopy()).ToList(),
        Current = this.Current.DeepCopy()
    };

    /// <inheritdoc/>
    public object Clone() => DeepCopy();
}
