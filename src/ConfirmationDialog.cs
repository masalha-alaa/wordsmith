using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class ConfirmationDialog : Window
    {
        internal ConfirmationDialog(Toolbar rail, string title, string message, string action = null, Point? panelTopRight = null)
        {
            Owner = rail; Title = title; Icon = Theme.Logo;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = 308; SizeToContent = SizeToContent.Height;
            var frame = Theme.Box(ThemeColors.Surface, DetailsLayout.CornerRadius, 16);
            frame.BorderBrush = ThemeColors.Edge; frame.BorderThickness = ControlLayout.Border;
            var body = new StackPanel(); frame.Child = body; Content = frame;
            body.Children.Add(Theme.Label(action == null ? title : title + "?", AppFonts.WindowTitle, ThemeColors.Ink, true));
            var question = Theme.Label(message, AppFonts.Body, ThemeColors.Muted);
            question.TextWrapping = TextWrapping.Wrap; question.Margin = new Thickness(0, 8, 0, 18);
            body.Children.Add(question);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (action == null) {
                var ok = Theme.Button(Theme.Label("OK", AppFonts.MenuLabel, ThemeColors.Mint, true), "OK", ThemeColors.Active);
                ok.IsDefault = ok.IsCancel = true;
                ok.Padding = DetailsLayout.TabPadding;
                ok.Click += delegate { DialogResult = true; };
                actions.Children.Add(ok);
            } else {
                var cancel = Theme.Button(Theme.Label("Cancel", AppFonts.MenuLabel, ThemeColors.Ink), "Cancel", ThemeColors.Panel);
                var confirm = Theme.Button(Theme.Label(action, AppFonts.MenuLabel, ThemeColors.ShortcutError, true), action, ThemeColors.Panel);
                cancel.IsCancel = true; cancel.Padding = confirm.Padding = DetailsLayout.TabPadding;
                confirm.Margin = DetailsLayout.SwitchMargin;
                cancel.Click += delegate { DialogResult = false; };
                confirm.Click += delegate { DialogResult = true; };
                actions.Children.Add(cancel); actions.Children.Add(confirm);
            }
            body.Children.Add(actions);
            if (panelTopRight.HasValue) AlignWithPanel(panelTopRight.Value);
            else {
                SourceInitialized += delegate { Desktop.PlaceAtSettingsPosition(this, rail); };
                Loaded += delegate { Desktop.PlaceAtSettingsPosition(this, rail); };
            }
            Loaded += delegate { actions.Children[0].Focus(); };
        }
        private void AlignWithPanel(Point topRight)
        {
            // The right edge can lie on the next monitor, so use a point just inside the panel.
            Point panelPixel = topRight - new Vector(1, 0);
            Rect work = Desktop.WorkArea(panelPixel);
            double scale = Desktop.MonitorScale(panelPixel);
            MaxWidth = work.Width / scale; MaxHeight = work.Height / scale;
            System.Action<double, double> place = (width, height) => Desktop.Place(this,
                Desktop.Clamp(topRight.X - width, work.Left, work.Right - width),
                Desktop.Clamp(topRight.Y, work.Top, work.Bottom - height));
            SourceInitialized += delegate { place(System.Math.Min(Width, MaxWidth) * scale, 0); };
            Loaded += delegate {
                Vector size = PointToScreen(new Point(ActualWidth, ActualHeight)) - PointToScreen(new Point());
                place(size.X, size.Y);
            };
        }
    }
}
