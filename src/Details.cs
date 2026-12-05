using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class Details : Window
    {
        private readonly Studio studio;
        private readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly StackPanel body = new StackPanel { Margin = DetailsLayout.BodyMargin };
        private readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        internal Details(Studio studio, string page)
        {
            this.studio = studio;
            Title = AppInfo.Name; Icon = Theme.Logo; Width = DetailsLayout.Width; Height = DetailsLayout.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Loaded += delegate { ShowNearRail(); };
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; FontFamily = AppFonts.Family;
            var shell = Theme.Box(ThemeColors.Surface, DetailsLayout.CornerRadius, ControlLayout.BorderWidth);
            shell.BorderBrush = ThemeColors.Edge;
            shell.BorderThickness = ControlLayout.Border;
            var layout = new DockPanel(); shell.Child = layout; Content = shell;
            var titlebar = new DockPanel { Height = DetailsLayout.TitleBarHeight, Margin = DetailsLayout.TitleBarMargin, Background = Brushes.Transparent };
            var close = Theme.Button(Theme.Glyph(CommandIds.Close, ThemeColors.Muted, DetailsLayout.CloseIconSize), UiText.CloseWindow, Brushes.Transparent);
            close.Width = DetailsLayout.CloseButtonSize; close.Height = DetailsLayout.CloseButtonSize; close.Click += delegate { Close(); };
            DockPanel.SetDock(close, Dock.Right); titlebar.Children.Add(close);
            var logo = new Image { Source = Theme.Logo, Width = DetailsLayout.LogoSize, Height = DetailsLayout.LogoSize, Margin = DetailsLayout.LogoMargin };
            DockPanel.SetDock(logo, Dock.Left); titlebar.Children.Add(logo);
            titlebar.Children.Add(Theme.Label(AppInfo.Name, AppFonts.WindowTitle, ThemeColors.Ink, true));
            titlebar.MouseLeftButtonDown += delegate { DragMove(); };
            DockPanel.SetDock(titlebar, Dock.Top); layout.Children.Add(titlebar);
            tabs.Margin = DetailsLayout.TabStripMargin; DockPanel.SetDock(tabs, Dock.Top); layout.Children.Add(tabs);
            var rule = new Border { Height = ControlLayout.BorderWidth, Background = ThemeColors.Edge };
            DockPanel.SetDock(rule, Dock.Top); layout.Children.Add(rule);
            scroll.Content = body; layout.Children.Add(scroll);
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            Select(page);
        }
        private void ShowNearRail()
        {
            var rail = studio.Rail;
            Point origin = rail.PointToScreen(new Point());
            Rect area = Desktop.WorkArea(origin);
            double scale = Desktop.MonitorScale(origin);
            Width = Math.Min(Width, area.Width / scale); Height = Math.Min(Height, area.Height / scale);
            double x = origin.X - (Width + DetailsLayout.WindowGap) * scale;
            if (x < area.Left) x = origin.X + (rail.ActualWidth + DetailsLayout.WindowGap) * scale;
            Desktop.Place(this, Desktop.Clamp(x, area.Left, area.Right - Width * scale),
                Desktop.Clamp(origin.Y, area.Top, area.Bottom - Height * scale));
        }
        internal void Select(string page)
        {
            tabs.Children.Clear(); body.Children.Clear(); scroll.ScrollToTop();
            foreach (string id in ToolPresets.DetailsTabs) {
                string target = id;
                var b = Theme.Button(Theme.Label(id == CommandIds.Help ? UiText.HelpAndShortcuts : id, AppFonts.Tab, id == page ? ThemeColors.Mint : ThemeColors.Muted, true),
                    id, id == page ? ThemeColors.Active : Brushes.Transparent);
                b.Padding = DetailsLayout.TabPadding; b.Margin = DetailsLayout.TabMargin;
                b.Click += delegate { Select(target); }; tabs.Children.Add(b);
            }
            if (page == CommandIds.Settings) {
                Heading(UiText.Toolbar);
                Toggle(UiText.Tooltips, HelpText.Tooltips, studio.Prefs.Tooltips, v => studio.Prefs.Tooltips = v);
                Toggle(UiText.GlobalShortcuts, HelpText.GlobalShortcuts, studio.Prefs.Shortcuts,
                    delegate(bool v) { studio.Prefs.Shortcuts = v; studio.RegisterKeys(); });
                if (studio.Unavailable.Count > 0) Paragraph(UiText.UnavailableShortcuts + string.Join(", ", studio.Unavailable.ToArray()) + ".");
                Heading(UiText.Screenshots);
                Toggle(UiText.CopyToClipboard, HelpText.CopyCapture, studio.Prefs.CopyCapture, v => studio.Prefs.CopyCapture = v);
                Heading(UiText.Ink);
                Paragraph(HelpText.InkSettings);
            } else if (page == CommandIds.Help) {
                Heading(UiText.UsingTheToolbar);
                Paragraph(HelpText.MoveToolbar);
                Paragraph(HelpText.Drawing);
                Paragraph(HelpText.TextAndBoards);
                Paragraph(HelpText.FadingAndCapture);
                Heading(UiText.KeyboardShortcuts);
                foreach (var b in Shortcuts.All) {
                    var row = new DockPanel { Margin = DetailsLayout.ShortcutRowMargin };
                    var key = Theme.Label(b.Gesture, AppFonts.Shortcut, ThemeColors.Mint); DockPanel.SetDock(key, Dock.Right); row.Children.Add(key);
                    row.Children.Add(Theme.Label(b.Name, AppFonts.ShortcutLabel, ThemeColors.Ink)); body.Children.Add(row);
                }
            } else {
                var mark = new Image { Source = Theme.Logo, Height = DetailsLayout.AboutLogoSize, Width = DetailsLayout.AboutLogoSize,
                    HorizontalAlignment = HorizontalAlignment.Left, Margin = DetailsLayout.AboutLogoMargin };
                body.Children.Add(mark); Heading(AppInfo.Name);
                Paragraph(AppInfo.DisplayVersion); Paragraph(HelpText.About);
            }
        }
        private void Heading(string text)
        {
            var heading = Theme.Label(text, AppFonts.SectionHeading, ThemeColors.Ink, true); heading.Margin = DetailsLayout.HeadingMargin; body.Children.Add(heading);
        }
        private void Paragraph(string text)
        {
            var p = Theme.Label(text, AppFonts.Body, ThemeColors.Muted); p.TextWrapping = TextWrapping.Wrap; p.LineHeight = AppFonts.BodyLineHeight;
            p.Margin = DetailsLayout.ParagraphMargin; body.Children.Add(p);
        }
        private void Toggle(string name, string description, bool value, Action<bool> update)
        {
            var row = new DockPanel { Margin = DetailsLayout.ToggleRowMargin };
            var thumb = new Border { Width = DetailsLayout.ThumbSize, Height = DetailsLayout.ThumbSize,
                CornerRadius = new CornerRadius(DetailsLayout.ThumbRadius), Background = value ? ThemeColors.Mint : ThemeColors.Muted,
                HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            var track = Theme.Box(value ? ThemeColors.Active : ThemeColors.Hover, DetailsLayout.TrackRadius, DetailsLayout.TrackPadding);
            track.Width = DetailsLayout.TrackWidth;
            track.Height = DetailsLayout.TrackHeight;
            track.Child = thumb;
            var button = Theme.Button(track, name + (value ? UiText.OnSuffix : UiText.OffSuffix), Brushes.Transparent);
            button.Width = DetailsLayout.SwitchWidth;
            button.Height = DetailsLayout.SwitchHeight;
            button.VerticalAlignment = VerticalAlignment.Top;
            button.Margin = DetailsLayout.SwitchMargin;
            button.Click += delegate { update(!value); studio.SavePreferences(); Select(CommandIds.Settings); };
            DockPanel.SetDock(button, Dock.Right); row.Children.Add(button);
            var labels = new StackPanel(); labels.Children.Add(Theme.Label(name, AppFonts.SettingLabel, ThemeColors.Ink, true));
            var desc = Theme.Label(description, AppFonts.SettingDescription, ThemeColors.Muted);
            desc.TextWrapping = TextWrapping.Wrap;
            desc.Margin = DetailsLayout.DescriptionMargin;
            labels.Children.Add(desc); row.Children.Add(labels); body.Children.Add(row);
        }
    }
}
