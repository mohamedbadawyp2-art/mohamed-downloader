using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MohamedDownloader
{
    public class NewDownloadDialog : Window
    {
        public List<DownloadItem> CreatedItems { get; private set; }
        public bool StartImmediately { get; private set; }

        private readonly AppSettings _settings;
        private TextBox _txtUrls;
        private TextBox _txtName;
        private TextBox _txtDir;
        private Slider _sliderConns;
        private TextBlock _lblConns;
        private CheckBox _chkStart;
        private Border _previewHost;
        private StackPanel _fileOptsPanel;
        private TextBlock _lblErr;

        private DispatcherTimer _debounce;
        private int _analyzeSeq;
        private AnalyzeResult _analyzed;
        private string _torrentBase64 = "";
        private Dictionary<string, string> _headers;
        private string _selectedFormat = "best";
        private bool _embedSubs;
        private bool _sponsorBlock;
        private string _trimStart = "";
        private string _trimEnd = "";

        public NewDownloadDialog(Window owner, AppSettings settings, string initialUrls = "", string torrentFilePath = "", Dictionary<string, string> headers = null, string suggestedName = "")
        {
            Owner = owner;
            _settings = settings;
            _headers = headers;
            _sponsorBlock = settings.SponsorBlockDefault;
            CreatedItems = new List<DownloadItem>();

            Title = UiTheme.T("تحميل جديد - Mohamed Downloader", "New Download - Mohamed Downloader");
            Width = 620;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = UiTheme.Current.Bg;
            Foreground = UiTheme.Current.TextPrimary;
            FlowDirection = UiTheme.Lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UiTheme.ApplyChromelessWindow(this);

            BuildUi(initialUrls, suggestedName);

            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _debounce.Tick += (s, e) => { _debounce.Stop(); TriggerAnalyze(); };

            if (!string.IsNullOrEmpty(torrentFilePath) && File.Exists(torrentFilePath))
            {
                LoadTorrentFile(torrentFilePath);
            }
            else if (!string.IsNullOrWhiteSpace(initialUrls))
            {
                TriggerAnalyze();
            }
        }

        private void BuildUi(string initialUrls, string suggestedName)
        {
            var outer = new Border
            {
                Background = UiTheme.Current.Bg,
                BorderBrush = UiTheme.Current.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(20)
            };

            var root = new StackPanel();

            // Header
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var title = new TextBlock
            {
                Text = UiTheme.T("➕ إضافة تحميل جديد", "➕ New Download"),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            head.Children.Add(title);
            var closeBtn = UiTheme.CreateStyledButton("✕", false, 30);
            closeBtn.Width = 32;
            closeBtn.Padding = new Thickness(0);
            closeBtn.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(closeBtn, Dock.Right);
            closeBtn.Click += (s, e) => DialogResult = false;
            head.Children.Insert(0, closeBtn);
            head.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            root.Children.Add(head);

            // URL Input
            root.Children.Add(new TextBlock
            {
                Text = UiTheme.T("الرابط (ملف مباشر، يوتيوب و1800+ موقع، Magnet، أو نمط جماعي [01-20]):", "Link (HTTP/HTTPS, YouTube & 1,800+ sites, Magnet, or [01-20] batch):"),
                Foreground = UiTheme.Current.TextSecondary,
                Margin = new Thickness(0, 0, 0, 6)
            });

            _txtUrls = UiTheme.CreateInput();
            _txtUrls.AcceptsReturn = true;
            _txtUrls.Height = 68;
            _txtUrls.TextWrapping = TextWrapping.Wrap;
            _txtUrls.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _txtUrls.Text = initialUrls ?? "";
            _txtUrls.TextChanged += (s, e) => { _torrentBase64 = ""; _debounce.Stop(); _debounce.Start(); };
            root.Children.Add(_txtUrls);

            var pickTorRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 12) };
            var btnTor = UiTheme.CreateStyledButton(UiTheme.T("🧲 فتح ملف .torrent من الجهاز", "🧲 Open .torrent file"), false, 30);
            btnTor.Click += (s, e) =>
            {
                var ofd = new OpenFileDialog { Filter = "Torrent files (*.torrent)|*.torrent|All files (*.*)|*.*" };
                if (ofd.ShowDialog(this) == true) LoadTorrentFile(ofd.FileName);
            };
            pickTorRow.Children.Add(btnTor);
            root.Children.Add(pickTorRow);

            // Dynamic Smart Preview Host
            _previewHost = new Border
            {
                Background = UiTheme.Current.CardBg,
                BorderBrush = UiTheme.Current.Stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 12),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_previewHost);

            // File Options (Custom Name + Connections 1..64)
            _fileOptsPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var gridOpts = new Grid();
            gridOpts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            gridOpts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            gridOpts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftStack = new StackPanel();
            leftStack.Children.Add(new TextBlock { Text = UiTheme.T("اسم الملف (اختياري):", "File name (optional):"), Foreground = UiTheme.Current.TextSecondary, Margin = new Thickness(0, 0, 0, 5) });
            _txtName = UiTheme.CreateInput();
            _txtName.Text = suggestedName ?? "";
            leftStack.Children.Add(_txtName);
            Grid.SetColumn(leftStack, 0);
            gridOpts.Children.Add(leftStack);

            var rightStack = new StackPanel();
            _lblConns = new TextBlock
            {
                Text = string.Format(UiTheme.T("عدد الاتصالات المتوازية: {0}x", "Parallel connections: {0}x"), _settings.DefaultConnections),
                Foreground = UiTheme.Current.Accent,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            rightStack.Children.Add(_lblConns);
            _sliderConns = new Slider { Minimum = 1, Maximum = 64, Value = _settings.DefaultConnections, TickFrequency = 1, IsSnapToTickEnabled = true };
            _sliderConns.ValueChanged += (s, e) =>
            {
                if (_lblConns != null)
                    _lblConns.Text = string.Format(UiTheme.T("عدد الاتصالات المتوازية: {0}x", "Parallel connections: {0}x"), (int)_sliderConns.Value);
            };
            rightStack.Children.Add(_sliderConns);
            Grid.SetColumn(rightStack, 2);
            gridOpts.Children.Add(rightStack);

            _fileOptsPanel.Children.Add(gridOpts);
            root.Children.Add(_fileOptsPanel);

            // Save Folder
            root.Children.Add(new TextBlock { Text = UiTheme.T("مجلد الحفظ:", "Save to folder:"), Foreground = UiTheme.Current.TextSecondary, Margin = new Thickness(0, 0, 0, 5) });
            var dirRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnBrowse = UiTheme.CreateStyledButton(UiTheme.T("📂 استعراض", "📂 Browse"), false, 34);
            DockPanel.SetDock(btnBrowse, Dock.Right);
            btnBrowse.Margin = new Thickness(8, 0, 0, 0);
            btnBrowse.Click += (s, e) =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = _txtDir.Text })
                {
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) _txtDir.Text = fbd.SelectedPath;
                }
            };
            dirRow.Children.Add(btnBrowse);
            _txtDir = UiTheme.CreateInput();
            _txtDir.Text = _settings.DefaultDir;
            dirRow.Children.Add(_txtDir);
            root.Children.Add(dirRow);

            _chkStart = new CheckBox
            {
                Content = UiTheme.T("بدء التحميل فوراً", "Start download immediately"),
                IsChecked = true,
                Foreground = UiTheme.Current.TextPrimary,
                Margin = new Thickness(0, 2, 0, 8)
            };
            root.Children.Add(_chkStart);

            _lblErr = new TextBlock { Foreground = UiTheme.Current.DangerBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            root.Children.Add(_lblErr);

            // Footer buttons
            var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var btnCancel = UiTheme.CreateStyledButton(UiTheme.T("إلغاء", "Cancel"), false, 36);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => DialogResult = false;
            var btnGo = UiTheme.CreateStyledButton(UiTheme.T("⬇ بدء التحميل الآن", "⬇ Download Now"), true, 36);
            btnGo.Click += OnConfirmClick;
            foot.Children.Add(btnCancel);
            foot.Children.Add(btnGo);
            root.Children.Add(foot);

            outer.Child = root;
            Content = outer;
            Loaded += (s, e) => { _txtUrls.Focus(); _txtUrls.SelectAll(); };
        }

        private void LoadTorrentFile(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                _torrentBase64 = Convert.ToBase64String(bytes);
                _analyzed = BencodeParser.ParseTorrentBytes(bytes);
                _txtUrls.Text = "";
                RenderPreview(_analyzed);
            }
            catch (Exception ex)
            {
                _lblErr.Text = ex.Message;
            }
        }

        private List<string> ParseInputLinks()
        {
            var res = new List<string>();
            string[] tokens = (_txtUrls.Text ?? "").Split(new[] { '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string t in tokens)
            {
                if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    t.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string exp in StudioAndPowerTools.ExpandWildcard(t.Trim()))
                        res.Add(exp);
                }
            }
            return res;
        }

        private void TriggerAnalyze()
        {
            if (!string.IsNullOrEmpty(_torrentBase64)) return;
            List<string> links = ParseInputLinks();
            if (links.Count == 0)
            {
                _previewHost.Visibility = Visibility.Collapsed;
                return;
            }
            if (links.Count > 1)
            {
                _analyzed = null;
                _fileOptsPanel.Visibility = Visibility.Visible;
                _previewHost.Visibility = Visibility.Visible;
                _previewHost.Child = new TextBlock
                {
                    Text = string.Format(UiTheme.T("📦 تم اكتشاف {0} رابط — سيتم تحميلهم جميعاً دفعة واحدة!", "📦 {0} links ready for batch download!"), links.Count),
                    FontWeight = FontWeights.Bold,
                    Foreground = UiTheme.Current.Accent
                };
                return;
            }

            string url = links[0];
            int mySeq = ++_analyzeSeq;
            _previewHost.Visibility = Visibility.Visible;
            _previewHost.Child = new TextBlock
            {
                Text = UiTheme.T("⏳ جاري فحص الرابط واستخراج الجودات والبيانات...", "⏳ Checking link & extracting formats..."),
                Foreground = UiTheme.Current.TextSecondary
            };

            string cookies = _settings.CookiesBrowser;
            var hdrs = _headers;

            Task.Run(() =>
            {
                AnalyzeResult r = null;
                string err = "";
                try
                {
                    if (url.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) || url.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))
                    {
                        r = new AnalyzeResult { Url = url, Kind = "torrent", Name = ExtractMagnetName(url), Title = ExtractMagnetName(url) };
                    }
                    else if (VideoEngine.IsVideoUrl(url))
                    {
                        r = VideoEngine.Analyze(url, cookies);
                    }
                    else
                    {
                        ProbeInfo p = HttpTurboDownloadTask.ProbeUrl(url, hdrs);
                        if (p.IsHtmlPage)
                        {
                            try { r = VideoEngine.Analyze(url, cookies); }
                            catch { r = new AnalyzeResult { Url = url, Kind = "page", Error = UiTheme.T("هذا الرابط لصفحة ويب كاملة وليس ملفاً مباشراً. استخدم تبويب صائد الروابط لاستخراج ملفاتها!", "This URL is a web page, not a direct file. Use Site Spider tab to grab its links!") }; }
                        }
                        else
                        {
                            r = new AnalyzeResult { Url = url, Kind = "file", Name = p.FileName, Size = p.Size, Resumable = p.Resumable };
                        }
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                Dispatcher.Invoke(() =>
                {
                    if (mySeq != _analyzeSeq) return;
                    if (!string.IsNullOrEmpty(err))
                    {
                        _previewHost.Child = new TextBlock { Text = "⚠️ " + err, Foreground = UiTheme.Current.DangerBrush, TextWrapping = TextWrapping.Wrap };
                        return;
                    }
                    _analyzed = r;
                    RenderPreview(r);
                });
            });
        }

        private static string ExtractMagnetName(string url)
        {
            try
            {
                int q = url.IndexOf('?');
                if (q >= 0)
                {
                    foreach (string part in url.Substring(q + 1).Split('&'))
                    {
                        if (part.StartsWith("dn=", StringComparison.OrdinalIgnoreCase))
                            return Uri.UnescapeDataString(part.Substring(3).Replace('+', ' '));
                    }
                }
            }
            catch { }
            return "Magnet Torrent";
        }

        private void RenderPreview(AnalyzeResult r)
        {
            if (r == null) return;
            _previewHost.Visibility = Visibility.Visible;

            if (r.Kind == "video")
            {
                _fileOptsPanel.Visibility = Visibility.Collapsed;
                var sp = new StackPanel();

                var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                if (!string.IsNullOrEmpty(r.ThumbUrl) && r.ThumbUrl.StartsWith("http"))
                {
                    try
                    {
                        var img = new Image
                        {
                            Width = 104,
                            Height = 60,
                            Stretch = Stretch.UniformToFill,
                            Margin = new Thickness(0, 0, 12, 0),
                            Source = new BitmapImage(new Uri(r.ThumbUrl))
                        };
                        DockPanel.SetDock(img, Dock.Left);
                        topRow.Children.Add(img);
                    }
                    catch { }
                }
                var metaStack = new StackPanel();
                metaStack.Children.Add(new TextBlock { Text = r.Title ?? "Video", FontWeight = FontWeights.Bold, FontSize = 14, TextWrapping = TextWrapping.Wrap });
                string sub = string.Join(" · ", new List<string>
                {
                    r.Site, r.Uploader,
                    r.Duration > 0 ? FormatUtil.FmtDuration(r.Duration) : "",
                    r.Size > 0 ? "≈ " + FormatUtil.FmtSize(r.Size) : ""
                }.FindAll(s => !string.IsNullOrEmpty(s)).ToArray());
                metaStack.Children.Add(new TextBlock { Text = sub, Foreground = UiTheme.Current.TextSecondary, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) });
                topRow.Children.Add(metaStack);
                sp.Children.Add(topRow);

                // Quality Pills
                var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                var formats = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>("best", UiTheme.T("🏆 أفضل جودة", "🏆 Best"))
                };
                foreach (int h in new[] { 4320, 2160, 1440, 1080, 720, 480, 360 })
                {
                    if (r.Heights.Count == 0 || r.Heights.Exists(x => x >= h))
                        formats.Add(new KeyValuePair<string, string>(h.ToString(), h == 4320 ? "8K" : h == 2160 ? "4K" : h == 1440 ? "2K" : h + "p"));
                }
                formats.Add(new KeyValuePair<string, string>("audio-mp3", "🎵 MP3 320k"));
                formats.Add(new KeyValuePair<string, string>("audio-flac", "💎 FLAC"));
                formats.Add(new KeyValuePair<string, string>("audio-m4a", "🎧 M4A"));

                var pillButtons = new List<Button>();
                foreach (var kv in formats)
                {
                    string fKey = kv.Key;
                    var b = UiTheme.CreateStyledButton(kv.Value, _selectedFormat == fKey, 28);
                    b.Margin = new Thickness(0, 0, 6, 6);
                    b.Click += (s, e) =>
                    {
                        _selectedFormat = fKey;
                        foreach (var pb in pillButtons) UiTheme.StyleButton(pb, pb == b);
                    };
                    pillButtons.Add(b);
                    wrap.Children.Add(b);
                }
                sp.Children.Add(wrap);

                // Clip Trimmer Row!
                var trimGrid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
                trimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                trimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                trimGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var tsStack = new StackPanel();
                tsStack.Children.Add(new TextBlock { Text = UiTheme.T("✂️ قص من الدقيقة (مثال 00:01:10):", "✂️ Trim Start (e.g. 00:01:10):"), FontSize = 11.5, Foreground = UiTheme.Current.TextSecondary });
                var tbTs = UiTheme.CreateInput();
                tbTs.TextChanged += (s, e) => _trimStart = tbTs.Text.Trim();
                tsStack.Children.Add(tbTs);
                Grid.SetColumn(tsStack, 0);
                trimGrid.Children.Add(tsStack);

                var teStack = new StackPanel();
                teStack.Children.Add(new TextBlock { Text = UiTheme.T("✂️ إلى الدقيقة (مثال 00:03:30):", "✂️ Trim End (e.g. 00:03:30):"), FontSize = 11.5, Foreground = UiTheme.Current.TextSecondary });
                var tbTe = UiTheme.CreateInput();
                tbTe.TextChanged += (s, e) => _trimEnd = tbTe.Text.Trim();
                teStack.Children.Add(tbTe);
                Grid.SetColumn(teStack, 2);
                trimGrid.Children.Add(teStack);
                sp.Children.Add(trimGrid);

                // SponsorBlock & Subtitles
                var chkRow = new WrapPanel();
                var chkSb = new CheckBox { Content = UiTheme.T("🚫 حذف إعلانات يوتيوب (SponsorBlock)", "🚫 Remove Sponsors (SponsorBlock)"), IsChecked = _sponsorBlock, Foreground = UiTheme.Current.TextPrimary, Margin = new Thickness(0, 0, 16, 4) };
                chkSb.Checked += (s, e) => _sponsorBlock = true;
                chkSb.Unchecked += (s, e) => _sponsorBlock = false;
                var chkSub = new CheckBox { Content = UiTheme.T("💬 دمج الترجمة (عربي + إنجليزي)", "💬 Embed Subtitles (AR + EN)"), IsChecked = _embedSubs, Foreground = UiTheme.Current.TextPrimary };
                chkSub.Checked += (s, e) => _embedSubs = true;
                chkSub.Unchecked += (s, e) => _embedSubs = false;
                chkRow.Children.Add(chkSb);
                chkRow.Children.Add(chkSub);
                sp.Children.Add(chkRow);

                _previewHost.Child = sp;
            }
            else if (r.Kind == "torrent")
            {
                _fileOptsPanel.Visibility = Visibility.Collapsed;
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = "🧲 " + (r.Name ?? "Torrent"), FontWeight = FontWeights.Bold, FontSize = 14 });
                sp.Children.Add(new TextBlock
                {
                    Text = (r.Size > 0 ? FormatUtil.FmtSize(r.Size) : UiTheme.T("يظهر الحجم عند الاتصال بالأقران", "Size shown upon connecting")) +
                           (!string.IsNullOrEmpty(r.InfoHash) ? " · Hash: " + r.InfoHash.Substring(0, Math.Min(12, r.InfoHash.Length)) + "…" : ""),
                    Foreground = UiTheme.Current.TextSecondary,
                    FontSize = 12,
                    Margin = new Thickness(0, 3, 0, 6)
                });

                if (r.TorrentFiles.Count > 1)
                {
                    var listScroll = new ScrollViewer { MaxHeight = 140, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                    var flStack = new StackPanel();
                    foreach (var tf in r.TorrentFiles)
                    {
                        TorrentFileEntry entry = tf;
                        var cb = new CheckBox
                        {
                            Content = entry.Path + "  (" + FormatUtil.FmtSize(entry.Size) + ")",
                            IsChecked = entry.Selected,
                            Foreground = UiTheme.Current.TextPrimary,
                            Margin = new Thickness(0, 2, 0, 2)
                        };
                        cb.Checked += (s, e) => entry.Selected = true;
                        cb.Unchecked += (s, e) => entry.Selected = false;
                        flStack.Children.Add(cb);
                    }
                    listScroll.Content = flStack;
                    sp.Children.Add(listScroll);
                }
                _previewHost.Child = sp;
            }
            else if (r.Kind == "page")
            {
                _previewHost.Child = new TextBlock { Text = "⚠️ " + r.Error, Foreground = UiTheme.Current.WarnBrush, TextWrapping = TextWrapping.Wrap };
            }
            else
            {
                _fileOptsPanel.Visibility = Visibility.Visible;
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock { Text = "📄 " + r.Name, FontWeight = FontWeights.Bold, FontSize = 14 });
                sp.Children.Add(new TextBlock
                {
                    Text = FormatUtil.FmtSize(r.Size) + " · " + (r.Resumable ? UiTheme.T("⚡ يدعم التقسيم حتى 64 اتصال والاستكمال", "⚡ Resumable up to 64 parallel connections") : UiTheme.T("اتصال مفرد", "Single stream")),
                    Foreground = UiTheme.Current.Accent,
                    FontSize = 12,
                    Margin = new Thickness(0, 3, 0, 0)
                });
                _previewHost.Child = sp;
            }
        }

        private void OnConfirmClick(object sender, RoutedEventArgs e)
        {
            string baseDir = (_txtDir.Text ?? "").Trim();
            if (string.IsNullOrEmpty(baseDir)) baseDir = _settings.DefaultDir;
            StartImmediately = _chkStart.IsChecked == true;
            int conns = (int)_sliderConns.Value;

            if (!string.IsNullOrEmpty(_torrentBase64) && _analyzed != null)
            {
                var selectedIdx = new List<string>();
                if (_analyzed.TorrentFiles.Count > 1)
                {
                    foreach (var f in _analyzed.TorrentFiles) if (f.Selected) selectedIdx.Add(f.Index.ToString());
                    if (selectedIdx.Count == 0) { _lblErr.Text = UiTheme.T("اختر ملفاً واحداً على الأقل من التورنت.", "Select at least one file."); return; }
                }
                string selStr = (selectedIdx.Count > 0 && selectedIdx.Count < _analyzed.TorrentFiles.Count) ? string.Join(",", selectedIdx.ToArray()) : "";
                CreatedItems.Add(MakeBaseItem("", "torrent", _analyzed.Name, baseDir, conns, selStr));
                CreatedItems[0].TorrentBase64 = _torrentBase64;
                DialogResult = true;
                return;
            }

            List<string> links = ParseInputLinks();
            if (links.Count == 0)
            {
                _lblErr.Text = UiTheme.T("الرجاء لصق رابط صحيح أو اختيار ملف .torrent", "Please paste a valid link or choose a .torrent file.");
                return;
            }

            if (links.Count == 1 && _analyzed != null && _analyzed.Kind == "video")
            {
                if (_analyzed.IsPlaylist && _analyzed.PlaylistEntries.Count > 0)
                {
                    foreach (var pe in _analyzed.PlaylistEntries)
                    {
                        if (!pe.Selected) continue;
                        var vi = MakeBaseItem(pe.Url, "video", pe.Title, baseDir, conns, "");
                        ApplyVideoOpts(vi, pe.Title, "");
                        CreatedItems.Add(vi);
                    }
                }
                else
                {
                    var vi = MakeBaseItem(links[0], "video", _analyzed.Name, baseDir, conns, "");
                    ApplyVideoOpts(vi, _analyzed.Title, _analyzed.ThumbUrl);
                    CreatedItems.Add(vi);
                }
            }
            else
            {
                foreach (string u in links)
                {
                    string kind = u.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) || u.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase)
                        ? "torrent"
                        : VideoEngine.IsVideoUrl(u) ? "video" : "file";
                    string nm = (links.Count == 1 && !string.IsNullOrWhiteSpace(_txtName.Text)) ? _txtName.Text.Trim()
                              : (_analyzed != null && links.Count == 1 && !string.IsNullOrEmpty(_analyzed.Name)) ? _analyzed.Name
                              : GuessUrlName(u);
                    var di = MakeBaseItem(u, kind, nm, baseDir, conns, "");
                    if (links.Count == 1 && !string.IsNullOrWhiteSpace(_txtName.Text)) di.CustomName = _txtName.Text.Trim();
                    CreatedItems.Add(di);
                }
            }

            DialogResult = true;
        }

        private DownloadItem MakeBaseItem(string url, string kind, string name, string baseDir, int conns, string selectFiles)
        {
            var item = new DownloadItem
            {
                Url = url,
                Kind = kind,
                Name = FormatUtil.SanitizeFileName(name),
                Connections = conns,
                SelectFiles = selectFiles,
                AddedUnixMs = FormatUtil.NowMs(),
                Status = StartImmediately ? "queued" : "paused",
                Headers = _headers != null ? new Dictionary<string, string>(_headers) : new Dictionary<string, string>()
            };
            string catId = FormatUtil.GetCategoryId(item);
            item.SaveDir = _settings.CategoryFolders
                ? Path.Combine(baseDir, FormatUtil.GetCategoryFolderName(catId))
                : baseDir;
            return item;
        }

        private void ApplyVideoOpts(DownloadItem vi, string title, string thumb)
        {
            vi.Title = title;
            vi.ThumbUrl = thumb;
            vi.Format = _selectedFormat;
            vi.EmbedSubs = _embedSubs;
            vi.SponsorBlock = _sponsorBlock;
            vi.TrimStart = _trimStart;
            vi.TrimEnd = _trimEnd;
            vi.CookiesBrowser = _settings.CookiesBrowser;
        }

        private static string GuessUrlName(string u)
        {
            if (u.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase)) return ExtractMagnetName(u);
            try
            {
                Uri uri = new Uri(u);
                string fn = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
                return string.IsNullOrEmpty(fn) ? uri.Host : fn;
            }
            catch { return "download.bin"; }
        }
    }

    /// <summary>
    /// Native WPF Settings, Browser Integration, Components & Security Shield Dialog!
    /// </summary>
    public class SettingsDialog : Window
    {
        private readonly AppSettings _settings;
        private readonly Action _onSettingsSaved;
        private TextBox _tbDir, _tbConns, _tbMax, _tbLimit, _tbSchedStart, _tbSchedStop;
        private ComboBox _cbTheme, _cbCookies;
        private CheckBox _chkCat, _chkClip, _chkSound, _chkWinStart, _chkSeed, _chkSb, _chkSched;
        private StackPanel _componentsStack;

        public SettingsDialog(Window owner, AppSettings settings, Action onSettingsSaved, int initialTab = 0)
        {
            Owner = owner;
            _settings = settings;
            _onSettingsSaved = onSettingsSaved;

            Title = UiTheme.T("الإعدادات والأمان - Mohamed Downloader", "Settings & Security - Mohamed Downloader");
            Width = 660;
            Height = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = UiTheme.Current.Bg;
            Foreground = UiTheme.Current.TextPrimary;
            FlowDirection = UiTheme.Lang == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UiTheme.ApplyChromelessWindow(this);

            BuildUi(initialTab);
        }

        private void BuildUi(int initialTab)
        {
            var border = new Border
            {
                Background = UiTheme.Current.Bg,
                BorderBrush = UiTheme.Current.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18)
            };

            var dock = new DockPanel();

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(head, Dock.Top);
            var closeBtn = UiTheme.CreateStyledButton("✕", false, 30);
            closeBtn.Width = 32;
            closeBtn.Padding = new Thickness(0);
            DockPanel.SetDock(closeBtn, Dock.Right);
            closeBtn.Click += (s, e) => Close();
            head.Children.Add(closeBtn);
            head.Children.Add(new TextBlock { Text = UiTheme.T("⚙️ الإعدادات والمكونات والأمان", "⚙️ Settings, Components & Security"), FontSize = 17, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            head.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            dock.Children.Add(head);

            var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(foot, Dock.Bottom);
            var btnCancel = UiTheme.CreateStyledButton(UiTheme.T("إغلاق", "Close"), false, 35);
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.Click += (s, e) => Close();
            var btnSave = UiTheme.CreateStyledButton(UiTheme.T("💾 حفظ الإعدادات", "💾 Save Settings"), true, 35);
            btnSave.Click += SaveClick;
            foot.Children.Add(btnCancel);
            foot.Children.Add(btnSave);
            dock.Children.Add(foot);

            var tabs = new TabControl
            {
                Background = UiTheme.Current.CardBg,
                Foreground = UiTheme.Current.TextPrimary,
                BorderBrush = UiTheme.Current.Stroke
            };

            // TAB 1: General & Appearance
            var t1 = new StackPanel { Margin = new Thickness(14) };
            t1.Children.Add(new TextBlock { Text = UiTheme.T("مجلد الحفظ الافتراضي:", "Default download folder:"), Foreground = UiTheme.Current.TextSecondary, Margin = new Thickness(0, 0, 0, 4) });
            var dirDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var btnBr = UiTheme.CreateStyledButton(UiTheme.T("استعراض", "Browse"), false, 32);
            DockPanel.SetDock(btnBr, Dock.Right);
            btnBr.Margin = new Thickness(8, 0, 0, 0);
            _tbDir = UiTheme.CreateInput();
            _tbDir.Text = _settings.DefaultDir;
            btnBr.Click += (s, e) =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = _tbDir.Text })
                {
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK) _tbDir.Text = fbd.SelectedPath;
                }
            };
            dirDock.Children.Add(btnBr);
            dirDock.Children.Add(_tbDir);
            t1.Children.Add(dirDock);

            t1.Children.Add(new TextBlock { Text = UiTheme.T("ثيم التطبيق:", "Theme:"), Foreground = UiTheme.Current.TextSecondary, Margin = new Thickness(0, 0, 0, 4) });
            _cbTheme = new ComboBox { Height = 32, Margin = new Thickness(0, 0, 0, 10) };
            foreach (string th in new[] { "cyber", "midnight", "emerald", "crimson", "light" }) _cbTheme.Items.Add(th);
            _cbTheme.SelectedItem = _settings.Theme;
            t1.Children.Add(_cbTheme);

            _chkCat = MakeChk(UiTheme.T("فرز التحميلات تلقائياً في مجلدات (Videos, Music, Programs...)", "Organize downloads into category subfolders"), _settings.CategoryFolders);
            _chkClip = MakeChk(UiTheme.T("مراقبة الحافظة تلقائياً عند نسخ أي رابط تحميل أو Magnet", "Monitor clipboard automatically for download & magnet links"), _settings.ClipboardMonitor);
            _chkSound = MakeChk(UiTheme.T("تشغيل نغمة هادئة عند اكتمال التحميل", "Play completion chime"), _settings.SoundEffects);
            _chkWinStart = MakeChk(UiTheme.T("بدء التشغيل تلقائياً مع ويندوز في شريط المهام المصغر (Tray)", "Start with Windows in system tray"), _settings.StartWithWindows);
            t1.Children.Add(_chkCat);
            t1.Children.Add(_chkClip);
            t1.Children.Add(_chkSound);
            t1.Children.Add(_chkWinStart);
            tabs.Items.Add(new TabItem { Header = UiTheme.T("عام والمظهر", "General & Look"), Content = new ScrollViewer { Content = t1 } });

            // TAB 2: Engine & Scheduler
            var t2 = new StackPanel { Margin = new Thickness(14) };
            t2.Children.Add(new TextBlock { Text = UiTheme.T("عدد الاتصالات المتوازية لكل ملف (1 إلى 64):", "Connections per file (1 to 64):"), Foreground = UiTheme.Current.TextSecondary });
            _tbConns = UiTheme.CreateInput(); _tbConns.Text = _settings.DefaultConnections.ToString(); _tbConns.Margin = new Thickness(0, 4, 0, 10);
            t2.Children.Add(_tbConns);

            t2.Children.Add(new TextBlock { Text = UiTheme.T("أقصى عدد تحميلات متزامنة في نفس الوقت:", "Max concurrent active downloads:"), Foreground = UiTheme.Current.TextSecondary });
            _tbMax = UiTheme.CreateInput(); _tbMax.Text = _settings.MaxConcurrent.ToString(); _tbMax.Margin = new Thickness(0, 4, 0, 10);
            t2.Children.Add(_tbMax);

            t2.Children.Add(new TextBlock { Text = UiTheme.T("حد السرعة الكلي (KB/s — ضع 0 لسرعة مفتوحة):", "Global speed limit (KB/s — 0 for unlimited):"), Foreground = UiTheme.Current.TextSecondary });
            _tbLimit = UiTheme.CreateInput(); _tbLimit.Text = _settings.SpeedLimitKb.ToString(); _tbLimit.Margin = new Thickness(0, 4, 0, 10);
            t2.Children.Add(_tbLimit);

            t2.Children.Add(new TextBlock { Text = UiTheme.T("سحب الكوكيز من المتصفح للفيديوهات المقيدة:", "Import browser cookies for private videos:"), Foreground = UiTheme.Current.TextSecondary });
            _cbCookies = new ComboBox { Height = 32, Margin = new Thickness(0, 4, 0, 10) };
            foreach (string b in new[] { "", "edge", "chrome", "brave" }) _cbCookies.Items.Add(b);
            _cbCookies.SelectedItem = _settings.CookiesBrowser ?? "";
            t2.Children.Add(_cbCookies);

            _chkSeed = MakeChk(UiTheme.T("مشاركة التورنت (Seeding) لمدة 60 دقيقة بعد الانتهاء", "Seed torrents for 60 minutes after completion"), _settings.SeedTorrents);
            _chkSb = MakeChk(UiTheme.T("تفعيل SponsorBlock تلقائياً لحذف إعلانات يوتيوب", "Enable SponsorBlock by default"), _settings.SponsorBlockDefault);
            t2.Children.Add(_chkSeed);
            t2.Children.Add(_chkSb);

            _chkSched = MakeChk(UiTheme.T("⏰ تفعيل الجدولة الليلية التلقائية للطابور", "⏰ Enable Automatic Queue Scheduler"), _settings.SchedulerEnabled);
            t2.Children.Add(_chkSched);
            var schedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            _tbSchedStart = UiTheme.CreateInput(); _tbSchedStart.Width = 90; _tbSchedStart.Text = _settings.SchedulerStart;
            _tbSchedStop = UiTheme.CreateInput(); _tbSchedStop.Width = 90; _tbSchedStop.Text = _settings.SchedulerStop;
            schedRow.Children.Add(new TextBlock { Text = UiTheme.T("بدء: ", "Start: "), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            schedRow.Children.Add(_tbSchedStart);
            schedRow.Children.Add(new TextBlock { Text = UiTheme.T("   إيقاف: ", "   Stop: "), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) });
            schedRow.Children.Add(_tbSchedStop);
            t2.Children.Add(schedRow);
            tabs.Items.Add(new TabItem { Header = UiTheme.T("المحرك والجدولة", "Engine & Scheduler"), Content = new ScrollViewer { Content = t2 } });

            // TAB 3: Browser & Default Apps (Native Messaging!)
            var t3 = new StackPanel { Margin = new Thickness(14) };
            t3.Children.Add(new TextBlock
            {
                Text = UiTheme.T("🌐 التكامل الأصلي مع المتصفحات (Chrome Native Messaging — بدون سيرفر محلي)", "🌐 Native Browser Integration (Chrome/Edge/Brave Native Messaging)"),
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                Margin = new Thickness(0, 0, 0, 6)
            });
            t3.Children.Add(new TextBlock
            {
                Text = UiTheme.T("1. اضغط الزر بالأسفل لنسخ مسار الإضافة وفتح صفحة الإضافات في متصفحك.\n2. فعّل Developer mode ثم اضغط Load unpacked والصق المسار (Ctrl+V).",
                                 "1. Click your browser below to copy the extension folder and open Extensions.\n2. Enable Developer mode -> click Load unpacked -> press Ctrl+V."),
                Foreground = UiTheme.Current.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var extRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            var btnEdge = UiTheme.CreateStyledButton("Install in Microsoft Edge", true, 34);
            btnEdge.Margin = new Thickness(0, 0, 8, 8);
            btnEdge.Click += (s, e) => OpenBrowserExtSetup("msedge.exe", "edge://extensions");
            var btnChrome = UiTheme.CreateStyledButton("Install in Google Chrome", false, 34);
            btnChrome.Margin = new Thickness(0, 0, 8, 8);
            btnChrome.Click += (s, e) => OpenBrowserExtSetup("chrome.exe", "chrome://extensions");
            var btnExtFolder = UiTheme.CreateStyledButton(UiTheme.T("📂 فتح مجلد الإضافة", "📂 Open Extension Folder"), false, 34);
            btnExtFolder.Margin = new Thickness(0, 0, 8, 8);
            btnExtFolder.Click += (s, e) =>
            {
                WindowsIntegration.RegisterNativeMessagingHosts();
                if (Directory.Exists(WindowsIntegration.ExtensionFolder))
                    Process.Start("explorer.exe", "\"" + WindowsIntegration.ExtensionFolder + "\"");
            };
            extRow.Children.Add(btnEdge);
            extRow.Children.Add(btnChrome);
            extRow.Children.Add(btnExtFolder);
            t3.Children.Add(extRow);

            var btnDefApps = UiTheme.CreateStyledButton(UiTheme.T("🧲 تعيين Mohamed Downloader كتطبيق افتراضي لروابط Magnet وملفات .torrent", "🧲 Set as Default App for Magnet links & .torrent files"), false, 36);
            btnDefApps.Click += (s, e) =>
            {
                WindowsIntegration.RegisterMagnetAndTorrentAssociations(Process.GetCurrentProcess().MainModule.FileName);
                try { Process.Start("ms-settings:defaultapps"); } catch { }
            };
            t3.Children.Add(btnDefApps);
            tabs.Items.Add(new TabItem { Header = UiTheme.T("المتصفح والتورنت", "Browser & Defaults"), Content = t3 });

            // TAB 4: Components & SHA-256 Security Shield
            _componentsStack = new StackPanel { Margin = new Thickness(14) };
            tabs.Items.Add(new TabItem { Header = UiTheme.T("🛡️ المكونات والأمان", "🛡️ Components & Security"), Content = new ScrollViewer { Content = _componentsStack } });

            tabs.SelectedIndex = initialTab;
            dock.Children.Add(tabs);
            border.Child = dock;
            Content = border;

            RefreshComponentsUi();
        }

        private void OpenBrowserExtSetup(string exeName, string url)
        {
            WindowsIntegration.RegisterNativeMessagingHosts();
            try { Clipboard.SetText(WindowsIntegration.ExtensionFolder); } catch { }
            try { Process.Start(exeName, url); }
            catch { try { Process.Start("explorer.exe", "\"" + WindowsIntegration.ExtensionFolder + "\""); } catch { } }
        }

        private void RefreshComponentsUi()
        {
            _componentsStack.Children.Clear();
            _componentsStack.Children.Add(new TextBlock
            {
                Text = UiTheme.T("🛡️ فحص نزاهة المكونات ببصمة SHA-256 (يتم التحميل من المصادر الرسمية فقط):", "🛡️ SHA-256 Verified Components:"),
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 10)
            });

            foreach (var c in ComponentManager.GetAllStatuses())
            {
                ComponentStatus comp = c;
                var card = new Border
                {
                    Background = UiTheme.Current.Bg,
                    BorderBrush = comp.Tampered ? UiTheme.Current.DangerBrush : UiTheme.Current.Stroke,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                var dp = new DockPanel();
                string btnText = comp.Busy ? (comp.Progress + "%") : comp.Installed ? UiTheme.T("تحديث", "Update") : UiTheme.T("تثبيت", "Install");
                var actBtn = UiTheme.CreateStyledButton(btnText, !comp.Installed, 30);
                actBtn.IsEnabled = !comp.Busy;
                DockPanel.SetDock(actBtn, Dock.Right);
                actBtn.Click += (s, e) =>
                {
                    ComponentManager.InstallOrUpdateAsync(comp.Name, () => Dispatcher.BeginInvoke(new Action(RefreshComponentsUi)));
                };
                dp.Children.Add(actBtn);

                var info = new StackPanel();
                info.Children.Add(new TextBlock
                {
                    Text = comp.Title + (comp.Installed ? "  ✓  " + comp.Version : ""),
                    FontWeight = FontWeights.Bold,
                    Foreground = comp.Installed ? UiTheme.Current.OkBrush : UiTheme.Current.TextPrimary
                });
                info.Children.Add(new TextBlock { Text = UiTheme.Lang == "ar" ? comp.PurposeAr : comp.PurposeEn, FontSize = 12, Foreground = UiTheme.Current.TextSecondary });
                if (!string.IsNullOrEmpty(comp.Sha256))
                    info.Children.Add(new TextBlock { Text = "SHA-256: " + comp.Sha256, FontSize = 11, Foreground = UiTheme.Current.TextMuted });
                if (!string.IsNullOrEmpty(comp.Error))
                    info.Children.Add(new TextBlock { Text = comp.Error, FontSize = 11.5, Foreground = UiTheme.Current.DangerBrush });
                dp.Children.Add(info);
                card.Child = dp;
                _componentsStack.Children.Add(card);
            }
        }

        private CheckBox MakeChk(string label, bool val)
        {
            return new CheckBox
            {
                Content = label,
                IsChecked = val,
                Foreground = UiTheme.Current.TextPrimary,
                Margin = new Thickness(0, 0, 0, 8)
            };
        }

        private void SaveClick(object sender, RoutedEventArgs e)
        {
            _settings.DefaultDir = (_tbDir.Text ?? "").Trim();
            if (_cbTheme.SelectedItem != null) _settings.Theme = _cbTheme.SelectedItem.ToString();
            if (_cbCookies.SelectedItem != null) _settings.CookiesBrowser = _cbCookies.SelectedItem.ToString();

            int conns = 32; int.TryParse(_tbConns.Text, out conns);
            _settings.DefaultConnections = Math.Max(1, Math.Min(64, conns));

            int maxC = 4; int.TryParse(_tbMax.Text, out maxC);
            _settings.MaxConcurrent = Math.Max(1, Math.Min(16, maxC));

            int lim = 0; int.TryParse(_tbLimit.Text, out lim);
            _settings.SpeedLimitKb = Math.Max(0, lim);

            _settings.CategoryFolders = _chkCat.IsChecked == true;
            _settings.ClipboardMonitor = _chkClip.IsChecked == true;
            _settings.SoundEffects = _chkSound.IsChecked == true;
            _settings.StartWithWindows = _chkWinStart.IsChecked == true;
            _settings.SeedTorrents = _chkSeed.IsChecked == true;
            _settings.SponsorBlockDefault = _chkSb.IsChecked == true;
            _settings.SchedulerEnabled = _chkSched.IsChecked == true;
            _settings.SchedulerStart = (_tbSchedStart.Text ?? "02:00").Trim();
            _settings.SchedulerStop = (_tbSchedStop.Text ?? "08:00").Trim();

            WindowsIntegration.SetStartWithWindows(_settings.StartWithWindows);
            UiTheme.Apply(_settings.Theme);
            if (_onSettingsSaved != null) _onSettingsSaved();
            Close();
        }
    }

    /// <summary>
    /// Floating Always-On-Top Mini Drop Target Widget (IDM-style Drop Box)!
    /// </summary>
    public class FloatingDropWidget : Window
    {
        private readonly TextBlock _speedText;
        private readonly Action<string, string> _onDropped;
        private readonly Action _onRestoreMain;

        public FloatingDropWidget(Action<string, string> onDropped, Action onRestoreMain)
        {
            _onDropped = onDropped;
            _onRestoreMain = onRestoreMain;

            Width = 148;
            Height = 52;
            Topmost = true;
            ShowInTaskbar = false;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            AllowDrop = true;
            Left = SystemParameters.WorkArea.Right - 168;
            Top = SystemParameters.WorkArea.Bottom - 76;

            var bd = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(230, 17, 19, 24)),
                BorderBrush = UiTheme.Current.Accent,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(26),
                Padding = new Thickness(10, 6, 14, 6),
                Cursor = Cursors.SizeAll
            };

            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var orb = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = new LinearGradientBrush(UiTheme.Current.AccentColor, UiTheme.Current.Accent2Color, 45),
                Margin = new Thickness(0, 0, 8, 0)
            };
            orb.Child = new TextBlock
            {
                Text = "M",
                Foreground = Brushes.White,
                FontWeight = FontWeights.ExtraBold,
                FontSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(orb);

            var txtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txtStack.Children.Add(new TextBlock { Text = "Drop Link", FontSize = 10, Foreground = UiTheme.Current.TextSecondary });
            _speedText = new TextBlock { Text = "0 B/s", FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = UiTheme.Current.Accent };
            txtStack.Children.Add(_speedText);
            sp.Children.Add(txtStack);

            bd.Child = sp;
            Content = bd;

            MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) { if (_onRestoreMain != null) _onRestoreMain(); }
                else if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            DragOver += (s, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
            Drop += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                    if (files != null && files.Length > 0 && files[0].EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))
                    {
                        if (_onDropped != null) _onDropped("", files[0]);
                        return;
                    }
                }
                if (e.Data.GetDataPresent(DataFormats.Text))
                {
                    string t = (e.Data.GetData(DataFormats.Text) as string ?? "").Trim();
                    if (!string.IsNullOrEmpty(t) && _onDropped != null) _onDropped(t, "");
                }
            };
        }

        public void UpdateSpeed(long speed)
        {
            _speedText.Text = FormatUtil.FmtSpeed(speed);
        }
    }
}
