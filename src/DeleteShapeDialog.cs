using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class DeleteShapeDialog : Window
    {
        internal DeleteShapeDialog(Toolbar rail, string shapeName)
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
            Loaded += delegate { Desktop.PlaceAtSettingsPosition(this, rail); cancel.Focus(); };
        }
    }
}
