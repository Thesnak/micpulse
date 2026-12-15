using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("MicPulse")]
[assembly: AssemblyProduct("MicPulse")]
[assembly: AssemblyVersion("1.2.0.0")]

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
        readonly BatteryHistory history;
        readonly DrainEstimator[] drain = { new DrainEstimator(), new DrainEstimator() };
        const int HotkeyId = 1;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        readonly string shot;
        readonly bool background;
        Receiver receiver;
        MicStatus status;
        bool arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        bool busy;

        public MainView(string shot, bool background)
        {
            this.shot = shot; this.background = background;
            Settings.Persist = shot == null;
            if (shot == null) Settings.Load();
            history = new BatteryHistory(shot == null);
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
            for (int i = 0; i < 6; i++)
            {
                int v = i;
                Get<ToggleButton>("Voice" + i).Click += delegate { Send(r => r.SetVoiceLevel(v)); };
            }
            string[] reverb = { "ReverbOff", "ReverbSmall", "ReverbMid", "ReverbLarge" };
            for (int i = 0; i < reverb.Length; i++)
            {
                int rl = i - 1;
                Get<ToggleButton>(reverb[i]).Click += delegate
                {
                    if (status == null) return;
                    int l = rl >= 0 ? rl : status.ReverbLevel;
                    Send(r => r.SetReverb(rl >= 0, l));
                };
            }
            Get<ToggleButton>("SigNormal").Click += delegate { Send(r => r.SetPerformance(false)); };
            Get<ToggleButton>("SigPerf").Click += delegate { Send(r => r.SetPerformance(true)); };
            Get<ToggleButton>("LightOn").Click += delegate { Send(r => r.SetLight(true)); };
            Get<ToggleButton>("LightOff").Click += delegate { Send(r => r.SetLight(false)); };
            Get<ToggleButton>("Off15").Click += delegate { Send(r => r.SetAutoOff(false)); };
            Get<ToggleButton>("OffNever").Click += delegate { Send(r => r.SetAutoOff(true)); };
            Get<ToggleButton>("MoreToggle").Click += delegate { ShowMore(Get<ToggleButton>("MoreToggle").IsChecked == true); };
            Get<ToggleButton>("HistoryToggle").Click += delegate { ShowSection("History", Get<ToggleButton>("HistoryToggle").IsChecked == true); };
            Get<ToggleButton>("AlertsToggle").Click += delegate { ShowSection("Alerts", Get<ToggleButton>("AlertsToggle").IsChecked == true); };
            foreach (int hours in new[] { 1, 8, 24 })
            {
                int hh = hours;
                Get<ToggleButton>("Range" + hh).Click += delegate { Settings.RangeHours = hh; Settings.Save(); RefreshAlertsUi(); DrawHistory(); };
            }
            Get<Button>("LowMinus").Click += delegate { StepLow(-5); };
            Get<Button>("LowPlus").Click += delegate { StepLow(5); };
            Get<Button>("CriticalMinus").Click += delegate { StepCritical(-5); };
            Get<Button>("CriticalPlus").Click += delegate { StepCritical(5); };
            Get<ToggleButton>("SoundOn").Click += delegate { SetSound(true); };
            Get<ToggleButton>("SoundOff").Click += delegate { SetSound(false); };
            Get<Button>("Lang").Click += delegate { arabic = !arabic; Translate(); Render(); DrawHistory(); };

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
            soundItem = new Forms.MenuItem("Alert sound / صوت التنبيه", delegate { SetSound(!soundItem.Checked); });
            soundItem.Checked = Settings.Sound;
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
            if (shot == null) window.MaxHeight = SystemParameters.WorkArea.Height;   // longer content scrolls
            RefreshAlertsUi();

            statusTimer.Interval = TimeSpan.FromSeconds(1.5);
            statusTimer.Tick += delegate { Poll(); };
            meterTimer.Interval = TimeSpan.FromMilliseconds(60);
            meterTimer.Tick += delegate { UpdateMeter(); };

            window.Loaded += delegate
            {
                Translate(); Render(); Poll(); statusTimer.Start(); meterTimer.Start();
                if (shot == null) RegisterMuteHotkey();
                if (shot != null) Capture(); else if (widget.Enabled) ShowWidget(true);
                if (background && shot == null) window.Hide();
            };
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            window.Closed += delegate { app.Shutdown(); };
            app.Exit += delegate { UnregisterHotKey(new WindowInteropHelper(window).Handle, HotkeyId); tray.Dispose(); foreach (var icon in micTray) icon.Dispose(); meter.Dispose(); if (receiver != null) receiver.Dispose(); };
            app.Run(window);
        }

        int AlertLevel(int battery) { return battery <= Settings.Critical ? 2 : battery <= Settings.Low ? 1 : 0; }

        void SetSound(bool on)
        {
            Settings.Sound = soundItem.Checked = on;
            Settings.Save();
            RefreshAlertsUi();
        }

        void StepLow(int delta)
        {
            Settings.Low = Math.Max(10, Math.Min(50, Settings.Low + delta));
            if (Settings.Critical > Settings.Low - 5) Settings.Critical = Settings.Low - 5;
            ThresholdsChanged();
        }

        void StepCritical(int delta)
        {
            Settings.Critical = Math.Max(5, Math.Min(Settings.Low - 5, Settings.Critical + delta));
            ThresholdsChanged();
        }

        void ThresholdsChanged()
        {
            Settings.Save();
            RefreshAlertsUi();
            // Do not alert for a level the battery is already at.
            for (int i = 0; i < 2; i++) if (status != null && status.Online[i]) level[i] = AlertLevel(status.Battery[i]);
        }

        void RefreshAlertsUi()
        {
            Get<TextBlock>("LowValue").Text = Settings.Low + "%";
            Get<TextBlock>("CriticalValue").Text = Settings.Critical + "%";
            Check("SoundOn", Settings.Sound); Check("SoundOff", !Settings.Sound);
            foreach (int hours in new[] { 1, 8, 24 }) Check("Range" + hours, Settings.RangeHours == hours);
        }

        void ShowSection(string name, bool visible)
        {
            Get<ToggleButton>(name + "Toggle").IsChecked = visible;
            Get<StackPanel>(name + "Panel").Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible && name == "History") DrawHistory();
        }

        void DrawHistory()
        {
            if (Get<StackPanel>("HistoryPanel").Visibility != Visibility.Visible) return;
            var colors = new Brush[] { new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)), new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)) };
            history.Draw(Get<Canvas>("Graph"), TimeSpan.FromHours(Settings.RangeHours), DateTime.Now,
                CultureInfo.GetCultureInfo(arabic ? "ar-EG" : "en-US"), Tr("now", "الآن"), colors);
        }

        void ShowMore(bool visible)
        {
            Get<ToggleButton>("MoreToggle").IsChecked = visible;
            Get<StackPanel>("MorePanel").Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        // Ctrl+Alt+M mutes or unmutes every connected mic, from any program.
        void RegisterMuteHotkey()
        {
            IntPtr hwnd = new WindowInteropHelper(window).EnsureHandle();
            HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
            {
                if (msg == 0x0312 && wParam.ToInt32() == HotkeyId) { handled = true; ToggleMuteAll(); }
                return IntPtr.Zero;
            });
            // MOD_ALT | MOD_CONTROL | MOD_NOREPEAT, key M
            if (!RegisterHotKey(hwnd, HotkeyId, 0x4003, 0x4D))
                Alert(Tr("Ctrl+Alt+M is taken", "Ctrl+Alt+M مستخدم"), Tr("Another app uses this shortcut, so MicPulse cannot mute with it.", "برنامج تاني بيستخدم الاختصار ده، فمش هينفع الكتم بيه."), false);
        }

        void ToggleMuteAll()
        {
            if (status == null) return;
            var targets = new System.Collections.Generic.List<int>();
            bool anyLive = false;
            for (int i = 0; i < 2; i++) if (status.Online[i]) { targets.Add(i); anyLive |= !status.Muted[i]; }
            if (targets.Count == 0) return;
            bool mute = anyLive;
            Send(r => { bool ok = true; foreach (int tx in targets) ok &= r.SetMute(tx, mute); return ok; });
            Alert(mute ? Tr("Mics muted", "الميكات مكتومة") : Tr("Mics live", "الميكات شغالة"), "Ctrl+Alt+M", false, true);
        }

        // Estimated time left for a mic: short for the widget, long for the app.
        string Left(int i, bool shortForm)
        {
            if (status == null || !status.Online[i]) return null;
            TimeSpan? r = drain[i].Remaining(DateTime.Now);
            if (!r.HasValue) return null;
            string span = r.Value.TotalHours >= 48 ? "48" + Tr("h+", "س+")
                : r.Value.TotalHours >= 1 ? (int)r.Value.TotalHours + Tr("h ", "س ") + r.Value.Minutes + Tr("m", "د")
                : Math.Max(1, r.Value.Minutes) + Tr("m", "د");
            return shortForm ? "≈" + span : Tr("≈ " + span + " left", "تكفي حوالي " + span);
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

        async void About()
        {
            string info = "";
            var r = receiver;
            if (r != null)
            {
                bool[] online = status != null ? status.Online : new bool[2];
                try
                {
                    info = await Task.Run(() =>
                    {
                        string text = "";
                        string fw = r.GetFirmware(0);
                        if (fw != null) text += "\n" + Tr("Receiver firmware: ", "إصدار الريسيفر: ") + fw;
                        for (int i = 0; i < 2; i++)
                        {
                            fw = online[i] ? r.GetFirmware(i + 1) : null;
                            if (fw != null) text += "\n" + Tr("Mic ", "ميك ") + (i + 1) + Tr(" firmware: ", " إصدار: ") + fw;
                        }
                        string serial = r.GetSerial();
                        if (serial != null) text += "\n" + Tr("Serial: ", "الرقم التسلسلي: ") + serial;
                        return text.Length > 0 ? "\n" + text : "";
                    });
                }
                catch (ObjectDisposedException) { }
            }
            MessageBox.Show(
                "MicPulse\n" + Tr("Version ", "الإصدار ") + Assembly.GetExecutingAssembly().GetName().Version.ToString(3) +
                "\n\n" + Tr("Developed by Mohamed Mahmoud", "من تطويري: محمد محمود") + "\n\n" + Tr("Mute / unmute all mics: Ctrl+Alt+M", "كتم / تشغيل كل الميكات: Ctrl+Alt+M") +
                info + "\n\n" + Disclaimer(),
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
                DateTime t = DateTime.Now;
                for (int i = 0; i < 2; i++)
                {
                    if (status != null && status.Online[i]) { drain[i].Add(status.Battery[i], t); history.Add(i, status.Battery[i], t); }
                    else { drain[i].Missing(t); history.Break(i, t); }
                }
                if (status != null) meter.Open(); else meter.Dispose();
                Render();
                CheckAlerts();
                DrawHistory();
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
            if (!ok && !window.IsVisible) Alert(Tr("The receiver rejected the change", "الريسيفر رفض التغيير"), "", false);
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
                    // 1 = low, 2 = critical (thresholds from the settings); each is announced once.
                    int now = AlertLevel(b);
                    if (now > level[i])
                        Alert(mic + ": " + Tr("battery ", "البطارية ") + b + "%", Tr("Charge it soon.", "اشحنه قريب."), now == 2);
                    if (now > level[i] || b > Settings.Low + 5) level[i] = now;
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

        void Alert(string title, string body, bool critical, bool info = false)
        {
            if (shot != null) return;
            new Alert(title, body, critical, arabic, info).Show();
            if (soundItem.Checked && !info) (critical ? System.Media.SystemSounds.Hand : System.Media.SystemSounds.Exclamation).Play();
        }

        void Translate()
        {
            window.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            Get<TextBlock>("NoiseTitle").Text = Tr("Noise cancellation", "عزل الضوضاء");
            Get<TextBlock>("ModeTitle").Text = Tr("Output", "الإخراج");
            Get<TextBlock>("EqTitle").Text = Tr("Tone", "نغمة الصوت");
            Get<TextBlock>("LevelTitle").Text = Tr("Live level", "مستوى الصوت");
            Get<TextBlock>("VoiceTitle").Text = Tr("Voice level", "مستوى الصوت في الجهاز");
            Get<TextBlock>("ReverbTitle").Text = Tr("Reverb", "الصدى");
            Get<TextBlock>("SignalTitle").Text = Tr("Signal", "قوة الإشارة");
            Get<TextBlock>("LightTitle").Text = Tr("Indicator light", "لمبة المؤشر");
            Get<TextBlock>("AutoOffTitle").Text = Tr("Auto power-off", "الإغلاق التلقائي");
            Get<ToggleButton>("MoreToggle").Content = Tr("More settings", "إعدادات أكتر");
            Get<ToggleButton>("HistoryToggle").Content = Tr("Battery history", "سجل البطارية");
            Get<ToggleButton>("AlertsToggle").Content = Tr("Alert settings", "إعدادات التنبيه");
            Get<ToggleButton>("Range1").Content = Tr("1 hour", "ساعة");
            Get<ToggleButton>("Range8").Content = Tr("8 hours", "8 ساعات");
            Get<ToggleButton>("Range24").Content = Tr("24 hours", "24 ساعة");
            Get<TextBlock>("LowTitle").Text = Tr("Warn at", "تحذير عند");
            Get<TextBlock>("CriticalTitle").Text = Tr("Critical at", "تحذير شديد عند");
            Get<TextBlock>("SoundTitle").Text = Tr("Alert sound", "صوت التنبيه");
            Get<ToggleButton>("SoundOn").Content = Tr("On", "شغال");
            Get<ToggleButton>("SoundOff").Content = Tr("Off", "مقفول");
            var legend = Get<TextBlock>("Legend");
            legend.Inlines.Clear();
            legend.Inlines.Add(new System.Windows.Documents.Run("●  ") { Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)) });
            legend.Inlines.Add(new System.Windows.Documents.Run(Tr("Mic 1", "ميك 1") + "      ") { Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)) });
            legend.Inlines.Add(new System.Windows.Documents.Run("●  ") { Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)) });
            legend.Inlines.Add(new System.Windows.Documents.Run(Tr("Mic 2", "ميك 2")) { Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)) });
            Get<ToggleButton>("ReverbOff").Content = Tr("Off", "مقفول");
            Get<ToggleButton>("ReverbSmall").Content = Tr("Small", "صغير");
            Get<ToggleButton>("ReverbMid").Content = Tr("Medium", "متوسط");
            Get<ToggleButton>("ReverbLarge").Content = Tr("Large", "كبير");
            Get<ToggleButton>("SigNormal").Content = Tr("Normal", "عادي");
            Get<ToggleButton>("SigPerf").Content = Tr("Performance", "أقوى");
            Get<ToggleButton>("LightOn").Content = Tr("On", "شغالة");
            Get<ToggleButton>("LightOff").Content = Tr("Off", "مقفولة");
            Get<ToggleButton>("Off15").Content = Tr("15 min", "15 دقيقة");
            Get<ToggleButton>("OffNever").Content = Tr("Never", "أبدًا");
            for (int i = 0; i < 6; i++) Get<ToggleButton>("Voice" + i).Content = i.ToString();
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
                Get<TextBlock>("Left" + i).Text = !tx ? "" : Left(i, false) ?? Tr("Estimating time left…", "بحسب الوقت المتبقي…");
                if (!tx && LastReading(i) != null)
                    Get<TextBlock>("State" + i).Text += "\n" + Tr("Last reading ", "آخر قراءة ") + LastReading(i);
                var bar = Get<ProgressBar>("Bar" + i);
                bar.Value = b; bar.Foreground = b <= 25 ? red : b <= 50 ? amber : green;
                var mute = Get<Button>("Mute" + i);
                mute.IsEnabled = tx;
                mute.Content = tx && status.Muted[i] ? Tr("Unmute", "إلغاء الكتم") : Tr("Mute", "كتم");
                if (tx) tip += " | TX" + (i + 1) + " " + b + "%" + (Left(i, true) != null ? " " + Left(i, true) : "");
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
            for (int i = 0; i < 6; i++) Check("Voice" + i, on && status.VoiceLevel == i);
            Check("ReverbOff", on && !status.ReverbOn);
            Check("ReverbSmall", on && status.ReverbOn && status.ReverbLevel == 0);
            Check("ReverbMid", on && status.ReverbOn && status.ReverbLevel == 1);
            Check("ReverbLarge", on && status.ReverbOn && status.ReverbLevel == 2);
            Check("SigNormal", on && !status.Performance);
            Check("SigPerf", on && status.Performance);
            Check("LightOn", on && status.LightOn);
            Check("LightOff", on && !status.LightOn);
            Check("Off15", on && !status.AutoOffNever);
            Check("OffNever", on && status.AutoOffNever);
            widget.Update(status, arabic, NoiseText(), new[] { LastReading(0), LastReading(1) }, new[] { Left(0, true), Left(1, true) });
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
            status.VoiceLevel = 2; status.ReverbOn = true; status.ReverbLevel = 1; status.LightOn = true;
            // Sample drain history so the screenshots show the time estimate.
            DateTime t0 = DateTime.Now;
            for (int i = 0; i < 2; i++)
            {
                int top = status.Battery[i] + 3;
                for (int k = 0; k < 4; k++) drain[i].Add(top - k, t0.AddMinutes(-24 + 6 * k));
            }
            foreach (bool ar in new[] { false, true })
            {
                arabic = ar; Translate(); Render();
                widget.Window.Show();
                await Task.Delay(1500);
                string suffix = ar ? "-ar.png" : ".png";
                Widget.SavePng((FrameworkElement)((ScrollViewer)window.Content).Content, shot.Replace(".png", suffix), window.Background, 18);
                Widget.SavePng((FrameworkElement)widget.Window.Content, shot.Replace(".png", "-widget" + suffix), null, 0);
            }
            history.Clear();   // drop readings taken from a real mic before the sample data
            for (int m = 0; m < 2; m++)
            {
                int top = status.Battery[m] + 12;
                for (int k = 0; k <= 36; k++)
                    history.Seed(m, Math.Min(100, top - (int)Math.Round(k * 12.0 / 36) - (k % 7 == 3 ? 1 : 0)), t0.AddMinutes(-360 + 10 * k));
            }
            ShowMore(true);
            await Task.Delay(800);
            Widget.SavePng((FrameworkElement)((ScrollViewer)window.Content).Content, shot.Replace(".png", "-more.png"), window.Background, 18);
            ShowMore(false);
            ShowSection("History", true); ShowSection("Alerts", true);
            arabic = false; Translate(); Render(); DrawHistory();
            await Task.Delay(800);
            Widget.SavePng((FrameworkElement)((ScrollViewer)window.Content).Content, shot.Replace(".png", "-tools.png"), window.Background, 18);
            SaveSamples();
        }

        async void SaveSamples()
        {
            var demo = new MicStatus { NoiseOn = true, NoiseLevel = 2 };
            demo.Online[0] = demo.Online[1] = true; demo.Battery[0] = 85; demo.Battery[1] = 18;
            statusTimer.Stop();
            widget.Update(demo, true, "قوي", new string[2], new[] { "≈8س 30د", "≈45د" });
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
