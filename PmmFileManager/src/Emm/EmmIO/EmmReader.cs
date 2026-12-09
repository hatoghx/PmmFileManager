using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PmmFileManager.EmmIO;

/// <summary>
/// EMM テキストの読み込み。
/// MikuMikuMethods の実装と違い行順や空行の並びに依存せず、セクション見出しだけを頼りに読む。
/// 途中で書き換えた中間テキストも扱うため、想定外の行は捨てずに残す方向で倒す。
/// </summary>
internal static class EmmReader
{
    public static EmmDocument ReadFile(string path, Encoding encoding) =>
        Read(File.ReadAllText(path, encoding));

    public static EmmDocument Read(string text)
    {
        var document = new EmmDocument();
        // [Object] より後に現れる参照でも解決できるよう、オブジェクトは先に集める。
        var objects = ReadObjects(text, document);
        EmmEffectSettings? effect = null;

        foreach (var raw in SplitLines(text))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            if (TryReadHeader(line, out var section))
            {
                effect = null;
                if (section.Equals("Object", StringComparison.OrdinalIgnoreCase)) continue;
                if (!IsEffectSection(section, out var name)) continue;
                effect = new EmmEffectSettings(name);
                document.EffectSettings.Add(effect);
                continue;
            }

            var at = line.IndexOf('=');
            if (at < 0) continue;
            var key = line[..at].Trim();
            var value = line[(at + 1)..].Trim();

            if (effect == null)
            {
                // [Info] の Version。ここ以外に読むべき素のキーは実ファイル上に存在しない。
                if (key.Equals("Version", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var version))
                    document.Version = version;
                continue;
            }

            if (key.Equals("Owner", StringComparison.OrdinalIgnoreCase)) { ReadOwner(effect, value, objects); continue; }
            if (key.Equals("Default", StringComparison.OrdinalIgnoreCase)) { effect.Default = new EmmMaterial { Path = value }; continue; }
            if (!EmmKey.TryParse(key, out var parsed)) continue;

            var target = Resolve(parsed, objects);
            var setting = effect.Find(target);
            if (setting == null) { setting = new EmmObjectSetting(target); effect.ObjectSettings.Add(setting); }
            var material = parsed.Subset is int subset ? setting.Subset(subset) : setting.Material;
            if (parsed.IsShow) material.Show = ParseShow(value);
            else material.Path = value;
        }
        return document;
    }

    private static Dictionary<string, EmmObject> ReadObjects(string text, EmmDocument document)
    {
        var objects = new Dictionary<string, EmmObject>(StringComparer.OrdinalIgnoreCase);
        var inObject = false;
        foreach (var raw in SplitLines(text))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (TryReadHeader(line, out var section))
            {
                inObject = section.Equals("Object", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inObject) continue;
            var at = line.IndexOf('=');
            if (at < 0) continue;
            if (!EmmKey.TryParse(line[..at].Trim(), out var key) || key.Subset != null || key.IsShow) continue;
            var value = line[(at + 1)..].Trim();
            EmmObject item = key.IsModel ? new EmmModel(key.Index, value) : new EmmAccessory(key.Index, value);
            if (objects.TryAdd(item.Name, item)) document.Objects.Add(item);
        }
        document.SortObjects();
        return objects;
    }

    /// <summary>
    /// 参照先が [Object] に無い場合でも、その場でオブジェクトを起こして参照を保つ。
    /// 書き換え途中のテキストを読み直しても行が消えないようにするため。
    /// </summary>
    private static EmmObject Resolve(EmmKey key, Dictionary<string, EmmObject> objects)
    {
        if (objects.TryGetValue(key.ObjectName, out var found)) return found;
        EmmObject created = key.IsModel ? new EmmModel(key.Index, "") : new EmmAccessory(key.Index, "");
        objects[created.Name] = created;
        return created;
    }

    private static void ReadOwner(EmmEffectSettings effect, string value, Dictionary<string, EmmObject> objects)
    {
        var at = value.IndexOf('@');
        var name = at < 0 ? value : value[..at];
        if (objects.TryGetValue(name, out var owner))
        {
            effect.Owner = owner;
            effect.OwnerReference = at < 0 ? null : value[(at + 1)..];
            return;
        }
        // "none" や未知の名前。表記をそのまま持ち回して書き戻す。
        effect.RawOwner = value;
    }

    private static bool? ParseShow(string value) =>
        bool.TryParse(value, out var show) ? show : null;

    internal static bool TryReadHeader(string line, out string section)
    {
        if (line.Length >= 2 && line[0] == '[' && line[^1] == ']')
        {
            section = line[1..^1].Trim();
            return true;
        }
        section = "";
        return false;
    }

    /// <summary>[Effect] は Main タブ、[Effect@名前] は名前付きタブ。</summary>
    internal static bool IsEffectSection(string section, out string name)
    {
        name = "";
        var value = section.Trim();
        if (!value.StartsWith("Effect", StringComparison.OrdinalIgnoreCase)) return false;
        var rest = value["Effect".Length..].Trim();
        if (rest.Length == 0) { name = "Main"; return true; }
        if (rest[0] != '@') return false;
        name = rest[1..].Trim();
        if (name.Length == 0) name = "Main";
        return true;
    }

    internal static string[] SplitLines(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
}
