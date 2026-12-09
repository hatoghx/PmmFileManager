using MmdAssetMethods.Pmm.ElementState;
using MmdAssetMethods.Pmm.Frame;

namespace MmdAssetMethods.Pmm;

/// <summary>
/// PMM用アクセサリークラス
/// </summary>
public class PmmAccessory
{
    private PmmText _name;
    private PmmText _path;
    /// <summary>
    /// 名前
    /// </summary>
    public string Name => _name.Value;
    /// <summary>
    /// ファイルパス
    /// </summary>
    public string Path { get => _path.Value; set => _path.Value = value; }

    internal byte[] NameBytes => _name.Bytes;
    internal byte[] PathBytes => _path.Bytes;

    /// <summary>
    /// 加算合成のOn/Off
    /// </summary>
    public bool EnableAlphaBlend { get; set; } = false;

    /// <summary>
    /// フレーム
    /// </summary>
    public List<PmmAccessoryFrame> Frames { get; private init; } = new();
    /// <summary>
    /// 現在の編集状態
    /// </summary>
    public PmmAccessoryState Current { get; private init; } = new();

    /// <summary>
    /// コンストラクタ
    /// </summary>
    /// <param name="name">名前</param>
    /// <param name="path">ファイルパス</param>
    public PmmAccessory(string name, string path)
    {
        var encoding = MmdAssetMethods.Encoding.Get(932);
        _name = new(name, encoding);
        _path = new(path, encoding);
    }

    internal PmmAccessory(byte[] name, byte[] path, System.Text.Encoding encoding)
    {
        _name = new(name, encoding);
        _path = new(path, encoding);
    }

    internal void SetTextEncoding(System.Text.Encoding encoding)
    {
        _name.SetEncoding(encoding);
        _path.SetEncoding(encoding);
    }

    /// <summary>
    /// PMM移行用ディープコピー
    /// </summary>
    /// <param name="modelMap">移行前モデルと移行先モデルの対応辞書</param>
    /// <param name="boneMap">移行前ボーンと移行先ボーンの対応辞書</param>
    /// <returns>複製</returns>
    public PmmAccessory DeepCopy(Dictionary<PmmModel, PmmModel> modelMap, Dictionary<PmmBone, PmmBone> boneMap) => new PmmAccessory(NameBytes, PathBytes, MmdAssetMethods.Encoding.Get(932))
    {
        _name = this._name.DeepCopy(),
        _path = this._path.DeepCopy(),
        EnableAlphaBlend = EnableAlphaBlend,
        Frames = Frames.Select(f => f.DeepCopy(modelMap.GetOrDefault(f.ParentModel), boneMap.GetOrDefault(f.ParentBone))).ToList(),
        Current = Current.DeepCopy(modelMap.GetOrDefault(Current.ParentModel), boneMap.GetOrDefault(Current.ParentBone))
    };

    /// <inheritdoc/>
    public override string ToString() => Name;
}
