using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class DeleteShapeDialog : Window
    {
        internal DeleteShapeDialog(Toolbar rail, string shapeName, Point topRight)
        {
            Owner = rail; Title = "Delete custom shape"; Icon = Theme.Logo;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = 308; SizeToContent = SizeToContent.Height;
            var frame = Theme.Box(ThemeColors.Surface, DetailsLayout.CornerRadius, 16);
            frame.BorderBrush = ThemeColors.Edge; frame.BorderThickness = ControlLayout.Border;
            var body = new StackPanel(); frame.Child = body; Content = frame;
            body.Children.Add(Theme.Label("Delete custom shape?", AppFonts.WindowTitle, ThemeColors.Ink, true));
            var question = Theme.Label("Remove \"" + shapeName + "\" from Shapes?", AppFonts.Body, ThemeColors.Muted);
            question.TextWrapping = TextWrapping.Wrap; question.Margin = new Thickness(0, 8, 0, 18);
            body.Children.Add(question);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = Theme.Button(Theme.Label("Cancel", AppFonts.MenuLabel, ThemeColors.Ink), "Cancel", ThemeColors.Panel);
            var delete = Theme.Button(Theme.Label("Delete", AppFonts.MenuLabel, ThemeColors.ShortcutError, true), "Delete", ThemeColors.Panel);
            cancel.IsCancel = true; cancel.Padding = delete.Padding = DetailsLayout.TabPadding;
            delete.Margin = DetailsLayout.SwitchMargin;
            cancel.Click += delegate { DialogResult = false; };
            delete.Click += delegate { DialogResult = true; };
            actions.Children.Add(cancel); actions.Children.Add(delete); body.Children.Add(actions);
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
                cancel.Focus();
            };
        }
    }
}
