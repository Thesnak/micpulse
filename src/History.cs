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

        public void Draw(Canvas canvas, TimeSpan range, DateTime now, CultureInfo culture, string nowText, Color[] colors, bool[] visible)
        {
            canvas.Children.Clear();
            double w = canvas.ActualWidth > 100 ? canvas.ActualWidth : 400, h = canvas.Height, x0 = 30, x1 = w - 8, y0 = 8, y1 = h - 22;
            DateTime start = now - range;
            Func<DateTime, double> X = t => x0 + (t - start).TotalSeconds / range.TotalSeconds * (x1 - x0);
            Func<int, double> Y = b => y1 - b / 100.0 * (y1 - y0);
            Brush grid = new SolidColorBrush(Theme.Light ? Color.FromRgb(0xCF, 0xDB, 0xF1) : Color.FromRgb(0x1D, 0x2D, 0x5E)), text = new SolidColorBrush(Theme.Light ? Color.FromRgb(0x52, 0x62, 0x8A) : Color.FromRgb(0x8F, 0xA3, 0xCC));

            foreach (int g in new[] { 0, 25, 50, 75, 100 })
            {
                canvas.Children.Add(new Line { X1 = x0, X2 = x1, Y1 = Y(g), Y2 = Y(g), Stroke = grid, StrokeThickness = 1 });
                Label(canvas, g.ToString(), 4, Y(g) - 8, text);
            }
            string format = range.TotalHours <= 8 ? "h:mm tt" : "h tt";
            for (int k = 0; k <= 4; k++)
            {
                DateTime t = start + TimeSpan.FromTicks(range.Ticks * k / 4);
                Label(canvas, k == 4 ? nowText : t.ToString(format, culture), X(t) - (k == 0 ? 2 : k == 4 ? 18 : 22), y1 + 5, text);
            }

            for (int m = 0; m < 2; m++)
            {
                if (!visible[m]) continue;
                var seg = new PointCollection();
                int? prev = null;
                foreach (Pt p in Points[m])
                {
                    if (p.Time < start) { prev = p.Battery == -1 ? (int?)null : p.Battery; continue; }
                    if (p.Battery == -1)
                    {
                        if (seg.Count > 0) { seg.Add(new Point(X(p.Time), Y(prev.Value))); Flush(canvas, seg, colors[m], y1); }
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
                    Flush(canvas, seg, colors[m], y1);
                }
            }
        }

        static void Flush(Canvas canvas, PointCollection points, Color color, double floor)
        {
            if (points.Count > 1)
            {
                var area = new PointCollection(points);
                area.Add(new Point(points[points.Count - 1].X, floor));
                area.Add(new Point(points[0].X, floor));
                var fill = new LinearGradientBrush(Color.FromArgb(0x55, color.R, color.G, color.B), Color.FromArgb(0x00, color.R, color.G, color.B), 90);
                canvas.Children.Add(new Polygon { Points = area, Fill = fill });
            }
            canvas.Children.Add(new Polyline { Points = points, Stroke = new SolidColorBrush(color), StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round });
        }

        static void Label(Canvas canvas, string text, double left, double top, Brush color)
        {
            var t = new TextBlock { Text = text, FontSize = 10, Foreground = color };
            Canvas.SetLeft(t, left); Canvas.SetTop(t, top);
            canvas.Children.Add(t);
        }
    }
}
