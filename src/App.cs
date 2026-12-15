using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("MicPulse")]
[assembly: AssemblyProduct("MicPulse")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace MicPulse
{
    public class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool created;
            string shot = args.Length == 2 && args[0] == "--shot" ? args[1] : null;
            using (new System.Threading.Mutex(true, "MicPulse", out created))
            {
                if (!created && shot == null) return;
                new MainView(shot, Array.IndexOf(args, "--background") >= 0).Run();
            }
        }
    }

    sealed class MainView
    {
        readonly Window window;
        readonly DispatcherTimer statusTimer = new DispatcherTimer(), meterTimer = new DispatcherTimer();
        readonly Meter meter = new Meter();
        readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        readonly Forms.NotifyIcon[] micTray = { new Forms.NotifyIcon(), new Forms.NotifyIcon() };
        readonly string[] micIconKey = new string[2];
        Widget widget;
        Forms.MenuItem widgetItem, topItem, soundItem;
        readonly bool[] wasOnline = new bool[2];
        readonly int[] missed = new int[2], lastBattery = new int[2], level = new int[2];
        string windowIconKey;
        readonly DateTime[] seen = new DateTime[2];
        static readonly string LastFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicPulse", "last.txt");
        bool exiting;
        readonly string shot;
        readonly bool background;
        Receiver receiver;
        MicStatus status;
        bool arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        bool busy;

        public MainView(string shot, bool background)
        {
            this.shot = shot; this.background = background;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
                window = (Window)XamlReader.Load(s);
        }

        T Get<T>(string name) where T : class { return window.FindName(name) as T; }
        string Tr(string en, string ar) { return arabic ? ar : en; }

        public void Run()
        {
            for (int i = 0; i < 2; i++)
            {
                int tx = i;
                Get<Button>("Mute" + i).Click += delegate { if (status != null) { bool m = !status.Muted[tx]; Send(r => r.SetMute(tx, m)); } };
            }
            string[] noise = { "NoiseOff", "NoiseLow", "NoiseMid", "NoiseHigh" };
            for (int i = 0; i < noise.Length; i++)
            {
                int level = i - 1;
                Get<ToggleButton>(noise[i]).Click += delegate
                {
                    if (status == null) return;
                    int l = level >= 0 ? level : status.NoiseLevel;
                    Send(r => r.SetNoise(level >= 0, l));
                };
            }
            Get<ToggleButton>("Mono").Click += delegate { Send(r => r.SetStereo(false)); };
            Get<ToggleButton>("Stereo").Click += delegate { Send(r => r.SetStereo(true)); };
            string[] eq = { "EqLow", "EqBright", "EqBalance" };
            for (int i = 0; i < eq.Length; i++)
            {
                int preset = i + 1;
                Get<ToggleButton>(eq[i]).Click += delegate { Send(r => r.SetEq(preset)); };
            }
            Get<Button>("Lang").Click += delegate { arabic = !arabic; Translate(); Render(); };

            tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray.Visible = shot == null;
            tray.DoubleClick += delegate { Show(); };
            LoadLast();
            widget = new Widget();
            widgetItem = new Forms.MenuItem("Desktop widget / الويدجت", delegate { ShowWidget(!widget.Window.IsVisible); });
            topItem = new Forms.MenuItem("Widget always on top / فوق كل النوافذ", delegate
            {
                widget.Window.Topmost = topItem.Checked = !topItem.Checked; widget.Save();
            });
            topItem.Checked = widget.Window.Topmost;
            soundItem = new Forms.MenuItem("Alert sound / صوت التنبيه", delegate { soundItem.Checked = !soundItem.Checked; });
            soundItem.Checked = true;
            var menu = new Forms.ContextMenu(new[] {
                new Forms.MenuItem("Open / فتح", delegate { Show(); }), widgetItem, topItem, soundItem,
                new Forms.MenuItem("About / عن البرنامج", delegate { About(); }),
                new Forms.MenuItem("Exit / خروج", delegate { Exit(); }) });
            tray.ContextMenu = menu;
            foreach (var icon in micTray) { icon.ContextMenu = menu; icon.DoubleClick += delegate { Show(); }; }
            widget.Open += Show;
            widget.HideRequested += delegate { ShowWidget(false); };
            Get<ToggleButton>("WidgetButton").Click += delegate { ShowWidget(!widget.Window.IsVisible); };
            Get<Button>("AboutButton").Click += delegate { About(); };
            // Closing the window keeps the widget and tray icons running; Exit is in their menu.
            window.Closing += delegate(object o, System.ComponentModel.CancelEventArgs e)
            {
                if (!exiting && shot == null) { e.Cancel = true; window.Hide(); }
            };
            window.TaskbarItemInfo = new System.Windows.Shell.TaskbarItemInfo();

            statusTimer.Interval = TimeSpan.FromSeconds(1.5);
            statusTimer.Tick += delegate { Poll(); };
            meterTimer.Interval = TimeSpan.FromMilliseconds(60);
            meterTimer.Tick += delegate { UpdateMeter(); };

            window.Loaded += delegate
            {
                Translate(); Render(); Poll(); statusTimer.Start(); meterTimer.Start();
                if (shot != null) Capture(); else if (widget.Enabled) ShowWidget(true);
                if (background && shot == null) window.Hide();
            };
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            window.Closed += delegate { app.Shutdown(); };
            app.Exit += delegate { tray.Dispose(); foreach (var icon in micTray) icon.Dispose(); meter.Dispose(); if (receiver != null) receiver.Dispose(); };
            app.Run(window);
        }

        void Show() { window.Show(); window.WindowState = WindowState.Normal; window.Activate(); }

        void Exit() { exiting = true; SaveLast(); widget.Save(); window.Close(); }

        void ShowWidget(bool visible)
        {
            if (visible) widget.Window.Show(); else widget.Window.Hide();
            widget.Enabled = widgetItem.Checked = visible;
            Get<ToggleButton>("WidgetButton").IsChecked = visible;
            widget.Save();
        }

        void About()
        {
            MessageBox.Show(
                "MicPulse\n" + Tr("Version ", "الإصدار ") + Assembly.GetExecutingAssembly().GetName().Version.ToString(3) +
                "\n\n" + Tr("Developed by Mohamed Mahmoud", "من تطويري: محمد محمود") + "\n\n" + Disclaimer(),
                Tr("About", "عن البرنامج"), MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK,
                arabic ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None);
        }

        string NoiseText()
        {
            if (status == null || !(status.Online[0] || status.Online[1])) return "—";
            if (!status.NoiseOn) return Tr("Off", "مقفول");
            return status.NoiseLevel == 0 ? Tr("Low", "ضعيف") : status.NoiseLevel == 1 ? Tr("Medium", "متوسط") : Tr("High", "قوي");
        }

        // A tray icon per connected mic, with the battery percentage drawn on it.
        void UpdateMicIcon(int i, bool online, int battery)
        {
            var icon = micTray[i];
            if (!online || shot != null) { icon.Visible = false; return; }
            string key = battery + (status.Muted[i] ? "m" : "");
            if (micIconKey[i] != key)
            {
                micIconKey[i] = key;
                var old = icon.Icon;
                icon.Icon = Widget.MicIcon(battery, status.Muted[i]);
                if (old != null) { Widget.DestroyIcon(old.Handle); old.Dispose(); }
            }
            string text = Tr("Mic ", "ميك ") + (i + 1) + ": " + battery + "% | " + Tr("Noise ", "العزل ") + NoiseText();
            icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
            icon.Visible = true;
        }

        void UpdateTaskbar()
        {
            string title = "";
            int lowest = 101;
            for (int i = 0; i < 2; i++)
            {
                bool tx = status != null && status.Online[i];
                UpdateMicIcon(i, tx, tx ? status.Battery[i] : 0);
                if (!tx) continue;
                title += Tr("Mic", "ميك") + (i + 1) + " " + status.Battery[i] + "% · ";
                lowest = Math.Min(lowest, status.Battery[i]);
            }
            tray.Visible = shot == null && lowest > 100;
            SetWindowIcon(lowest > 100 ? -1 : lowest);
            window.Title = title.Length == 0 ? "MicPulse" : title + Tr("NC ", "العزل ") + NoiseText();
            window.TaskbarItemInfo.ProgressValue = lowest > 100 ? 0 : lowest / 100.0;
            window.TaskbarItemInfo.ProgressState = lowest > 100 ? System.Windows.Shell.TaskbarItemProgressState.None
                : lowest <= 25 ? System.Windows.Shell.TaskbarItemProgressState.Error
                : lowest <= 50 ? System.Windows.Shell.TaskbarItemProgressState.Paused
                : System.Windows.Shell.TaskbarItemProgressState.Normal;
        }

        // The taskbar button shows the mic drained to the lowest battery.
        void SetWindowIcon(int battery)
        {
            string key = battery.ToString();
            if (key == windowIconKey) return;
            windowIconKey = key;
            if (battery < 0) { window.Icon = null; return; }
            using (var icon = Widget.MicIcon(battery, false))
            {
                window.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                Widget.DestroyIcon(icon.Handle);
            }
        }

        async void Poll()
        {
            if (busy) return;
            busy = true;
            try
            {
                status = await Task.Run(() =>
                {
                    if (receiver == null) receiver = Receiver.Open();
                    if (receiver == null) return null;
                    var s = receiver.GetStatus();
                    if (s == null) { receiver.Dispose(); receiver = null; }
                    return s;
                });
                if (status != null) meter.Open(); else meter.Dispose();
                Render();
                CheckAlerts();
            }
            finally { busy = false; }
        }

        async void Send(Func<Receiver, bool> command)
        {
            var r = receiver;
            if (r == null) return;
            bool ok;
            try { ok = await Task.Run(() => command(r)); }
            catch (ObjectDisposedException) { ok = false; }
            Get<TextBlock>("Footer").Text = ok ? Disclaimer() : Tr("The receiver rejected the change", "الريسيفر رفض التغيير");
            Poll();
        }

        string Disclaimer() { return Tr("Unofficial app. Not affiliated with Hollyland.", "تطبيق غير رسمي، وغير تابع لشركة Hollyland."); }

        void CheckAlerts()
        {
            for (int i = 0; i < 2; i++)
            {
                string mic = Tr("Mic ", "ميك ") + (i + 1);
                if (status != null && status.Online[i])
                {
                    int b = status.Battery[i];
                    wasOnline[i] = true; missed[i] = 0;
                    bool changed = lastBattery[i] != b || (DateTime.Now - seen[i]).TotalSeconds >= 30;
                    lastBattery[i] = b; seen[i] = DateTime.Now;
                    if (changed) SaveLast();
                    // 1 = low (25%), 2 = critical (10%); each is announced once.
                    int now = b <= 10 ? 2 : b <= 25 ? 1 : 0;
                    if (now > level[i])
                        Alert(mic + ": " + Tr("battery ", "البطارية ") + b + "%", Tr("Charge it soon.", "اشحنه قريب."), now == 2);
                    if (now > level[i] || b > 30) level[i] = now;
                }
                // Two misses in a row, so one bad read does not raise an alarm.
                else if (wasOnline[i] && ++missed[i] >= 2)
                {
                    wasOnline[i] = false; level[i] = 0;
                    Alert(mic + Tr(" disconnected!", " فصل!"), Tr("Last battery reading: ", "آخر قراءة للبطارية: ") + lastBattery[i] + "%", true);
                }
            }
        }

        // Last battery reading of a mic that is away, or null if it was never seen.
        string LastReading(int i)
        {
            if (seen[i] == DateTime.MinValue) return null;
            var culture = CultureInfo.GetCultureInfo(arabic ? "ar-EG" : "en-US");
            string when = seen[i].ToString(seen[i].Date == DateTime.Today ? "h:mm tt" : "d/M h:mm tt", culture);
            return lastBattery[i] + "% · " + when;
        }

        void LoadLast()
        {
            try
            {
                string[] p = File.ReadAllText(LastFile).Split(';');
                for (int i = 0; i < 2; i++)
                {
                    lastBattery[i] = int.Parse(p[i * 2]);
                    seen[i] = new DateTime(long.Parse(p[i * 2 + 1]));
                }
            }
            catch (IOException) { }
            catch (FormatException) { }
            catch (IndexOutOfRangeException) { }
        }

        void SaveLast()
        {
            if (shot != null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LastFile));
                File.WriteAllText(LastFile, lastBattery[0] + ";" + seen[0].Ticks + ";" + lastBattery[1] + ";" + seen[1].Ticks);
            }
            catch (IOException) { }
        }

        void Alert(string title, string body, bool critical)
        {
            if (shot != null) return;
            new Alert(title, body, critical, arabic).Show();
            if (soundItem.Checked) (critical ? System.Media.SystemSounds.Hand : System.Media.SystemSounds.Exclamation).Play();
        }

        void Translate()
        {
            window.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            Get<TextBlock>("NoiseTitle").Text = Tr("Noise cancellation", "عزل الضوضاء");
            Get<TextBlock>("ModeTitle").Text = Tr("Output", "الإخراج");
            Get<TextBlock>("EqTitle").Text = Tr("Tone", "نغمة الصوت");
            Get<TextBlock>("LevelTitle").Text = Tr("Live level", "مستوى الصوت");
            Get<ToggleButton>("NoiseOff").Content = Tr("Off", "مقفول");
            Get<ToggleButton>("NoiseLow").Content = Tr("Low", "ضعيف");
            Get<ToggleButton>("NoiseMid").Content = Tr("Medium", "متوسط");
            Get<ToggleButton>("NoiseHigh").Content = Tr("High", "قوي");
            Get<ToggleButton>("Mono").Content = Tr("Mono", "مونو");
            Get<ToggleButton>("Stereo").Content = Tr("Stereo", "ستيريو");
            Get<ToggleButton>("EqLow").Content = Tr("Low", "عميق");
            Get<ToggleButton>("EqBright").Content = Tr("Bright", "حاد");
            Get<ToggleButton>("EqBalance").Content = Tr("Balanced", "متوازن");
            Get<Button>("Lang").Content = arabic ? "English" : "العربية";
            Get<TextBlock>("Footer").Text = Disclaimer();
            Get<ToggleButton>("WidgetButton").Content = Tr("Widget", "ويدجت");
            Get<Button>("AboutButton").Content = Tr("About", "عن البرنامج");
        }

        void Render()
        {
            bool on = status != null;
            var green = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
            var red = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
            var amber = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
            Get<TextBlock>("ReceiverText").Text = on ? Tr("Receiver connected", "الريسيفر متصل") : Tr("Plug in the receiver", "وصّل الريسيفر");
            Get<System.Windows.Shapes.Ellipse>("Dot").Fill = on ? green : red;
            string tip = "MicPulse";
            for (int i = 0; i < 2; i++)
            {
                bool tx = on && status.Online[i];
                int b = tx ? status.Battery[i] : 0;
                Get<TextBlock>("Name" + i).Text = Tr("Mic ", "ميك ") + (i + 1);
                Get<TextBlock>("State" + i).Text = !tx ? Tr("Not connected", "غير متصل") : status.Muted[i] ? Tr("Muted", "مكتوم") : Tr("Connected", "متصل");
                Get<TextBlock>("Battery" + i).Text = tx ? b + "%" : "—";
                if (!tx && LastReading(i) != null)
                    Get<TextBlock>("State" + i).Text += "\n" + Tr("Last reading ", "آخر قراءة ") + LastReading(i);
                var bar = Get<ProgressBar>("Bar" + i);
                bar.Value = b; bar.Foreground = b <= 25 ? red : b <= 50 ? amber : green;
                var mute = Get<Button>("Mute" + i);
                mute.IsEnabled = tx;
                mute.Content = tx && status.Muted[i] ? Tr("Unmute", "إلغاء الكتم") : Tr("Mute", "كتم");
                if (tx) tip += " | TX" + (i + 1) + " " + b + "%";
            }
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            Get<StackPanel>("Controls").IsEnabled = on && (status.Online[0] || status.Online[1]);
            Check("NoiseOff", on && !status.NoiseOn);
            Check("NoiseLow", on && status.NoiseOn && status.NoiseLevel == 0);
            Check("NoiseMid", on && status.NoiseOn && status.NoiseLevel == 1);
            Check("NoiseHigh", on && status.NoiseOn && status.NoiseLevel == 2);
            Check("Mono", on && !status.Stereo);
            Check("Stereo", on && status.Stereo);
            Check("EqLow", on && status.Eq == 1);
            Check("EqBright", on && status.Eq == 2);
            Check("EqBalance", on && status.Eq == 3);
            widget.Update(status, arabic, NoiseText(), new[] { LastReading(0), LastReading(1) });
            UpdateTaskbar();
        }

        void Check(string name, bool value) { Get<ToggleButton>(name).IsChecked = value; }

        void UpdateMeter()
        {
            double? db = meter.Read();
            var bar = Get<ProgressBar>("Level");
            if (!meter.IsOpen) bar.Value = 0;
            else if (db.HasValue) bar.Value = Math.Max(0, db.Value + 60);
        }

        // --shot: renders the UI with sample readings, for the README and Store screenshots.
        async void Capture()
        {
            await Task.Delay(2000);
            statusTimer.Stop(); meterTimer.Stop();
            status = new MicStatus { NoiseOn = true, NoiseLevel = 2, Eq = 3 };
            status.Online[0] = status.Online[1] = true; status.Battery[0] = 85; status.Battery[1] = 62;
            Get<ProgressBar>("Level").Value = 38;
            foreach (bool ar in new[] { false, true })
            {
                arabic = ar; Translate(); Render();
                widget.Window.Show();
                await Task.Delay(1500);
                string suffix = ar ? "-ar.png" : ".png";
                Widget.SavePng((FrameworkElement)window.Content, shot.Replace(".png", suffix), window.Background, 18);
                Widget.SavePng((FrameworkElement)widget.Window.Content, shot.Replace(".png", "-widget" + suffix), null, 0);
            }
            SaveSamples();
        }

        async void SaveSamples()
        {
            var demo = new MicStatus { NoiseOn = true, NoiseLevel = 2 };
            demo.Online[0] = demo.Online[1] = true; demo.Battery[0] = 85; demo.Battery[1] = 18;
            statusTimer.Stop();
            widget.Update(demo, true, "قوي", new string[2]);
            await Task.Delay(1500);
            Widget.SavePng((FrameworkElement)widget.Window.Content, shot.Replace(".png", "-demo.png"));
            using (var sheet = new System.Drawing.Bitmap(330, 90))
            using (var g = System.Drawing.Graphics.FromImage(sheet))
            {
                g.Clear(System.Drawing.Color.FromArgb(32, 32, 32));
                int[] values = { 100, 70, 40, 25, 8 };
                for (int i = 0; i < values.Length; i++)
                    using (var mb = Widget.MicBitmap(values[i], false)) { g.DrawImage(mb, 8 + i * 64, 8, 48, 48); g.DrawImage(mb, 24 + i * 64, 66, 16, 16); }
                sheet.Save(shot.Replace(".png", "-icons.png"));
            }
            var alert = new Alert("ميك 1 فصل!", "آخر قراءة للبطارية: 3%", true, true);
            alert.Show();
            await Task.Delay(800);
            Widget.SavePng((FrameworkElement)alert.Window.Content, shot.Replace(".png", "-alert.png"));
            alert.Window.Close();
            exiting = true;
            window.Close();
        }
    }
}
