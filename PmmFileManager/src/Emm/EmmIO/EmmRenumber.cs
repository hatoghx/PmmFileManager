using System;
using System.Collections.Generic;
using System.Linq;

namespace PmmFileManager.EmmIO;

/// <summary>
/// 並べ替え・複製・削除に伴うオブジェクト番号の振り直し。
/// <para>
/// 番号はキー名の算出元なので、<see cref="EmmObject.Index"/> を書き換えるだけで
/// [Object] と全エフェクトタブの表記が同時に追従する。行文字列は触らない。
/// 文字列のトークン置換で番号を書き換える方式は、値の側にも一致してしまうため
/// <c>C:\MMD\Pmd3\stage.fx</c> のようなパスを壊す余地があった。
/// </para>
/// </summary>
internal static class EmmRenumber
{
    /// <param name="renames">旧キー名 → 新キー名。削除されないオブジェクトすべてを含める。</param>
    /// <param name="duplicates">複製元の旧キー名 → 複製先の新キー名。</param>
    /// <param name="deleted">削除するオブジェクトの旧キー名。</param>
    internal static EmmDocument Apply(
        EmmDocument document,
        IReadOnlyDictionary<string, string> renames,
        IReadOnlyCollection<(string Source, string Clone)> duplicates,
        IReadOnlySet<string> deleted)
    {
        // 変更を始める前に旧名で引けるようにする。複製すると名前が一時的に重複するため。
        var byOldName = new Dictionary<string, EmmObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in document.Objects) byOldName.TryAdd(item.Name, item);

        foreach (var name in deleted)
        {
            if (!byOldName.TryGetValue(name, out var target)) continue;
            document.Objects.Remove(target);
            foreach (var effect in document.EffectSettings)
            {
                effect.ObjectSettings.RemoveAll(setting => ReferenceEquals(setting.Object, target));
                // タブ自体は残す。提供元を失ったことだけを記録する。
                if (ReferenceEquals(effect.Owner, target)) { effect.Owner = null; effect.RawOwner = "none"; }
            }
        }

        // 番号は最後にまとめて入れる。途中で入れると付け替えの順序で衝突する。
        var assignments = new List<(EmmObject Item, int Index)>();

        foreach (var (sourceName, cloneName) in duplicates)
        {
            if (!byOldName.TryGetValue(sourceName, out var source)) continue;
            if (!EmmKey.TryParse(cloneName, out var cloneKey)) continue;
            var clone = source.WithIndex(source.Index);
            document.Objects.Insert(document.Objects.IndexOf(source) + 1, clone);
            foreach (var effect in document.EffectSettings)
            {
                var origin = effect.Find(source);
                if (origin == null) continue;
                effect.ObjectSettings.Insert(effect.ObjectSettings.IndexOf(origin) + 1, origin.CloneFor(clone));
            }
            assignments.Add((clone, cloneKey.Index));
        }

        foreach (var pair in renames)
        {
            if (!byOldName.TryGetValue(pair.Key, out var target)) continue;
            if (EmmKey.TryParse(pair.Value, out var key)) assignments.Add((target, key.Index));
        }

        foreach (var assignment in assignments) assignment.Item.Index = assignment.Index;
        document.SortObjects();
        return document;
    }

    internal static string Apply(
        string text,
        IReadOnlyDictionary<string, string> renames,
        IReadOnlyCollection<(string Source, string Clone)> duplicates,
        IReadOnlySet<string> deleted) =>
        Apply(EmmDocument.Parse(text), renames, duplicates, deleted).ToText();
}
