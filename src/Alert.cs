// Always-on-top alert in the corner; shows even when Windows notifications are silenced.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MicPulse
{
    sealed class Alert
    {
        static int open;
        public readonly Window Window;
        readonly bool info;

        public Alert(string title, string body, bool critical, bool arabic, bool info = false)
        {
            this.info = info;
            var color = info ? Color.FromRgb(0x25, 0x63, 0xEB) : critical ? Color.FromRgb(0xDC, 0x26, 0x26) : Color.FromRgb(0xB4, 0x53, 0x09);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
            text.Children.Add(new TextBlock { Text = body, Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            Window = new Window
            {
                Width = 300, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                Content = new Border { Background = new SolidColorBrush(color), CornerRadius = new CornerRadius(12), Padding = new Thickness(16), Child = text }
            };
        }

        public void Show()
        {
            Rect area = SystemParameters.WorkArea;
            Window.Left = area.Right - Window.Width - 16;
            Window.Top = area.Bottom - 100 - 100 * (open % 4);
            open++;
            Window.Closed += delegate { open--; };
            Window.MouseLeftButtonDown += delegate { Window.Close(); };
            Window.Show();
            Window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { AutoReverse = false });
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(info ? 3 : 12) };
            timer.Tick += delegate { timer.Stop(); Window.Close(); };
            timer.Start();
        }
    }
}
