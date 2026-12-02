using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace MohamedDownloader
{
    public class ThemePalette
    {
        public Brush Bg;
        public Brush SidebarBg;
        public Brush CardBg;
        public Brush HoverBg;
        public Brush Stroke;
        public Brush Accent;
        public Brush Accent2;
        public Color AccentColor;
        public Color Accent2Color;
        public Brush OnAccent;
        public Brush TextPrimary;
        public Brush TextSecondary;
        public Brush TextMuted;
        public Brush OkBrush;
        public Brush WarnBrush;
        public Brush DangerBrush;
    }

    public static class UiTheme
    {
        public static ThemePalette Current { get; private set; }
        public static string Lang = "en";

        static UiTheme()
        {
            Apply("cyber");
        }

        private static SolidColorBrush Hex(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static Color HexColor(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        public static void Apply(string name)
        {
            switch (name)
            {
                case "midnight":
                    Current = new ThemePalette
                    {
                        Bg = Hex("#121215"),
                        SidebarBg = Hex("#0B0B0E"),
                        CardBg = Hex("#1C1C22"),
                        HoverBg = Hex("#262630"),
                        Stroke = Hex("#2E2E3A"),
                        Accent = Hex("#A855F7"),
                        Accent2 = Hex("#EC4899"),
                        AccentColor = HexColor("#A855F7"),
                        Accent2Color = HexColor("#EC4899"),
                        OnAccent = Brushes.White,
                        TextPrimary = Hex("#F8FAFC"),
                        TextSecondary = Hex("#A1A1AA"),
                        TextMuted = Hex("#71717A"),
                        OkBrush = Hex("#22C55E"),
                        WarnBrush = Hex("#F59E0B"),
                        DangerBrush = Hex("#EF4444")
                    };
                    break;
                case "emerald":
                    Current = new ThemePalette
                    {
                        Bg = Hex("#071510"),
                        SidebarBg = Hex("#040E0A"),
                        CardBg = Hex("#0E241C"),
                        HoverBg = Hex("#163529"),
                        Stroke = Hex("#1E4637"),
                        Accent = Hex("#10B981"),
                        Accent2 = Hex("#06B6D4"),
                        AccentColor = HexColor("#10B981"),
                        Accent2Color = HexColor("#06B6D4"),
                        OnAccent = Hex("#031810"),
                        TextPrimary = Hex("#ECFDF5"),
                        TextSecondary = Hex("#9CA3AF"),
                        TextMuted = Hex("#6B7280"),
                        OkBrush = Hex("#22C55E"),
                        WarnBrush = Hex("#F59E0B"),
                        DangerBrush = Hex("#EF4444")
                    };
                    break;
                case "crimson":
                    Current = new ThemePalette
                    {
                        Bg = Hex("#15080C"),
                        SidebarBg = Hex("#0E0508"),
                        CardBg = Hex("#220E15"),
                        HoverBg = Hex("#30141E"),
                        Stroke = Hex("#421C29"),
                        Accent = Hex("#F43F5E"),
                        Accent2 = Hex("#FB923C"),
                        AccentColor = HexColor("#F43F5E"),
                        Accent2Color = HexColor("#FB923C"),
                        OnAccent = Brushes.White,
                        TextPrimary = Hex("#FFF1F2"),
                        TextSecondary = Hex("#FDA4AF"),
                        TextMuted = Hex("#9F7A80"),
                        OkBrush = Hex("#22C55E"),
                        WarnBrush = Hex("#F59E0B"),
                        DangerBrush = Hex("#EF4444")
                    };
                    break;
                case "light":
                    Current = new ThemePalette
                    {
                        Bg = Hex("#F3F5F8"),
                        SidebarBg = Hex("#FFFFFF"),
                        CardBg = Hex("#FFFFFF"),
                        HoverBg = Hex("#E8EEF5"),
                        Stroke = Hex("#DCE3EC"),
                        Accent = Hex("#0067C0"),
                        Accent2 = Hex("#4F46E5"),
                        AccentColor = HexColor("#0067C0"),
                        Accent2Color = HexColor("#4F46E5"),
                        OnAccent = Brushes.White,
                        TextPrimary = Hex("#111827"),
                        TextSecondary = Hex("#4B5563"),
                        TextMuted = Hex("#9CA3AF"),
                        OkBrush = Hex("#15803D"),
                        WarnBrush = Hex("#D97706"),
                        DangerBrush = Hex("#DC2626")
                    };
                    break;
                default: // "cyber" (Fluent Dark Sapphire)
                    Current = new ThemePalette
                    {
                        Bg = Hex("#181A20"),
                        SidebarBg = Hex("#111318"),
                        CardBg = Hex("#20242D"),
                        HoverBg = Hex("#292E3A"),
                        Stroke = Hex("#2F3545"),
                        Accent = Hex("#4CC2FF"),
                        Accent2 = Hex("#6366F1"),
                        AccentColor = HexColor("#4CC2FF"),
                        Accent2Color = HexColor("#6366F1"),
                        OnAccent = Hex("#04131E"),
                        TextPrimary = Hex("#F3F4F6"),
                        TextSecondary = Hex("#9CA3AF"),
                        TextMuted = Hex("#6B7280"),
                        OkBrush = Hex("#4ADE80"),
                        WarnBrush = Hex("#FBBF24"),
                        DangerBrush = Hex("#F87171")
                    };
                    break;
            }
        }

        public static string T(string ar, string en)
        {
            return Lang == "ar" ? ar : en;
        }

        public static Color CategoryColor(string catId)
        {
            switch (catId)
            {
                case "video": return HexColor("#8B5CF6");
                case "audio": return HexColor("#EC4899");
                case "document": return HexColor("#0EA5E9");
                case "archive": return HexColor("#F97316");
                case "program": return HexColor("#22C55E");
                case "disk": return HexColor("#6366F1");
                case "image": return HexColor("#14B8A6");
                case "torrent": return HexColor("#A855F7");
                default: return HexColor("#64748B");
            }
        }

        public static void ApplyChromelessWindow(Window w)
        {
            w.WindowStyle = WindowStyle.None;
            w.AllowsTransparency = false;
            var chrome = new WindowChrome
            {
                CaptionHeight = 0,
                CornerRadius = new CornerRadius(10),
                GlassFrameThickness = new Thickness(1),
                ResizeBorderThickness = new Thickness(6),
                UseAeroCaptionButtons = false
            };
            WindowChrome.SetWindowChrome(w, chrome);
        }

        public static Button CreateStyledButton(string text, bool isPrimary, double height = 34)
        {
            var btn = new Button
            {
                Content = text,
                Height = height,
                Padding = new Thickness(14, 0, 14, 0),
                Cursor = Cursors.Hand,
                FontWeight = isPrimary ? FontWeights.Bold : FontWeights.SemiBold,
                FontSize = 13,
                BorderThickness = new Thickness(1)
            };
            StyleButton(btn, isPrimary);
            return btn;
        }

        public static void StyleButton(Button btn, bool isPrimary)
        {
            var p = Current;
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border), "bd");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            if (isPrimary)
            {
                var grad = new LinearGradientBrush(p.AccentColor, p.Accent2Color, 25.0);
                grad.Freeze();
                border.SetValue(Border.BackgroundProperty, grad);
                border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
                btn.Foreground = Brushes.White;
            }
            else
            {
                border.SetValue(Border.BackgroundProperty, p.CardBg);
                border.SetValue(Border.BorderBrushProperty, p.Stroke);
                btn.Foreground = p.TextPrimary;
            }

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            template.VisualTree = border;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (!isPrimary)
            {
                hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, p.HoverBg, "bd"));
                hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, p.Accent, "bd"));
            }
            else
            {
                hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.92, "bd"));
            }
            template.Triggers.Add(hoverTrigger);
            btn.Template = template;
        }

        public static TextBox CreateInput(string placeholder = "")
        {
            var tb = new TextBox
            {
                Background = Current.CardBg,
                Foreground = Current.TextPrimary,
                CaretBrush = Current.Accent,
                BorderBrush = Current.Stroke,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7),
                FontSize = 13,
                Tag = placeholder
            };
            return tb;
        }
    }

    /// <summary>
    /// Pure DirectX WPF Custom Control: Animated File Shape that fills with a moving liquid wave!
    /// </summary>
    public class LiquidFileIcon : FrameworkElement
    {
        public double FillPercent { get; set; }
        public double WavePhase { get; set; }
        public Color BaseColor { get; set; }
        public string ExtLabel { get; set; }
        public string Status { get; set; }

        public LiquidFileIcon()
        {
            Width = 40;
            Height = 46;
            BaseColor = UiTheme.HexColor("#4CC2FF");
            ExtLabel = "FILE";
            Status = "queued";
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth > 0 ? ActualWidth : 40;
            double h = ActualHeight > 0 ? ActualHeight : 46;

            var rect = new Rect(2, 2, w - 4, h - 4);
            var cardGeo = new RectangleGeometry(rect, 8, 8);

            Color bgTint = Color.FromArgb(40, BaseColor.R, BaseColor.G, BaseColor.B);
            Color borderTint = Color.FromArgb(140, BaseColor.R, BaseColor.G, BaseColor.B);
            dc.DrawGeometry(new SolidColorBrush(bgTint), new Pen(new SolidColorBrush(borderTint), 1.3), cardGeo);

            double pct = Status == "completed" ? 100.0 : Math.Max(0, Math.Min(100, FillPercent));
            if (Status == "downloading" && pct < 12) pct = 12;

            if (pct > 0)
            {
                dc.PushClip(cardGeo);
                double levelY = (h - 4) * (1.0 - pct / 100.0) + 2;
                var sg = new StreamGeometry();
                using (var ctx = sg.Open())
                {
                    ctx.BeginFigure(new Point(0, h), true, true);
                    for (double x = 0; x <= w + 2; x += 3)
                    {
                        double amp = Status == "downloading" ? 2.4 : 0.0;
                        double y = levelY + Math.Sin((x * 0.22) + WavePhase) * amp;
                        ctx.LineTo(new Point(x, y), true, false);
                    }
                    ctx.LineTo(new Point(w, h), true, false);
                }
                sg.Freeze();
                var fillGrad = new LinearGradientBrush(
                    Color.FromArgb(225, BaseColor.R, BaseColor.G, BaseColor.B),
                    Color.FromArgb(170, (byte)(BaseColor.R * 0.7), (byte)(BaseColor.G * 0.7), (byte)(BaseColor.B * 0.7)),
                    90.0);
                dc.DrawGeometry(fillGrad, null, sg);
                dc.Pop();
            }

            string lbl = (ExtLabel ?? "FILE").ToUpperInvariant();
            if (lbl.Length > 4) lbl = lbl.Substring(0, 4);
            var ft = new FormattedText(
                lbl,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.ExtraBold, FontStretches.Normal),
                9.5,
                Brushes.White,
                1.25);
            dc.DrawText(ft, new Point((w - ft.Width) / 2.0, (h - ft.Height) / 2.0));

            // Corner status badge
            if (Status == "completed" || Status == "error" || Status == "paused")
            {
                Brush bCol = Status == "completed" ? UiTheme.Current.OkBrush
                           : Status == "error" ? UiTheme.Current.DangerBrush
                           : UiTheme.Current.WarnBrush;
                dc.DrawEllipse(bCol, new Pen(UiTheme.Current.CardBg, 1.5), new Point(w - 7, h - 7), 6.5, 6.5);
                string sym = Status == "completed" ? "✓" : Status == "error" ? "!" : "❚❚";
                var sft = new FormattedText(
                    sym,
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                    7.5,
                    Brushes.Black,
                    1.25);
                dc.DrawText(sft, new Point(w - 7 - sft.Width / 2.0, h - 7 - sft.Height / 2.0));
            }
        }
    }

    /// <summary>
    /// Pure DirectX WPF Custom Control: 90-second Live Bezier Speed Graph!
    /// </summary>
    public class SpeedGraphControl : FrameworkElement
    {
        private readonly List<long> _samples = new List<long>();
        public long PeakSpeed { get; private set; }

        public SpeedGraphControl()
        {
            Height = 56;
        }

        public void PushSample(long speedBytesPerSec)
        {
            _samples.Add(speedBytesPerSec);
            if (_samples.Count > 90) _samples.RemoveAt(0);
            long max = 0;
            foreach (long v in _samples) if (v > max) max = v;
            PeakSpeed = max;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 4 || h <= 4) return;

            var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(28, 148, 163, 184)), 1);
            dc.DrawLine(gridPen, new Point(0, h * 0.33), new Point(w, h * 0.33));
            dc.DrawLine(gridPen, new Point(0, h * 0.66), new Point(w, h * 0.66));
            dc.DrawLine(gridPen, new Point(0, h - 1), new Point(w, h - 1));

            if (_samples.Count < 2 || PeakSpeed <= 0) return;

            double scale = PeakSpeed * 1.15;
            double step = w / 89.0;
            double offsetX = (90 - _samples.Count) * step;

            var pts = new List<Point>(_samples.Count);
            for (int i = 0; i < _samples.Count; i++)
            {
                double x = offsetX + i * step;
                double y = (h - 3) - (_samples[i] / scale) * (h - 9);
                pts.Add(new Point(x, y));
            }

            Color acc = UiTheme.Current.AccentColor;
            var areaGeo = new StreamGeometry();
            using (var ctx = areaGeo.Open())
            {
                ctx.BeginFigure(new Point(pts[0].X, h - 1), true, true);
                ctx.LineTo(pts[0], false, false);
                for (int i = 1; i < pts.Count; i++)
                {
                    double mx = (pts[i - 1].X + pts[i].X) / 2.0;
                    ctx.BezierTo(new Point(mx, pts[i - 1].Y), new Point(mx, pts[i].Y), pts[i], true, false);
                }
                ctx.LineTo(new Point(pts[pts.Count - 1].X, h - 1), false, false);
            }
            areaGeo.Freeze();

            var fillGrad = new LinearGradientBrush(
                Color.FromArgb(95, acc.R, acc.G, acc.B),
                Color.FromArgb(0, acc.R, acc.G, acc.B),
                90.0);
            dc.DrawGeometry(fillGrad, null, areaGeo);

            var lineGeo = new StreamGeometry();
            using (var ctx = lineGeo.Open())
            {
                ctx.BeginFigure(pts[0], false, false);
                for (int i = 1; i < pts.Count; i++)
                {
                    double mx = (pts[i - 1].X + pts[i].X) / 2.0;
                    ctx.BezierTo(new Point(mx, pts[i - 1].Y), new Point(mx, pts[i].Y), pts[i], true, false);
                }
            }
            lineGeo.Freeze();
            dc.DrawGeometry(null, new Pen(UiTheme.Current.Accent, 2.0), lineGeo);

            Point last = pts[pts.Count - 1];
            dc.DrawEllipse(UiTheme.Current.Accent, null, last, 3.2, 3.2);
        }
    }

    /// <summary>
    /// Pure DirectX WPF Custom Control: 64-Segment Live Connection Map!
    /// </summary>
    public class SegmentMapControl : FrameworkElement
    {
        public DownloadItem Item { get; set; }

        public SegmentMapControl()
        {
            Height = 20;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 4 || h <= 4) return;

            var bgRect = new Rect(0, 0, w, h);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(35, 148, 163, 184)), new Pen(UiTheme.Current.Stroke, 1), bgRect, 5, 5);

            if (Item == null) return;
            if (Item.Status == "completed")
            {
                dc.DrawRoundedRectangle(UiTheme.Current.OkBrush, null, new Rect(1, 1, w - 2, h - 2), 4, 4);
                return;
            }
            if (Item.TotalSize <= 0 || Item.Segments == null || Item.Segments.Count == 0) return;

            dc.PushClip(new RectangleGeometry(new Rect(1, 1, w - 2, h - 2), 4, 4));
            foreach (var seg in Item.Segments.ToArray())
            {
                if (seg == null || seg.Done <= 0) continue;
                double left = ((double)seg.Start / Item.TotalSize) * w;
                double width = Math.Max(1.5, ((double)seg.Done / Item.TotalSize) * w);
                Brush b = seg.Active ? UiTheme.Current.OkBrush : UiTheme.Current.Accent;
                dc.DrawRectangle(b, null, new Rect(left, 1, width, h - 2));
            }
            dc.Pop();
        }
    }
}
