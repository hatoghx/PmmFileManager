namespace PmmFileManager.EmmIO;

/// <summary>
/// EMM の [Object] に並ぶオブジェクト 1 件。
/// キー名は番号から算出するため、番号を振り直せば参照側の表記も自動で追従する。
/// </summary>
internal abstract class EmmObject(int index, string path)
{
    /// <summary>キーの接頭辞。Pmd または Acs。</summary>
    public abstract string Prefix { get; }

    /// <summary>1 始まりのオブジェクト番号。</summary>
    public int Index { get; set; } = index;

    /// <summary>EMM 上のキー名。</summary>
    public string Name => $"{Prefix}{Index}";

    /// <summary>モデルまたはアクセサリのファイルパス。</summary>
    public string Path { get; set; } = path;

    public abstract EmmObject WithIndex(int index);

    public override string ToString() => $"{Name} = {Path}";
}

/// <summary>モデル。キーは Pmd。</summary>
internal sealed class EmmModel(int index, string path) : EmmObject(index, path)
{
    public override string Prefix => "Pmd";
    public override EmmObject WithIndex(int index) => new EmmModel(index, Path);
}

/// <summary>アクセサリ。キーは Acs。</summary>
internal sealed class EmmAccessory(int index, string path) : EmmObject(index, path)
{
    public override string Prefix => "Acs";
    public override EmmObject WithIndex(int index) => new EmmAccessory(index, Path);
}
