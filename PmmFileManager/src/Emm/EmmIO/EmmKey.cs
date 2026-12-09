using System;
using System.Text.RegularExpressions;

namespace PmmFileManager.EmmIO;

/// <summary>
/// EMM の左辺キー。<c>Pmd10</c> / <c>Acs3.show</c> / <c>Pmd10[2]</c> / <c>Pmd10[2].show</c> を解釈する。
/// </summary>
internal readonly partial record struct EmmKey(string Prefix, int Index, int? Subset, bool IsShow)
{
    // AOT ではランタイムのコード生成が無く RegexOptions.Compiled が効かないので、
    // ソース生成側に寄せる。SvgIcon も同じ方式。
    [GeneratedRegex(@"^(?<prefix>Pmd|Acs)(?<index>\d+)(?:\[(?<subset>\d+)\])?(?<show>\.show)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    /// <summary>オブジェクト部分だけのキー。<c>Pmd10[2].show</c> なら <c>Pmd10</c>。</summary>
    public string ObjectName => $"{Prefix}{Index}";

    public bool IsModel => Prefix.Equals("Pmd", StringComparison.OrdinalIgnoreCase);

    public static bool TryParse(string text, out EmmKey key)
    {
        var match = Pattern().Match(text.Trim());
        if (!match.Success) { key = default; return false; }
        key = new EmmKey(
            match.Groups["prefix"].Value,
            int.Parse(match.Groups["index"].Value),
            match.Groups["subset"].Success ? int.Parse(match.Groups["subset"].Value) : null,
            match.Groups["show"].Success);
        return true;
    }

    public override string ToString() =>
        $"{ObjectName}{(Subset is int subset ? $"[{subset}]" : "")}{(IsShow ? ".show" : "")}";
}
