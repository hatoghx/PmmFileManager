using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Threading;
using System.Threading.Tasks;

namespace PmmFileManager;

public partial class MainWindow
{
    internal string SettingsDirectory
    {
        get
        {
#if DEBUG
            // デバッグ実行時は.build配下のビルド出力ではなく、ソースツリー本体のsrc\Settingsを直接参照する。
            // これでconfig.jsonのコピーが複数箇所に分裂しない。配布ビルド（Release/AOT）は
            // ソースツリーを持たないため、従来通りexeの隣の同梱コピーを使う。
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "PmmFileManager.csproj"))) dir = dir.Parent;
            if (dir != null) return Path.Combine(dir.FullName, "src", "Settings");
#endif
            return Path.Combine(AppContext.BaseDirectory, "src", "Settings");
        }
    }
    private string ConfigPath => Path.Combine(SettingsDirectory, "config.json");
    private static readonly (string Text, int Code)[] CodePages = [("日本語 (932)",932),("简体中文 (936)",936),("한국어 (949)",949),("繁體中文 (950)",950),("English (1252)",1252)];
    private FileSystemWatcher? _configWatcher;
    private bool _writingConfig;
    private bool _configReadFailed;
    private int _configReloadVersion;
    private bool _presetSaveEnabled;
    private bool _saveSameFolder = true;
    private bool _removeRedundantKeys;
    private bool _repairOverflow;
    private bool _disablePhysics;
    private bool _collectOverwriteExisting;
    private bool _collectCollapseRedundantFolders = true;
    private bool _collectPmd;
    private bool _settingsInitialized;
    private string _languageCode = "ja";
    private string _highlightStyle = "default";
    private bool _initializingSettings;
    private int _codePage = 932;

    internal void InitializeSettings(bool force = false)
    {
        if (_settingsInitialized && !force) return;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Directory.CreateDirectory(SettingsDirectory);
        BuildCodePageMenu();
        var data = ReadConfig();
        if (force && _configReadFailed) return;
        var collect = data.GetValueOrDefault("collect") ?? [];
        var relink = data.GetValueOrDefault("relink") ?? [];
        var vmd = data.GetValueOrDefault("vmd") ?? [];
        var settings = data.GetValueOrDefault("settings") ?? [];
        _initializingSettings = true;
        try
        {
            var savedCodePage = settings.GetValueOrDefault("code_page", "932");
            _codePage = int.TryParse(savedCodePage, out var code) && IndexFor(code) >= 0 ? code : 932;
            SetCodePageControl(_codePage);

            _languageCode = settings.GetValueOrDefault("app_lang", "ja");
            SetLanguageControl(_languageCode);
            var highlightStyle = settings.GetValueOrDefault("highlight_style", "default");
            _highlightStyle = highlightStyle switch
            {
                "inverse" => "inverse",
                "yellow" or "dim" => "yellow",
                _ => "default"
            };
            SetHighlightControl(_highlightStyle);
            _presetSaveEnabled = settings.GetValueOrDefault("preset_save_enabled", "0") == "1";
            PresetSaveEnabled.IsChecked = _presetSaveEnabled;
            _saveSameFolder = settings.GetValueOrDefault("save_same_folder", "1") == "1";
            SaveSameFolder.IsChecked = _saveSameFolder;
            _removeRedundantKeys = settings.GetValueOrDefault("remove_redundant_keys", "0") == "1";
            RemoveRedundantKeys.IsChecked = _removeRedundantKeys;
            _repairOverflow = settings.GetValueOrDefault("repair_overflow", "0") == "1";
            RepairOverflow.IsChecked = _repairOverflow;
            _disablePhysics = settings.GetValueOrDefault("disable_physics", "0") == "1";
            DisablePhysics.IsChecked = _disablePhysics;
            Preset.Text = settings.GetValueOrDefault("save_preset", "");
            _vmdOutputDirectory = vmd.GetValueOrDefault("output_folder_path", "");
            VmdOutputPathBox.Text = _vmdOutputDirectory;
            MmdExecutablePathBox.Text = collect.GetValueOrDefault("mmd_executable_path", "");
            CollectOutputPathBox.Text = collect.GetValueOrDefault("output_folder_path", "");
            _collectOverwriteExisting = collect.GetValueOrDefault("overwrite_existing", "0") == "1";
            CollectOverwriteExisting.IsChecked = _collectOverwriteExisting;
            _collectCollapseRedundantFolders = collect.GetValueOrDefault("collapse_redundant_folders", "1") == "1";
            CollectCollapseRedundantFolders.IsChecked = _collectCollapseRedundantFolders;
            _collectPmd = collect.GetValueOrDefault("collect_pmd", "0") == "1";
            CollectCollectPmd.IsChecked = _collectPmd;
            RelinkMmdExecutablePathBox.Text = relink.GetValueOrDefault("mmd_executable_path", "");
            // 置換元/置換先はプロジェクトごとに毎回自動検出するため、config.jsonには記憶しない。
        }
        finally { _initializingSettings = false; }
        _settingsInitialized = true;
        SetupConfigWatcher();
        UpdatePackageActionState();
        Dispatcher.UIThread.Post(ApplyLanguageUi);
    }

    private Dictionary<string, Dictionary<string, string>> ReadConfig()
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        _configReadFailed = false;
        if (!File.Exists(ConfigPath)) return result;
        try
        {
            var rawText = File.ReadAllText(ConfigPath, Encoding.UTF8);
            var normalizedText = Regex.Replace(rawText, @"\\u[0-9a-fA-F]{4}|\\[\\""/bfnrt]|\\", m => m.Value.Length > 1 ? m.Value : @"\\");
            using var document = JsonDocument.Parse(normalizedText);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var section in document.RootElement.EnumerateObject())
            {
                if (section.Value.ValueKind != JsonValueKind.Object) continue;
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in section.Value.EnumerateObject())
                {
                    values[item.Name] = item.Value.ValueKind switch
                    {
                        JsonValueKind.String => item.Value.GetString() ?? "",
                        JsonValueKind.True => "1",
                        JsonValueKind.False => "0",
                        JsonValueKind.Number => item.Value.GetRawText(),
                        _ => ""
                    };
                }
                result[section.Name] = values;
            }
        }
        catch (JsonException) { _configReadFailed = true; }
        catch (IOException) { _configReadFailed = true; }
        catch (UnauthorizedAccessException) { _configReadFailed = true; }
        return result;
    }

    private void SetupConfigWatcher()
    {
        if (_configWatcher != null) return;
        _configWatcher = new FileSystemWatcher(SettingsDirectory, Path.GetFileName(ConfigPath)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
        _configWatcher.Changed += ConfigChanged; _configWatcher.Created += ConfigChanged; _configWatcher.Renamed += ConfigChanged;
        _configWatcher.EnableRaisingEvents = true;
        Closed += (_, _) => _configWatcher?.Dispose();
    }

    private async void ConfigChanged(object sender, FileSystemEventArgs e)
    {
        if (_writingConfig) return;
        var version = Interlocked.Increment(ref _configReloadVersion);
        await Task.Delay(180);
        if (version != _configReloadVersion || _writingConfig) return;
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var oldCodePage = _codePage;
            InitializeSettings(true); ApplyLanguageUi();
            if (Project != null && oldCodePage != _codePage) await LoadPmmAsync(PmmPath);
        });
    }

    private void SettingsChanged(object? sender, RoutedEventArgs e)
    {
        if (_initializingSettings) return;
        SaveSettings();
    }

    private void SaveSettings()
    {
        _presetSaveEnabled = PresetSaveEnabled.IsChecked == true;
        _saveSameFolder = SaveSameFolder.IsChecked == true;
        _removeRedundantKeys = RemoveRedundantKeys.IsChecked == true;
        _repairOverflow = RepairOverflow.IsChecked == true;
        _disablePhysics = DisablePhysics.IsChecked == true;
        _collectOverwriteExisting = CollectOverwriteExisting.IsChecked == true;
        _collectCollapseRedundantFolders = CollectCollapseRedundantFolders.IsChecked == true;
        _collectPmd = CollectCollectPmd.IsChecked == true;
        _writingConfig = true;
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            using var stream = new FileStream(ConfigPath, FileMode.Create, FileAccess.Write, FileShare.Read);
            using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) });
            writer.WriteStartObject();
            writer.WritePropertyName("collect");
            writer.WriteStartObject();
            writer.WriteString("mmd_executable_path", MmdExecutablePathBox.Text ?? "");
            writer.WriteString("output_folder_path", CollectOutputPathBox.Text ?? "");
            writer.WriteBoolean("overwrite_existing", _collectOverwriteExisting);
            writer.WriteBoolean("collapse_redundant_folders", _collectCollapseRedundantFolders);
            writer.WriteBoolean("collect_pmd", _collectPmd);
            writer.WriteEndObject();
            writer.WritePropertyName("relink");
            writer.WriteStartObject();
            writer.WriteString("mmd_executable_path", RelinkMmdExecutablePathBox.Text ?? "");
            writer.WriteEndObject();
            writer.WritePropertyName("vmd");
            writer.WriteStartObject();
            writer.WriteString("output_folder_path", _vmdOutputDirectory);
            writer.WriteEndObject();
            writer.WritePropertyName("settings");
            writer.WriteStartObject();
            writer.WriteNumber("code_page", _codePage);
            writer.WriteString("app_lang", _languageCode);
            writer.WriteString("highlight_style", _highlightStyle);
            writer.WriteBoolean("preset_save_enabled", _presetSaveEnabled);
            writer.WriteBoolean("save_same_folder", _saveSameFolder);
            writer.WriteBoolean("remove_redundant_keys", _removeRedundantKeys);
            writer.WriteBoolean("repair_overflow", _repairOverflow);
            writer.WriteBoolean("disable_physics", _disablePhysics);
            writer.WriteString("save_preset", Preset.Text ?? "");
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.Flush();
        }
        catch (IOException ex) { AddLog(ex.ToString()); }
        catch (UnauthorizedAccessException ex) { AddLog(ex.ToString()); }
        finally { _writingConfig = false; }
    }
    private void LanguageMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_initializingSettings || sender is not MenuItem { Tag: string code }) return;
        SetLanguageControl(code);
        if (code == _languageCode) { SaveSettings(); return; }
        _languageCode = code;
        SaveSettings();
        ApplyLanguageUi();
    }

    private void HighlightMenuClick(object? sender, RoutedEventArgs e)
    {
        if (_initializingSettings || sender is not MenuItem { Tag: string style } || style is not ("default" or "inverse" or "yellow")) return;
        _highlightStyle = style;
        SetHighlightControl(style);
        SaveSettings();
    }

    private static int IndexFor(int code) { for (var i = 0; i < CodePages.Length; i++) if (CodePages[i].Code == code) return i; return -1; }

    // メニューバー「設定 > コードページ」の項目を CodePages 表から生成する。初回のみ。
    private void BuildCodePageMenu()
    {
        if (CodePageMenu.ItemCount > 0) return;
        foreach (var (text, code) in CodePages)
        {
            var item = new MenuItem { Header = text, Tag = code, ToggleType = MenuItemToggleType.Radio, GroupName = "AppCodePage" };
            item.Click += CodePageMenuClick;
            CodePageMenu.Items.Add(item);
        }
    }

    // ラジオ表示は設定値を単一のソースにする。クリック側のトグルに任せず毎回全項目を明示的に揃える。
    private void SetCodePageControl(int code)
    {
        var selected = IndexFor(code) >= 0 ? code : 932;
        foreach (var item in CodePageMenu.Items.OfType<MenuItem>()) item.IsChecked = item.Tag is int tag && tag == selected;
    }

    private void SetLanguageControl(string code)
    {
        foreach (var item in LanguageMenu.Items.OfType<MenuItem>()) item.IsChecked = (item.Tag as string ?? "ja") == code;
    }

    private void SetHighlightControl(string style)
    {
        foreach (var item in HighlightMenu.Items.OfType<MenuItem>()) item.IsChecked = (item.Tag as string ?? "default") == style;
        Pages.Classes.Set("highlightInverse", style == "inverse");
        Pages.Classes.Set("highlightYellow", style == "yellow");
    }
    internal int CurrentCodePage => _codePage;
    internal static Encoding EncodingFor(int code) => Encoding.GetEncoding(code, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);

    internal string ExpandPreset(string template)
    {
        var now = DateTime.Now; var project = string.IsNullOrEmpty(PmmPath) ? "untitled" : Path.GetFileNameWithoutExtension(PmmPath);
        return template.Replace("[projectName]", project).Replace("[dateYear]", now.ToString("yyyy")).Replace("[dateMonth]", now.ToString("MM")).Replace("[dateDay]", now.ToString("dd")).Replace("[timeHour]", now.ToString("HH")).Replace("[timeMins]", now.ToString("mm")).Replace("[timeSecs]", now.ToString("ss"));
    }

    private string Tr(string ja, string en, string zh) => _languageCode switch { "en" => en, "zh-CN" => zh, _ => ja };

    private static readonly string[][] UiTranslations =
    [
        ["ファイル", "File", "文件"], ["新規", "New", "新建"], ["開く", "Open", "打开"], ["保存", "Save", "保存"], ["プリセット保存", "Preset Save", "预设保存"], ["ログ", "Log", "日志"],
        ["表示", "View", "视图"], ["ファイルパス検証", "File Path Validation", "文件路径验证"],
        ["前:", "Before:", "前:"], ["後:", "After:", "后:"], ["検索", "Search", "搜索"], ["置換", "Replace", "替换"], ["リセット", "Reset", "重置"],
        ["消去", "Clear", "清除"],
        ["モデル", "Model", "模型"], ["複製/移植", "Duplicate/Transplant", "复制/移植"], ["移植", "Transplant", "移植"], ["モデル移植", "Model Transplant", "模型移植"], ["モデル削除", "Model Delete", "模型删除"], ["現在のプロジェクト（移植先）", "Current Project (Destination)", "当前项目（目标）"], ["移植元のプロジェクト", "Source Project", "源项目"], ["順序編集", "Order Editing", "顺序编辑"], ["アクセサリ編集", "Accessory Editing", "配件编辑"], ["モデル計算順", "Model Calculation Order", "模型计算顺序"], ["モデル描画順", "Model Drawing Order", "模型绘制顺序"], ["上", "Up", "上移"], ["下", "Down", "下移"], ["複製", "Duplicate", "复制"], ["削除", "Delete", "删除"], ["アクセサリ", "Accessory", "配件"], ["メディア", "Media", "媒体"], ["エフェクト", "Effect", "效果"], ["照合", "Path Check", "路径对照"], ["音声", "Audio", "音频"], ["背景動画", "Background Video", "背景视频"], ["背景画像", "Background Image", "背景图像"],
        ["Pmm保存", "Pmm Save", "Pmm保存"], ["Vcp読込", "Load Vcp", "加载Vcp"], ["Vcp保存", "Save Vcp", "保存Vcp"], ["Vmp読込", "Load Vmp", "加载Vmp"], ["Vmp保存", "Save Vmp", "保存Vmp"],
        ["選択", "Select", "选择"], ["適用", "Apply", "应用"], ["取得", "Get", "获取"], ["バイト数制限", "Byte Count Limit", "字节数限制"], ["個数制限", "Count Limits", "数量限制"],
        ["コードページ", "Code Page", "代码页"], ["言語", "Language", "语言"],
        ["UIスケール", "UI Scale", "界面缩放"], ["ハイライトスタイル", "Highlight Style", "高亮样式"], ["スケール", "Scale", "缩放"], ["オン", "On", "开启"], ["プリセット", "Preset", "预设"], ["設定を適用", "Apply", "应用"],
        ["置換対象文字を入力", "Enter search text", "输入搜索文字"], ["置換後の文字を入力", "Enter replacement text", "输入替换文字"],
        ["PMM読込", "Load PMM", "加载PMM"], ["保存先", "Output", "输出"], ["出力先フォルダ", "Output Folder", "输出文件夹"], ["抽出設定", "Extraction Settings", "提取设置"],
        ["抽出対象", "Extraction Target", "提取对象"], ["選択モデル", "Selected Model", "已选模型"], ["プロジェクト", "Project", "项目"],
        ["ボーン", "Bone", "骨骼"], ["モーフ", "Morph", "表情"], ["カメラ", "Camera", "镜头"], ["ライト", "Light", "灯光"],
        ["フレーム範囲", "Frame Range", "帧范围"], ["開始フレーム", "Start Frame", "起始帧"], ["終了フレーム", "End Frame", "结束帧"],
        ["-1 = 全フレーム", "-1 = All Frames", "-1 = 全部帧"], ["ファイルパス", "File Path", "文件路径"],
        ["コマンド一覧", "Command List", "命令列表"], ["設定", "Settings", "设置"], ["VMD抽出", "Extract VMD", "提取VMD"],
        ["フォルダ置換", "Replace Folder", "替换文件夹"], ["置換元フォルダ", "Source Folder", "源文件夹"], ["置換先フォルダ", "Destination Folder", "目标文件夹"], ["フォルダ選択", "Select Folder", "选择文件夹"],
        ["MMD実行ファイル", "MMD executable", "MMD可执行文件"],
        ["編集", "Edit", "编辑"], ["プレビュー", "Preview", "预览"], ["一覧", "List", "列表"], ["置換前", "Before", "替换前"], ["置換後", "After", "替换后"],
        ["解析", "Analyze", "解析"], ["詳細設定", "Advanced Settings", "高级设置"],
        ["既存ファイルを上書き", "Overwrite existing files", "覆盖现有文件"],
        ["冗長な単一階層を縮約", "Collapse redundant single-child folders", "折叠冗余单子目录"],
        ["PMD形式のモデルを収集", "Collect PMD-format models", "收集PMD格式模型"],
        ["最適化", "Optimization", "优化"],
        ["冗長キー削除", "Remove redundant keys", "删除冗余关键帧"],
        ["保存先を同階層に固定", "Save to source folder", "保存到源文件夹"],
        ["オーバーフロー修正", "Repair overflow", "修复溢出"],
        ["物理OFF", "Physics off", "关闭物理演算"],
        // サイドバーのナビゲーションラベル
        ["検証", "Validation", "验证"], ["モデル外部親", "Model Parent", "模型外部亲"], ["カメラ外部親", "Camera Parent", "镜头外部亲"],
        ["VMD抽出", "Motion Extraction", "动作提取"], ["リソース収集", "Collect Resources", "资源收集"], ["パス再リンク", "Relink Path", "路径重链接"],
        // メニューバー
        ["インポート", "Import", "导入"], ["エクスポート", "Export", "导出"], ["情報", "Info", "信息"],
        ["ログを開く", "Open Log", "打开日志"], ["設定フォルダを開く", "Open Settings Folder", "打开设置文件夹"],
        ["Pmm File Manager について", "About Pmm File Manager", "关于 Pmm File Manager"]
    ];

    private void InsertPresetCommand(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string command }) return;
        var text = Preset.Text ?? "";
        var start = Math.Clamp(Math.Min(Preset.SelectionStart, Preset.SelectionEnd), 0, text.Length);
        var end = Math.Clamp(Math.Max(Preset.SelectionStart, Preset.SelectionEnd), 0, text.Length);
        Preset.Text = text[..start] + command + text[end..];
        Preset.CaretIndex = start + command.Length;
    }

    private void ApplyLanguageUi()
    {
        var languageIndex = _languageCode switch { "en" => 1, "zh-CN" => 2, _ => 0 };
        string Translate(string value)
        {
            foreach (var row in UiTranslations) if (Array.IndexOf(row, value) >= 0) return row[languageIndex];
            return value;
        }
        var controls = this.GetLogicalDescendants().Concat(this.GetVisualDescendants()).Distinct();
        foreach (var control in controls)
        {
            switch (control)
            {
                case MenuItem menu when menu.Header is string text: menu.Header = Translate(text); break;
                case TabItem tab when tab.Header is string text: tab.Header = Translate(text); break;
                case RadioButton radio when radio.Content is string text: radio.Content = Translate(text); break;
                case Button button when button.Content is string text: button.Content = Translate(text); break;
                case TextBlock block when !Equals(block.Tag, "NoTranslate") && !block.GetVisualAncestors().OfType<Grid>().Any(grid => grid.Classes.Contains("tableHeader")): block.Text = Translate(block.Text ?? ""); break;
                case TextBox box when box.PlaceholderText != null: box.PlaceholderText = Translate(box.PlaceholderText); break;
            }
        }
        if (Media.Count >= 3)
        {
            Media[0].Name = Tr("音源", "Audio", "音频");
            Media[1].Name = Tr("背景動画", "BG video", "背景视频");
            Media[2].Name = Tr("背景画像", "BG image", "背景图像");
        }
        foreach (var row in VmpRows.Where(row => row.ModelIndex == -2)) row.ParentModel = $"-2 : {Tr("地面", "Ground", "地面")}";
        if (Project != null)
        {
            var selected = ParseLeadingInt(VmpBulkModel.SelectedItem?.ToString(), -1);
            var models = new List<string> { $"-2 : {Tr("地面", "Ground", "地面")}", "-1: null" };
            models.AddRange(Enumerable.Range(0, Project.Models.Count).Select(ModelText));
            VmpBulkModel.ItemsSource = models;
            VmpBulkModel.SelectedItem = models.FirstOrDefault(x => ParseLeadingInt(x) == selected) ?? models[1];
            RefreshVmpText();
        }
        if (Project != null) RunValidation();
    }
}
