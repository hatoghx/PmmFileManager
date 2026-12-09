using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PmmFileManager.EmmIO;

/// <summary>
/// EMM テキストの書き出し。
/// 実ファイル (MMD/MME が書いたもの 9 本) を突き合わせて確認した規約に合わせる。
///   ・改行は CRLF。
///   ・セクションはその中身の直後に空行を 1 行。最終セクションの後にも置き、ファイルは改行で終わる。
///     ※ 空行がセクション数 - 1 になっている手元のファイルは本ツールの旧実装が書いたもので、MMD 純正ではない。
///   ・[Object] は番号昇順。
///   ・エフェクトタブは Owner / Default を先頭に、以降オブジェクト番号昇順。
///     同一オブジェクトでは 本体 → 本体.show → [i] → [i].show の順に固める。
/// </summary>
internal static class EmmWriter
{
    private const string NewLine = "\r\n";

    public static void WriteFile(EmmDocument document, string path, Encoding encoding) =>
        File.WriteAllText(path, Write(document), encoding);

    public static string Write(EmmDocument document)
    {
        var builder = new StringBuilder();

        void Section(string header, IEnumerable<string> body)
        {
            builder.Append(header).Append(NewLine);
            foreach (var line in body) builder.Append(line).Append(NewLine);
            builder.Append(NewLine);
        }

        Section("[Info]", [$"Version = {document.Version}"]);
        Section("[Object]", document.Objects.OrderBy(item => item.Index).Select(item => $"{item.Name} = {item.Path}"));
        foreach (var effect in document.EffectSettings) Section(effect.Header, EffectBody(effect));
        return builder.ToString();
    }

    private static IEnumerable<string> EffectBody(EmmEffectSettings effect)
    {
        if (effect.RawOwner != null) yield return $"Owner = {effect.RawOwner}";
        else if (effect.Owner != null)
            yield return $"Owner = {effect.Owner.Name}{(effect.OwnerReference == null ? "" : $"@{effect.OwnerReference}")}";
        if (effect.Default != null) yield return $"Default = {effect.Default.Path ?? "none"}";

        foreach (var setting in effect.ObjectSettings.Where(item => !item.IsEmpty).OrderBy(item => item.Object.Index))
        {
            var name = setting.Object.Name;
            foreach (var line in MaterialLines(name, setting.Material)) yield return line;
            for (var index = 0; index < setting.Subsets.Count; index++)
                foreach (var line in MaterialLines($"{name}[{index}]", setting.Subsets[index])) yield return line;
        }
    }

    private static IEnumerable<string> MaterialLines(string key, EmmMaterial material)
    {
        if (material.Path != null) yield return $"{key} = {material.Path}";
        if (material.Show is bool show) yield return $"{key}.show = {(show ? "true" : "false")}";
    }
}
