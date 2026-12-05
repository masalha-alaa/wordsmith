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
        private readonly DispatcherTimer hover = new DispatcherTimer { Interval = Timing.HoverDelay };
        private readonly DispatcherTimer dismiss = new DispatcherTimer { Interval = Timing.DismissDelay };
        private string pending, opened;
        private Tool pen = Defaults.DrawTool, shape = Defaults.ShapeTool, pointer = Defaults.PointerTool;
        private Board board = Defaults.BoardTool;
        private readonly Border panel;
        private readonly Viewbox view;
        internal Toolbar(Studio studio)
        {
            this.studio = studio;
            Title = AppInfo.Name; Icon = Theme.Logo; FontFamily = AppFonts.Family;
            AllowsTransparency = true; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Transparent;
            SizeToContent = SizeToContent.WidthAndHeight; MaxWidth = ToolbarLayout.MaximumWidth; WindowStartupLocation = WindowStartupLocation.Manual;
            var logo = new Image { Source = Theme.Logo, Width = ToolbarLayout.LogoSize, Height = ToolbarLayout.LogoSize };
            var grip = Theme.Box(Brushes.Transparent, ToolbarLayout.GripRadius, 0);
            grip.Height = ToolbarLayout.GripHeight; grip.Child = logo; grip.Cursor = Cursors.SizeAll;
            Tip(grip, AppInfo.Name, UiText.DragToolbar);
            grip.MouseLeftButtonDown += delegate { HideFlyout(); DragMove(); KeepOnScreen(); };
            rail.Children.Add(grip);
            Divider(rail);
            Row(rail, CommandIds.Visible);
            rail.Children.Add(tools);
            foreach (string id in ToolPresets.DrawingRows) Row(tools, id);
            Divider(tools);
            foreach (string id in ToolPresets.ActionRows) Row(tools, id);
            rail.Children.Add(colors); Divider(colors);
            var quick = new UniformGrid { Columns = ToolbarLayout.QuickColorColumns, Width = ToolbarLayout.QuickColorWidth,
                Height = ToolbarLayout.QuickColorHeight, Margin = ToolbarLayout.QuickColorMargin };
            for (int i = 0; i < ToolPresets.Quick.Length; i++) {
                int slot = i;
                var chip = ColorDot(ToolPresets.Quick[i], ToolbarLayout.QuickDotSize);
                string cmd = CommandIds.Quick + i;
                var button = Theme.Button(chip, UiText.QuickColorPrefix + (i+1), Brushes.Transparent);
                Tip(button, UiText.QuickColorPrefix + (i+1), Binding.Hint(cmd));
                button.Click += delegate { HideFlyout(); studio.Run(CommandIds.Quick+slot); };
                quick.Children.Add(button);
            }
            colors.Children.Add(quick);
            Row(colors, CommandIds.Palette);
            panel = Theme.Box(ThemeColors.Surface, ToolbarLayout.CornerRadius, ToolbarLayout.Padding);
            panel.BorderThickness = ControlLayout.Border;
            panel.BorderBrush = ThemeColors.Edge;
            panel.Child = rail;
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
            return new Ellipse { Width = size, Height = size, Fill = Theme.Brush(color), Stroke = ThemeColors.SwatchOutline, StrokeThickness = ToolbarLayout.DotOutlineWidth,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }
        private void RailWheel(object sender, MouseWheelEventArgs e) { if (studio.Wheel(e.Delta)) e.Handled = true; }
        internal void InitialPosition()
        {
            Rect area = Desktop.WorkAreaAtPixel(this, Desktop.Pointer());
            view.MaxHeight = Math.Max(ToolbarLayout.MinimumViewHeight, area.Height-ToolbarLayout.ScreenVerticalMargin);
            UpdateLayout();
            Left = double.IsNaN(studio.Prefs.RailLeft) || double.IsInfinity(studio.Prefs.RailLeft)
                ? area.Right - ActualWidth - ToolbarLayout.DefaultRightMargin : studio.Prefs.RailLeft;
            Top = double.IsNaN(studio.Prefs.RailTop) || double.IsInfinity(studio.Prefs.RailTop) ? area.Top+(area.Height-ActualHeight)/2 : studio.Prefs.RailTop;
            KeepOnScreen();
        }
        internal void KeepOnScreen()
        {
            Rect area = Desktop.WorkArea(this, new Point(Left + ActualWidth/2, Top + ToolbarLayout.GripAnchorY));
            view.MaxHeight = Math.Max(ToolbarLayout.MinimumViewHeight, area.Height-ToolbarLayout.ScreenVerticalMargin); UpdateLayout();
            Left = Desktop.Clamp(Left, area.Left, area.Right-ActualWidth); Top = Desktop.Clamp(Top, area.Top, area.Bottom-ActualHeight);
            studio.Prefs.RailLeft = Left; studio.Prefs.RailTop = Top;
        }
        private static void Divider(Panel parent)
        {
            parent.Children.Add(new Border { Height = ControlLayout.BorderWidth, Background = ThemeColors.Edge, Margin = ToolbarLayout.DividerMargin });
        }
        private void Tip(FrameworkElement target, string name, string detail)
        {
            var stack = new StackPanel();
            stack.Children.Add(Theme.Label(name, AppFonts.TooltipHeading, ThemeColors.Ink, true));
            if (!string.IsNullOrEmpty(detail)) stack.Children.Add(Theme.Label(detail, AppFonts.TooltipDetail, ThemeColors.Muted));
            var tip = new ToolTip { Content = stack, Background = ThemeColors.Panel, BorderBrush = ThemeColors.Edge, Padding = ToolbarLayout.TooltipPadding,
                HasDropShadow = false, Placement = PlacementMode.Mouse };
            target.ToolTip = tip;
            ToolTipService.SetInitialShowDelay(target, Timing.TooltipDelayMilliseconds);
            target.ToolTipOpening += delegate(object sender, ToolTipEventArgs e) { if (!studio.Prefs.Tooltips || flyout.IsOpen) e.Handled = true; };
        }
        private bool Group(string id)
        {
            return id == CommandIds.Pointer || id == CommandIds.Fade || id == CommandIds.Draw || id == CommandIds.Shape
                || id == CommandIds.Size || id == CommandIds.Board || id == CommandIds.Palette || id == CommandIds.Menu;
        }
        private void Row(Panel parent, string id)
        {
            var b = Theme.Button(null, id, Brushes.Transparent);
            b.Width = ToolbarLayout.ButtonWidth;
            b.Height = id == CommandIds.Palette ? ToolbarLayout.SwatchButtonHeight : ToolbarLayout.ButtonHeight;
            b.Margin = ToolbarLayout.ButtonMargin;
            buttons.Add(id, b); parent.Children.Add(b);
            b.MouseEnter += delegate {
                if (Group(id) && id != CommandIds.Menu && id != CommandIds.Palette) {
                    dismiss.Stop(); hover.Stop(); pending = id; hover.Start();
                } else if (opened != id) HideFlyout();
            };
            b.MouseLeave += delegate { if (pending == id) hover.Stop(); dismiss.Start(); };
            b.PreviewMouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (Group(id)) { ShowFlyout(id); e.Handled = true; }
            };
            b.Click += delegate {
                if (id == CommandIds.Menu || id == CommandIds.Palette || id == CommandIds.Size) {
                    if (opened == id && id != CommandIds.Size) HideFlyout(); else ShowFlyout(id);
                } else { HideFlyout(); studio.Run(Command(id)); }
            };
        }
        private string Command(string id)
        {
            switch (id) {
                case CommandIds.Pointer: return pointer.ToString();
                case CommandIds.Draw: return pen.ToString();
                case CommandIds.Shape: return shape.ToString();
                case CommandIds.Board: return board.ToString();
                default: return id;
            }
        }
        private bool Active(string id)
        {
            switch (id) {
                case CommandIds.Pointer: case CommandIds.Draw: case CommandIds.Shape: case CommandIds.Eraser: return Command(id) == studio.Tool.ToString();
                case CommandIds.Visible: return studio.Visible;
                case CommandIds.Fade: return studio.Prefs.FadeEnabled;
                case CommandIds.Board: return studio.Board != Board.Desktop;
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
                if (id == CommandIds.Size) {
                    var label = Theme.Label(studio.Prefs.Width.ToString()+UiText.PixelSuffix, AppFonts.PenWidthReadout, ThemeColors.Muted, true);
                    label.HorizontalAlignment = HorizontalAlignment.Center; grid.Children.Add(label);
                } else if (id == CommandIds.Palette) {
                    var swatch = Theme.Box(new SolidColorBrush(studio.InkColor), ToolbarLayout.SwatchRadius, 0);
                    swatch.Width = ToolbarLayout.SwatchWidth;
                    swatch.Height = ToolbarLayout.SwatchHeight;
                    swatch.BorderThickness = ControlLayout.Border;
                    swatch.BorderBrush = ThemeColors.Muted;
                    grid.Children.Add(swatch);
                } else {
                    string glyph = id == CommandIds.Board ? CommandIds.Board : id == CommandIds.Visible && !studio.Visible ? IconPaths.Hidden : command;
                    grid.Children.Add(Theme.Glyph(glyph, active ? ThemeColors.Mint : ThemeColors.Ink, ToolbarLayout.IconSize));
                }
                if (id == CommandIds.Draw || id == CommandIds.Shape || id == CommandIds.Pointer || id == CommandIds.Board || id == CommandIds.Fade) {
                    var dot = new Ellipse { Width = ToolbarLayout.GroupDotSize, Height = ToolbarLayout.GroupDotSize, Fill = active ? ThemeColors.Mint : ThemeColors.Muted,
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = ToolbarLayout.GroupDotMargin };
                    grid.Children.Add(dot);
                }
                pair.Value.Content = grid; pair.Value.Background = active ? ThemeColors.Active : Brushes.Transparent;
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
            var header = Theme.Label(Studio.TitleOf(id), AppFonts.MenuHeading, ThemeColors.Muted, true);
            header.Margin = ToolbarLayout.FlyoutHeadingMargin; stack.Children.Add(header);
            switch (id) {
                case CommandIds.Pointer: Options(stack, ToolPresets.PointerModes); break;
                case CommandIds.Draw: Options(stack, ToolPresets.DrawingTools); break;
                case CommandIds.Shape: Options(stack, ToolPresets.Shapes); break;
                case CommandIds.Board: Options(stack, ToolPresets.Surfaces); break;
                case CommandIds.Menu: Options(stack, ToolPresets.MenuItems); break;
                case CommandIds.Fade:
                    Option(stack, UiText.Off, CommandIds.FadeOff, !studio.Prefs.FadeEnabled, "");
                    for (int i = 0; i < ToolPresets.Lifetimes.Length; i++)
                        Option(stack, ToolPresets.FadeNames[i], CommandIds.Fade+i,
                            studio.Prefs.FadeEnabled && studio.Prefs.FadeIndex == i, ToolPresets.Lifetimes[i]+UiText.SecondsSuffix);
                    break;
                case CommandIds.Size:
                    for (int i = 0; i < ToolPresets.Widths.Length; i++) {
                        int width = ToolPresets.Widths[i];
                        Option(stack, ToolPresets.SizeNames[i], CommandIds.Size+width, studio.Prefs.Width == width, width+UiText.PixelSuffix);
                    }
                    break;
                case CommandIds.Palette:
                    var palette = new UniformGrid { Columns = ToolbarLayout.PaletteColumns };
                    foreach (string color in ToolPresets.Palette) {
                        string selected = color;
                        var b = Theme.Button(ColorDot(color, ToolbarLayout.PaletteDotSize), color,
                            studio.InkColor == Theme.ColorOf(color) ? ThemeColors.Active : Brushes.Transparent);
                        b.Width = ToolbarLayout.PaletteButtonWidth;
                        b.Height = ToolbarLayout.PaletteButtonHeight;
                        b.Click += delegate { HideFlyout(); studio.SetColor(selected); };
                        palette.Children.Add(b);
                    }
                    stack.Children.Add(palette); break;
            }
            var wrap = Theme.Box(ThemeColors.Panel, ToolbarLayout.FlyoutRadius, ToolbarLayout.FlyoutPadding);
            wrap.BorderBrush = ThemeColors.Edge;
            wrap.BorderThickness = ControlLayout.Border;
            wrap.Child = stack;
            wrap.MouseEnter += delegate { dismiss.Stop(); }; wrap.MouseLeave += delegate { dismiss.Start(); };
            wrap.PreviewMouseWheel += RailWheel;
            wrap.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var origin = view.PointToScreen(new Point(0,0));
            var transform = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            Point anchor = transform.Transform(buttons[id].PointToScreen(new Point(0,0)));
            Point railOrigin = transform.Transform(origin); Rect work = Desktop.WorkAreaAtPixel(this, origin);
            double x = railOrigin.X + view.ActualWidth + ToolbarLayout.FlyoutGap;
            if (x + wrap.DesiredSize.Width > work.Right) x = railOrigin.X-wrap.DesiredSize.Width-ToolbarLayout.FlyoutGap;
            flyout.HorizontalOffset = Desktop.Clamp(x, work.Left, work.Right-wrap.DesiredSize.Width);
            flyout.VerticalOffset = Desktop.Clamp(anchor.Y-ToolbarLayout.FlyoutTopOffset, work.Top, work.Bottom-wrap.DesiredSize.Height);
            flyout.Child = wrap; flyout.PlacementTarget = buttons[id]; flyout.IsOpen = true;
        }
        private void Options(Panel stack, params string[] commands)
        {
            foreach (string cmd in commands)
                Option(stack, Studio.TitleOf(cmd), cmd, cmd == studio.Tool.ToString() || cmd == studio.Board.ToString(), Binding.Hint(cmd));
        }
        private void Option(Panel stack, string label, string command, bool selected, string hint)
        {
            var line = new DockPanel { Margin = ToolbarLayout.OptionMargin };
            var check = Theme.Glyph(IconPaths.Check, selected ? ThemeColors.Mint : Brushes.Transparent, ToolbarLayout.CheckIconSize);
            check.Margin = ToolbarLayout.CheckMargin; DockPanel.SetDock(check, Dock.Left); line.Children.Add(check);
            var key = Theme.Label(hint, AppFonts.MenuHint, ThemeColors.Muted); DockPanel.SetDock(key, Dock.Right); line.Children.Add(key);
            var title = Theme.Label(label, AppFonts.MenuLabel, selected ? ThemeColors.Mint : ThemeColors.Ink);
            // TextOptions.SetTextFormattingMode(title, AppFonts.MenuLabelFormatting);
            title.Margin = ToolbarLayout.OptionLabelMargin;
            line.Children.Add(title);
            var button = Theme.Button(line, label, selected ? ThemeColors.Active : Brushes.Transparent);
            button.Height = ToolbarLayout.OptionHeight;
            button.MinWidth = ToolbarLayout.MinimumOptionWidth;
            button.Click += delegate { HideFlyout(); studio.Run(command); };
            stack.Children.Add(button);
        }
    }
}
