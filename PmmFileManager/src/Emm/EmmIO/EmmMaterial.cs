namespace PmmFileManager.EmmIO;

/// <summary>
/// 1 つの割り当て先に対するエフェクト設定。オブジェクト本体にもサブセットにも使う。
/// </summary>
internal sealed class EmmMaterial
{
    /// <summary>
    /// エフェクトのパス。null なら行そのものを書かない。
    /// "none" は「明示的に未割り当て」を意味する正当な値なので null と区別する。
    /// </summary>
    public string? Path { get; set; }

    /// <summary>表示状態。null なら .show 行を書かない。</summary>
    public bool? Show { get; set; }

    /// <summary>書き出すべき情報を何も持たないか。疎なサブセットの穴埋めがこれになる。</summary>
    public bool IsEmpty => Path == null && Show == null;

    public EmmMaterial Clone() => new() { Path = Path, Show = Show };

    public override string ToString() => $"{Path ?? "-"}{(Show is bool show ? show ? " (visible)" : " (hidden)" : "")}";
}
