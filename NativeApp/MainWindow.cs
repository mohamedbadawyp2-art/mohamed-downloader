using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MohamedDownloader
{
    public class RowVisualRefs
    {
        public Border Card;
        public LiquidFileIcon Icon;
        public TextBlock NameText;
        public Border QualBadge;
        public TextBlock QualText;
        public Border StatBadge;
        public TextBlock StatText;
        public Border ProgTrack;
        public Border ProgFill;
        public TextBlock MetaText;
        public TextBlock SpeedText;
        public TextBlock EtaText;
        public TextBlock PctText;
        public Button PrimaryBtn;
    }

    public class MainWindow : Window
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        private static readonly Regex ClipboardLinkRegex = new Regex(
            @"^(magnet:\?xt=urn:btih:[^\s]+|https?://[^\s]+\.(zip|rar|7z|exe|msi|iso|mp4|mkv|webm|mp3|m4a|flac|pdf|apk|dmg|tar|gz|xz|torrent)(\?[^\s]*)?)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private AppSettings _settings = new AppSettings();
        private List<DownloadItem> _items = new List<DownloadItem>();
        private int _nextId = 1;

        private readonly Dictionary<int, object> _activeRunners = new Dictionary<int, object>();
        private TorrentEngineManager _torrentMgr;
        private readonly List<StudioJob> _studioJobs = new List<StudioJob>();
        private int _studioSeq = 1;
        private List<SpiderLink> _spiderResults = new List<SpiderLink>();

        private string _activeWorkspace = "downloads"; // "downloads", "studio", "spider"
        private string _activeFilter = "all"; // "all", "active", "completed", "paused", "error"
        private string _activeCategory = null;
        private string _searchQuery = "";
        private int _selectedItemId = -1;
        private string _whenDone = ""; // "", "exit", "sleep", "shutdown"
        private int _powerCountdown = 0;
        private string _lastClipboard = "";
        private double _wavePhase = 0;

        // UI References
        private Border _outerBorder;
        private StackPanel _navStack;
        private SpeedGraphControl _speedGraph;
        private TextBlock _lblLiveSpeed, _lblLiveUp, _lblPeakSpeed;
        private Button _btnLimitChip, _btnDoneChip;
        private TextBlock _lblViewTitle, _lblViewSub;
        private TextBox _txtSearch;
        private StackPanel _rowsHost;
        private Border _emptyPanel;
        private TextBlock _emptyTitleText;
        private WrapPanel _emptyTipsWrap;
        private Grid _downloadsPane, _studioPane, _spiderPane;
        private Border _inspectorPanel;
        private StackPanel _inspectorContent;
        private SegmentMapControl _activeSegMap;
        private Border _powerBanner;
        private TextBlock _powerBannerText;
        private TextBlock _footActive, _footQueued, _footDone, _footSaveDir, _footStatusShield;
        private StackPanel _studioJobsStack;
        private ComboBox _studioCompletedCombo;
        private TextBox _studioInputBox;
        private string _studioSelectedPreset = "mp3";
        private StackPanel _spiderResultsStack;

        private readonly Dictionary<int, RowVisualRefs> _rowViews = new Dictionary<int, RowVisualRefs>();
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private FloatingDropWidget _dropWidget;
        private DispatcherTimer _uiTimer;
        private DispatcherTimer _graphTimer;
        private bool _dirtyDb;

        public MainWindow(bool startMinimized, string[] startupArgs)
        {
            LoadSettingsAndDb();
            _settings.Language = "en";
            UiTheme.Lang = "en";
            UiTheme.Apply(_settings.Theme);

            _torrentMgr = new TorrentEngineManager(changed =>
            {
                if (changed) _dirtyDb = true;
            });

            WindowsIntegration.RegisterNativeMessagingHosts();

            Title = "Mohamed Downloader " + AppPaths.AppVersion;
            Width = 1240;
            Height = 780;
            MinWidth = 920;
            MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            AllowDrop = true;
            UiTheme.ApplyChromelessWindow(this);

            string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (File.Exists(icoPath))
            {
                try { Icon = new BitmapImage(new Uri(icoPath)); } catch { }
            }

            RebuildEntireShell();
            SetupTrayIcon(icoPath);

            // Listen for Named Pipe IPC messages (Browser Native Messaging & magnet/.torrent clicks!)
            NativeMessagingAndIpc.StartPipeServer(json =>
            {
                Dispatcher.BeginInvoke(new Action(() => HandleIncomingIpcJson(json)));
            });

            // 30 FPS Wave & UI Smooth Refresh Timer
            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            // 1s Graph + Queue + Scheduler + DB Persistence Timer
            _graphTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _graphTimer.Tick += OnOneSecondTick;
            _graphTimer.Start();

            SourceInitialized += (s, e) =>
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    AddClipboardFormatListener(hwnd);
                    HwndSource src = HwndSource.FromHwnd(hwnd);
                    if (src != null) src.AddHook(WndProc);
                }
                catch { }
            };

            PreviewKeyDown += OnMainKeyDown;
            DragOver += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
            Drop += OnMainWindowDrop;

            if (startMinimized)
            {
                WindowState = WindowState.Minimized;
                Hide();
            }

            Loaded += (s, e) =>
            {
                ProcessStartupArgs(startupArgs);
            };
        }

        private void LoadSettingsAndDb()
        {
            var js = FormatUtil.CreateJson();
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                {
                    var s = js.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8));
                    if (s != null) _settings = s;
                }
            }
            catch { }

            try
            {
                if (File.Exists(AppPaths.DbFile))
                {
                    var list = js.Deserialize<List<DownloadItem>>(File.ReadAllText(AppPaths.DbFile, Encoding.UTF8));
                    if (list != null)
                    {
                        _items = list;
                        foreach (var it in _items)
                        {
                            if (it.Id >= _nextId) _nextId = it.Id + 1;
                            if (it.Status == "downloading" || it.Status == "queued")
                            {
                                it.Status = "paused";
                                it.Speed = 0;
                                it.UploadSpeed = 0;
                                it.ActiveConnections = 0;
                                it.Stage = "";
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                var js = FormatUtil.CreateJson();
                File.WriteAllText(AppPaths.SettingsFile, js.Serialize(_settings), Encoding.UTF8);
            }
            catch { }
        }

        private void SaveDbNow()
        {
            try
            {
                var js = FormatUtil.CreateJson();
                File.WriteAllText(AppPaths.DbFile, js.Serialize(_items), Encoding.UTF8);
                _dirtyDb = false;
            }
            catch { }
        }

        private void SetupTrayIcon(string icoPath)
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Text = "Mohamed Downloader " + AppPaths.AppVersion,
                Icon = File.Exists(icoPath) ? new System.Drawing.Icon(icoPath) : System.Drawing.SystemIcons.Application,
                Visible = true
            };
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("⚡ Open Mohamed Downloader", null, (s, e) => RestoreFromTray());
            menu.Items.Add("➕ New Download", null, (s, e) => { RestoreFromTray(); OpenAddDialog("", ""); });
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("▶ Resume All", null, (s, e) => Dispatcher.BeginInvoke(new Action(ResumeAll)));
            menu.Items.Add("⏸ Pause All", null, (s, e) => Dispatcher.BeginInvoke(new Action(PauseAll)));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("⏻ Exit Mohamed Downloader", null, (s, e) => ExitCompletely());
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        private void ExitCompletely()
        {
            foreach (var it in _items)
            {
                if (it.Status == "downloading") PauseItem(it);
            }
            SaveDbNow();
            SaveSettings();
            _torrentMgr.Shutdown();
            if (_dropWidget != null) _dropWidget.Close();
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
            Application.Current.Shutdown();
        }

        /* ==================== PURE NATIVE WPF SHELL ==================== */
        private void RebuildEntireShell()
        {
            _rowViews.Clear();
            var p = UiTheme.Current;
            Background = p.Bg;
            Foreground = p.TextPrimary;
            FlowDirection = UiTheme.Lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            _outerBorder = new Border
            {
                Background = p.Bg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1)
            };

            var masterRows = new Grid();
            masterRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) }); // Native Custom TitleBar
            masterRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });     // Power Countdown Banner
            masterRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
            masterRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) }); // Footer StatusBar

            // 1. Custom Windows 11 TitleBar
            var titleBar = new Border
            {
                Background = p.SidebarBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 8, 0)
            };
            var tbDock = new DockPanel();
            var winBtns = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight };
            DockPanel.SetDock(winBtns, Dock.Right);

            var btnMin = MakeCaptionBtn("—", false, () => WindowState = WindowState.Minimized);
            var btnMax = MakeCaptionBtn("▢", false, () => WindowState = (WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
            var btnClose = MakeCaptionBtn("✕", true, () =>
            {
                bool anyRunning = _items.Exists(i => i.Status == "downloading");
                if (anyRunning)
                {
                    Hide();
                    _trayIcon.ShowBalloonTip(2000, "Mohamed Downloader", UiTheme.T("التطبيق يعمل في الخلفية لاستكمال التحميلات.", "Still running in tray while downloads finish."), System.Windows.Forms.ToolTipIcon.Info);
                }
                else
                {
                    ExitCompletely();
                }
            });
            winBtns.Children.Add(btnMin);
            winBtns.Children.Add(btnMax);
            winBtns.Children.Add(btnClose);
            tbDock.Children.Add(winBtns);

            var tbLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var miniLogo = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = new LinearGradientBrush(p.AccentColor, p.Accent2Color, 45),
                Margin = new Thickness(0, 0, 8, 0)
            };
            miniLogo.Child = new TextBlock { Text = "M", Foreground = Brushes.White, FontWeight = FontWeights.ExtraBold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            tbLeft.Children.Add(miniLogo);
            tbLeft.Children.Add(new TextBlock { Text = "Mohamed Downloader", FontWeight = FontWeights.SemiBold, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            tbLeft.Children.Add(new TextBlock { Text = "  v" + AppPaths.AppVersion + " Native", Foreground = p.Accent, FontSize = 11.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            tbDock.Children.Add(tbLeft);

            titleBar.Child = tbDock;
            titleBar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) WindowState = (WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
                else if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            Grid.SetRow(titleBar, 0);
            masterRows.Children.Add(titleBar);

            // 2. Power Countdown Banner
            _powerBanner = new Border
            {
                Background = p.HoverBg,
                BorderBrush = p.WarnBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 8, 16, 8),
                Visibility = Visibility.Collapsed
            };
            var pbDock = new DockPanel();
            var btnCancelPower = UiTheme.CreateStyledButton(UiTheme.T("إلغاء", "Cancel"), false, 28);
            DockPanel.SetDock(btnCancelPower, Dock.Right);
            btnCancelPower.Click += (s, e) => { _powerCountdown = 0; _whenDone = ""; _powerBanner.Visibility = Visibility.Collapsed; RefreshView(); };
            pbDock.Children.Add(btnCancelPower);
            _powerBannerText = new TextBlock { Foreground = p.WarnBrush, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            pbDock.Children.Add(_powerBannerText);
            _powerBanner.Child = pbDock;
            Grid.SetRow(_powerBanner, 1);
            masterRows.Children.Add(_powerBanner);

            // 3. Body Grid: Sidebar | Main Workspace | Details Inspector
            var bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(252) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // --- Left Sidebar ---
            var sidebar = new Border
            {
                Background = p.SidebarBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(12)
            };
            var sideDock = new DockPanel();

            // Brand + New Download Button at top
            var sideTop = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            var brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 12) };
            var bigLogo = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(10),
                Background = new LinearGradientBrush(p.AccentColor, p.Accent2Color, 45),
                Margin = new Thickness(0, 0, 10, 0)
            };
            bigLogo.Child = new TextBlock { Text = "M", Foreground = Brushes.White, FontWeight = FontWeights.ExtraBold, FontSize = 21, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            brandRow.Children.Add(bigLogo);
            var brandTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandTxt.Children.Add(new TextBlock { Text = "Mohamed Downloader", FontWeight = FontWeights.Bold, FontSize = 14 });
            brandTxt.Children.Add(new TextBlock { Text = "Version " + AppPaths.AppVersion + " · 64x Engine", Foreground = p.TextSecondary, FontSize = 11.5 });
            brandRow.Children.Add(brandTxt);
            sideTop.Children.Add(brandRow);

            var btnNew = UiTheme.CreateStyledButton(UiTheme.T("＋  تحميل جديد", "＋  New download"), true, 40);
            btnNew.Click += (s, e) => OpenAddDialog("", "");
            sideTop.Children.Add(btnNew);
            DockPanel.SetDock(sideTop, Dock.Top);
            sideDock.Children.Add(sideTop);

            // Bottom Speed Graph Card
            var telCard = new Border
            {
                Background = p.CardBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 10, 11, 10),
                Margin = new Thickness(0, 10, 0, 0)
            };
            var telStack = new StackPanel();
            var telHead = new DockPanel();
            _lblLiveUp = new TextBlock { Foreground = p.OkBrush, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Bottom };
            DockPanel.SetDock(_lblLiveUp, Dock.Right);
            telHead.Children.Add(_lblLiveUp);
            _lblLiveSpeed = new TextBlock { Text = "0 B/s", FontSize = 18, FontWeight = FontWeights.ExtraBold, Foreground = p.TextPrimary };
            telHead.Children.Add(_lblLiveSpeed);
            telStack.Children.Add(telHead);

            _lblPeakSpeed = new TextBlock { Text = "", FontSize = 11, Foreground = p.TextMuted, Margin = new Thickness(0, 1, 0, 4) };
            telStack.Children.Add(_lblPeakSpeed);

            if (_speedGraph == null) _speedGraph = new SpeedGraphControl();
            telStack.Children.Add(_speedGraph);

            var chipGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            chipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            chipGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnLimitChip = UiTheme.CreateStyledButton(UiTheme.T("⚡ بلا حد", "⚡ No limit"), false, 28);
            _btnLimitChip.FontSize = 11.5;
            _btnLimitChip.Padding = new Thickness(6, 0, 6, 0);
            _btnLimitChip.Click += ShowSpeedLimitMenu;
            Grid.SetColumn(_btnLimitChip, 0);
            chipGrid.Children.Add(_btnLimitChip);

            _btnDoneChip = UiTheme.CreateStyledButton(UiTheme.T("⏻ عند الانتهاء", "⏻ When done"), false, 28);
            _btnDoneChip.FontSize = 11.5;
            _btnDoneChip.Padding = new Thickness(6, 0, 6, 0);
            _btnDoneChip.Click += ShowWhenDoneMenu;
            Grid.SetColumn(_btnDoneChip, 2);
            chipGrid.Children.Add(_btnDoneChip);

            telStack.Children.Add(chipGrid);
            telCard.Child = telStack;
            DockPanel.SetDock(telCard, Dock.Bottom);
            sideDock.Children.Add(telCard);

            // Nav List
            _navStack = new StackPanel();
            sideDock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _navStack });
            sidebar.Child = sideDock;
            Grid.SetColumn(sidebar, 0);
            bodyGrid.Children.Add(sidebar);

            // --- Center Main Area ---
            var centerDock = new DockPanel();

            // Toolbar
            var toolbar = new Border
            {
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 12, 18, 12)
            };
            var barDock = new DockPanel();

            var barRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(barRight, Dock.Right);

            _txtSearch = UiTheme.CreateInput();
            _txtSearch.Width = 210;
            _txtSearch.Height = 34;
            _txtSearch.Text = _searchQuery;
            _txtSearch.Margin = new Thickness(0, 0, 8, 0);
            _txtSearch.TextChanged += (s, e) => { _searchQuery = (_txtSearch.Text ?? "").Trim(); RefreshView(); };
            barRight.Children.Add(_txtSearch);

            var btnSort = UiTheme.CreateStyledButton("⇅", false, 34);
            btnSort.ToolTip = UiTheme.T("ترتيب القائمة", "Sort downloads");
            btnSort.Margin = new Thickness(0, 0, 6, 0);
            btnSort.Click += ShowSortMenu;
            barRight.Children.Add(btnSort);

            var btnResumeAll = UiTheme.CreateStyledButton(UiTheme.T("▶ استئناف الكل", "▶ Resume all"), false, 34);
            btnResumeAll.Margin = new Thickness(0, 0, 6, 0);
            btnResumeAll.Click += (s, e) => ResumeAll();
            barRight.Children.Add(btnResumeAll);

            var btnPauseAll = UiTheme.CreateStyledButton(UiTheme.T("⏸ إيقاف الكل", "⏸ Pause all"), false, 34);
            btnPauseAll.Margin = new Thickness(0, 0, 6, 0);
            btnPauseAll.Click += (s, e) => PauseAll();
            barRight.Children.Add(btnPauseAll);

            var btnWidget = UiTheme.CreateStyledButton("🧲", false, 34);
            btnWidget.ToolTip = "Toggle Floating Drop Box";
            btnWidget.Margin = new Thickness(0, 0, 6, 0);
            btnWidget.Click += ToggleDropWidget;
            barRight.Children.Add(btnWidget);

            var btnTheme = UiTheme.CreateStyledButton("🎨", false, 34);
            btnTheme.ToolTip = UiTheme.T("تبديل الثيم", "Switch Theme");
            btnTheme.Margin = new Thickness(0, 0, 6, 0);
            btnTheme.Click += (s, e) =>
            {
                string[] themes = new[] { "cyber", "midnight", "emerald", "crimson", "light" };
                int idx = Array.IndexOf(themes, _settings.Theme ?? "cyber");
                _settings.Theme = themes[(idx + 1) % themes.Length];
                UiTheme.Apply(_settings.Theme);
                SaveSettings();
                RebuildEntireShell();
            };
            barRight.Children.Add(btnTheme);

            var btnSettings = UiTheme.CreateStyledButton("⚙️", false, 34);
            btnSettings.ToolTip = UiTheme.T("الإعدادات والمكونات والأمان", "Settings & Components");
            btnSettings.Click += (s, e) => OpenSettings(0);
            barRight.Children.Add(btnSettings);

            barDock.Children.Add(barRight);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _lblViewTitle = new TextBlock { FontSize = 21, FontWeight = FontWeights.ExtraBold };
            _lblViewSub = new TextBlock { FontSize = 12, Foreground = p.TextSecondary };
            titleStack.Children.Add(_lblViewTitle);
            titleStack.Children.Add(_lblViewSub);
            barDock.Children.Add(titleStack);

            toolbar.Child = barDock;
            DockPanel.SetDock(toolbar, Dock.Top);
            centerDock.Children.Add(toolbar);

            // Switchable Center Panes
            var panesHost = new Grid();
            _downloadsPane = BuildDownloadsPane();
            _studioPane = BuildStudioPane();
            _spiderPane = BuildSpiderPane();
            panesHost.Children.Add(_downloadsPane);
            panesHost.Children.Add(_studioPane);
            panesHost.Children.Add(_spiderPane);
            centerDock.Children.Add(panesHost);

            Grid.SetColumn(centerDock, 1);
            bodyGrid.Children.Add(centerDock);

            // --- Right Details Inspector ---
            _inspectorPanel = new Border
            {
                Width = 335,
                Background = p.SidebarBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(16),
                Visibility = Visibility.Collapsed
            };
            _inspectorContent = new StackPanel();
            _inspectorPanel.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _inspectorContent };
            Grid.SetColumn(_inspectorPanel, 2);
            bodyGrid.Children.Add(_inspectorPanel);

            Grid.SetRow(bodyGrid, 2);
            masterRows.Children.Add(bodyGrid);

            // 4. Footer StatusBar
            var footer = new Border
            {
                Background = p.SidebarBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 0, 16, 0)
            };
            var footDock = new DockPanel();
            var footRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(footRight, Dock.Right);

            _footSaveDir = new TextBlock { Foreground = p.TextSecondary, FontSize = 11.5, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            footRight.Children.Add(_footSaveDir);

            _footStatusShield = new TextBlock { Text = "● Protected (SHA-256)", Foreground = p.OkBrush, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            _footStatusShield.MouseLeftButtonDown += (s, e) => OpenSettings(3);
            footRight.Children.Add(_footStatusShield);
            footDock.Children.Add(footRight);

            var footLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _footActive = new TextBlock { Foreground = p.TextSecondary, FontSize = 11.5, Margin = new Thickness(0, 0, 14, 0) };
            _footQueued = new TextBlock { Foreground = p.TextSecondary, FontSize = 11.5, Margin = new Thickness(0, 0, 14, 0) };
            _footDone = new TextBlock { Foreground = p.TextSecondary, FontSize = 11.5 };
            footLeft.Children.Add(_footActive);
            footLeft.Children.Add(_footQueued);
            footLeft.Children.Add(_footDone);
            footDock.Children.Add(footLeft);

            footer.Child = footDock;
            Grid.SetRow(footer, 3);
            masterRows.Children.Add(footer);

            _outerBorder.Child = masterRows;
            Content = _outerBorder;

            RefreshView();
            RenderInspector(true);
        }

        private Grid BuildDownloadsPane()
        {
            var p = UiTheme.Current;
            var g = new Grid();

            _rowsHost = new StackPanel { Margin = new Thickness(16, 12, 16, 20) };
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rowsHost };
            sv.MouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource == sv || e.OriginalSource == _rowsHost)
                {
                    _selectedItemId = -1;
                    RefreshView();
                    RenderInspector(true);
                }
            };
            g.Children.Add(sv);

            // Empty State (matches Badawys Downloader + upgraded!)
            _emptyPanel = new Border { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(24) };
            var empStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 660 };

            var iconBox = new Border
            {
                Width = 68,
                Height = 56,
                CornerRadius = new CornerRadius(12),
                Background = p.CardBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };
            iconBox.Child = new TextBlock { Text = "⬇", FontSize = 26, Foreground = p.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            empStack.Children.Add(iconBox);

            _emptyTitleText = new TextBlock
            {
                Text = UiTheme.T("لا توجد تحميلات بعد", "Nothing downloading yet"),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            empStack.Children.Add(_emptyTitleText);

            empStack.Children.Add(new TextBlock
            {
                Text = UiTheme.T("ملفات بـ 64 اتصال متوازي، فيديوهات يوتيوب و1800+ موقع مع قص المقاطع، وتورنت: الصق أي رابط للبدء فوراً.",
                                 "Files (64x turbo), YouTube & 1,800+ video sites with clip trimming, and torrents: paste any link to start."),
                Foreground = p.TextSecondary,
                FontSize = 13,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 20)
            });

            _emptyTipsWrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            _emptyTipsWrap.Children.Add(MakeTipCard("📋", UiTheme.T("الصق رابطاً", "Paste a link"), UiTheme.T("اضغط Ctrl + V في أي مكان داخل النافذة لبدء التحميل فوراً.", "Press Ctrl + V anywhere in this window to start.")));
            _emptyTipsWrap.Children.Add(MakeTipCard("🌐", UiTheme.T("كليك يمين في المتصفح", "Right-click in browser"), UiTheme.T("اختر Download with Mohamed Downloader على أي ملف أو فيديو.", "Choose Download with Mohamed Downloader on any link or video.")));
            _emptyTipsWrap.Children.Add(MakeTipCard("🧲", UiTheme.T("أسقط ملف تورنت", "Drop a torrent"), UiTheme.T("اسحب أي ملف .torrent أو رابط Magnet مباشرة إلى هذه النافذة.", "Drag any .torrent file or magnet link onto this window.")));
            empStack.Children.Add(_emptyTipsWrap);

            _emptyPanel.Child = empStack;
            g.Children.Add(_emptyPanel);
            return g;
        }

        private Border MakeTipCard(string emoji, string title, string desc)
        {
            var p = UiTheme.Current;
            var b = new Border
            {
                Width = 198,
                MinHeight = 128,
                Background = p.CardBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14),
                Margin = new Thickness(6)
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = emoji, FontSize = 20, Margin = new Thickness(0, 0, 0, 8) });
            sp.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.Bold, FontSize = 13.5, Margin = new Thickness(0, 0, 0, 5) });
            sp.Children.Add(new TextBlock { Text = desc, Foreground = p.TextSecondary, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            b.Child = sp;
            return b;
        }

        private Grid BuildStudioPane()
        {
            var p = UiTheme.Current;
            var g = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(20) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

            var leftCard = new Border { Background = p.CardBg, BorderBrush = p.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11), Padding = new Thickness(18) };
            var ls = new StackPanel();
            ls.Children.Add(new TextBlock { Text = UiTheme.T("🎬 استوديو تحويل وضغط الميديا المدمج (FFmpeg)", "🎬 Built-in FFmpeg Media Converter & Compressor"), FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            ls.Children.Add(new TextBlock { Text = UiTheme.T("حوّل أي فيديو أو ملف صوتي، اضغط الحجم للواتساب/ديسكورد، استخرج MP3 320k أو FLAC، أو اصنع GIF بدون أي برامج خارجية.", "Convert media formats, compress video size, extract MP3 320k/FLAC, or create GIFs natively."), Foreground = p.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });

            var pickDock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var btnPick = UiTheme.CreateStyledButton(UiTheme.T("📂 اختر ملف", "📂 Pick File"), false, 34);
            DockPanel.SetDock(btnPick, Dock.Right);
            btnPick.Margin = new Thickness(8, 0, 0, 0);
            _studioInputBox = UiTheme.CreateInput();
            btnPick.Click += (s, e) =>
            {
                var ofd = new Microsoft.Win32.OpenFileDialog { Filter = "Media Files|*.mp4;*.mkv;*.webm;*.mov;*.avi;*.mp3;*.m4a;*.wav;*.flac|All Files|*.*" };
                if (ofd.ShowDialog(this) == true) _studioInputBox.Text = ofd.FileName;
            };
            pickDock.Children.Add(btnPick);
            pickDock.Children.Add(_studioInputBox);
            ls.Children.Add(pickDock);

            _studioCompletedCombo = new ComboBox { Height = 32, Margin = new Thickness(0, 0, 0, 12) };
            _studioCompletedCombo.SelectionChanged += (s, e) =>
            {
                if (_studioCompletedCombo.SelectedItem is ComboBoxItem)
                {
                    string tag = ((ComboBoxItem)_studioCompletedCombo.SelectedItem).Tag as string;
                    if (!string.IsNullOrEmpty(tag)) _studioInputBox.Text = tag;
                }
            };
            ls.Children.Add(_studioCompletedCombo);

            var presetsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            var presets = new[]
            {
                new KeyValuePair<string, string>("mp3", "🎵 MP3 320k"),
                new KeyValuePair<string, string>("flac", "💎 FLAC Lossless"),
                new KeyValuePair<string, string>("wav", "🎙️ WAV"),
                new KeyValuePair<string, string>("compress", UiTheme.T("📉 ضغط حجم الفيديو", "📉 Compress Video")),
                new KeyValuePair<string, string>("mp4", "🎞️ MP4 H.264"),
                new KeyValuePair<string, string>("gif", "✨ Animated GIF"),
                new KeyValuePair<string, string>("mute", UiTheme.T("🔇 كتم الصوت", "🔇 Mute Audio")),
                new KeyValuePair<string, string>("trim", UiTheme.T("✂️ قص سريع", "✂️ Fast Trim"))
            };
            var pBtns = new List<Button>();
            foreach (var kv in presets)
            {
                string key = kv.Key;
                var b = UiTheme.CreateStyledButton(kv.Value, _studioSelectedPreset == key, 30);
                b.Margin = new Thickness(0, 0, 6, 6);
                b.Click += (s, e) =>
                {
                    _studioSelectedPreset = key;
                    foreach (var pb in pBtns) UiTheme.StyleButton(pb, pb == b);
                };
                pBtns.Add(b);
                presetsWrap.Children.Add(b);
            }
            ls.Children.Add(presetsWrap);

            var trimRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            var tbS = UiTheme.CreateInput(); tbS.Width = 100;
            var tbE = UiTheme.CreateInput(); tbE.Width = 100;
            trimRow.Children.Add(new TextBlock { Text = UiTheme.T("من (اختياري): ", "From: "), VerticalAlignment = VerticalAlignment.Center });
            trimRow.Children.Add(tbS);
            trimRow.Children.Add(new TextBlock { Text = UiTheme.T("   إلى: ", "   To: "), VerticalAlignment = VerticalAlignment.Center });
            trimRow.Children.Add(tbE);
            ls.Children.Add(trimRow);

            var btnRunStudio = UiTheme.CreateStyledButton(UiTheme.T("⚡ بدء المعالجة والتحويل الآن", "⚡ Start FFmpeg Conversion"), true, 40);
            btnRunStudio.Click += (s, e) =>
            {
                string inp = (_studioInputBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(inp) || !File.Exists(inp))
                {
                    MessageBox.Show(this, UiTheme.T("اختر ملف ميديا موجود أولاً.", "Choose an existing media file first."), "Media Studio");
                    return;
                }
                string ext = _studioSelectedPreset == "mp3" ? ".mp3" : _studioSelectedPreset == "flac" ? ".flac" : _studioSelectedPreset == "wav" ? ".wav" : _studioSelectedPreset == "gif" ? ".gif" : ".mp4";
                string outFile = FormatUtil.UniqueFilePath(Path.GetDirectoryName(inp), Path.GetFileNameWithoutExtension(inp) + "_" + _studioSelectedPreset + ext);
                var job = new StudioJob { Id = _studioSeq++, InputPath = inp, OutputPath = outFile, Preset = _studioSelectedPreset, Status = "running", Progress = 1 };
                _studioJobs.Insert(0, job);
                RenderStudioJobs();
                StudioAndPowerTools.RunFfmpegJobAsync(job, tbS.Text, tbE.Text, () => Dispatcher.BeginInvoke(new Action(RenderStudioJobs)));
            };
            ls.Children.Add(btnRunStudio);
            leftCard.Child = ls;
            Grid.SetColumn(leftCard, 0);
            g.Children.Add(leftCard);

            var rightCard = new Border { Background = p.CardBg, BorderBrush = p.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11), Padding = new Thickness(18) };
            var rs = new DockPanel();
            rs.Children.Add(new TextBlock { Text = UiTheme.T("📋 مهام التحويل الجارية والمكتملة", "📋 Studio Jobs"), FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
            DockPanel.SetDock(rs.Children[0], Dock.Top);
            _studioJobsStack = new StackPanel();
            rs.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _studioJobsStack });
            rightCard.Child = rs;
            Grid.SetColumn(rightCard, 2);
            g.Children.Add(rightCard);

            return g;
        }

        private Grid BuildSpiderPane()
        {
            var p = UiTheme.Current;
            var g = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(20) };
            var card = new Border { Background = p.CardBg, BorderBrush = p.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(11), Padding = new Thickness(18) };
            var dock = new DockPanel();

            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(new TextBlock { Text = UiTheme.T("🕸️ صائد روابط الصفحات ومولد التحميل الجماعي", "🕸️ Site Link Spider & Batch URL Generator"), FontSize = 16, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            top.Children.Add(new TextBlock { Text = UiTheme.T("ضع رابط أي صفحة ويب لاستخراج كل الملفات والفيديوهات والـ PDF منها، أو استخدم نمط أرقام مثل: https://site.com/ep-[01-24].mp4", "Paste any webpage URL to extract all downloadable files, or use a wildcard range like https://site.com/ep-[01-24].mp4"), Foreground = p.TextSecondary, Margin = new Thickness(0, 0, 0, 12) });

            var urlDock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var btnScan = UiTheme.CreateStyledButton(UiTheme.T("🔍 فحص واستخراج الروابط", "🔍 Scan & Extract Links"), true, 36);
            var btnDlSel = UiTheme.CreateStyledButton(UiTheme.T("⬇ تحميل المحدد دفعة واحدة", "⬇ Download Selected"), false, 36);
            btnDlSel.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(btnDlSel, Dock.Right);
            DockPanel.SetDock(btnScan, Dock.Right);
            btnScan.Margin = new Thickness(8, 0, 0, 0);
            var tbSpider = UiTheme.CreateInput();
            urlDock.Children.Add(btnDlSel);
            urlDock.Children.Add(btnScan);
            urlDock.Children.Add(tbSpider);
            top.Children.Add(urlDock);

            btnScan.Click += (s, e) =>
            {
                string u = (tbSpider.Text ?? "").Trim();
                if (string.IsNullOrEmpty(u)) return;
                _spiderResultsStack.Children.Clear();
                _spiderResultsStack.Children.Add(new TextBlock { Text = UiTheme.T("⏳ جاري استخراج الروابط...", "⏳ Scanning page..."), Foreground = p.TextSecondary });
                Task.Run(() =>
                {
                    try
                    {
                        var found = StudioAndPowerTools.SpiderWebPage(u);
                        Dispatcher.Invoke(() =>
                        {
                            _spiderResults = found;
                            RenderSpiderList();
                        });
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() =>
                        {
                            _spiderResultsStack.Children.Clear();
                            _spiderResultsStack.Children.Add(new TextBlock { Text = "⚠️ " + ex.Message, Foreground = p.DangerBrush });
                        });
                    }
                });
            };

            btnDlSel.Click += (s, e) =>
            {
                int added = 0;
                foreach (var sl in _spiderResults)
                {
                    if (!sl.Selected) continue;
                    var di = new DownloadItem
                    {
                        Id = _nextId++,
                        Url = sl.Url,
                        Kind = sl.Category == "torrent" ? "torrent" : VideoEngine.IsVideoUrl(sl.Url) ? "video" : "file",
                        Name = FormatUtil.SanitizeFileName(sl.Name),
                        SaveDir = _settings.DefaultDir,
                        Connections = _settings.DefaultConnections,
                        AddedUnixMs = FormatUtil.NowMs(),
                        Status = "queued"
                    };
                    _items.Insert(0, di);
                    added++;
                }
                if (added > 0)
                {
                    _dirtyDb = true;
                    _activeWorkspace = "downloads";
                    PumpQueue();
                    RefreshView();
                }
            };

            dock.Children.Add(top);
            _spiderResultsStack = new StackPanel();
            dock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _spiderResultsStack });
            card.Child = dock;
            g.Children.Add(card);
            return g;
        }

        private void RenderSpiderList()
        {
            _spiderResultsStack.Children.Clear();
            if (_spiderResults.Count == 0)
            {
                _spiderResultsStack.Children.Add(new TextBlock { Text = UiTheme.T("لم يتم العثور على ملفات قابلة للتحميل في الصفحة.", "No downloadable links found."), Foreground = UiTheme.Current.TextSecondary });
                return;
            }
            foreach (var sl in _spiderResults)
            {
                SpiderLink item = sl;
                var cb = new CheckBox
                {
                    Content = "[" + item.Category.ToUpperInvariant() + "]  " + item.Name,
                    ToolTip = item.Url,
                    IsChecked = item.Selected,
                    Foreground = UiTheme.Current.TextPrimary,
                    Margin = new Thickness(0, 3, 0, 3)
                };
                cb.Checked += (s, e) => item.Selected = true;
                cb.Unchecked += (s, e) => item.Selected = false;
                _spiderResultsStack.Children.Add(cb);
            }
        }

        private void RenderStudioJobs()
        {
            if (_studioJobsStack == null) return;
            _studioJobsStack.Children.Clear();
            foreach (var j in _studioJobs)
            {
                StudioJob job = j;
                var b = new Border
                {
                    Background = UiTheme.Current.Bg,
                    BorderBrush = UiTheme.Current.Stroke,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = Path.GetFileName(job.OutputPath), FontWeight = FontWeights.Bold });
                string stTxt = job.Status == "completed" ? ("✓ 100% · " + FormatUtil.FmtSize(job.OutputSize)) : job.Status == "error" ? ("⚠️ " + job.Error) : (job.Progress + "%");
                sp.Children.Add(new TextBlock { Text = stTxt, Foreground = job.Status == "completed" ? UiTheme.Current.OkBrush : UiTheme.Current.Accent, FontSize = 12, Margin = new Thickness(0, 3, 0, 4) });
                if (job.Status == "completed")
                {
                    var btnShow = UiTheme.CreateStyledButton(UiTheme.T("📁 عرض في المجلد", "📁 Show in folder"), false, 26);
                    btnShow.HorizontalAlignment = HorizontalAlignment.Left;
                    btnShow.Click += (s, e) => Process.Start("explorer.exe", "/select,\"" + job.OutputPath + "\"");
                    sp.Children.Add(btnShow);
                }
                b.Child = sp;
                _studioJobsStack.Children.Add(b);
            }
        }

        private Button MakeCaptionBtn(string txt, bool isClose, Action onClick)
        {
            var b = new Button
            {
                Content = txt,
                Width = 42,
                Height = 30,
                Background = Brushes.Transparent,
                Foreground = UiTheme.Current.TextSecondary,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                FontSize = 12
            };
            b.MouseEnter += (s, e) =>
            {
                b.Background = isClose ? Brushes.Crimson : UiTheme.Current.HoverBg;
                b.Foreground = Brushes.White;
            };
            b.MouseLeave += (s, e) =>
            {
                b.Background = Brushes.Transparent;
                b.Foreground = UiTheme.Current.TextSecondary;
            };
            b.Click += (s, e) => onClick();
            return b;
        }

        /* ==================== RENDERING & IN-PLACE UPDATES ==================== */
        private List<DownloadItem> GetVisibleItems()
        {
            string q = (_searchQuery ?? "").ToLowerInvariant();
            var filtered = _items.FindAll(i =>
            {
                if (_activeCategory != null && FormatUtil.GetCategoryId(i) != _activeCategory) return false;
                if (_activeCategory == null)
                {
                    if (_activeFilter == "active" && i.Status != "downloading" && i.Status != "queued") return false;
                    if (_activeFilter == "completed" && i.Status != "completed") return false;
                    if (_activeFilter == "paused" && i.Status != "paused") return false;
                    if (_activeFilter == "error" && i.Status != "error") return false;
                }
                if (!string.IsNullOrEmpty(q))
                {
                    bool match = (i.Name ?? "").ToLowerInvariant().Contains(q) || (i.Url ?? "").ToLowerInvariant().Contains(q);
                    if (!match) return false;
                }
                return true;
            });

            switch (_settings.SortBy)
            {
                case "oldest": filtered.Sort((a, b) => a.AddedUnixMs.CompareTo(b.AddedUnixMs)); break;
                case "name": filtered.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)); break;
                case "size": filtered.Sort((a, b) => b.TotalSize.CompareTo(a.TotalSize)); break;
                case "progress": filtered.Sort((a, b) => b.ProgressPercent.CompareTo(a.ProgressPercent)); break;
                default: filtered.Sort((a, b) => b.AddedUnixMs.CompareTo(a.AddedUnixMs)); break;
            }
            return filtered;
        }

        private void RefreshSidebarNav()
        {
            _navStack.Children.Clear();
            var filters = new[]
            {
                new { Id = "all", Label = UiTheme.T("≡  كل التحميلات", "≡  All downloads"), Count = _items.Count },
                new { Id = "active", Label = UiTheme.T("⬇  جاري التحميل", "⬇  Downloading"), Count = _items.FindAll(x => x.Status == "downloading" || x.Status == "queued").Count },
                new { Id = "completed", Label = UiTheme.T("✓  المكتملة", "✓  Completed"), Count = _items.FindAll(x => x.Status == "completed").Count },
                new { Id = "paused", Label = UiTheme.T("❚❚  المتوقفة", "❚❚  Paused"), Count = _items.FindAll(x => x.Status == "paused").Count },
                new { Id = "error", Label = UiTheme.T("⚠  الفاشلة", "⚠  Failed"), Count = _items.FindAll(x => x.Status == "error").Count }
            };

            foreach (var f in filters)
            {
                string fid = f.Id;
                bool active = (_activeWorkspace == "downloads" && _activeFilter == fid && _activeCategory == null);
                _navStack.Children.Add(MakeNavButton(f.Label, f.Count, active, null, () =>
                {
                    _activeWorkspace = "downloads";
                    _activeFilter = fid;
                    _activeCategory = null;
                    RefreshView();
                }));
            }

            _navStack.Children.Add(new TextBlock
            {
                Text = UiTheme.T("أدوات خارقة", "POWER TOOLS"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.Current.TextMuted,
                Margin = new Thickness(8, 12, 8, 4)
            });

            _navStack.Children.Add(MakeNavButton(UiTheme.T("🎬  استوديو الميديا (FFmpeg)", "🎬  Media Studio (FFmpeg)"), 0, _activeWorkspace == "studio", null, () =>
            {
                _activeWorkspace = "studio";
                PopulateStudioCompletedDropdown();
                RefreshView();
            }));
            _navStack.Children.Add(MakeNavButton(UiTheme.T("🕸️  صائد الروابط والجماعي", "🕸️  Site Spider & Batch"), 0, _activeWorkspace == "spider", null, () =>
            {
                _activeWorkspace = "spider";
                RefreshView();
            }));

            // Smart Categories
            var catCounts = new Dictionary<string, int>();
            foreach (var it in _items)
            {
                string c = FormatUtil.GetCategoryId(it);
                catCounts[c] = (catCounts.ContainsKey(c) ? catCounts[c] : 0) + 1;
            }
            if (catCounts.Count > 0)
            {
                _navStack.Children.Add(new TextBlock
                {
                    Text = UiTheme.T("التصنيفات", "CATEGORIES"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = UiTheme.Current.TextMuted,
                    Margin = new Thickness(8, 12, 8, 4)
                });
                string[,] catDefs = new string[,]
                {
                    { "video", "Video", "فيديو" },
                    { "audio", "Music", "صوتيات" },
                    { "document", "Documents", "مستندات" },
                    { "archive", "Compressed", "مضغوطة" },
                    { "program", "Programs", "برامج" },
                    { "disk", "Disk Images", "اسطوانات" },
                    { "image", "Pictures", "صور" },
                    { "torrent", "Torrents", "تورنت" },
                    { "other", "Other", "أخرى" }
                };
                for (int r = 0; r < catDefs.GetLength(0); r++)
                {
                    string cid = catDefs[r, 0];
                    if (!catCounts.ContainsKey(cid)) continue;
                    string label = UiTheme.Lang == "ar" ? catDefs[r, 2] : catDefs[r, 1];
                    bool act = (_activeWorkspace == "downloads" && _activeCategory == cid);
                    _navStack.Children.Add(MakeNavButton(label, catCounts[cid], act, UiTheme.CategoryColor(cid), () =>
                    {
                        _activeWorkspace = "downloads";
                        _activeCategory = cid;
                        RefreshView();
                    }));
                }
            }
        }

        private Button MakeNavButton(string text, int count, bool active, Color? dotColor, Action onClick)
        {
            var p = UiTheme.Current;
            var btn = new Button
            {
                Height = 35,
                Margin = new Thickness(0, 1, 0, 1),
                Cursor = Cursors.Hand,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 0, 10, 0)
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "b");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, active ? p.HoverBg : Brushes.Transparent);
            bd.SetValue(Border.BorderBrushProperty, active ? p.Accent : Brushes.Transparent);
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(active ? 2 : 0, 0, 0, 0));
            bd.SetValue(Border.PaddingProperty, new Thickness(10, 0, 10, 0));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, p.HoverBg, "b"));
            tpl.Triggers.Add(trig);
            btn.Template = tpl;

            var dp = new DockPanel();
            if (count > 0)
            {
                var cntTxt = new TextBlock { Text = count.ToString(), Foreground = p.TextSecondary, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(cntTxt, Dock.Right);
                dp.Children.Add(cntTxt);
            }
            if (dotColor.HasValue)
            {
                var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(dotColor.Value), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(dot, Dock.Left);
                dp.Children.Add(dot);
            }
            dp.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = active ? p.TextPrimary : p.TextSecondary,
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            });
            btn.Content = dp;
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private void PopulateStudioCompletedDropdown()
        {
            if (_studioCompletedCombo == null) return;
            _studioCompletedCombo.Items.Clear();
            _studioCompletedCombo.Items.Add(new ComboBoxItem { Content = UiTheme.T("— أو اختر من التحميلات المكتملة —", "— Or pick from completed downloads —"), Tag = "" });
            foreach (var it in _items)
            {
                if (it.Status == "completed" && !string.IsNullOrEmpty(it.FilePath) && File.Exists(it.FilePath))
                    _studioCompletedCombo.Items.Add(new ComboBoxItem { Content = it.Name, Tag = it.FilePath });
            }
            _studioCompletedCombo.SelectedIndex = 0;
        }

        private void RefreshView()
        {
            RefreshSidebarNav();

            _downloadsPane.Visibility = _activeWorkspace == "downloads" ? Visibility.Visible : Visibility.Collapsed;
            _studioPane.Visibility = _activeWorkspace == "studio" ? Visibility.Visible : Visibility.Collapsed;
            _spiderPane.Visibility = _activeWorkspace == "spider" ? Visibility.Visible : Visibility.Collapsed;

            if (_activeWorkspace != "downloads")
            {
                _inspectorPanel.Visibility = Visibility.Collapsed;
                _lblViewTitle.Text = _activeWorkspace == "studio"
                    ? UiTheme.T("استوديو الميديا (FFmpeg)", "FFmpeg Media Studio")
                    : UiTheme.T("صائد الروابط والجماعي", "Site Spider & Batch");
                _lblViewSub.Text = "Mohamed Downloader Native Power Suite";
                UpdateFooterAndChips();
                return;
            }

            string title = _activeCategory != null ? FormatUtil.GetCategoryFolderName(_activeCategory)
                : _activeFilter == "active" ? UiTheme.T("جاري التحميل", "Downloading")
                : _activeFilter == "completed" ? UiTheme.T("المكتملة", "Completed")
                : _activeFilter == "paused" ? UiTheme.T("المتوقفة", "Paused")
                : _activeFilter == "error" ? UiTheme.T("الفاشلة", "Failed")
                : UiTheme.T("كل التحميلات", "All downloads");

            List<DownloadItem> vis = GetVisibleItems();
            _lblViewTitle.Text = title;
            _lblViewSub.Text = vis.Count > 0 ? string.Format(UiTheme.T("{0} عنصر", "{0} items"), vis.Count) : "";

            if (vis.Count == 0)
            {
                _rowsHost.Visibility = Visibility.Collapsed;
                _emptyPanel.Visibility = Visibility.Visible;
                bool isFreshAll = (_items.Count == 0 && _activeFilter == "all" && _activeCategory == null && string.IsNullOrEmpty(_searchQuery));
                _emptyTipsWrap.Visibility = isFreshAll ? Visibility.Visible : Visibility.Collapsed;
                _emptyTitleText.Text = !string.IsNullOrEmpty(_searchQuery) ? UiTheme.T("لا توجد نتائج مطابقة للبحث", "Nothing matches your search")
                    : isFreshAll ? UiTheme.T("لا توجد تحميلات بعد", "Nothing downloading yet")
                    : _activeFilter == "error" ? UiTheme.T("لا توجد تحميلات فاشلة", "No failed downloads")
                    : _activeFilter == "completed" ? UiTheme.T("لا توجد تحميلات مكتملة", "No completed downloads")
                    : _activeFilter == "paused" ? UiTheme.T("لا توجد تحميلات متوقفة", "No paused downloads")
                    : UiTheme.T("لا شيء يجري تحميله حالياً", "Nothing is downloading");
            }
            else
            {
                _emptyPanel.Visibility = Visibility.Collapsed;
                _rowsHost.Visibility = Visibility.Visible;

                // Rebuild row list order cleanly while reusing row visuals
                _rowsHost.Children.Clear();
                foreach (var it in vis)
                {
                    RowVisualRefs rv;
                    if (!_rowViews.TryGetValue(it.Id, out rv))
                    {
                        rv = CreateRowVisual(it);
                        _rowViews[it.Id] = rv;
                    }
                    UpdateRowVisual(rv, it);
                    _rowsHost.Children.Add(rv.Card);
                }
            }

            UpdateFooterAndChips();
        }

        private RowVisualRefs CreateRowVisual(DownloadItem item)
        {
            var p = UiTheme.Current;
            var rv = new RowVisualRefs();

            rv.Card = new Border
            {
                Background = p.CardBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = Cursors.Hand
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            rv.Icon = new LiquidFileIcon { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(rv.Icon, 0);
            grid.Children.Add(rv.Icon);

            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) };
            var line1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            rv.NameText = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13.5, MaxWidth = 430, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            line1.Children.Add(rv.NameText);

            rv.QualBadge = new Border { Background = p.HoverBg, BorderBrush = p.Stroke, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0) };
            rv.QualText = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = p.Accent };
            rv.QualBadge.Child = rv.QualText;
            line1.Children.Add(rv.QualBadge);

            rv.StatBadge = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(6, 0, 0, 0) };
            rv.StatText = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold };
            rv.StatBadge.Child = rv.StatText;
            line1.Children.Add(rv.StatBadge);
            mid.Children.Add(line1);

            rv.ProgTrack = new Border { Height = 5, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), Margin = new Thickness(0, 0, 0, 5) };
            rv.ProgFill = new Border { Height = 5, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Background = new LinearGradientBrush(p.AccentColor, p.Accent2Color, 0) };
            rv.ProgTrack.Child = rv.ProgFill;
            mid.Children.Add(rv.ProgTrack);

            rv.MetaText = new TextBlock { FontSize = 11.8, Foreground = p.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis };
            mid.Children.Add(rv.MetaText);
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            rv.SpeedText = new TextBlock { FontWeight = FontWeights.Bold, Foreground = p.Accent, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(rv.SpeedText, 2);
            grid.Children.Add(rv.SpeedText);

            rv.EtaText = new TextBlock { FontSize = 12, Foreground = p.TextSecondary, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0, 12, 0) };
            Grid.SetColumn(rv.EtaText, 3);
            grid.Children.Add(rv.EtaText);

            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rv.PctText = new TextBlock { Width = 46, FontWeight = FontWeights.Bold, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };
            acts.Children.Add(rv.PctText);

            int itemId = item.Id;
            rv.PrimaryBtn = UiTheme.CreateStyledButton("▶", false, 30);
            rv.PrimaryBtn.Width = 32;
            rv.PrimaryBtn.Padding = new Thickness(0);
            rv.PrimaryBtn.Margin = new Thickness(0, 0, 4, 0);
            rv.PrimaryBtn.Click += (s, e) => { e.Handled = true; TriggerPrimaryAction(FindItem(itemId)); };
            acts.Children.Add(rv.PrimaryBtn);

            var btnFolder = UiTheme.CreateStyledButton("📁", false, 30);
            btnFolder.Width = 32;
            btnFolder.Padding = new Thickness(0);
            btnFolder.Margin = new Thickness(0, 0, 4, 0);
            btnFolder.ToolTip = UiTheme.T("عرض في المجلد", "Show in folder");
            btnFolder.Click += (s, e) => { e.Handled = true; ShowInFolder(FindItem(itemId)); };
            acts.Children.Add(btnFolder);

            var btnDel = UiTheme.CreateStyledButton("🗑", false, 30);
            btnDel.Width = 32;
            btnDel.Padding = new Thickness(0);
            btnDel.ToolTip = UiTheme.T("حذف", "Delete");
            btnDel.Click += (s, e) => { e.Handled = true; PromptDeleteItem(FindItem(itemId)); };
            acts.Children.Add(btnDel);

            Grid.SetColumn(acts, 4);
            grid.Children.Add(acts);

            rv.Card.Child = grid;

            rv.Card.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2)
                {
                    TriggerPrimaryAction(FindItem(itemId));
                    return;
                }
                _selectedItemId = itemId;
                foreach (var kv in _rowViews)
                    kv.Value.Card.BorderBrush = (kv.Key == _selectedItemId) ? UiTheme.Current.Accent : UiTheme.Current.Stroke;
                RenderInspector(true);
            };

            rv.Card.MouseRightButtonUp += (s, e) =>
            {
                _selectedItemId = itemId;
                RenderInspector(true);
                ShowItemContextMenu(FindItem(itemId));
            };

            return rv;
        }

        private void UpdateRowVisual(RowVisualRefs rv, DownloadItem it)
        {
            var p = UiTheme.Current;
            rv.Card.BorderBrush = (it.Id == _selectedItemId) ? p.Accent : p.Stroke;

            string catId = FormatUtil.GetCategoryId(it);
            string ext = (Path.GetExtension(it.Name ?? "") ?? "").TrimStart('.');
            if (string.IsNullOrEmpty(ext)) ext = it.Kind == "torrent" ? "TOR" : it.Kind == "video" ? "MP4" : "FILE";

            rv.Icon.BaseColor = UiTheme.CategoryColor(catId);
            rv.Icon.ExtLabel = ext;
            rv.Icon.Status = it.Status;
            rv.Icon.FillPercent = it.ProgressPercent;
            rv.Icon.WavePhase = _wavePhase;
            rv.Icon.InvalidateVisual();

            rv.NameText.Text = it.Name;
            rv.NameText.ToolTip = it.Name;

            rv.QualText.Text = it.Kind == "video" ? (it.Format == "best" ? "Best" : it.Format.ToUpperInvariant())
                             : it.Kind == "torrent" ? "Torrent"
                             : (it.Connections + "x");

            if (it.Status == "downloading")
            {
                rv.StatBadge.Visibility = Visibility.Collapsed;
            }
            else
            {
                rv.StatBadge.Visibility = Visibility.Visible;
                rv.StatText.Text = it.Status == "completed" ? UiTheme.T("مكتمل", "Completed")
                                 : it.Status == "paused" ? UiTheme.T("متوقف", "Paused")
                                 : it.Status == "queued" ? UiTheme.T("في الطابور", "Queued")
                                 : UiTheme.T("فشل", "Failed");
                rv.StatText.Foreground = it.Status == "completed" ? p.OkBrush
                                       : it.Status == "error" ? p.DangerBrush
                                       : it.Status == "paused" ? p.WarnBrush : p.TextSecondary;
            }

            rv.ProgTrack.Visibility = it.Status == "completed" ? Visibility.Collapsed : Visibility.Visible;
            double trackW = rv.ProgTrack.ActualWidth > 10 ? rv.ProgTrack.ActualWidth : 380;
            rv.ProgFill.Width = Math.Max(0, trackW * (it.ProgressPercent / 100.0));

            // Metadata text
            if (it.Status == "downloading")
            {
                if (!string.IsNullOrEmpty(it.Stage)) rv.MetaText.Text = it.Stage;
                else if (it.Kind == "torrent")
                    rv.MetaText.Text = string.Format("{0} of {1}  ·  {2} peers ({3} seeds)  ·  ↑ {4}", FormatUtil.FmtSize(it.DoneBytes), FormatUtil.FmtSize(it.TotalSize), it.Peers, it.Seeds, FormatUtil.FmtSpeed(it.UploadSpeed));
                else
                    rv.MetaText.Text = string.Format("{0} of {1}  ·  {2}/{3} connections", FormatUtil.FmtSize(it.DoneBytes), FormatUtil.FmtSize(it.TotalSize), Math.Max(1, it.ActiveConnections), it.Connections);
            }
            else if (it.Status == "completed")
            {
                rv.MetaText.Text = FormatUtil.FmtSize(it.TotalSize);
            }
            else if (it.Status == "error")
            {
                rv.MetaText.Text = it.ErrorMessage ?? "Failed";
            }
            else if (it.Status == "queued")
            {
                rv.MetaText.Text = UiTheme.T("في انتظار الدور في الطابور", "Waiting in queue") + (it.QueuePos > 0 ? " #" + it.QueuePos : "");
            }
            else
            {
                rv.MetaText.Text = it.DoneBytes > 0 ? (FormatUtil.FmtSize(it.DoneBytes) + " / " + FormatUtil.FmtSize(it.TotalSize)) : UiTheme.T("متوقف مؤقتاً", "Paused");
            }

            rv.SpeedText.Text = (it.Status == "downloading" && string.IsNullOrEmpty(it.Stage)) ? FormatUtil.FmtSpeed(it.Speed) : "";
            rv.EtaText.Text = (it.Status == "downloading" && it.EtaSeconds >= 0) ? (FormatUtil.FmtEta(it.EtaSeconds) + " left") : "";

            double pct = it.ProgressPercent;
            rv.PctText.Text = (it.Status != "completed" && it.TotalSize > 0 && pct > 0)
                ? (pct < 10 ? pct.ToString("0.0") + "%" : ((int)pct) + "%")
                : "";

            rv.PrimaryBtn.Content = (it.Status == "downloading" || it.Status == "queued") ? "⏸"
                                  : it.Status == "completed" ? "↗" : "▶";
        }

        private void RenderInspector(bool rebuildStructure)
        {
            if (_activeWorkspace != "downloads" || _selectedItemId < 0)
            {
                _inspectorPanel.Visibility = Visibility.Collapsed;
                _activeSegMap = null;
                return;
            }
            DownloadItem it = FindItem(_selectedItemId);
            if (it == null)
            {
                _inspectorPanel.Visibility = Visibility.Collapsed;
                _activeSegMap = null;
                return;
            }

            _inspectorPanel.Visibility = Visibility.Visible;
            if (!rebuildStructure && _activeSegMap != null)
            {
                _activeSegMap.InvalidateVisual();
                return;
            }

            var p = UiTheme.Current;
            _inspectorContent.Children.Clear();

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var btnClose = UiTheme.CreateStyledButton("✕", false, 26);
            btnClose.Width = 28;
            btnClose.Padding = new Thickness(0);
            DockPanel.SetDock(btnClose, Dock.Right);
            btnClose.Click += (s, e) => { _selectedItemId = -1; RefreshView(); RenderInspector(true); };
            head.Children.Add(btnClose);
            head.Children.Add(new TextBlock { Text = UiTheme.T("تفاصيل الملف", "Download Details"), FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            _inspectorContent.Children.Add(head);

            _inspectorContent.Children.Add(new TextBlock { Text = it.Name, FontWeight = FontWeights.Bold, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });

            if (it.Kind == "file")
            {
                var segCard = MakeInspCard(UiTheme.T("⚡ خريطة الـ 64 اتصال المتوازية", "⚡ Live 64x Connection Map"));
                _activeSegMap = new SegmentMapControl { Item = it };
                ((StackPanel)segCard.Child).Children.Add(_activeSegMap);
                _inspectorContent.Children.Add(segCard);
            }

            var statsCard = MakeInspCard(UiTheme.T("📌 المعلومات الفنية", "📌 Technical Stats"));
            var stStack = (StackPanel)statsCard.Child;
            AddKvRow(stStack, UiTheme.T("الحجم الكلي:", "Total Size:"), FormatUtil.FmtSize(it.TotalSize));
            AddKvRow(stStack, UiTheme.T("تم تحميل:", "Downloaded:"), FormatUtil.FmtSize(it.Status == "completed" ? it.TotalSize : it.DoneBytes));
            AddKvRow(stStack, UiTheme.T("النسبة:", "Progress:"), it.ProgressPercent.ToString("0.0") + "%");
            AddKvRow(stStack, UiTheme.T("الاستكمال:", "Resume support:"), (it.Kind != "file" || it.Resumable) ? "Yes ✓" : "No");
            _inspectorContent.Children.Add(statsCard);

            // Multi-Hash Checksum Card
            if (it.Status == "completed" && !string.IsNullOrEmpty(it.FilePath) && File.Exists(it.FilePath))
            {
                var hashCard = MakeInspCard(UiTheme.T("🛡️ التحقق من سلامة الملف (MD5 / SHA-256)", "🛡️ Verify File Integrity"));
                var hs = (StackPanel)hashCard.Child;
                if (it.IsHashing)
                {
                    hs.Children.Add(new TextBlock { Text = UiTheme.T("⏳ جاري حساب البصمات الرقمية الأربع...", "⏳ Calculating MD5, SHA-1, SHA-256, SHA-512..."), Foreground = p.Accent });
                }
                else if (it.Hashes != null)
                {
                    hs.Children.Add(new TextBlock { Text = "SHA-256:", FontSize = 11, Foreground = p.TextSecondary });
                    var tbSha = UiTheme.CreateInput(); tbSha.IsReadOnly = true; tbSha.FontSize = 11; tbSha.Text = it.Hashes.Sha256; tbSha.Margin = new Thickness(0, 2, 0, 6);
                    hs.Children.Add(tbSha);

                    hs.Children.Add(new TextBlock { Text = "MD5:", FontSize = 11, Foreground = p.TextSecondary });
                    var tbMd5 = UiTheme.CreateInput(); tbMd5.IsReadOnly = true; tbMd5.FontSize = 11; tbMd5.Text = it.Hashes.Md5; tbMd5.Margin = new Thickness(0, 2, 0, 8);
                    hs.Children.Add(tbMd5);

                    var tbCmp = UiTheme.CreateInput();
                    var lblMatch = new TextBlock { FontWeight = FontWeights.Bold, FontSize = 12, Margin = new Thickness(0, 5, 0, 0) };
                    hs.Children.Add(new TextBlock { Text = UiTheme.T("الصق البصمة المنشورة بالموقع للمطابقة:", "Paste website checksum to compare:"), FontSize = 11, Foreground = p.TextSecondary, Margin = new Thickness(0, 0, 0, 3) });
                    tbCmp.TextChanged += (s, e) =>
                    {
                        string v = (tbCmp.Text ?? "").Trim().ToLowerInvariant();
                        if (string.IsNullOrEmpty(v)) { lblMatch.Text = ""; return; }
                        bool ok = (v == it.Hashes.Sha256 || v == it.Hashes.Md5 || v == it.Hashes.Sha1 || v == it.Hashes.Sha512);
                        lblMatch.Text = ok ? UiTheme.T("✓ متطابق تماماً! الملف سليم 100%", "✓ Match! File is intact") : UiTheme.T("✗ غير متطابق!", "✗ Checksum mismatch!");
                        lblMatch.Foreground = ok ? p.OkBrush : p.DangerBrush;
                    };
                    hs.Children.Add(tbCmp);
                    hs.Children.Add(lblMatch);
                }
                else
                {
                    var btnHash = UiTheme.CreateStyledButton(UiTheme.T("🛡️ حساب SHA-256 و MD5", "🛡️ Calculate SHA-256 & MD5"), false, 30);
                    btnHash.Click += (s, e) =>
                    {
                        StudioAndPowerTools.ComputeMultiHashesAsync(it, () => Dispatcher.BeginInvoke(new Action(() => RenderInspector(true))));
                    };
                    hs.Children.Add(btnHash);
                }
                _inspectorContent.Children.Add(hashCard);
            }

            // Source & Path Card
            var pathCard = MakeInspCard(UiTheme.T("💾 المسار والمصدر", "💾 Location & Source"));
            var ps = (StackPanel)pathCard.Child;
            ps.Children.Add(new TextBlock { Text = it.FilePath ?? it.SaveDir, FontSize = 11.5, Foreground = p.TextSecondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var actWrap = new WrapPanel();
            var bOpen = UiTheme.CreateStyledButton(UiTheme.T("فتح", "Open"), true, 30);
            bOpen.Margin = new Thickness(0, 0, 6, 6);
            bOpen.Click += (s, e) => TriggerPrimaryAction(it);
            var bFold = UiTheme.CreateStyledButton(UiTheme.T("المجلد", "Folder"), false, 30);
            bFold.Margin = new Thickness(0, 0, 6, 6);
            bFold.Click += (s, e) => ShowInFolder(it);
            var bCopy = UiTheme.CreateStyledButton(UiTheme.T("نسخ الرابط", "Copy URL"), false, 30);
            bCopy.Margin = new Thickness(0, 0, 6, 6);
            bCopy.Click += (s, e) => { try { if (!string.IsNullOrEmpty(it.Url)) Clipboard.SetText(it.Url); } catch { } };
            actWrap.Children.Add(bOpen);
            actWrap.Children.Add(bFold);
            actWrap.Children.Add(bCopy);
            ps.Children.Add(actWrap);
            _inspectorContent.Children.Add(pathCard);
        }

        private Border MakeInspCard(string heading)
        {
            var p = UiTheme.Current;
            var b = new Border
            {
                Background = p.CardBg,
                BorderBrush = p.Stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = heading, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = p.TextSecondary, Margin = new Thickness(0, 0, 0, 8) });
            b.Child = sp;
            return b;
        }

        private void AddKvRow(StackPanel host, string k, string v)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var valTxt = new TextBlock { Text = v, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(valTxt, Dock.Right);
            dp.Children.Add(valTxt);
            dp.Children.Add(new TextBlock { Text = k, Foreground = UiTheme.Current.TextSecondary });
            host.Children.Add(dp);
        }

        private void UpdateFooterAndChips()
        {
            int act = _items.FindAll(x => x.Status == "downloading").Count;
            int qd = _items.FindAll(x => x.Status == "queued").Count;
            int dn = _items.FindAll(x => x.Status == "completed").Count;

            _footActive.Text = string.Format(UiTheme.T("{0} جاري التحميل", "{0} downloading"), act);
            _footQueued.Text = string.Format(UiTheme.T("{0} في الطابور", "{0} queued"), qd);
            _footDone.Text = string.Format(UiTheme.T("{0} مكتمل", "{0} completed"), dn);
            _footSaveDir.Text = UiTheme.T("الحفظ في ", "Saving to ") + _settings.DefaultDir;

            _btnLimitChip.Content = _settings.SpeedLimitKb > 0
                ? ("⚡ " + FormatUtil.FmtSize(_settings.SpeedLimitKb * 1024L) + "/s")
                : UiTheme.T("⚡ بلا حد", "⚡ No limit");

            _btnDoneChip.Content = string.IsNullOrEmpty(_whenDone)
                ? UiTheme.T("⏻ عند الانتهاء", "⏻ When done")
                : ("⏻ " + _whenDone);
        }

        /* ==================== TIMERS, QUEUE & ACTIONS ==================== */
        private void OnUiTick(object sender, EventArgs e)
        {
            _wavePhase += 0.38;
            bool anyActive = false;
            foreach (var it in _items)
            {
                if (it.Status == "downloading") anyActive = true;
                RowVisualRefs rv;
                if (_rowViews.TryGetValue(it.Id, out rv))
                    UpdateRowVisual(rv, it);
            }
            if (anyActive && _activeSegMap != null) _activeSegMap.InvalidateVisual();
        }

        private void OnOneSecondTick(object sender, EventArgs e)
        {
            long totalDown = 0;
            long totalUp = 0;
            foreach (var it in _items)
            {
                if (it.Status == "downloading")
                {
                    totalDown += it.Speed;
                    totalUp += it.UploadSpeed;
                }
            }

            _lblLiveSpeed.Text = FormatUtil.FmtSpeed(totalDown);
            _lblLiveUp.Text = totalUp > 0 ? ("↑ " + FormatUtil.FmtSpeed(totalUp)) : "";
            _speedGraph.PushSample(totalDown);
            _lblPeakSpeed.Text = _speedGraph.PeakSpeed > 0 ? ("Peak " + FormatUtil.FmtSpeed(_speedGraph.PeakSpeed)) : "";
            if (_dropWidget != null) _dropWidget.UpdateSpeed(totalDown);

            // Scheduler check
            if (_settings.SchedulerEnabled)
            {
                string hhmm = DateTime.Now.ToString("HH:mm");
                if (hhmm == _settings.SchedulerStart && DateTime.Now.Second < 2) ResumeAll();
                else if (hhmm == _settings.SchedulerStop && DateTime.Now.Second < 2) PauseAll();
            }

            // Power countdown check
            if (_powerCountdown > 0)
            {
                _powerCountdown--;
                _powerBanner.Visibility = Visibility.Visible;
                _powerBannerText.Text = string.Format(
                    UiTheme.T("اكتملت كل التحميلات! سيتم تنفيذ ({0}) خلال {1} ثانية...", "All downloads finished. PC will {0} in {1}s..."),
                    _whenDone, _powerCountdown);
                if (_powerCountdown <= 0)
                {
                    string action = _whenDone;
                    _whenDone = "";
                    _powerBanner.Visibility = Visibility.Collapsed;
                    if (action == "shutdown") Process.Start("shutdown.exe", "/s /t 0");
                    else if (action == "sleep") Process.Start("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0");
                }
            }

            PumpQueue();
            if (_dirtyDb) SaveDbNow();
        }

        private long GetGlobalSpeedLimitBytes()
        {
            return _settings.SpeedLimitKb > 0 ? (_settings.SpeedLimitKb * 1024L) : 0L;
        }

        private void PumpQueue()
        {
            // Clean finished runners
            var doneKeys = new List<int>();
            foreach (var kv in _activeRunners)
            {
                DownloadItem di = FindItem(kv.Key);
                if (di == null || di.Status != "downloading") doneKeys.Add(kv.Key);
            }
            foreach (int k in doneKeys) _activeRunners.Remove(k);

            int activeCount = _items.FindAll(x => x.Status == "downloading").Count;
            var queued = _items.FindAll(x => x.Status == "queued");
            for (int i = 0; i < queued.Count; i++) queued[i].QueuePos = i + 1;

            int max = Math.Max(1, _settings.MaxConcurrent);
            int idx = 0;
            while (activeCount < max && idx < queued.Count)
            {
                StartItemNow(queued[idx++]);
                activeCount++;
            }

            // When Done check
            if (!string.IsNullOrEmpty(_whenDone) && _powerCountdown == 0 &&
                !_items.Exists(x => x.Status == "downloading" || x.Status == "queued") &&
                _items.Exists(x => x.Status == "completed"))
            {
                if (_whenDone == "exit") ExitCompletely();
                else _powerCountdown = 60;
            }
        }

        private void StartItemNow(DownloadItem it)
        {
            if (it == null || _activeRunners.ContainsKey(it.Id)) return;
            it.QueuePos = 0;

            Action<bool> cb = stateChanged =>
            {
                if (stateChanged)
                {
                    _dirtyDb = true;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (it.Status == "completed" && _settings.SoundEffects)
                            SystemSounds.Asterisk.Play();
                        RefreshView();
                        if (_selectedItemId == it.Id) RenderInspector(true);
                    }));
                }
            };

            if (it.Kind == "video")
            {
                var vr = new VideoDownloadRunner(it, GetGlobalSpeedLimitBytes, cb);
                _activeRunners[it.Id] = vr;
                vr.StartAsync();
            }
            else if (it.Kind == "torrent")
            {
                _activeRunners[it.Id] = "torrent";
                _torrentMgr.StartTorrentAsync(it, _settings.SeedTorrents, GetGlobalSpeedLimitBytes());
            }
            else
            {
                var hr = new HttpTurboDownloadTask(it, GetGlobalSpeedLimitBytes, cb);
                _activeRunners[it.Id] = hr;
                hr.StartAsync();
            }
        }

        private void PauseItem(DownloadItem it)
        {
            if (it == null) return;
            object runner;
            if (_activeRunners.TryGetValue(it.Id, out runner))
            {
                _activeRunners.Remove(it.Id);
                if (runner is HttpTurboDownloadTask) ((HttpTurboDownloadTask)runner).Pause();
                else if (runner is VideoDownloadRunner) ((VideoDownloadRunner)runner).Pause();
                else if (it.Kind == "torrent") _torrentMgr.PauseTorrent(it);
            }
            else
            {
                it.Status = "paused";
                it.Speed = 0;
            }
            _dirtyDb = true;
            RefreshView();
        }

        private void ResumeAll()
        {
            foreach (var it in _items)
            {
                if (it.Status == "paused" || it.Status == "error")
                {
                    it.ErrorMessage = "";
                    it.Status = "queued";
                }
            }
            _dirtyDb = true;
            PumpQueue();
            RefreshView();
        }

        private void PauseAll()
        {
            foreach (var it in _items.ToArray())
            {
                if (it.Status == "downloading" || it.Status == "queued")
                    PauseItem(it);
            }
        }

        private DownloadItem FindItem(int id)
        {
            return _items.Find(x => x.Id == id);
        }

        private void TriggerPrimaryAction(DownloadItem it)
        {
            if (it == null) return;
            if (it.Status == "downloading" || it.Status == "queued")
            {
                PauseItem(it);
            }
            else if (it.Status == "completed")
            {
                if (!string.IsNullOrEmpty(it.FilePath) && (File.Exists(it.FilePath) || Directory.Exists(it.FilePath)))
                {
                    try { Process.Start(new ProcessStartInfo { FileName = it.FilePath, UseShellExecute = true }); } catch { }
                }
                else ShowInFolder(it);
            }
            else
            {
                it.ErrorMessage = "";
                it.Status = "queued";
                PumpQueue();
                RefreshView();
            }
        }

        private void ShowInFolder(DownloadItem it)
        {
            if (it == null) return;
            string p = (!string.IsNullOrEmpty(it.FilePath) && File.Exists(it.FilePath)) ? it.FilePath : it.SaveDir;
            if (File.Exists(p)) Process.Start("explorer.exe", "/select,\"" + p + "\"");
            else if (Directory.Exists(p)) Process.Start("explorer.exe", "\"" + p + "\"");
        }

        private void PromptDeleteItem(DownloadItem it)
        {
            if (it == null) return;
            var res = MessageBox.Show(
                this,
                UiTheme.T("هل تريد حذف هذا التحميل من القائمة؟\n(اضغط Yes لحذفه مع إبقاء الملف على القرص، أو Cancel للإلغاء)",
                          "Remove \"" + it.Name + "\" from download list?"),
                "Mohamed Downloader",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;

            DeleteItemInternal(it, false);
        }

        private void DeleteItemInternal(DownloadItem it, bool deleteDiskFile)
        {
            object runner;
            if (_activeRunners.TryGetValue(it.Id, out runner))
            {
                _activeRunners.Remove(it.Id);
                if (runner is HttpTurboDownloadTask) ((HttpTurboDownloadTask)runner).Cancel(true);
                else if (runner is VideoDownloadRunner) ((VideoDownloadRunner)runner).Cancel();
                else if (it.Kind == "torrent") _torrentMgr.RemoveTorrent(it);
            }
            if (deleteDiskFile && !string.IsNullOrEmpty(it.FilePath) && File.Exists(it.FilePath))
            {
                try { File.Delete(it.FilePath); } catch { }
            }
            _items.Remove(it);
            _rowViews.Remove(it.Id);
            if (_selectedItemId == it.Id) _selectedItemId = -1;
            _dirtyDb = true;
            RefreshView();
            RenderInspector(true);
        }

        private void ShowItemContextMenu(DownloadItem it)
        {
            if (it == null) return;
            var cm = new ContextMenu();
            AddMenuItem(cm, UiTheme.T("↗ فتح الملف", "↗ Open"), it.Status == "completed", () => TriggerPrimaryAction(it));
            AddMenuItem(cm, UiTheme.T("📁 عرض في المجلد", "📁 Show in folder"), true, () => ShowInFolder(it));
            cm.Items.Add(new Separator());
            AddMenuItem(cm, UiTheme.T("⚡ بدء الآن (تجاوز الطابور)", "⚡ Start now (skip queue)"), it.Status != "downloading" && it.Status != "completed", () => StartItemNow(it));
            AddMenuItem(cm, UiTheme.T("▶ استئناف", "▶ Resume"), it.Status == "paused" || it.Status == "error", () => { it.Status = "queued"; PumpQueue(); RefreshView(); });
            AddMenuItem(cm, UiTheme.T("⏸ إيقاف مؤقت", "⏸ Pause"), it.Status == "downloading" || it.Status == "queued", () => PauseItem(it));
            AddMenuItem(cm, UiTheme.T("🔄 إعادة التحميل من الصفر", "🔄 Restart from beginning"), true, () =>
            {
                PauseItem(it);
                it.DoneBytes = 0;
                it.Segments.Clear();
                it.Status = "queued";
                PumpQueue();
                RefreshView();
            });
            cm.Items.Add(new Separator());
            AddMenuItem(cm, UiTheme.T("🔗 نسخ الرابط", "🔗 Copy link"), !string.IsNullOrEmpty(it.Url), () => Clipboard.SetText(it.Url));
            AddMenuItem(cm, UiTheme.T("🛡️ فحص البصمة (SHA-256 / MD5)", "🛡️ Verify SHA-256 / MD5"), it.Status == "completed", () =>
            {
                StudioAndPowerTools.ComputeMultiHashesAsync(it, () => Dispatcher.BeginInvoke(new Action(() => RenderInspector(true))));
            });
            cm.Items.Add(new Separator());
            AddMenuItem(cm, UiTheme.T("🗑 حذف من القائمة", "🗑 Remove from list"), true, () => DeleteItemInternal(it, false));
            AddMenuItem(cm, UiTheme.T("🔥 حذف من القائمة ومن القرص نهائياً", "🔥 Delete from list & disk"), true, () =>
            {
                if (MessageBox.Show(this, UiTheme.T("تأكيد حذف الملف من القرص نهائياً؟", "Permanently delete file from disk?"), "Confirm", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    DeleteItemInternal(it, true);
            });
            cm.IsOpen = true;
        }

        private void AddMenuItem(ContextMenu cm, string header, bool enabled, Action action)
        {
            var mi = new MenuItem { Header = header, IsEnabled = enabled };
            mi.Click += (s, e) => action();
            cm.Items.Add(mi);
        }

        private void ShowSpeedLimitMenu(object sender, RoutedEventArgs e)
        {
            var cm = new ContextMenu();
            int[] limits = new[] { 0, 256, 512, 1024, 2048, 5120, 10240 };
            foreach (int kb in limits)
            {
                int val = kb;
                string label = val == 0 ? UiTheme.T("بلا حد (سرعة قصوى)", "No limit") : (FormatUtil.FmtSize(val * 1024L) + "/s");
                AddMenuItem(cm, label + (_settings.SpeedLimitKb == val ? "  ✓" : ""), true, () =>
                {
                    _settings.SpeedLimitKb = val;
                    SaveSettings();
                    UpdateFooterAndChips();
                });
            }
            cm.IsOpen = true;
        }

        private void ShowWhenDoneMenu(object sender, RoutedEventArgs e)
        {
            var cm = new ContextMenu();
            var opts = new[]
            {
                new KeyValuePair<string, string>("", UiTheme.T("لا تفعل شيئاً", "Do nothing")),
                new KeyValuePair<string, string>("exit", UiTheme.T("إغلاق البرنامج", "Exit the app")),
                new KeyValuePair<string, string>("sleep", UiTheme.T("وضع السكون (Sleep)", "Sleep")),
                new KeyValuePair<string, string>("shutdown", UiTheme.T("إيقاف تشغيل الكمبيوتر", "Shut down PC"))
            };
            foreach (var kv in opts)
            {
                string k = kv.Key;
                AddMenuItem(cm, kv.Value + (_whenDone == k ? "  ✓" : ""), true, () =>
                {
                    _whenDone = k;
                    UpdateFooterAndChips();
                });
            }
            cm.IsOpen = true;
        }

        private void ShowSortMenu(object sender, RoutedEventArgs e)
        {
            var cm = new ContextMenu();
            var sorts = new[]
            {
                new KeyValuePair<string, string>("newest", UiTheme.T("الأحدث أولاً", "Newest first")),
                new KeyValuePair<string, string>("oldest", UiTheme.T("الأقدم أولاً", "Oldest first")),
                new KeyValuePair<string, string>("name", UiTheme.T("الاسم", "Name")),
                new KeyValuePair<string, string>("size", UiTheme.T("الحجم", "Size")),
                new KeyValuePair<string, string>("progress", UiTheme.T("نسبة التقدم", "Progress"))
            };
            foreach (var kv in sorts)
            {
                string k = kv.Key;
                AddMenuItem(cm, kv.Value + (_settings.SortBy == k ? "  ✓" : ""), true, () =>
                {
                    _settings.SortBy = k;
                    SaveSettings();
                    RefreshView();
                });
            }
            cm.IsOpen = true;
        }

        private void ToggleDropWidget(object sender, RoutedEventArgs e)
        {
            if (_dropWidget == null)
            {
                _dropWidget = new FloatingDropWidget((url, tor) => OpenAddDialog(url, tor), RestoreFromTray);
                _dropWidget.Show();
            }
            else if (_dropWidget.IsVisible) _dropWidget.Hide();
            else _dropWidget.Show();
        }

        private void OpenAddDialog(string urls, string torrentPath, Dictionary<string, string> headers = null, string filename = "")
        {
            RestoreFromTray();
            var dlg = new NewDownloadDialog(this, _settings, urls, torrentPath, headers, filename);
            if (dlg.ShowDialog() == true && dlg.CreatedItems.Count > 0)
            {
                foreach (var di in dlg.CreatedItems)
                {
                    di.Id = _nextId++;
                    _items.Insert(0, di);
                }
                _activeWorkspace = "downloads";
                _activeFilter = "all";
                _activeCategory = null;
                _dirtyDb = true;
                if (dlg.StartImmediately) PumpQueue();
                RefreshView();
            }
        }

        private void OpenSettings(int tabIndex)
        {
            var dlg = new SettingsDialog(this, _settings, () =>
            {
                SaveSettings();
                RebuildEntireShell();
            }, tabIndex);
            dlg.ShowDialog();
        }

        /* ==================== IPC, CLIPBOARD, KEYS & DRAG-DROP ==================== */
        private void ProcessStartupArgs(string[] args)
        {
            if (args == null) return;
            foreach (string a in args)
            {
                if (string.IsNullOrWhiteSpace(a) || a.StartsWith("--")) continue;
                if (a.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
                {
                    OpenAddDialog(a, "");
                    return;
                }
                if (a.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(a))
                {
                    OpenAddDialog("", a);
                    return;
                }
            }
        }

        private void HandleIncomingIpcJson(string json)
        {
            try
            {
                var js = FormatUtil.CreateJson();
                var d = js.Deserialize<Dictionary<string, object>>(json);
                if (d == null) return;

                string type = d.ContainsKey("type") ? Convert.ToString(d["type"]) : "add";
                if (type == "open")
                {
                    RestoreFromTray();
                    return;
                }
                if (type == "torrentFile" && d.ContainsKey("path"))
                {
                    OpenAddDialog("", Convert.ToString(d["path"]));
                    return;
                }

                var hdrs = new Dictionary<string, string>();
                if (d.ContainsKey("cookies") && !string.IsNullOrEmpty(Convert.ToString(d["cookies"])))
                    hdrs["Cookie"] = Convert.ToString(d["cookies"]);
                if (d.ContainsKey("referrer") && !string.IsNullOrEmpty(Convert.ToString(d["referrer"])))
                    hdrs["Referer"] = Convert.ToString(d["referrer"]);
                if (d.ContainsKey("userAgent") && !string.IsNullOrEmpty(Convert.ToString(d["userAgent"])))
                    hdrs["User-Agent"] = Convert.ToString(d["userAgent"]);

                string fn = d.ContainsKey("filename") ? Convert.ToString(d["filename"]) : "";
                string singleUrl = d.ContainsKey("url") ? Convert.ToString(d["url"]) : "";
                if (type == "capture" && _settings.AutoStartCapture && !string.IsNullOrEmpty(singleUrl))
                {
                    string kind = singleUrl.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) || singleUrl.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase)
                        ? "torrent"
                        : VideoEngine.IsVideoUrl(singleUrl) ? "video" : "file";
                    string itemName = !string.IsNullOrEmpty(fn) ? fn : Path.GetFileName(singleUrl.Split('?')[0]);
                    if (string.IsNullOrEmpty(itemName)) itemName = "download.bin";
                    var di = new DownloadItem
                    {
                        Id = _nextId++,
                        Url = singleUrl,
                        Kind = kind,
                        Name = FormatUtil.SanitizeFileName(itemName),
                        CustomName = fn,
                        SaveDir = _settings.CategoryFolders
                            ? Path.Combine(_settings.DefaultDir, FormatUtil.GetCategoryFolderName(kind))
                            : _settings.DefaultDir,
                        Connections = _settings.DefaultConnections,
                        AddedUnixMs = FormatUtil.NowMs(),
                        Status = "queued",
                        Headers = hdrs
                    };
                    _items.Insert(0, di);
                    _dirtyDb = true;
                    PumpQueue();
                    RefreshView();
                    _trayIcon.ShowBalloonTip(2000, "Mohamed Downloader", "Downloading from browser: " + di.Name, System.Windows.Forms.ToolTipIcon.Info);
                    return;
                }
                if (d.ContainsKey("urls") && d["urls"] is System.Collections.ArrayList)
                {
                    var list = new List<string>();
                    foreach (object u in (System.Collections.ArrayList)d["urls"]) list.Add(Convert.ToString(u));
                    OpenAddDialog(string.Join("\n", list.ToArray()), "", hdrs, fn);
                }
                else if (!string.IsNullOrEmpty(singleUrl))
                {
                    OpenAddDialog(singleUrl, "", hdrs, fn);
                }
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_CLIPBOARDUPDATE && _settings.ClipboardMonitor)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string t = (Clipboard.GetText() ?? "").Trim();
                        if (t.Length > 10 && t.Length < 2048 && t != _lastClipboard && ClipboardLinkRegex.IsMatch(t))
                        {
                            _lastClipboard = t;
                            _trayIcon.ShowBalloonTip(2500, "Mohamed Downloader", UiTheme.T("تم رصد رابط تحميل في الحافظة!", "Download link detected in clipboard!"), System.Windows.Forms.ToolTipIcon.Info);
                            OpenAddDialog(t, "");
                        }
                    }
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        private void OnMainKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N)
            {
                e.Handled = true;
                OpenAddDialog("", "");
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
            {
                e.Handled = true;
                _txtSearch.Focus();
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.V && !(Keyboard.FocusedElement is TextBox))
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string t = (Clipboard.GetText() ?? "").Trim();
                        if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                            t.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
                        {
                            e.Handled = true;
                            _lastClipboard = t;
                            OpenAddDialog(t, "");
                        }
                    }
                }
                catch { }
            }
            else if (e.Key == Key.Delete && _selectedItemId >= 0 && !(Keyboard.FocusedElement is TextBox))
            {
                PromptDeleteItem(FindItem(_selectedItemId));
            }
        }

        private void OnMainWindowDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0 && files[0].EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))
                {
                    OpenAddDialog("", files[0]);
                    return;
                }
            }
            if (e.Data.GetDataPresent(DataFormats.Text))
            {
                string txt = (e.Data.GetData(DataFormats.Text) as string ?? "").Trim();
                if (!string.IsNullOrEmpty(txt)) OpenAddDialog(txt, "");
            }
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // 1. If launched by Chrome/Edge/Brave Extension via Native Messaging (stdio) -> handle with ZERO GUI & ZERO localhost!
            if (NativeMessagingAndIpc.IsBrowserNativeMessagingInvocation(args))
            {
                NativeMessagingAndIpc.RunStdioNativeMessagingLoop();
                return;
            }

            // 2. Single-Instance Mutex check
            bool createdNew;
            using (new Mutex(true, "MohamedDownloader_NativeApp_Mutex_v2", out createdNew))
            {
                if (!createdNew)
                {
                    // Forward CLI args (magnet:? or .torrent or wakeup) to the running native instance over Named Pipe!
                    var js = FormatUtil.CreateJson();
                    if (args != null && args.Length > 0)
                    {
                        foreach (string a in args)
                        {
                            if (a.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
                            {
                                NativeMessagingAndIpc.SendToRunningGui(js.Serialize(new Dictionary<string, object> { { "type", "add" }, { "url", a } }), false);
                                return;
                            }
                            if (a.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(a))
                            {
                                NativeMessagingAndIpc.SendToRunningGui(js.Serialize(new Dictionary<string, object> { { "type", "torrentFile" }, { "path", a } }), false);
                                return;
                            }
                        }
                    }
                    NativeMessagingAndIpc.SendToRunningGui("{\"type\":\"open\"}", false);
                    return;
                }

                bool startMin = args != null && Array.Exists(args, x => x == "--minimized" || x == "--tray-wakeup");
                var app = new Application();
                app.DispatcherUnhandledException += (s, ex) =>
                {
                    try { File.AppendAllText(Path.Combine(AppPaths.DataDir, "crash.log"), DateTime.Now + " " + ex.Exception + "\r\n"); } catch { }
                    ex.Handled = true;
                };
                var win = new MainWindow(startMin, args);
                app.Run(win);
            }
        }
    }
}
