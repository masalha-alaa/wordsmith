using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Wordsmith
{
    internal sealed class Toolbar : Window
    {
        private readonly Studio studio;
        private readonly StackPanel rail = new StackPanel(), tools = new StackPanel(), colors = new StackPanel();
        private readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        private readonly Popup flyout = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.AbsolutePoint };
        private readonly DispatcherTimer hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        private readonly DispatcherTimer dismiss = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        private string pending, opened;
        private Tool pen = Tool.Pen, shape = Tool.Line, pointer = Tool.Cursor;
        private Board board = Board.White;
        private readonly Border panel;
        private readonly Viewbox view;
        internal Toolbar(Studio studio)
        {
            this.studio = studio;
            Title = "Wordsmith"; Icon = Theme.Logo; FontFamily = Theme.UiFont; UseLayoutRounding = true;
            AllowsTransparency = true; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Transparent;
            SizeToContent = SizeToContent.WidthAndHeight; MaxWidth = 50; WindowStartupLocation = WindowStartupLocation.Manual;
            var logo = new Image { Source = Theme.Logo, Width = 32, Height = 32 };
            var grip = Theme.Box(Brushes.Transparent, 5, 0);
            grip.Height = 44; grip.Child = logo; grip.Cursor = Cursors.SizeAll;
            Tip(grip, "Wordsmith", "Drag to move the toolbar");
            grip.MouseLeftButtonDown += delegate { HideFlyout(); DragMove(); KeepOnScreen(); };
            rail.Children.Add(grip);
            Divider(rail);
            Row(rail, "Visible");
            rail.Children.Add(tools);
            Row(tools, "Pointer"); Row(tools, "Fade"); Row(tools, "Draw"); Row(tools, "Shape"); Row(tools, "Eraser"); Row(tools, "Size");
            Divider(tools);
            Row(tools, "Undo"); Row(tools, "Clear"); Row(tools, "Board"); Row(tools, "Camera"); Row(tools, "Menu");
            rail.Children.Add(colors); Divider(colors);
            var quick = new UniformGrid { Columns = 2, Width = 38, Height = 36, Margin = new Thickness(0, 1, 0, 4) };
            for (int i = 0; i < Studio.Quick.Length; i++) {
                int slot = i;
                var chip = ColorDot(Studio.Quick[i], 13);
                string cmd = "Quick" + i;
                var button = Theme.Button(chip, "Quick color " + (i+1), Brushes.Transparent);
                Tip(button, "Quick color " + (i+1), Binding.Hint(cmd));
                button.Click += delegate { HideFlyout(); studio.Run("Quick"+slot); };
                quick.Children.Add(button);
            }
            colors.Children.Add(quick);
            Row(colors, "Palette");
            panel = Theme.Box(Theme.Surface, 12, 4); panel.BorderThickness = new Thickness(1); panel.BorderBrush = Theme.Edge; panel.Child = rail;
            view = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = panel };
            Content = view;
            hover.Tick += delegate { hover.Stop(); if (pending != null && buttons[pending].IsMouseOver) ShowFlyout(pending); };
            dismiss.Tick += delegate {
                dismiss.Stop();
                if (opened != null && !buttons[opened].IsMouseOver && !flyout.Child.IsMouseOver) HideFlyout();
            };
            LocationChanged += delegate { HideFlyout(); };
            SourceInitialized += delegate { ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)).AddHook(studio.WheelMessage); };
            PreviewMouseWheel += RailWheel;
            Closed += delegate { HideFlyout(); };
            Refresh();
        }
        private static FrameworkElement ColorDot(string color, double size)
        {
            return new Ellipse { Width = size, Height = size, Fill = Theme.Brush(color), Stroke = Theme.Brush("#789095"), StrokeThickness = .7,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }
        private void RailWheel(object sender, MouseWheelEventArgs e) { if (studio.Wheel(e.Delta)) e.Handled = true; }
        internal void InitialPosition()
        {
            Rect area = Desktop.WorkAreaAtPixel(this, Desktop.Pointer());
            view.MaxHeight = Math.Max(150, area.Height-12);
            UpdateLayout();
            Left = double.IsNaN(studio.Prefs.RailLeft) || double.IsInfinity(studio.Prefs.RailLeft) ? area.Right-ActualWidth-18 : studio.Prefs.RailLeft;
            Top = double.IsNaN(studio.Prefs.RailTop) || double.IsInfinity(studio.Prefs.RailTop) ? area.Top+(area.Height-ActualHeight)/2 : studio.Prefs.RailTop;
            KeepOnScreen();
        }
        internal void KeepOnScreen()
        {
            Rect area = Desktop.WorkArea(this, new Point(Left + ActualWidth/2, Top + 18));
            view.MaxHeight = Math.Max(150, area.Height-12); UpdateLayout();
            Left = Desktop.Clamp(Left, area.Left, area.Right-ActualWidth); Top = Desktop.Clamp(Top, area.Top, area.Bottom-ActualHeight);
            studio.Prefs.RailLeft = Left; studio.Prefs.RailTop = Top;
        }
        private static void Divider(Panel parent)
        {
            parent.Children.Add(new Border { Height = 1, Background = Theme.Edge, Margin = new Thickness(7,4,7,4) });
        }
        private void Tip(FrameworkElement target, string name, string detail)
        {
            var stack = new StackPanel();
            stack.Children.Add(Theme.Label(name, 15, Theme.Ink, true));
            if (!string.IsNullOrEmpty(detail)) stack.Children.Add(Theme.Label(detail, 13, Theme.Muted));
            var tip = new ToolTip { Content = stack, Background = Theme.Panel, BorderBrush = Theme.Edge, Padding = new Thickness(9,5,9,5),
                HasDropShadow = false, Placement = PlacementMode.Mouse };
            target.ToolTip = tip;
            ToolTipService.SetInitialShowDelay(target, 600);
            target.ToolTipOpening += delegate(object sender, ToolTipEventArgs e) { if (!studio.Prefs.Tooltips || flyout.IsOpen) e.Handled = true; };
        }
        private bool Group(string id)
        { return id == "Pointer" || id == "Fade" || id == "Draw" || id == "Shape" || id == "Size" || id == "Board" || id == "Palette" || id == "Menu"; }
        private void Row(Panel parent, string id)
        {
            var b = Theme.Button(null, id, Brushes.Transparent);
            b.Width = 40; b.Height = id == "Palette" ? 27 : 33; b.Margin = new Thickness(0, .5, 0, .5);
            buttons.Add(id, b); parent.Children.Add(b);
            b.MouseEnter += delegate {
                if (Group(id) && id != "Menu" && id != "Palette") {
                    dismiss.Stop(); hover.Stop(); pending = id; hover.Start();
                } else if (opened != id) HideFlyout();
            };
            b.MouseLeave += delegate { if (pending == id) hover.Stop(); dismiss.Start(); };
            b.PreviewMouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (Group(id)) { ShowFlyout(id); e.Handled = true; }
            };
            b.Click += delegate {
                if (id == "Menu" || id == "Palette" || id == "Size") {
                    if (opened == id && id != "Size") HideFlyout(); else ShowFlyout(id);
                } else { HideFlyout(); studio.Run(Command(id)); }
            };
        }
        private string Command(string id)
        {
            switch (id) {
                case "Pointer": return pointer.ToString();
                case "Draw": return pen.ToString();
                case "Shape": return shape.ToString();
                case "Board": return board.ToString();
                default: return id;
            }
        }
        private bool Active(string id)
        {
            switch (id) {
                case "Pointer": case "Draw": case "Shape": case "Eraser": return Command(id) == studio.Tool.ToString();
                case "Visible": return studio.Visible;
                case "Fade": return studio.Prefs.FadeEnabled;
                case "Board": return studio.Board != Board.Desktop;
                default: return false;
            }
        }
        internal void Refresh()
        {
            switch (studio.Tool) {
                case Tool.Cursor: case Tool.Spotlight: pointer = studio.Tool; break;
                case Tool.Pen: case Tool.Marker: case Tool.Text: pen = studio.Tool; break;
                case Tool.Line: case Tool.Arrow: case Tool.Rectangle: case Tool.Ellipse: shape = studio.Tool; break;
            }
            if (studio.Board != Board.Desktop) board = studio.Board;
            tools.Visibility = studio.Visible ? Visibility.Visible : Visibility.Collapsed;
            foreach (var pair in buttons) {
                string id = pair.Key, command = Command(id);
                string name = Studio.TitleOf(command);
                bool active = Active(id);
                var grid = new Grid();
                if (id == "Size") {
                    var label = Theme.Label(studio.Prefs.Width.ToString()+" px", 13, Theme.Ink, true);
                    label.HorizontalAlignment = HorizontalAlignment.Center; grid.Children.Add(label);
                } else if (id == "Palette") {
                    var swatch = Theme.Box(new SolidColorBrush(studio.InkColor), 4, 0);
                    swatch.Width = 29; swatch.Height = 15; swatch.BorderThickness = new Thickness(1); swatch.BorderBrush = Theme.Muted;
                    grid.Children.Add(swatch);
                } else {
                    string glyph = id == "Board" ? "Board" : id == "Visible" && !studio.Visible ? "Hidden" : command;
                    grid.Children.Add(Theme.Glyph(glyph, active ? Theme.Mint : Theme.Ink, 19));
                }
                if (id == "Draw" || id == "Shape" || id == "Pointer" || id == "Board" || id == "Fade") {
                    var dot = new Ellipse { Width = 2.5, Height = 2.5, Fill = active ? Theme.Mint : Theme.Muted,
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0,0,4,4) };
                    grid.Children.Add(dot);
                }
                pair.Value.Content = grid; pair.Value.Background = active ? Theme.Active : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetName(pair.Value, name);
                if (pair.Value.ToolTip == null) Tip(pair.Value, name, Binding.Hint(command));
                else {
                    var stack = (StackPanel)((ToolTip)pair.Value.ToolTip).Content;
                    ((TextBlock)stack.Children[0]).Text = name;
                    if (stack.Children.Count > 1) ((TextBlock)stack.Children[1]).Text = Binding.Hint(command);
                }
            }
        }
        internal void HideFlyout()
        {
            hover.Stop(); dismiss.Stop(); pending = null; opened = null; flyout.IsOpen = false;
        }
        private void ShowFlyout(string id)
        {
            HideFlyout(); opened = id;
            var stack = new StackPanel();
            var header = Theme.Label(Studio.TitleOf(id), 16, Theme.Ink, true);
            header.Margin = new Thickness(9,5,9,8); stack.Children.Add(header);
            switch (id) {
                case "Pointer": Options(stack, "Cursor", "Spotlight"); break;
                case "Draw": Options(stack, "Pen", "Marker", "Text"); break;
                case "Shape": Options(stack, "Line", "Ellipse", "Rectangle", "Arrow"); break;
                case "Board": Options(stack, "Desktop", "White", "Black"); break;
                case "Menu": Options(stack, "Settings", "Help", "About", "Close"); break;
                case "Fade":
                    Option(stack, "Off", "FadeOff", !studio.Prefs.FadeEnabled, "");
                    for (int i = 0; i < Studio.Lifetimes.Length; i++)
                        Option(stack, Studio.FadeNames[i], "Fade"+i, studio.Prefs.FadeEnabled && studio.Prefs.FadeIndex == i, Studio.Lifetimes[i]+" s");
                    break;
                case "Size":
                    for (int i = 0; i < Studio.Widths.Length; i++) {
                        int width = Studio.Widths[i];
                        Option(stack, Studio.SizeNames[i], "Size"+width, studio.Prefs.Width == width, width+" px");
                    }
                    break;
                case "Palette":
                    var palette = new UniformGrid { Columns = 4 };
                    foreach (string color in Studio.Palette) {
                        string selected = color;
                        var b = Theme.Button(ColorDot(color, 24), color, studio.InkColor == Theme.ColorOf(color) ? Theme.Active : Brushes.Transparent);
                        b.Width = 37; b.Height = 34; b.Click += delegate { HideFlyout(); studio.SetColor(selected); };
                        palette.Children.Add(b);
                    }
                    stack.Children.Add(palette); break;
            }
            var wrap = Theme.Box(Theme.Panel, 9, 5); wrap.BorderBrush = Theme.Edge; wrap.BorderThickness = new Thickness(1); wrap.Child = stack;
            wrap.UseLayoutRounding = true;
            wrap.MouseEnter += delegate { dismiss.Stop(); }; wrap.MouseLeave += delegate { dismiss.Start(); };
            wrap.PreviewMouseWheel += RailWheel;
            wrap.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var origin = view.PointToScreen(new Point(0,0));
            var transform = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            Point anchor = transform.Transform(buttons[id].PointToScreen(new Point(0,0)));
            Point railOrigin = transform.Transform(origin); Rect work = Desktop.WorkAreaAtPixel(this, origin);
            double x = railOrigin.X + view.ActualWidth + 3;
            if (x + wrap.DesiredSize.Width > work.Right) x = railOrigin.X-wrap.DesiredSize.Width-3;
            flyout.HorizontalOffset = Desktop.Clamp(x, work.Left, work.Right-wrap.DesiredSize.Width);
            flyout.VerticalOffset = Desktop.Clamp(anchor.Y-3, work.Top, work.Bottom-wrap.DesiredSize.Height);
            flyout.Child = wrap; flyout.PlacementTarget = buttons[id]; flyout.IsOpen = true;
        }
        private void Options(Panel stack, params string[] commands)
        {
            foreach (string cmd in commands)
                Option(stack, Studio.TitleOf(cmd), cmd, cmd == studio.Tool.ToString() || cmd == studio.Board.ToString(), Binding.Hint(cmd));
        }
        private void Option(Panel stack, string label, string command, bool selected, string hint)
        {
            var line = new DockPanel { Margin = new Thickness(8,0,10,0) };
            var check = Theme.Glyph("Check", selected ? Theme.Mint : Brushes.Transparent, 13);
            check.Margin = new Thickness(0,0,7,0); DockPanel.SetDock(check, Dock.Left); line.Children.Add(check);
            var key = Theme.Label(hint, 15, Theme.Muted); DockPanel.SetDock(key, Dock.Right); line.Children.Add(key);
            var title = Theme.Label(label, 15, selected ? Theme.Mint : Theme.Ink, selected); title.Margin = new Thickness(0,0,16,0); line.Children.Add(title);
            var button = Theme.Button(line, label, selected ? Theme.Active : Brushes.Transparent); button.Height = 36; button.MinWidth = 190;
            button.Click += delegate { HideFlyout(); studio.Run(command); };
            stack.Children.Add(button);
        }
    }
}
