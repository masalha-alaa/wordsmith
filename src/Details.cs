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
        private readonly StackPanel body = new StackPanel { Margin = new Thickness(19,17,19,18) };
        private readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        internal Details(Studio studio, string page)
        {
            this.studio = studio;
            Title = "Wordsmith"; Icon = Theme.Logo; Width = 410; Height = 482;
            ShowNearRail();
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; FontFamily = Theme.UiFont; UseLayoutRounding = true;
            var shell = Theme.Box(Theme.Surface, 12, 1); shell.BorderBrush = Theme.Edge; shell.BorderThickness = new Thickness(1);
            var layout = new DockPanel(); shell.Child = layout; Content = shell;
            var titlebar = new DockPanel { Height = 54, Margin = new Thickness(14,0,9,0), Background = Brushes.Transparent };
            var close = Theme.Button(Theme.Glyph("Close", Theme.Muted, 16), "Close window", Brushes.Transparent);
            close.Width = 32; close.Height = 32; close.Click += delegate { Close(); };
            DockPanel.SetDock(close, Dock.Right); titlebar.Children.Add(close);
            var logo = new Image { Source = Theme.Logo, Width = 28, Height = 28, Margin = new Thickness(0,0,9,0) };
            DockPanel.SetDock(logo, Dock.Left); titlebar.Children.Add(logo);
            titlebar.Children.Add(Theme.Label("Wordsmith", 16, Theme.Ink, true));
            titlebar.MouseLeftButtonDown += delegate { DragMove(); };
            DockPanel.SetDock(titlebar, Dock.Top); layout.Children.Add(titlebar);
            tabs.Margin = new Thickness(13,0,13,10); DockPanel.SetDock(tabs, Dock.Top); layout.Children.Add(tabs);
            var rule = new Border { Height = 1, Background = Theme.Edge };
            DockPanel.SetDock(rule, Dock.Top); layout.Children.Add(rule);
            scroll.Content = body; layout.Children.Add(scroll);
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            Select(page);
        }
        private void ShowNearRail()
        {
            var rail = studio.Rail;
            Rect area = Desktop.WorkArea(rail, new Point(rail.Left, rail.Top));
            Width = Math.Min(Width, area.Width); Height = Math.Min(Height, area.Height);
            double x = rail.Left-Width-8;
            if (x < area.Left) x = rail.Left+rail.ActualWidth+8;
            Left = Desktop.Clamp(x, area.Left, area.Right-Width); Top = Desktop.Clamp(rail.Top, area.Top, area.Bottom-Height);
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        internal void Select(string page)
        {
            tabs.Children.Clear(); body.Children.Clear(); scroll.ScrollToTop();
            foreach (string id in new[] { "Settings", "Help", "About" }) {
                string target = id;
                var b = Theme.Button(Theme.Label(id == "Help" ? "Help & shortcuts" : id, 14, id == page ? Theme.Mint : Theme.Muted, true),
                    id, id == page ? Theme.Active : Brushes.Transparent);
                b.Padding = new Thickness(10,5,10,6); b.Margin = new Thickness(0,0,3,0);
                b.Click += delegate { Select(target); }; tabs.Children.Add(b);
            }
            if (page == "Settings") {
                Heading("Toolbar");
                Toggle("Tooltips", "Show tool names and shortcuts on hover.", studio.Prefs.Tooltips, v => studio.Prefs.Tooltips = v);
                Toggle("Global shortcuts", "Switch tools while another app is active.", studio.Prefs.Shortcuts,
                    delegate(bool v) { studio.Prefs.Shortcuts = v; studio.RegisterKeys(); });
                if (studio.Unavailable.Count > 0) Paragraph("Shortcuts in use by another app: " + string.Join(", ", studio.Unavailable.ToArray()) + ".");
                Heading("Screenshots");
                Toggle("Copy to clipboard", "Copy the annotated image before choosing a PNG file.", studio.Prefs.CopyCapture, v => studio.Prefs.CopyCapture = v);
                Heading("Ink");
                Paragraph("Pen width and ink color are remembered when you close the toolbar. With Pen selected, roll the wheel up to thicken the stroke or down to narrow it.");
            } else if (page == "Help") {
                Heading("Using the toolbar");
                Paragraph("Drag the nib to move the toolbar. Hover or right-click a grouped tool to see its options. Click the eye to hide your ink and collapse the toolbar.");
                Paragraph("Select Cursor to work in the app underneath. Choose Pen to draw and use the wheel to change its width. The eraser removes touched marks. Undo also restores erased or cleared ink.");
                Paragraph("With Text selected, click to type. Enter places the text, Shift+Enter adds a line and Esc cancels. Select a board again to return to the desktop.");
                Paragraph("Choose a fading-ink duration before drawing. The camera saves the desktop and visible ink together.");
                Heading("Keyboard shortcuts");
                foreach (var b in Binding.All) {
                    var row = new DockPanel { Margin = new Thickness(0,3,0,3) };
                    var key = Theme.Label(b.Gesture, 14, Theme.Mint); DockPanel.SetDock(key, Dock.Right); row.Children.Add(key);
                    row.Children.Add(Theme.Label(b.Name, 14, Theme.Ink)); body.Children.Add(row);
                }
            } else {
                var mark = new Image { Source = Theme.Logo, Height = 70, Width = 70, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,4,0,10) };
                body.Children.Add(mark); Heading("Wordsmith");
                Paragraph("Version 1.0"); Paragraph("A desktop annotation tool for Windows. Draw over the screen, mark up a presentation, or sketch on a whiteboard or blackboard.");
            }
        }
        private void Heading(string text)
        {
            var heading = Theme.Label(text, 18, Theme.Ink, true); heading.Margin = new Thickness(0,4,0,8); body.Children.Add(heading);
        }
        private void Paragraph(string text)
        {
            var p = Theme.Label(text, 15, Theme.Muted); p.TextWrapping = TextWrapping.Wrap; p.LineHeight = 22;
            p.Margin = new Thickness(0,0,0,13); body.Children.Add(p);
        }
        private void Toggle(string name, string description, bool value, Action<bool> update)
        {
            var row = new DockPanel { Margin = new Thickness(0,2,0,12) };
            var thumb = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(7), Background = value ? Theme.Mint : Theme.Muted,
                HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            var track = Theme.Box(value ? Theme.Active : Theme.Hover, 9, 2); track.Width = 33; track.Height = 17; track.Child = thumb;
            var button = Theme.Button(track, name + (value ? " on" : " off"), Brushes.Transparent);
            button.Width = 43; button.Height = 32; button.VerticalAlignment = VerticalAlignment.Top; button.Margin = new Thickness(8,0,0,0);
            button.Click += delegate { update(!value); studio.SavePreferences(); Select("Settings"); };
            DockPanel.SetDock(button, Dock.Right); row.Children.Add(button);
            var labels = new StackPanel(); labels.Children.Add(Theme.Label(name, 15, Theme.Ink, true));
            var desc = Theme.Label(description, 14, Theme.Muted); desc.TextWrapping = TextWrapping.Wrap; desc.Margin = new Thickness(0,3,0,0);
            labels.Children.Add(desc); row.Children.Add(labels); body.Children.Add(row);
        }
    }
}
