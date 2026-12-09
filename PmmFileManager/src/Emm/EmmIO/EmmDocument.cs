using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PmmFileManager.EmmIO;

/// <summary>
/// EMM ファイルの内部表現。
/// キー名は <see cref="EmmObject.Index"/> から算出されるので、番号を振り直すだけで
/// [Object] と全エフェクトタブの表記が一斉に追従する。文字列の置換は行わない。
/// </summary>
internal sealed class EmmDocument
{
    public int Version { get; set; } = 3;

    /// <summary>[Object] の中身。番号昇順で保持する。</summary>
    public List<EmmObject> Objects { get; init; } = [];

    /// <summary>エフェクトタブ。ファイル中の出現順を保つ。</summary>
    public List<EmmEffectSettings> EffectSettings { get; init; } = [];

    public static EmmDocument Parse(string text) => EmmReader.Read(text);

    public static EmmDocument ReadFile(string path, Encoding encoding) => EmmReader.ReadFile(path, encoding);

    public string ToText() => EmmWriter.Write(this);

    public void WriteFile(string path, Encoding encoding) => EmmWriter.WriteFile(this, path, encoding);

    public EmmObject? FindObject(string name) =>
        Objects.FirstOrDefault(item => item.Name.Equals(name, System.StringComparison.OrdinalIgnoreCase));

    /// <summary>番号順に整える。表示順を決めるのは番号なので、並べ替えの基準もこれに揃える。</summary>
    public void SortObjects() => Objects.Sort((left, right) => left.Index.CompareTo(right.Index));

    /// <summary>
    /// 現在の並びのまま 1 始まりで番号を振り直す。
    /// 複製や削除で番号が飛んだあとの締めに使う。
    /// </summary>
    public void Renumber()
    {
        for (var index = 0; index < Objects.Count; index++) Objects[index].Index = index + 1;
    }

    /// <summary>
    /// オブジェクトを取り除き、それを参照していたエフェクト設定と、
    /// それが提供していたエフェクトタブもまとめて落とす。
    /// </summary>
    public void RemoveObject(EmmObject target)
    {
        Objects.Remove(target);
        EffectSettings.RemoveAll(effect => ReferenceEquals(effect.Owner, target));
        foreach (var effect in EffectSettings)
            effect.ObjectSettings.RemoveAll(setting => ReferenceEquals(setting.Object, target));
    }

    /// <summary>
    /// オブジェクトを複製し、複製元の直後へ差し込む。
    /// 各エフェクトタブの設定も複製元の直後へ同じ順で複製する。
    /// </summary>
    public EmmObject DuplicateObject(EmmObject source)
    {
        var clone = source.WithIndex(source.Index);
        Objects.Insert(Objects.IndexOf(source) + 1, clone);
        foreach (var effect in EffectSettings)
        {
            var origin = effect.Find(source);
            if (origin == null) continue;
            effect.ObjectSettings.Insert(effect.ObjectSettings.IndexOf(origin) + 1, origin.CloneFor(clone));
        }
        Renumber();
        return clone;
    }

    /// <summary>
    /// 別の EMM から選んだオブジェクトを取り込む。
    /// 取り込み元のタブ名に一致するタブへ設定を寄せ、無ければタブごと作る。
    /// </summary>
    public void Import(EmmDocument source, IReadOnlyDictionary<EmmObject, EmmObject> objectMap)
    {
        foreach (var pair in objectMap) Objects.Add(pair.Value);
        foreach (var sourceEffect in source.EffectSettings)
        {
            var settings = sourceEffect.ObjectSettings.Where(setting => objectMap.ContainsKey(setting.Object)).ToArray();
            if (settings.Length == 0) continue;
            var target = EffectSettings.FirstOrDefault(effect => effect.Name.Equals(sourceEffect.Name, System.StringComparison.OrdinalIgnoreCase));
            if (target == null)
            {
                target = new EmmEffectSettings(sourceEffect.Name) { Default = sourceEffect.Default?.Clone() };
                EffectSettings.Add(target);
            }
            foreach (var setting in settings) target.ObjectSettings.Add(setting.CloneFor(objectMap[setting.Object]));
        }
        Renumber();
    }

    public override string ToString() => $"EMM v{Version} Object[{Objects.Count}] Effect[{EffectSettings.Count}]";
}
