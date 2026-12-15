// Battery history of both mics: kept for 24 hours and drawn as a line graph.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MicPulse
{
    sealed class BatteryHistory
    {
        public struct Pt { public DateTime Time; public int Battery; }   // Battery -1 marks the mic going away

        static readonly string FilePath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicPulse", "history.txt");
        static readonly TimeSpan Keep = TimeSpan.FromHours(24);

        public readonly List<Pt>[] Points = { new List<Pt>(), new List<Pt>() };
        readonly bool persist;

        public BatteryHistory(bool persist)
        {
            this.persist = persist;
            if (persist) Load();
        }

        void Load()
        {
            DateTime cutoff = DateTime.Now - Keep;
            var kept = new List<string>();
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] p = line.Split(';');
                    long ticks; int mic, b;
                    if (p.Length != 3 || !long.TryParse(p[0], out ticks) || !int.TryParse(p[1], out mic) || !int.TryParse(p[2], out b) || mic < 0 || mic > 1) continue;
                    var t = new DateTime(ticks);
                    if (t < cutoff) continue;
                    Points[mic].Add(new Pt { Time = t, Battery = b });
                    kept.Add(line);
                }
                File.WriteAllLines(FilePath, kept.ToArray());   // drop what is older than 24 hours
            }
            catch (IOException) { }
        }

        void Append(int mic, int battery, DateTime now)
        {
            Points[mic].Add(new Pt { Time = now, Battery = battery });
            if (!persist) return;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
                File.AppendAllText(FilePath, now.Ticks + ";" + mic + ";" + battery + Environment.NewLine);
            }
            catch (IOException) { }
        }

        // A reading is stored when the value changes, or every 5 minutes while it stays the same.
        public void Add(int mic, int battery, DateTime now)
        {
            var list = Points[mic];
            if (list.Count > 0)
            {
                Pt last = list[list.Count - 1];
                if (last.Battery == battery && (now - last.Time).TotalMinutes < 5) return;
            }
            Append(mic, battery, now);
        }

        public void Break(int mic, DateTime now)
        {
            var list = Points[mic];
            if (list.Count == 0 || list[list.Count - 1].Battery == -1) return;
            Append(mic, -1, now);
        }

        public void Seed(int mic, int battery, DateTime now) { Append(mic, battery, now); }

        public void Clear() { foreach (var list in Points) list.Clear(); }

        public void Draw(Canvas canvas, TimeSpan range, DateTime now, CultureInfo culture, string nowText, Brush[] colors)
        {
            canvas.Children.Clear();
            double w = canvas.Width, h = canvas.Height, x0 = 32, x1 = w - 8, y0 = 8, y1 = h - 20;
            DateTime start = now - range;
            Func<DateTime, double> X = t => x0 + (t - start).TotalSeconds / range.TotalSeconds * (x1 - x0);
            Func<int, double> Y = b => y1 - b / 100.0 * (y1 - y0);
            Brush grid = new SolidColorBrush(Color.FromRgb(0x2A, 0x2F, 0x3A)), text = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80));

            foreach (int g in new[] { 0, 25, 50, 75, 100 })
            {
                canvas.Children.Add(new Line { X1 = x0, X2 = x1, Y1 = Y(g), Y2 = Y(g), Stroke = grid, StrokeThickness = 1 });
                if (g % 50 == 0) Label(canvas, g.ToString(), 4, Y(g) - 8, text);
            }
            Label(canvas, start.ToString("h:mm tt", culture), x0 - 10, y1 + 4, text);
            Label(canvas, nowText, x1 - 22, y1 + 4, text);

            for (int m = 0; m < 2; m++)
            {
                var seg = new PointCollection();
                int? prev = null;
                foreach (Pt p in Points[m])
                {
                    if (p.Time < start) { prev = p.Battery == -1 ? (int?)null : p.Battery; continue; }
                    if (p.Battery == -1)
                    {
                        if (seg.Count > 0) { seg.Add(new Point(X(p.Time), Y(prev.Value))); Flush(canvas, seg, colors[m]); }
                        seg = new PointCollection(); prev = null;
                        continue;
                    }
                    if (seg.Count == 0 && prev.HasValue) seg.Add(new Point(x0, Y(prev.Value)));   // carried in from before the window
                    seg.Add(new Point(X(p.Time), Y(p.Battery)));
                    prev = p.Battery;
                }
                if (prev.HasValue)   // the mic is still reporting: extend to now
                {
                    if (seg.Count == 0) seg.Add(new Point(x0, Y(prev.Value)));
                    seg.Add(new Point(X(now), Y(prev.Value)));
                    Flush(canvas, seg, colors[m]);
                }
            }
        }

        static void Flush(Canvas canvas, PointCollection points, Brush color)
        {
            canvas.Children.Add(new Polyline { Points = points, Stroke = color, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
        }

        static void Label(Canvas canvas, string text, double left, double top, Brush color)
        {
            var t = new TextBlock { Text = text, FontSize = 10, Foreground = color };
            Canvas.SetLeft(t, left); Canvas.SetTop(t, top);
            canvas.Children.Add(t);
        }
    }
}
