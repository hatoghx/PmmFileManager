using System;
using System.Collections.Generic;
using System.Linq;

namespace PmmFileManager.EmmIO;

/// <summary>
/// 別の EMM から選んだオブジェクトを取り込む。モデル移植で使う。
/// </summary>
internal static class EmmMerge
{
    /// <param name="objectMap">移植元のキー名 → 移植先での新しいキー名。</param>
    /// <param name="imported">取り込んだエフェクト設定の件数。</param>
    /// <param name="skipped">
    /// 移植先に無いタブに属していて取り込めなかった件数。
    /// [Effect@名前] のタブは提供元オブジェクト (Owner) があって初めて成立するので、
    /// その Owner ごと移植されない限りタブを新設しても意味を成さない。捨てた件数を呼び出し元へ返す。
    /// </param>
    internal static EmmDocument Import(
        EmmDocument destination,
        EmmDocument source,
        IReadOnlyDictionary<string, string> objectMap,
        out int imported,
        out int skipped)
    {
        imported = 0;
        skipped = 0;

        // 移植元インスタンス → 移植先に新しく作ったインスタンス。
        var clones = new Dictionary<EmmObject, EmmObject>();
        foreach (var item in source.Objects)
        {
            if (!objectMap.TryGetValue(item.Name, out var newName)) continue;
            if (!EmmKey.TryParse(newName, out var key)) continue;
            var clone = item.WithIndex(key.Index);
            clones[item] = clone;
            destination.Objects.Add(clone);
        }

        foreach (var sourceEffect in source.EffectSettings)
        {
            var settings = sourceEffect.ObjectSettings.Where(setting => clones.ContainsKey(setting.Object)).ToArray();
            if (settings.Length == 0) continue;

            var target = destination.EffectSettings
                .FirstOrDefault(effect => effect.Name.Equals(sourceEffect.Name, StringComparison.OrdinalIgnoreCase));
            if (target == null) { skipped += settings.Length; continue; }

            foreach (var setting in settings)
            {
                target.ObjectSettings.Add(setting.CloneFor(clones[setting.Object]));
                imported++;
            }
        }

        destination.SortObjects();
        return destination;
    }
}
