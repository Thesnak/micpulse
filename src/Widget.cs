// Frameless desktop widget: drag to move, double-click to open, right-click to hide.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Draw = System.Drawing;

namespace MicPulse
{
    sealed class Widget
    {
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);

        static readonly string Settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicPulse", "widget.txt");

        public readonly Window Window;
        public bool Enabled = true;
        public event Action Open, HideRequested;

        public Widget()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Widget.xaml"))
                Window = (Window)XamlReader.Load(s);
            Rect area = SystemParameters.WorkArea;
            Window.Left = area.Right - Window.Width - 20; Window.Top = area.Top + 20;
            Load();
            Window.IsVisibleChanged += delegate
            {
                if (Window.IsVisible) Window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)));
            };
            Window.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2) { if (Open != null) Open(); return; }
                Window.DragMove(); Save();
            };
            var hide = new MenuItem { Header = "Hide / إخفاء" };
            hide.Click += delegate { if (HideRequested != null) HideRequested(); };
            Window.ContextMenu = new ContextMenu(); Window.ContextMenu.Items.Add(hide);
        }

        void Load()
        {
            try
            {
                string[] p = File.ReadAllText(Settings).Split(';');
                double x = double.Parse(p[0]), y = double.Parse(p[1]);
                // Ignore a position left on a monitor that is no longer there.
                if (x >= SystemParameters.VirtualScreenLeft && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 40 &&
                    y >= SystemParameters.VirtualScreenTop && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40)
                { Window.Left = x; Window.Top = y; }
                Enabled = p[2] == "1"; Window.Topmost = p[3] == "1";
            }
            catch (IOException) { }
            catch (FormatException) { }
            catch (IndexOutOfRangeException) { }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Settings));
                File.WriteAllText(Settings, Window.Left + ";" + Window.Top + ";" + (Enabled ? 1 : 0) + ";" + (Window.Topmost ? 1 : 0));
            }
            catch (IOException) { }
        }

        T Get<T>(string name) where T : class { return Window.FindName(name) as T; }

        readonly string[] shown = new string[2];

        public void Update(MicStatus status, bool arabic, string noise, string[] last, string[] left)
        {
            Window.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            for (int i = 0; i < 2; i++)
            {
                bool on = status != null && status.Online[i];
                int b = on ? status.Battery[i] : 0;
                Get<TextBlock>("Name" + i).Text = (arabic ? "ميك " : "Mic ") + (i + 1) + (on && status.Muted[i] ? (arabic ? " (مكتوم)" : " (muted)") : "");
                Get<TextBlock>("Value" + i).Text = on ? b + "%" + (left[i] != null ? " · " + left[i] : "") : (arabic ? "غير متصل" : "Not connected");

                var note = Get<TextBlock>("Last" + i);
                note.Visibility = !on && last[i] != null ? Visibility.Visible : Visibility.Collapsed;
                note.Text = (arabic ? "آخر قراءة " : "Last reading ") + last[i];

                // Restart animations only when something changed.
                string key = on + ":" + b;
                if (key == shown[i]) continue;
                shown[i] = key;
                Color color = b <= 25 ? Color.FromRgb(0xF8, 0x71, 0x71) : b <= 50 ? Color.FromRgb(0xFB, 0xBF, 0x24) : Color.FromRgb(0x34, 0xD3, 0x99);
                var fill = Get<Border>("Fill" + i);
                fill.Background = new SolidColorBrush(color);
                fill.BeginAnimation(FrameworkElement.WidthProperty,
                    new DoubleAnimation(186 * b / 100.0, TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase() });
                var shell = Get<Border>("Shell" + i);
                var edge = new SolidColorBrush(on ? color : Color.FromRgb(0x4B, 0x55, 0x63));
                shell.BorderBrush = edge;
                Get<Border>("Nub" + i).Background = edge;

                // A light sweeping across the charge.
                var shine = Get<System.Windows.Shapes.Rectangle>("Shine" + i);
                var move = new TranslateTransform(-50, 0);
                shine.RenderTransform = move;
                if (on) move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimationUsingKeyFrames
                {
                    Duration = TimeSpan.FromSeconds(3), RepeatBehavior = RepeatBehavior.Forever,
                    KeyFrames = { new LinearDoubleKeyFrame(-50, KeyTime.FromPercent(0)), new LinearDoubleKeyFrame(190, KeyTime.FromPercent(0.5)), new LinearDoubleKeyFrame(190, KeyTime.FromPercent(1)) }
                });

                // Low battery blinks.
                var battery = Get<FrameworkElement>("Battery" + i);
                battery.BeginAnimation(UIElement.OpacityProperty, on && b <= 25
                    ? new DoubleAnimation(1, 0.35, TimeSpan.FromMilliseconds(600)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever }
                    : null);
            }
            Get<TextBlock>("NoiseLabel").Text = arabic ? "عزل الضوضاء" : "Noise cancellation";
            Get<TextBlock>("NoiseValue").Text = noise;
        }

        // A microphone whose capsule is the battery: it drains from the top.
        public static Draw.Bitmap MicBitmap(int battery, bool muted)
        {
            var bmp = new Draw.Bitmap(32, 32);
            Draw.Color color = muted ? Draw.Color.FromArgb(156, 163, 175) : battery <= 25 ? Draw.Color.FromArgb(239, 68, 68)
                : battery <= 50 ? Draw.Color.FromArgb(251, 191, 36) : Draw.Color.FromArgb(52, 211, 153);
            using (var g = Draw.Graphics.FromImage(bmp))
            using (var capsule = new Draw.Drawing2D.GraphicsPath())
            using (var pen = new Draw.Pen(battery <= 25 ? color : Draw.Color.White, 2.5f))
            using (var fill = new Draw.SolidBrush(color))
            using (var empty = new Draw.SolidBrush(Draw.Color.FromArgb(75, 85, 99)))
            {
                g.SmoothingMode = Draw.Drawing2D.SmoothingMode.AntiAlias;
                capsule.AddArc(8, 1, 16, 16, 180, 180);
                capsule.AddArc(8, 7, 16, 16, 0, 180);
                capsule.CloseFigure();
                g.FillPath(empty, capsule);
                float height = 22f * Math.Max(battery, 6) / 100f;
                g.SetClip(capsule);
                g.FillRectangle(fill, 8, 23 - height, 16, height);
                g.ResetClip();
                g.DrawPath(pen, capsule);
                g.DrawArc(pen, 4, 7, 24, 20, 0, 180);
                g.DrawLine(pen, 16, 27, 16, 31);
                g.DrawLine(pen, 9, 31, 23, 31);
            }
            return bmp;
        }

        public static Draw.Icon MicIcon(int battery, bool muted)
        {
            using (var bmp = MicBitmap(battery, muted)) return Draw.Icon.FromHandle(bmp.GetHicon());
        }

        public static void SavePng(FrameworkElement element, string path, Brush background = null, int pad = 0, double height = 0)
        {
            double w = element.ActualWidth, h = height > 0 ? height : element.ActualHeight;
            var bmp = new RenderTargetBitmap((int)w + pad * 2, (int)h + pad * 2, 96, 96, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                if (background != null) dc.DrawRectangle(background, null, new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight));
                // An element rendered apart from its right-to-left window loses the mirroring; undo that.
                if (element.FlowDirection == FlowDirection.RightToLeft) dc.PushTransform(new ScaleTransform(-1, 1, pad + w / 2, 0));
                dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(pad, pad, w, h));
            }
            bmp.Render(visual);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) enc.Save(f);
        }
    }
}
