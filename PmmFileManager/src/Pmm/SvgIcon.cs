using Avalonia.Media;
using ShapePath = Avalonia.Controls.Shapes.Path;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PmmFileManager;

/// <summary>
/// 実行ファイル内に埋め込んだ単一パス SVG を Avalonia の図形として描く。
/// Avalonia 本体に SVG の読み込みは無いので、d 属性と fill 属性だけを取り出して Geometry に変換する。
/// </summary>
internal static partial class SvgIcon
{
    internal const string Check = "check";
    internal const string Error = "error";
    internal const string Warning = "warning";

    private static readonly Dictionary<string, (Geometry? Data, IBrush Fill)> Cache = new(StringComparer.OrdinalIgnoreCase);
    [GeneratedRegex("\\sd\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex PathData();

    [GeneratedRegex("\\sfill\\s*=\\s*\"(#[0-9A-Fa-f]{3,8})\"", RegexOptions.IgnoreCase)]
    private static partial Regex FillColor();

    /// <summary>XAML のバインディング用。読み込めない場合は null。</summary>
    internal static Geometry? Data(string name) => Load(name).Data;

    /// <summary>XAML のバインディング用。SVG の fill 属性の色。</summary>
    internal static IBrush Fill(string name) => Load(name).Fill;

    /// <summary>指定した SVG を描く Path を作る。読み込めない場合は null を返す。</summary>
    internal static ShapePath? Create(string name, double size)
    {
        var (data, fill) = Load(name);
        if (data == null) return null;
        return new ShapePath
        {
            Data = data,
            Fill = fill,
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
        };
    }

    private static (Geometry? Data, IBrush Fill) Load(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;

        var result = ((Geometry?)null, (IBrush)Brushes.White);
        try
        {
            using var stream = typeof(SvgIcon).Assembly.GetManifestResourceStream($"PmmFileManager.img.{name}.svg");
            if (stream != null)
            {
                using var reader = new System.IO.StreamReader(stream);
                var text = reader.ReadToEnd();
                var data = PathData().Matches(text);
                var fill = FillColor().Match(text);
                if (data.Count > 0)
                {
                    var geometry = new GeometryGroup();
                    foreach (Match match in data) geometry.Children.Add(Geometry.Parse(match.Groups[1].Value));
                    result = (geometry, fill.Success ? Brush.Parse(fill.Groups[1].Value) : Brushes.White);
                }
            }
        }
        catch { }

        Cache[name] = result;
        return result;
    }
}
