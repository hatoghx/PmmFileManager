using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Collections.Specialized;
using System.Linq;

namespace PmmFileManager;

public partial class MainWindow
{
    private Window? _logWindow;
    private TextBox? _logText;

    /// <summary>
    /// ログウィンドウを開く。既に開いていれば前面に出すだけで、二重には開かない。
    /// 作業しながら見られるようモーダルにはしない。
    /// </summary>
    private Window? _uiScaleWindow;
    private double _uiScale = 1.0;

    /// <summary>
    /// 「表示 &gt; UIスケール」。モードレスで開き、変更と同時に UI 全体へ拡大率を適用する。
    /// 既に開いていれば前面に出すだけで二重には開かない。
    /// </summary>
    private void ShowUiScale(object? sender, RoutedEventArgs e)
    {
        if (_uiScaleWindow != null) { _uiScaleWindow.Activate(); return; }

        var spin = new NumericUpDown
        {
            MinWidth = 150,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            Minimum = 50,
            Maximum = 200,
            Increment = 10,
            FormatString = "0",
            Value = (decimal)Math.Round(_uiScale * 100)
        };
        spin.ValueChanged += (_, _) =>
        {
            if (spin.Value is not { } value) return;
            ApplyUiScale((double)value / 100);
        };

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("90,*") };
        var caption = new TextBlock
        {
            Text = Tr("スケール", "Scale", "缩放"),
            Foreground = Brush.Parse("#D0D0D0"),
            FontSize = 13,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        Grid.SetColumn(spin, 1);
        row.Children.Add(caption); row.Children.Add(spin);

        _uiScaleWindow = new Window
        {
            Title = Tr("UIスケール", "UI Scale", "界面缩放"),
            Width = 320,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush.Parse("#242424"),
            Content = new Border { Padding = new Thickness(20), Child = row }
        };
        _uiScaleWindow.Closed += (_, _) => _uiScaleWindow = null;
        _uiScaleWindow.Show(this);
    }

    /// <summary>ルートの LayoutTransformControl に拡大率を掛ける。レイアウトごと拡縮される。</summary>
    private void ApplyUiScale(double scale)
    {
        _uiScale = scale;
        UiScaleHost.LayoutTransform = new ScaleTransform(scale, scale);
    }

    /// <summary>「情報」メニュー。アプリ名・作者・バージョンだけのモーダル。</summary>
    private async void ShowAbout(object? sender, RoutedEventArgs e)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        var rows = new[]
        {
            (Tr("名前", "Name", "名称"), "Pmm File Manager"),
            (Tr("作者", "Author", "作者"), "派戸"),
            (Tr("バージョン", "Version", "版本"), "3.4.1")
        };
        for (var i = 0; i < rows.Length; i++)
        {
            var (caption, value) = rows[i];
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("88,*"), Margin = new Thickness(0, i == 0 ? 0 : 10, 0, 0) };
            var key = new TextBlock { Text = caption, Foreground = Avalonia.Media.Brush.Parse("#9A9A9A"), FontSize = 13 };
            var val = new TextBlock { Text = value, Foreground = Avalonia.Media.Brush.Parse("#FFFFFF"), FontSize = 13 };
            Grid.SetColumn(val, 1);
            line.Children.Add(key); line.Children.Add(val);
            Grid.SetRow(line, i);
            grid.Children.Add(line);
        }

        var dialog = new Window
        {
            Title = Tr("情報", "Info", "信息"),
            Width = 340,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Avalonia.Media.Brush.Parse("#242424"),
            Content = new Border { Padding = new Thickness(24), Child = grid }
        };
        await dialog.ShowDialog(this);
    }

    private void ShowLog(object? sender, RoutedEventArgs e)
    {
        if (_logWindow != null) { _logWindow.Activate(); return; }

        _logText = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono,Consolas,MS Gothic"),
            FontSize = 13,
            Background = Brush.Parse("#252525"),
            Foreground = Brushes.White,
            BorderThickness = new Avalonia.Thickness(0),
            Margin = new Avalonia.Thickness(10)
        };

        _logWindow = new Window
        {
            Title = Tr("ログ", "Log", "日志"),
            Width = 750,
            Height = 420,
            Background = Brush.Parse("#202020"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = _logText
        };

        LogLines.CollectionChanged += LogLinesChanged;
        _logWindow.Closed += (_, _) =>
        {
            LogLines.CollectionChanged -= LogLinesChanged;
            _logWindow = null;
            _logText = null;
        };
        _logWindow.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) _logWindow?.Close();
        };

        RefreshLogText();
        _logWindow.Show(this);
    }

    private void LogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshLogText();

    private void RefreshLogText()
    {
        if (_logText == null) return;
        _logText.Text = string.Join(Environment.NewLine, LogLines);
        // 末尾を見せる。追記のたびに最新行へ送る。
        _logText.CaretIndex = _logText.Text?.Length ?? 0;
    }
}
