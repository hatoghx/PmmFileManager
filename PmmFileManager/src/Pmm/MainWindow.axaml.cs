using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MmdAssetMethods.Pmm;

namespace PmmFileManager;

public partial class MainWindow : Window
{
    internal readonly ObservableCollection<PathRow> Models = [];
    internal readonly ObservableCollection<PathRow> Accessories = [];
    internal readonly ObservableCollection<PathRow> Media = [];
    public ObservableCollection<EmmTab> EmmTabsData { get; } = [];
    internal readonly ObservableCollection<ParentRow> VcpRows = [];
    internal readonly ObservableCollection<ParentRow> VmpRows = [];
    internal readonly ObservableCollection<ValidationRow> Validation = [];
    internal readonly ObservableCollection<CheckRow> Checks = [];
    internal readonly ObservableCollection<PathCheckRow> PathChecks = [];
    internal readonly ObservableCollection<VmdModelRow> VmdModels = [];
    internal readonly ObservableCollection<CollectRow> CollectRows = [];
    internal readonly ObservableCollection<RelinkRow> RelinkPreviewRows = [];
    internal readonly ObservableCollection<RelinkRow> RelinkPreviewDestRows = [];
    internal readonly ObservableCollection<PathRow> OperationRows = [];
    internal readonly ObservableCollection<PathRow> AccessoryOrderRows = [];
    internal readonly ObservableCollection<PathRow> RenderOrderRows = [];
    internal PolygonMovieMaker? Project;
    internal string PmmPath = "";
    internal string EmmPath = "";
    internal string? InitialPath;
    internal readonly ObservableCollection<string> LogLines = [];
    private bool SidebarOpen = true;

    private Border Sidebar = null!;
    private Grid SidebarToggleIcon = null!;
    private Border ToggleBar1 = null!;
    private Border ToggleBar2 = null!;
    private Border ToggleBar3 = null!;
    private Border PmmDropOverlay = null!;
    private Border LoadingOverlay = null!;
    private Ellipse LoadingSpinner = null!;
    private readonly DispatcherTimer _loadingSpinnerTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly RotateTransform _loadingSpinnerTransform = new();
    private StackPanel ToastHost = null!;
    private Border DialogOverlay = null!;
    private TextBlock DialogTitle = null!;
    private TextBlock DialogMessage = null!;
    private Button DialogCancelButton = null!;
    private Button DialogAcceptButton = null!;
    private TaskCompletionSource<bool>? _confirmationCompletion;
    private TextBlock PmmNavLabel = null!;
    private TextBlock ModelOperationsNavLabel = null!;
    private TextBlock VcpNavLabel = null!;
    private TextBlock VmpNavLabel = null!;
    private TextBlock ValidateNavLabel = null!;
    private TextBlock ExtractVmdNavLabel = null!;
    private TextBlock CollectFilesNavLabel = null!;
    private TextBlock ReplaceFolderNavLabel = null!;
    private TextBlock SettingsNavLabel = null!;
    private Button PmmButton = null!;
    private Button ModelOperationsButton = null!;
    private Button VcpButton = null!;
    private Button VmpButton = null!;
    private Button ValidateButton = null!;
    private Button ExtractVmdButton = null!;
    private Button CollectFilesButton = null!;
    private Button ReplaceFolderButton = null!;
    private Button SettingsButton = null!;
    private PathIcon PmmNavIcon = null!;
    private PathIcon ModelOperationsNavIcon = null!;
    private PathIcon ValidateNavIcon = null!;
    private PathIcon VcpNavIcon = null!;
    private PathIcon VmpNavIcon = null!;
    private PathIcon ExtractVmdNavIcon = null!;
    private PathIcon CollectFilesNavIcon = null!;
    private PathIcon ReplaceFolderNavIcon = null!;
    private PathIcon SettingsNavIcon = null!;
    private PathIcon ExplorerRowsIcon = null!;
    private PathIcon VmdOutputPickerIcon = null!;
    private PathIcon CollectExecutablePickerIcon = null!;
    private PathIcon CollectOutputPickerIcon = null!;
    private PathIcon RelinkExecutablePickerIcon = null!;
    private PathIcon ReplaceSourcePickerIcon = null!;
    private PathIcon ReplaceDestinationPickerIcon = null!;
    private PathIcon SceneSourcePickerIcon = null!;
    private ProgressBar Progress = null!;
    private Carousel Pages = null!;
    private TextBox SearchText = null!;
    private TextBox ReplaceText = null!;
    private Border ModelNameHeader = null!;
    private Border AccessoryNameHeader = null!;
    private Border EmmKeyHeader = null!;
    private double _pathColumnWidth = 150;
    private double _emmColumnWidth = 150;
    private TabControl PmmTabs = null!;
    private ListBox ModelList = null!;
    private ListBox OperationList = null!;
    private TabControl OperationTabs = null!;
    private Grid DuplicateButtonBar = null!;
    private Grid ImportButtonBar = null!;
    private ListBox AccessoryOrderList = null!;
    private ListBox RenderOrderList = null!;
    private Canvas OrderDragLayer = null!;
    private Border OrderDropIndicator = null!;
    private Border OrderDragPreview = null!;
    private TextBlock OrderDragPreviewText = null!;
    private Avalonia.Media.TranslateTransform _orderIndicatorTransform = null!;
    private ListBox AccessoryList = null!;
    private ListBox MediaList = null!;
    private ListBox CheckList = null!;
    private ListBox PathCheckList = null!;

    private ComboBox EmmTabs = null!;
    private ListBox EmmRowsList = null!;
    private ComboBox VcpReference = null!;
    private ListBox VcpList = null!;
    private TextBox VcpPreview = null!;
    private TextBox VcpText = null!;
    private ComboBox VcpBulkModel = null!;
    private ComboBox VcpBulkBone = null!;
    private ComboBox VmpReference = null!;
    private ComboBox VmpModel = null!;
    private ListBox VmpList = null!;
    private TextBox VmpPreview = null!;
    private TextBox VmpText = null!;
    private ComboBox VmpBulkModel = null!;
    private ComboBox VmpBulkBone = null!;
    private ListBox ValidateModels = null!;
    private ListBox ValidateDetails = null!;
    private ListBox ValidateCounts = null!;
    private TabControl ValidationTabs = null!;
    private MenuItem CodePageMenu = null!;
    private MenuItem LanguageMenu = null!;
    private MenuItem HighlightMenu = null!;
    private ToggleSwitch PresetSaveEnabled = null!;
    private ToggleSwitch SaveSameFolder = null!;
    private ToggleSwitch RemoveRedundantKeys = null!;
    private ToggleSwitch RepairOverflow = null!;
    private ToggleSwitch DisablePhysics = null!;
    private TextBox Preset = null!;
    private TextBox VmdOutputPathBox = null!;
    private ListBox VmdModelList = null!;
    private ToggleSwitch VmdCamera = null!;
    private ToggleSwitch VmdMorph = null!;
    private ToggleSwitch VmdMotion = null!;
    private Button VmdExtractButton = null!;
    private LayoutTransformControl UiScaleHost = null!;
    private TextBox CollectOutputPathBox = null!;
    private TextBox MmdExecutablePathBox = null!;
    private ListBox CollectFilesList = null!;
    private Button CollectFilesRunButton = null!;
    private Button CollectAnalyzeButton = null!;
    private ToggleSwitch CollectOverwriteExisting = null!;
    private ToggleSwitch CollectCollapseRedundantFolders = null!;
    private ToggleSwitch CollectCollectPmd = null!;
    private TextBox RelinkMmdExecutablePathBox = null!;
    private TextBox ReplaceSourceFolderBox = null!;
    private TextBox ReplaceDestinationFolderBox = null!;
    private Button ReplaceFolderRunButton = null!;
    private ListBox RelinkPreviewList = null!;
    private ListBox RelinkPreviewDestList = null!;

    public MainWindow() : this(null) { }

    public MainWindow(string? initialPath)
    {
        InitialPath = initialPath;
        InitializeComponent();
        ModelList.ItemsSource = Models;
        OperationList.ItemsSource = OperationRows;
        RenderOrderList.ItemsSource = RenderOrderRows;
        InitializeSceneImport();
        AccessoryList.ItemsSource = Accessories;
        MediaList.ItemsSource = Media;
        InitializePathCheckTracking();
        CheckList.ItemsSource = Checks;
        PathCheckList.ItemsSource = PathChecks;
        CollectFilesList.ItemsSource = CollectRows;
        RelinkPreviewList.ItemsSource = RelinkPreviewRows;
        RelinkPreviewDestList.ItemsSource = RelinkPreviewDestRows;
        DataContext = this;
        EmmTabs.ItemsSource = EmmTabsData;

VcpList.ItemsSource = VcpRows;
        VmpList.ItemsSource = VmpRows;
        ValidateDetails.ItemsSource = Validation;
        LoadSampleData();
        LoadParents();
        ClearValidationData();
        RefreshPathCheck();
        InitializeSettings();
        InitializeVmdExtractor();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, DragOver);
        AddHandler(DragDrop.DragLeaveEvent, DragLeave);
        AddHandler(DragDrop.DropEvent, DropFile);
        Progress.PropertyChanged += (_, args) => { if (args.Property == ProgressBar.ValueProperty) Progress.IsVisible = Progress.Value > 0; };
        _loadingSpinnerTimer.Tick += (_, _) => _loadingSpinnerTransform.Angle = (_loadingSpinnerTransform.Angle + 6) % 360;
        _toggleBarTimer.Tick += ToggleBarTick;
        Opened += WindowOpened;
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
        Sidebar = this.FindControl<Border>("Sidebar")!;
        SidebarToggleIcon = this.FindControl<Grid>("SidebarToggleIcon")!;
        ToggleBar1 = this.FindControl<Border>("ToggleBar1")!;
        ToggleBar2 = this.FindControl<Border>("ToggleBar2")!;
        ToggleBar3 = this.FindControl<Border>("ToggleBar3")!;
        PmmDropOverlay = this.FindControl<Border>("PmmDropOverlay")!;
        LoadingOverlay = this.FindControl<Border>("LoadingOverlay")!;
        LoadingSpinner = this.FindControl<Ellipse>("LoadingSpinner")!;
        LoadingSpinner.RenderTransform = _loadingSpinnerTransform;
        ToastHost = this.FindControl<StackPanel>("ToastHost")!;
        DialogOverlay = this.FindControl<Border>("DialogOverlay")!;
        DialogTitle = this.FindControl<TextBlock>("DialogTitle")!;
        DialogMessage = this.FindControl<TextBlock>("DialogMessage")!;
        DialogCancelButton = this.FindControl<Button>("DialogCancelButton")!;
        DialogAcceptButton = this.FindControl<Button>("DialogAcceptButton")!;
        PmmNavLabel = this.FindControl<TextBlock>("PmmNavLabel")!; ModelOperationsNavLabel = this.FindControl<TextBlock>("ModelOperationsNavLabel")!; VcpNavLabel = this.FindControl<TextBlock>("VcpNavLabel")!; VmpNavLabel = this.FindControl<TextBlock>("VmpNavLabel")!; ValidateNavLabel = this.FindControl<TextBlock>("ValidateNavLabel")!; ExtractVmdNavLabel = this.FindControl<TextBlock>("ExtractVmdNavLabel")!; CollectFilesNavLabel = this.FindControl<TextBlock>("CollectFilesNavLabel")!; ReplaceFolderNavLabel = this.FindControl<TextBlock>("ReplaceFolderNavLabel")!; SettingsNavLabel = this.FindControl<TextBlock>("SettingsNavLabel")!;
        PmmButton = this.FindControl<Button>("PmmButton")!; ModelOperationsButton = this.FindControl<Button>("ModelOperationsButton")!; VcpButton = this.FindControl<Button>("VcpButton")!; VmpButton = this.FindControl<Button>("VmpButton")!; ValidateButton = this.FindControl<Button>("ValidateButton")!; ExtractVmdButton = this.FindControl<Button>("ExtractVmdButton")!; CollectFilesButton = this.FindControl<Button>("CollectFilesButton")!; ReplaceFolderButton = this.FindControl<Button>("ReplaceFolderButton")!; SettingsButton = this.FindControl<Button>("SettingsButton")!;
        PmmNavIcon = this.FindControl<PathIcon>("PmmNavIcon")!; ModelOperationsNavIcon = this.FindControl<PathIcon>("ModelOperationsNavIcon")!; ValidateNavIcon = this.FindControl<PathIcon>("ValidateNavIcon")!; VcpNavIcon = this.FindControl<PathIcon>("VcpNavIcon")!; VmpNavIcon = this.FindControl<PathIcon>("VmpNavIcon")!; ExtractVmdNavIcon = this.FindControl<PathIcon>("ExtractVmdNavIcon")!; CollectFilesNavIcon = this.FindControl<PathIcon>("CollectFilesNavIcon")!; ReplaceFolderNavIcon = this.FindControl<PathIcon>("ReplaceFolderNavIcon")!; SettingsNavIcon = this.FindControl<PathIcon>("SettingsNavIcon")!;        ExplorerRowsIcon = this.FindControl<PathIcon>("ExplorerRowsIcon")!; VmdOutputPickerIcon = this.FindControl<PathIcon>("VmdOutputPickerIcon")!; CollectExecutablePickerIcon = this.FindControl<PathIcon>("CollectExecutablePickerIcon")!; CollectOutputPickerIcon = this.FindControl<PathIcon>("CollectOutputPickerIcon")!; RelinkExecutablePickerIcon = this.FindControl<PathIcon>("RelinkExecutablePickerIcon")!; ReplaceSourcePickerIcon = this.FindControl<PathIcon>("ReplaceSourcePickerIcon")!; ReplaceDestinationPickerIcon = this.FindControl<PathIcon>("ReplaceDestinationPickerIcon")!; SceneSourcePickerIcon = this.FindControl<PathIcon>("SceneSourcePickerIcon")!;
        Progress = this.FindControl<ProgressBar>("Progress")!; Pages = this.FindControl<Carousel>("Pages")!;
        SearchText = this.FindControl<TextBox>("SearchText")!; ReplaceText = this.FindControl<TextBox>("ReplaceText")!; PmmTabs = this.FindControl<TabControl>("PmmTabs")!;
        ModelNameHeader = this.FindControl<Border>("ModelNameHeader")!; AccessoryNameHeader = this.FindControl<Border>("AccessoryNameHeader")!; EmmKeyHeader = this.FindControl<Border>("EmmKeyHeader")!;
        ModelList = this.FindControl<ListBox>("ModelList")!; OperationList = this.FindControl<ListBox>("OperationList")!; RenderOrderList = this.FindControl<ListBox>("RenderOrderList")!; AccessoryList = this.FindControl<ListBox>("AccessoryList")!; MediaList = this.FindControl<ListBox>("MediaList")!; CheckList = this.FindControl<ListBox>("CheckList")!;
        OperationTabs = this.FindControl<TabControl>("OperationTabs")!; DuplicateButtonBar = this.FindControl<Grid>("DuplicateButtonBar")!; ImportButtonBar = this.FindControl<Grid>("ImportButtonBar")!;
        PathCheckList = this.FindControl<ListBox>("PathCheckList")!;
        EmmTabs = this.FindControl<ComboBox>("EmmTabs")!; EmmRowsList = this.FindControl<ListBox>("EmmRowsList")!;
        VcpReference = this.FindControl<ComboBox>("VcpReference")!; VcpList = this.FindControl<ListBox>("VcpList")!; VcpPreview = this.FindControl<TextBox>("VcpPreview")!; VcpText = this.FindControl<TextBox>("VcpText")!; VcpBulkModel = this.FindControl<ComboBox>("VcpBulkModel")!; VcpBulkBone = this.FindControl<ComboBox>("VcpBulkBone")!;
        VmpReference = this.FindControl<ComboBox>("VmpReference")!; VmpModel = this.FindControl<ComboBox>("VmpModel")!; VmpList = this.FindControl<ListBox>("VmpList")!; VmpPreview = this.FindControl<TextBox>("VmpPreview")!; VmpText = this.FindControl<TextBox>("VmpText")!; VmpBulkModel = this.FindControl<ComboBox>("VmpBulkModel")!; VmpBulkBone = this.FindControl<ComboBox>("VmpBulkBone")!;
        ValidateModels = this.FindControl<ListBox>("ValidateModels")!; ValidateDetails = this.FindControl<ListBox>("ValidateDetails")!; ValidateCounts = this.FindControl<ListBox>("ValidateCounts")!; ValidationTabs = this.FindControl<TabControl>("ValidationTabs")!;
        CodePageMenu = this.FindControl<MenuItem>("CodePageMenu")!; LanguageMenu = this.FindControl<MenuItem>("LanguageMenu")!; HighlightMenu = this.FindControl<MenuItem>("HighlightMenu")!; PresetSaveEnabled = this.FindControl<ToggleSwitch>("PresetSaveEnabled")!; SaveSameFolder = this.FindControl<ToggleSwitch>("SaveSameFolder")!; RemoveRedundantKeys = this.FindControl<ToggleSwitch>("RemoveRedundantKeys")!; RepairOverflow = this.FindControl<ToggleSwitch>("RepairOverflow")!; DisablePhysics = this.FindControl<ToggleSwitch>("DisablePhysics")!; Preset = this.FindControl<TextBox>("Preset")!;
        VmdOutputPathBox = this.FindControl<TextBox>("VmdOutputPathBox")!; VmdModelList = this.FindControl<ListBox>("VmdModelList")!; VmdCamera = this.FindControl<ToggleSwitch>("VmdCamera")!; VmdMorph = this.FindControl<ToggleSwitch>("VmdMorph")!; VmdMotion = this.FindControl<ToggleSwitch>("VmdMotion")!; VmdExtractButton = this.FindControl<Button>("VmdExtractButton")!;
        UiScaleHost = this.FindControl<LayoutTransformControl>("UiScaleHost")!;
        CollectOutputPathBox = this.FindControl<TextBox>("CollectOutputPathBox")!; MmdExecutablePathBox = this.FindControl<TextBox>("MmdExecutablePathBox")!; CollectFilesList = this.FindControl<ListBox>("CollectFilesList")!; CollectFilesRunButton = this.FindControl<Button>("CollectFilesRunButton")!; CollectAnalyzeButton = this.FindControl<Button>("CollectAnalyzeButton")!; CollectOverwriteExisting = this.FindControl<ToggleSwitch>("CollectOverwriteExisting")!; CollectCollapseRedundantFolders = this.FindControl<ToggleSwitch>("CollectCollapseRedundantFolders")!; CollectCollectPmd = this.FindControl<ToggleSwitch>("CollectCollectPmd")!;
        RelinkMmdExecutablePathBox = this.FindControl<TextBox>("RelinkMmdExecutablePathBox")!; ReplaceSourceFolderBox = this.FindControl<TextBox>("ReplaceSourceFolderBox")!; ReplaceDestinationFolderBox = this.FindControl<TextBox>("ReplaceDestinationFolderBox")!; ReplaceFolderRunButton = this.FindControl<Button>("ReplaceFolderRunButton")!; RelinkPreviewList = this.FindControl<ListBox>("RelinkPreviewList")!; RelinkPreviewDestList = this.FindControl<ListBox>("RelinkPreviewDestList")!;
        LoadNavigationIcons();
        InitializeSidebarTransitions();
        InitializeValidationTabs();
    }

    private void LoadNavigationIcons()
    {
        // サイドバー項目とアイコンの対応。src/img の SVG 名と 1 対 1。
        PmmNavIcon.Data = SvgIcon.Data("filepath");
        ModelOperationsNavIcon.Data = SvgIcon.Data("duplicate");
        ValidateNavIcon.Data = SvgIcon.Data(SvgIcon.Check);
        VmpNavIcon.Data = SvgIcon.Data("model");
        VcpNavIcon.Data = SvgIcon.Data("camera");
        ExtractVmdNavIcon.Data = SvgIcon.Data("extract");
        CollectFilesNavIcon.Data = SvgIcon.Data("collect");
        ReplaceFolderNavIcon.Data = SvgIcon.Data("replace");
        SettingsNavIcon.Data = SvgIcon.Data("settings");
        ExplorerRowsIcon.Data = SvgIcon.Data("explorer");
        foreach (var icon in new[] { VmdOutputPickerIcon, CollectExecutablePickerIcon, CollectOutputPickerIcon, RelinkExecutablePickerIcon, ReplaceSourcePickerIcon, ReplaceDestinationPickerIcon, SceneSourcePickerIcon })
            icon.Data = SvgIcon.Data("folder_open");
    }

    // ShadUI の Sidebar.axaml.cs (accntech/shad-ui) が使う値をそのまま採用する。
    // 開くときと閉じるときで別のイージング・別の速さを使う非対称アニメーション。
    // index_btn07_05.html の実測値をそのまま採用する。
    //   .workspace { transition: grid-template-columns 160ms ease; }  … 幅、開閉とも同じ160ms/ease
    //   .nav-label { transition: opacity 100ms ease; }                … ラベルは幅とは独立した100ms/ease
    // 以前の別参照 (ShadUI) 由来の非対称300ms/200msベジエは、この参照には無いため撤回済み。
    //
    private void InitializeSidebarTransitions()
    {
        Sidebar.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition { Property = Border.WidthProperty, Duration = TimeSpan.FromMilliseconds(160), Easing = new Avalonia.Animation.Easings.CubicEaseInOut() }
        };
        foreach (var label in new[] { PmmNavLabel, ModelOperationsNavLabel, VcpNavLabel, VmpNavLabel, ValidateNavLabel, ExtractVmdNavLabel, CollectFilesNavLabel, ReplaceFolderNavLabel, SettingsNavLabel })
        {
            label.Transitions = new Avalonia.Animation.Transitions
            {
                new Avalonia.Animation.DoubleTransition { Property = TextBlock.OpacityProperty, Duration = TimeSpan.FromMilliseconds(100), Easing = new Avalonia.Animation.Easings.CubicEaseInOut() }
            };
        }
    }

    private void InitializeOrderTransitions()
    {
        _orderIndicatorTransform = new Avalonia.Media.TranslateTransform();
        _orderIndicatorTransform.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition
            {
                Property = Avalonia.Media.TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(110),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut()
            }
        };
        OrderDropIndicator.RenderTransform = _orderIndicatorTransform;
    }

    private void InitializeValidationTabs()
    {
        var tabs = ValidationTabs.Items.OfType<TabItem>().ToArray();
        if (tabs.Length != 4) return;
        var byteLimit = tabs[0];
        var countLimit = tabs[1];
        var pathMatch = tabs[2];
        var pathValidation = tabs[3];
        byteLimit.Header = "バイト数制限";
        ValidationTabs.Items.Clear();
        ValidationTabs.Items.Add(pathValidation);
        ValidationTabs.Items.Add(pathMatch);
        ValidationTabs.Items.Add(byteLimit);
        ValidationTabs.Items.Add(countLimit);
        ValidationTabs.SelectedIndex = 0;
    }

    private async void WindowOpened(object? sender, EventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(InitialPath) && File.Exists(InitialPath) && InitialPath.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase))
            await LoadPmmAsync(InitialPath);
    }

    private void DragOver(object? sender, DragEventArgs e)
    {
        var path = DroppedFilePath(e);
        var isPmm = path != null && path.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase);
        PmmDropOverlay.IsVisible = isPmm;
        e.DragEffects = isPmm ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DragLeave(object? sender, DragEventArgs e)
    {
        PmmDropOverlay.IsVisible = false;
        e.Handled = true;
    }

    private async void DropFile(object? sender, DragEventArgs e)
    {
        var path = DroppedFilePath(e);
        PmmDropOverlay.IsVisible = false;
        e.Handled = true;
        if (path != null && path.EndsWith(".pmm", StringComparison.OrdinalIgnoreCase))
            await LoadPmmAsync(path);
    }

    private async Task BeginLoadingAsync()
    {
        PmmDropOverlay.IsVisible = false;
        LoadingOverlay.IsVisible = true;
        _loadingSpinnerTransform.Angle = 0;
        _loadingSpinnerTimer.Start();
        await Task.Yield();
        await Task.Delay(20);
    }

    private void EndLoading()
    {
        _loadingSpinnerTimer.Stop();
        LoadingOverlay.IsVisible = false;
        _loadingSpinnerTransform.Angle = 0;
    }
    private void ToggleSidebar(object? sender, RoutedEventArgs e)
    {
        SidebarOpen = !SidebarOpen;
        Sidebar.Width = SidebarOpen ? 188 : 51;
        Sidebar.Classes.Set("collapsed", !SidebarOpen);
        SidebarToggleIcon.Classes.Set("open", SidebarOpen);
        // 中央帯のopacity遅延は開閉で非対称: 閉じる(復帰)時のみ0.25s遅延、開く時は遅延なし。
        ToggleBar2.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition { Property = Border.OpacityProperty, Duration = TimeSpan.FromMilliseconds(250), Delay = SidebarOpen ? TimeSpan.Zero : TimeSpan.FromMilliseconds(250) }
        };
        PlayToggleBarAnimation(opening: SidebarOpen);
        var opacity = SidebarOpen ? 1d : 0d;
        TextBlock[] labels = [PmmNavLabel, ModelOperationsNavLabel, VcpNavLabel, VmpNavLabel, ValidateNavLabel, ExtractVmdNavLabel, CollectFilesNavLabel, ReplaceFolderNavLabel, SettingsNavLabel];
        foreach (var label in labels) label.Opacity = opacity;
    }

    private readonly DispatcherTimer _toggleBarTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private DateTime _toggleBarStart;
    private bool _toggleBarOpening;
    // 従来 500ms。速度を 150% に上げるため所要時間は 1/1.5 倍。
    private const double ToggleBarDurationMs = 333;
    private const double ToggleBarOffset = 7;

    /// <summary>
    /// ハンバーガー3本線 ⇔ ✕ の変形 (btn07 の CSS keyframes を移植)。
    /// Avalonia の Animation/RunAsync は Transform 派生オブジェクトへの適用時に
    /// TransformAnimator 内部で InvalidCastException を投げ、実機で確認して使えないと判明した。
    /// このコードベースにローディングスピナーが DispatcherTimer で RotateTransform.Angle を
    /// 直接書き換えて動かしている実例が既にあるため、同じ方式（毎フレーム手動で値を計算して代入）に倣う。
    /// 0%→50%: 平行移動のみ／50%→100%: 回転のみ、という btn07 の2段階を区分線形で再現する。
    /// </summary>
    private void PlayToggleBarAnimation(bool opening)
    {
        _toggleBarOpening = opening;
        _toggleBarStart = DateTime.UtcNow;
        _toggleBarTimer.Start();
    }

    private void ToggleBarTick(object? sender, EventArgs e)
    {
        var t = (DateTime.UtcNow - _toggleBarStart).TotalMilliseconds / ToggleBarDurationMs;
        if (t >= 1) { t = 1; _toggleBarTimer.Stop(); }

        // CSS の @keyframes は timing-function 未指定なので既定の ease が「各区間ごと」に掛かる。
        // 区間内の進捗にイージングを通してから線形補間することで同じ質感にする。
        var ease = new Avalonia.Animation.Easings.CubicEaseInOut();
        double Piecewise(double v0, double v50, double v100) =>
            t <= 0.5
                ? v0 + (v50 - v0) * ease.Ease(t / 0.5)
                : v50 + (v100 - v50) * ease.Ease((t - 0.5) / 0.5);

        // XAML 側は Rotate → Translate の順 (CSS の translateY() rotate() と等価) なので Children[0] が Rotate。
        var bar1 = (TransformGroup)ToggleBar1.RenderTransform!;
        var bar3 = (TransformGroup)ToggleBar3.RenderTransform!;
        var bar1Rotate = (RotateTransform)bar1.Children[0];
        var bar1Translate = (TranslateTransform)bar1.Children[1];
        var bar3Rotate = (RotateTransform)bar3.Children[0];
        var bar3Translate = (TranslateTransform)bar3.Children[1];

        // ハンバーガー状態 = 変形ゼロ (レイアウト位置そのまま)。X 状態のときだけ中央へ寄せて回す。
        // 平行移動が動く区間では回転を、回転が動く区間では平行移動を、それぞれ固定する。
        if (_toggleBarOpening)
        {
            bar1Translate.Y = Piecewise(0, ToggleBarOffset, ToggleBarOffset); bar1Rotate.Angle = Piecewise(0, 0, 45);
            bar3Translate.Y = Piecewise(0, -ToggleBarOffset, -ToggleBarOffset); bar3Rotate.Angle = Piecewise(0, 0, -45);
        }
        else
        {
            bar1Translate.Y = Piecewise(ToggleBarOffset, ToggleBarOffset, 0); bar1Rotate.Angle = Piecewise(45, 0, 0);
            bar3Translate.Y = Piecewise(-ToggleBarOffset, -ToggleBarOffset, 0); bar3Rotate.Angle = Piecewise(-45, 0, 0);
        }
    }
    private bool _selectionDragging;
    private ListBox? _selectionDragList;

    private void SelectionDragStarted(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not ListBox list || !e.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
        var source = e.Source as Visual;
        if (source != null && source.GetVisualAncestors().Any(x => x is TextBox or ComboBox or Button or CheckBox)) return;
        _selectionDragging = true;
        _selectionDragList = list;
        list.SelectedItems?.Clear();
        SelectDraggedItem(list, e.GetPosition(list));
        e.Pointer.Capture(list);
        e.Handled = true;
    }

    private void SelectionDragMoved(object? sender, PointerEventArgs e)
    {
        if (!_selectionDragging || sender is not ListBox list || _selectionDragList != list || !e.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
        SelectDraggedItem(list, e.GetPosition(list));
        e.Handled = true;
    }

    private void SelectionDragEnded(object? sender, PointerReleasedEventArgs e)
    {
        if (!_selectionDragging || sender is not ListBox list || _selectionDragList != list) return;
        SelectDraggedItem(list, e.GetPosition(list));
        _selectionDragging = false;
        _selectionDragList = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private static void SelectDraggedItem(ListBox list, Point point)
    {
        var hit = list.InputHitTest(point) as Visual;
        var container = hit as ListBoxItem ?? hit?.GetVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();
        var item = container?.DataContext;
        if (item != null && list.SelectedItems != null && !list.SelectedItems.Contains(item)) list.SelectedItems.Add(item);
    }
    private void SwitchPage(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !int.TryParse(button.Tag?.ToString(), out var index)) return;
        SelectPage(index);
    }

    private void SelectPage(int index)
    {
        // ページを離れる前に書き戻す。複製/削除が Project.Models を変える前に
        // 確定させておかないと、LoadParents() の再構築で編集が捨てられる。
        FlushVcpToProject(); FlushVmpToProject();
        if (index == 6) RefreshRelinkPreview();
        Pages.SelectedIndex = index;
        Button[] buttons = [PmmButton, ModelOperationsButton, VcpButton, VmpButton, ValidateButton, ExtractVmdButton, CollectFilesButton, ReplaceFolderButton, SettingsButton];
        foreach (var button in buttons)
        {
            button.Classes.Remove("active");
            if (int.TryParse(button.Tag?.ToString(), out var buttonIndex) && buttonIndex == index) button.Classes.Add("active");
        }
        Dispatcher.UIThread.Post(ApplyLanguageUi);
    }

    private static void SetPathHighlight(PathRow row, string query)
    {
        var start = query.Length == 0 ? -1 : row.Path.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        row.HighlightStart = Math.Max(0, start);
        row.HighlightEnd = start < 0 ? 0 : start + query.Length;
    }

    private static void SetEmmHighlight(EmmRow row, string query)
    {
        var keyStart = query.Length == 0 ? -1 : row.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        var valueStart = query.Length == 0 ? -1 : row.Value.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        row.KeyHighlightStart = Math.Max(0, keyStart);
        row.KeyHighlightEnd = keyStart < 0 ? 0 : keyStart + query.Length;
        row.ValueHighlightStart = Math.Max(0, valueStart);
        row.ValueHighlightEnd = valueStart < 0 ? 0 : valueStart + query.Length;
    }

    private void ClearSearchHighlights()
    {
        foreach (var row in Models.Concat(Accessories).Concat(Media))
        {
            row.HighlightStart = 0;
            row.HighlightEnd = 0;
        }
        foreach (var row in EmmTabsData.SelectMany(tab => tab.Rows))
        {
            row.KeyHighlightStart = 0;
            row.KeyHighlightEnd = 0;
            row.ValueHighlightStart = 0;
            row.ValueHighlightEnd = 0;
        }
    }

    internal void AddLog(string text)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {text}";
        LogLines.Add(line);
        if (LogLines.Count > 1000) LogLines.RemoveAt(0);
    }

    internal async Task ShowMessage(string title, string message)
    {
        await Dispatcher.UIThread.InvokeAsync(() => AddToast(title, message));
    }

    private void AddToast(string title, string message)
    {
        var palette = GetToastPalette(title, message);
        var close = new Button
        {
            Content = "×", Width = 28, Height = 28, Padding = new Thickness(0),
            FontSize = 18, Background = Avalonia.Media.Brush.Parse("#00000000"),
            Foreground = Avalonia.Media.Brush.Parse("#A8A8A8"),
            BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(4)
        };
        var titleText = new TextBlock
        {
            Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold,
            Foreground = Avalonia.Media.Brush.Parse(palette.Title), TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        var messageText = new TextBox
        {
            Text = message, Margin = new Thickness(0, 5, 0, 0), Padding = new Thickness(0),
            Foreground = Avalonia.Media.Brush.Parse("#C7C7C7"), Background = Avalonia.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0), TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            IsReadOnly = true, AcceptsReturn = true, MaxHeight = 300
        };
        var text = new StackPanel { Margin = new Thickness(14, 12), Spacing = 0 };
        text.Children.Add(titleText);
        text.Children.Add(new ScrollViewer { Content = messageText, MaxHeight = 300, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("4,*,Auto") };
        layout.Children.Add(new Border { Background = Avalonia.Media.Brush.Parse(palette.Accent), CornerRadius = new CornerRadius(7, 0, 0, 7) });
        layout.Children.Add(text);
        Grid.SetColumn(text, 1);
        close.Margin = new Thickness(4, 6, 6, 0);
        close.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        layout.Children.Add(close);
        Grid.SetColumn(close, 2);
        var toast = new Border
        {
            Background = Avalonia.Media.Brush.Parse(palette.Background), BorderBrush = Avalonia.Media.Brush.Parse(palette.Border),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            BoxShadow = Avalonia.Media.BoxShadows.Parse("0 8 24 0 #80000000"), Child = layout
        };
        close.Click += (_, _) => ToastHost.Children.Remove(toast);
        ToastHost.Children.Add(toast);
        // 詳細付き（複数行）の通知はコピーして確認できるよう、自動では消さない。閉じるのは手動のみ。
        if (!message.Contains('\n')) _ = DismissToastAfterDelay(toast);
    }

    private static (string Accent, string Background, string Border, string Title) GetToastPalette(string title, string message)
    {
        var value = title + "\n" + message;
        if (value.Contains("エラー", StringComparison.OrdinalIgnoreCase) || value.Contains("Error", StringComparison.OrdinalIgnoreCase) || value.Contains("错误", StringComparison.OrdinalIgnoreCase) || value.Contains("できません", StringComparison.OrdinalIgnoreCase)) return ("#E05A5A", "#2B2B2B", "#3A3A3A", "#FFFFFF");
        if (value.Contains("警告", StringComparison.OrdinalIgnoreCase) || value.Contains("Warning", StringComparison.OrdinalIgnoreCase) || value.Contains("取消", StringComparison.OrdinalIgnoreCase)) return ("#E0A63A", "#2B2B2B", "#3A3A3A", "#FFFFFF");
        if (value.Contains("完了", StringComparison.OrdinalIgnoreCase) || value.Contains("Complete", StringComparison.OrdinalIgnoreCase) || value.Contains("完成", StringComparison.OrdinalIgnoreCase) || value.Contains("保存しました", StringComparison.OrdinalIgnoreCase)) return ("#4CB87A", "#2B2B2B", "#3A3A3A", "#FFFFFF");
        return ("#60CDFF", "#2B2B2B", "#3A3A3A", "#FFFFFF");
    }

    private async Task DismissToastAfterDelay(Border toast)
    {
        await Task.Delay(TimeSpan.FromSeconds(7));
        await Dispatcher.UIThread.InvokeAsync(() => ToastHost.Children.Remove(toast));
    }

    internal Task<bool> ShowConfirmation(string title, string message)
    {
        _confirmationCompletion?.TrySetResult(false);
        _confirmationCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        DialogTitle.Text = title;
        DialogMessage.Text = message;
        DialogCancelButton.Content = Tr("キャンセル", "Cancel", "取消");
        DialogAcceptButton.Content = Tr("削除", "Delete", "删除");
        DialogOverlay.IsVisible = true;
        DialogCancelButton.Focus();
        return _confirmationCompletion.Task;
    }

    private void CancelConfirmation(object? sender, RoutedEventArgs e) => CompleteConfirmation(false);

    private void AcceptConfirmation(object? sender, RoutedEventArgs e) => CompleteConfirmation(true);

    private void CompleteConfirmation(bool result)
    {
        if (_confirmationCompletion == null) return;
        var completion = _confirmationCompletion;
        _confirmationCompletion = null;
        DialogOverlay.IsVisible = false;
        completion.TrySetResult(result);
    }

    private async void WindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DialogOverlay.IsVisible)
        {
            CompleteConfirmation(false);
            e.Handled = true;
            return;
        }
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        var redo = e.Key == Key.Y || e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var undo = e.Key == Key.Z && !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (Pages.SelectedIndex == 8 && (redo ? await RedoDuplicate() : undo && await UndoDuplicate())) e.Handled = true;
    }

    private void OpenSettings(object? sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(SettingsDirectory);
        Process.Start(new ProcessStartInfo(SettingsDirectory) { UseShellExecute = true });
    }

    internal async Task<string?> PickOpen(string title, string pattern, string description)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(description) { Patterns = [pattern] }]
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    internal async Task<string?> PickSave(string title, string extension, string pattern, string description, string? suggested = null, string? startFolder = null)
    {
        // 初期フォルダを指定しないと OS の「前回開いた場所」が使われる。取得できない場合はその従来動作に任せる。
        var start = string.IsNullOrEmpty(startFolder) ? null : await StorageProvider.TryGetFolderFromPathAsync(startFolder);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, DefaultExtension = extension, SuggestedFileName = suggested,
            SuggestedStartLocation = start,
            FileTypeChoices = [new FilePickerFileType(description) { Patterns = [pattern] }]
        });
        return file?.TryGetLocalPath();
    }
}
