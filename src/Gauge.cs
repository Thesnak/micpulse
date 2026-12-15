// A 240-degree arc gauge with a glow, drawn directly. Value is 0-100 and can be animated.
using System;
using System.Windows;
using System.Windows.Media;

namespace MicPulse
{
    sealed class Gauge : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Gauge),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StartColorProperty = DependencyProperty.Register("StartColor", typeof(Color), typeof(Gauge),
            new FrameworkPropertyMetadata(Colors.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty EndColorProperty = DependencyProperty.Register("EndColor", typeof(Color), typeof(Gauge),
            new FrameworkPropertyMetadata(Colors.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Value { get { return (double)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }
        public Color StartColor { get { return (Color)GetValue(StartColorProperty); } set { SetValue(StartColorProperty, value); } }
        public Color EndColor { get { return (Color)GetValue(EndColorProperty); } set { SetValue(EndColorProperty, value); } }

        const double Thickness = 12, StartAngle = 150, Sweep = 240;

        static Point OnCircle(Point c, double r, double degrees)
        {
            double a = degrees * Math.PI / 180;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }

        static Geometry Arc(Point c, double r, double sweep)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(OnCircle(c, r, StartAngle), false, false);
                ctx.ArcTo(OnCircle(c, r, StartAngle + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;
            double r = Math.Min((h - Thickness - 8) / 1.5, (w - Thickness) / 2);
            var center = new Point(w / 2, Thickness / 2 + 4 + r);

            var track = new Pen(new SolidColorBrush(Theme.Light ? Color.FromRgb(0xD3, 0xDE, 0xF3) : Color.FromRgb(0x1A, 0x29, 0x57)), Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, track, Arc(center, r, Sweep));

            double sweep = Sweep * Math.Max(0, Math.Min(100, Value)) / 100;
            if (sweep < 1) return;
            Geometry arc = Arc(center, r, sweep);

            var glow = new Pen(new SolidColorBrush(Color.FromArgb(0x38, EndColor.R, EndColor.G, EndColor.B)), Thickness + 10) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, glow, arc);

            var brush = new LinearGradientBrush(StartColor, EndColor, new Point(0, 1), new Point(1, 0));
            var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, pen, arc);
        }
    }
}
