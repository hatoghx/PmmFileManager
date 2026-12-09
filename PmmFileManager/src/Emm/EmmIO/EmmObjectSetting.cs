using System.Collections.Generic;
using System.Linq;

namespace PmmFileManager.EmmIO;

/// <summary>
/// エフェクトタブ 1 枚の中の、オブジェクト 1 件分の設定。
/// </summary>
internal sealed class EmmObjectSetting(EmmObject target)
{
    /// <summary>設定対象。<see cref="EmmDocument.Objects"/> の要素と同一参照を持つ。</summary>
    public EmmObject Object { get; set; } = target;

    /// <summary>オブジェクト全体への割り当て。</summary>
    public EmmMaterial Material { get; init; } = new();

    /// <summary>
    /// サブセット展開したときの材質ごとの割り当て。
    /// 添字は EMM 上の番号そのままで、飛び番があれば空の要素で埋める。
    /// </summary>
    public List<EmmMaterial> Subsets { get; init; } = [];

    /// <summary>指定添字のサブセットを取り出す。無ければ空要素で伸ばしてから返す。</summary>
    public EmmMaterial Subset(int index)
    {
        while (Subsets.Count <= index) Subsets.Add(new EmmMaterial());
        return Subsets[index];
    }

    /// <summary>書き出す行が 1 行も無いか。</summary>
    public bool IsEmpty => Material.IsEmpty && Subsets.All(subset => subset.IsEmpty);

    public EmmObjectSetting CloneFor(EmmObject target)
    {
        var clone = new EmmObjectSetting(target) { Material = Material.Clone() };
        clone.Subsets.AddRange(Subsets.Select(subset => subset.Clone()));
        return clone;
    }

    public override string ToString() => $"{Object.Name} - {Material} - Subset[{Subsets.Count}]";
}
