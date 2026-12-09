using System;
using System.Collections.Generic;
using System.Linq;

namespace PmmFileManager.EmmIO;

/// <summary>
/// エフェクトタブ 1 枚。[Effect] が Main、[Effect@名前] がそれ以外。
/// </summary>
internal sealed class EmmEffectSettings(string name)
{
    /// <summary>タブ名。Main タブは "Main"。</summary>
    public string Name { get; init; } = name;

    public bool IsMain => Name.Equals("Main", StringComparison.OrdinalIgnoreCase);

    /// <summary>Main タブの (default) 行。Main 以外では null。</summary>
    public EmmMaterial? Default { get; set; }

    /// <summary>このタブを提供しているオブジェクト。Main タブでは null。</summary>
    public EmmObject? Owner { get; set; }

    /// <summary>Owner が <c>Acs2@Foo</c> 形式のときの @ 以降。通常は null。</summary>
    public string? OwnerReference { get; set; }

    /// <summary>
    /// Owner の解決に失敗したときに元の表記をそのまま保持する。
    /// 読み書きで情報を落とさないための退避先で、通常は null。
    /// </summary>
    public string? RawOwner { get; set; }

    public List<EmmObjectSetting> ObjectSettings { get; init; } = [];

    /// <summary>セクション見出しの文字列。</summary>
    public string Header => IsMain ? "[Effect]" : $"[Effect@{Name}]";

    public EmmObjectSetting? Find(EmmObject target) =>
        ObjectSettings.FirstOrDefault(setting => ReferenceEquals(setting.Object, target));

    public override string ToString() => $"{Header} ({ObjectSettings.Count})";
}
