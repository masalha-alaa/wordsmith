using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Wordsmith
{
    internal sealed class Toolbar : Window
    {
        private readonly Studio studio;
        private readonly PenSizeBadge penSizeBadge = new PenSizeBadge { IsHitTestVisible = false };
        private readonly Border folding = new Border { ClipToBounds = true };
        private bool expanded = true;
        private string recentCustomColor;
        private readonly Ellipse[] quickDots = new Ellipse[ToolPresets.Quick.Length];
        private readonly StackPanel rail = new StackPanel(), tools = new StackPanel(), colors = new StackPanel();
        private readonly Border grip = Theme.Box(Brushes.Transparent, ToolbarLayout.GripRadius, 0);
        private readonly MenuItem rotate = new MenuItem();
        private readonly UniformGrid quick = new UniformGrid { Columns = ToolbarLayout.QuickColorColumns };
        private readonly List<Border> dividers = new List<Border>();
        internal bool Horizontal { get { return rail.Orientation == Orientation.Horizontal; } }
        internal Point CenterPixel { get { return PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2)); } }
        private readonly Dictionary<string, Button> buttons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Action<Panel>> drawingControls;
        private readonly Popup flyout = new Popup { AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Relative };
        private readonly DispatcherTimer hover = new DispatcherTimer { Interval = Timing.HoverDelay };
        private readonly DispatcherTimer dismiss = new DispatcherTimer { Interval = Timing.DismissDelay };
        private readonly DispatcherTimer hintDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Timing.TooltipDelayMilliseconds) };
        private readonly DispatcherTimer hintDuration = new DispatcherTimer();
        private FrameworkElement hintOwner;
        private string pending, opened;
        private ContextMenu openShapeMenu;
        private readonly Canvas flyoutSurface = new Canvas();
        private Rect flyoutBounds;
        private bool flyoutBeforeRail;
        private readonly Dictionary<string, Border> flyoutPanels = new Dictionary<string, Border>();
        private readonly Dictionary<string, Size> flyoutSizes = new Dictionary<string, Size>();
        private readonly Dictionary<string, Size> constrainedFlyoutSizes = new Dictionary<string, Size>();
        private Size flyoutLimit = new Size(double.PositiveInfinity, double.PositiveInfinity);
        private CustomShape[] measuredShapes = new CustomShape[0];
        private int? measuredStepsRestart;
        private bool measuredPenControls;
        private Tool pen = Defaults.DrawTool, shape = Defaults.ShapeTool, pointer = Defaults.PointerTool;
        private readonly Border panel;
        private readonly Viewbox view;
        internal Toolbar(Studio studio)
        {
            this.studio = studio;
            drawingControls = new Dictionary<string, Action<Panel>> {
                { CommandIds.Pen, AddPenSmoothnessControls },
                { CommandIds.NumberSteps, AddNumberStepControls }
            };
            Title = AppInfo.Name; Icon = Theme.Logo; FontFamily = AppFonts.Family;
            AllowsTransparency = true; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Transparent;
            SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.Manual;
            var logo = new Image { Source = Theme.Logo, Width = ToolbarLayout.LogoSize, Height = ToolbarLayout.LogoSize };
            grip.Child = logo; grip.Cursor = Cursors.SizeAll;
            Tip(grip, AppInfo.Name, UiText.DragToolbar);
            grip.MouseLeftButtonDown += delegate { HideFlyout(); DragMove(); KeepOnScreen(); };
            var gripMenu = Theme.ContextMenu();
            var import = new MenuItem { Header = CommandIds.Import };
            var export = new MenuItem { Header = CommandIds.Export };
            import.Click += delegate { studio.Run(CommandIds.Import); };
            export.Click += delegate { studio.Run(CommandIds.Export); };
            gripMenu.Items.Add(import);
            gripMenu.Items.Add(export);
            gripMenu.Items.Add(new Separator {
                Style = (Style)gripMenu.Resources[typeof(Separator)], Background = ThemeColors.Edge
            });
            rotate.Click += delegate {
                studio.Prefs.HorizontalToolbar = !Horizontal;
                ApplyOrientation();
                Refresh();
                KeepOnScreen();
                studio.SavePreferences();
            };
            gripMenu.Items.Add(rotate);
            var hide = new MenuItem { Header = UiText.HideToolbar };
            hide.Click += delegate { studio.HideToTray(); };
            gripMenu.Items.Add(hide);
            gripMenu.Opened += delegate { CloseHoverHint(); HideFlyout(); };
            AttachContextMenu(grip, gripMenu, () => Horizontal ? PlacementMode.Bottom :
                Desktop.OnRightHalf(CenterPixel) ? PlacementMode.Left : PlacementMode.Right);
            rail.Children.Add(grip);
            dividers.Add(Divider(rail));
            Row(rail, CommandIds.Visible);
            folding.Child = tools; rail.Children.Add(folding);
            foreach (string id in ToolPresets.DrawingRows) Row(tools, id);
            dividers.Add(Divider(tools));
            foreach (string id in ToolPresets.ActionRows) Row(tools, id);
            tools.Children.Add(colors); dividers.Add(Divider(colors));
            for (int i = 0; i < ToolPresets.Quick.Length; i++) {
                int slot = i;
                var chip = quickDots[i] = ColorDot(studio.Prefs.QuickColors[i], ToolbarLayout.QuickDotSize);
                string cmd = CommandIds.Quick + i;
                var button = Theme.Button(chip, UiText.QuickColorPrefix + (i+1), Brushes.Transparent);
                Tip(button, UiText.QuickColorPrefix + (i+1), studio.ShortcutHint(cmd));
                button.Click += delegate { HideFlyout(); studio.Run(CommandIds.Quick+slot); };
                ((ToolTip)button.ToolTip).Opened += delegate {
                    var labels = (StackPanel)((ToolTip)button.ToolTip).Content;
                    SetTipDetail((TextBlock)labels.Children[1], studio.ShortcutHint(cmd));
                };
                quick.Children.Add(button);
            }
            colors.Children.Add(quick);
            Row(colors, CommandIds.Palette);
            ApplyOrientation();
            panel = Theme.Box(ThemeColors.Surface, ToolbarLayout.CornerRadius, ToolbarLayout.Padding);
            panel.BorderThickness = ControlLayout.Border;
            panel.BorderBrush = ThemeColors.Edge;
            panel.Child = rail;
            // Keep right-clicks on the grip, but place its menu against the visible outer border.
            gripMenu.PlacementTarget = panel;
            view = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = panel };
            Content = view;
            flyout.Child = flyoutSurface;
            flyout.PlacementTarget = view;
            PreviewMouseDown += delegate { studio.Overlay.CommitTextEdit(); };
            flyoutSurface.PreviewMouseDown += delegate { studio.Overlay.CommitTextEdit(); };
            hintDelay.Tick += delegate { ShowHoverHint(); };
            hintDuration.Tick += delegate { CloseHoverHint(); };
            hover.Tick += delegate { hover.Stop(); if (pending != null) ShowFlyout(pending); };
            dismiss.Tick += delegate {
                dismiss.Stop();
                if (openShapeMenu == null && opened != null && pending == null && !buttons[opened].IsMouseOver &&
                    !flyoutSurface.IsMouseOver && !flyoutSurface.IsMouseCaptureWithin) HideFlyout();
            };
            flyoutSurface.IsMouseCaptureWithinChanged += delegate {
                if (!flyoutSurface.IsMouseCaptureWithin && opened != null) dismiss.Start();
            };
            LocationChanged += delegate { CloseHoverHint(); HideFlyout(); };
            DpiChanged += delegate { HideFlyout(); flyoutSizes.Clear(); constrainedFlyoutSizes.Clear(); };
            SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(studio.WheelMessage); };
            PreviewMouseWheel += RailWheel;
            Closed += delegate { CloseHoverHint(); HideFlyout(); };
            Refresh();
        }
        private void ApplyOrientation()
        {
            // Finish any fold in progress before switching its animation axis.
            folding.BeginAnimation(Horizontal ? WidthProperty : HeightProperty, null);
            folding.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            rail.Orientation = tools.Orientation = colors.Orientation =
                studio.Prefs.HorizontalToolbar ? Orientation.Horizontal : Orientation.Vertical;
            // Limit the window itself so dialogs anchor to the visible toolbar from the first show.
            MaxWidth = Horizontal ? double.PositiveInfinity : ToolbarLayout.ThicknessLimit;
            MaxHeight = Horizontal ? ToolbarLayout.ThicknessLimit : double.PositiveInfinity;
            rotate.Header = Horizontal ? UiText.VerticalToolbar : UiText.HorizontalToolbar;
            SizeControl(grip, double.NaN, ToolbarLayout.GripHeight);
            SizeControl(quick, ToolbarLayout.QuickColorWidth, ToolbarLayout.QuickColorHeight, ToolbarLayout.QuickColorMargin);
            foreach (var divider in dividers)
                SizeControl(divider, double.NaN, ControlLayout.BorderWidth, ToolbarLayout.DividerMargin);
            foreach (var pair in buttons) {
                double height = pair.Key == CommandIds.Palette ? ToolbarLayout.SwatchButtonHeight : ToolbarLayout.ButtonHeight;
                SizeControl(pair.Value, ToolbarLayout.ButtonWidth, height, ToolbarLayout.ButtonMargin);
            }
        }
        private void SizeControl(FrameworkElement control, double width, double height, Thickness margin = default(Thickness))
        {
            control.Width = Horizontal ? height : width;
            control.Height = Horizontal ? width : height;
            control.Margin = Horizontal ? new Thickness(margin.Top, margin.Left, margin.Bottom, margin.Right) : margin;
        }
        internal static Ellipse ColorDot(string color, double size)
        {
            return new Ellipse { Width = size, Height = size, Fill = color == null ? Brushes.Transparent : Theme.Brush(color),
                Stroke = ThemeColors.SwatchOutline, StrokeThickness = ToolbarLayout.DotOutlineWidth,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }
        private void RailWheel(object sender, MouseWheelEventArgs e) { if (studio.Wheel(e.Delta)) e.Handled = true; }
        internal void InitialPosition()
        {
            Point home = Desktop.Pointer();
            var prefs = studio.Prefs;
            // Saved positions use system-DPI units, including preferences from older versions.
            double units = Desktop.SystemScale;
            bool saved = !double.IsNaN(prefs.RailLeft) && !double.IsInfinity(prefs.RailLeft)
                && !double.IsNaN(prefs.RailTop) && !double.IsInfinity(prefs.RailTop);
            if (saved) home = new Point(prefs.RailLeft * units, prefs.RailTop * units);
            PlaceOnScreen(home, !saved);
        }
        internal void KeepOnScreen()
        {
            PlaceOnScreen(PointToScreen(new Point()), false);
        }
        private void PlaceOnScreen(Point origin, bool useDefault)
        {
            Rect area = Desktop.WorkArea(origin);
            double scale = Desktop.MonitorScale(origin);
            double length = Math.Max(ToolbarLayout.MinimumViewLength,
                (Horizontal ? area.Width : area.Height) / scale - ToolbarLayout.ScreenMargin);
            view.MaxWidth = Horizontal ? length : ToolbarLayout.ThicknessLimit;
            view.MaxHeight = Horizontal ? ToolbarLayout.ThicknessLimit : length;
            UpdateLayout();
            // On first placement the window is still hidden and has no arranged size.
            view.Measure(new Size(view.MaxWidth, view.MaxHeight));
            double width = view.DesiredSize.Width * scale, height = view.DesiredSize.Height * scale;
            double x = useDefault ? area.Right - width - ToolbarLayout.DefaultRightMargin * scale : origin.X;
            double y = useDefault ? area.Top + (area.Height - height) / 2 : origin.Y;
            x = Desktop.Clamp(x, area.Left, area.Right - width);
            y = Desktop.Clamp(y, area.Top, area.Bottom - height);
            Desktop.Place(this, x, y);
            studio.Prefs.RailLeft = x / Desktop.SystemScale;
            studio.Prefs.RailTop = y / Desktop.SystemScale;
        }
        internal double? MenuButtonBottom {
            get {
                var menu = buttons[CommandIds.Menu];
                return menu.IsVisible && menu.ActualHeight > 0
                    ? (double?)menu.TranslatePoint(new Point(0, menu.ActualHeight), this).Y : null;
            }
        }
        private static Border Divider(Panel parent)
        {
            var divider = new Border { Height = ControlLayout.BorderWidth, Background = ThemeColors.Edge, Margin = ToolbarLayout.DividerMargin };
            parent.Children.Add(divider);
            return divider;
        }
        private bool HintEnabled(FrameworkElement target)
        {
            // Tooltips controls toolbar names and shortcuts. Keep instructions inside flyouts available.
            return studio.Prefs.Tooltips || flyoutSurface.IsAncestorOf(target);
        }
        private void Tip(FrameworkElement target, string name, string detail)
        {
            var stack = new StackPanel();
            stack.Children.Add(Theme.Label(name, AppFonts.TooltipHeading, ThemeColors.Ink, true));
            var description = Theme.Label(detail, AppFonts.TooltipDetail, ThemeColors.Muted);
            SetTipDetail(description, detail);
            stack.Children.Add(description);
            var tip = new ToolTip { Content = stack, Background = ThemeColors.Panel, BorderBrush = ThemeColors.Edge, Padding = ToolbarLayout.TooltipPadding,
                HasDropShadow = false, Placement = PlacementMode.Mouse, PlacementTarget = target };
            target.ToolTip = tip;
            target.MouseEnter += delegate {
                CloseHoverHint();
                if (!HintEnabled(target)) return;
                hintOwner = target;
                hintDelay.Start();
            };
            target.MouseLeave += delegate {
                if (hintOwner == target) CloseHoverHint();
                else if (tip.IsOpen) tip.IsOpen = false;
            };
            target.PreviewMouseDown += delegate { CloseHoverHint(); };
            target.ToolTipOpening += delegate(object sender, ToolTipEventArgs e) {
                // Pointer hints have their own timer. WPF can still service keyboard tooltip requests.
                if (target.IsMouseOver || hintOwner == target || !HintEnabled(target) || pending != null || flyout.IsOpen) e.Handled = true;
            };
        }
        private void ShowHoverHint()
        {
            hintDelay.Stop();
            if (hintOwner == null) return;
            if (!hintOwner.IsVisible || !HintEnabled(hintOwner) || pending != null || (opened != null && buttons[opened] == hintOwner)) {
                CloseHoverHint();
                return;
            }
            if (flyout.IsOpen && !flyoutSurface.IsAncestorOf(hintOwner)) HideFlyout();
            ((ToolTip)hintOwner.ToolTip).IsOpen = true;
            hintDuration.Interval = TimeSpan.FromMilliseconds(ToolTipService.GetShowDuration(hintOwner));
            hintDuration.Start();
        }
        private void CloseHoverHint()
        {
            hintDelay.Stop();
            hintDuration.Stop();
            if (hintOwner != null) ((ToolTip)hintOwner.ToolTip).IsOpen = false;
            hintOwner = null;
        }
        private static void SetTipDetail(TextBlock label, string text)
        {
            label.Text = text;
            label.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }
        private static bool OpensOnHover(string id)
        {
            return id == CommandIds.Pointer || id == CommandIds.Fade || id == CommandIds.Draw || id == CommandIds.Shape
                || id == CommandIds.Size || id == CommandIds.Board || id == CommandIds.Eraser || id == CommandIds.Camera;
        }
        private static bool Group(string id)
        {
            return OpensOnHover(id) || id == CommandIds.Palette || id == CommandIds.Menu;
        }
        private void Row(Panel parent, string id)
        {
            var b = Theme.Button(null, id, Brushes.Transparent);
            if (id == CommandIds.Size) {
                b.Content = penSizeBadge;
                System.Windows.Automation.AutomationProperties.SetName(b, UiText.PenSize);
            }
            buttons.Add(id, b); parent.Children.Add(b);
            b.MouseEnter += delegate {
                if (OpensOnHover(id)) {
                    dismiss.Stop(); hover.Stop(); pending = id; hover.Start();
                } else if (opened != id) {
                    hover.Stop(); pending = null;
                    if (opened != null) dismiss.Start();
                } else dismiss.Stop();
            };
            b.MouseLeave += delegate {
                if (pending == id) { hover.Stop(); pending = null; }
                if (pending == null) dismiss.Start();
            };
            b.Click += delegate {
                if (id == CommandIds.Camera) {
                    studio.Run(CommandIds.Camera);
                    return;
                }
                string command = Command(id);
                bool alreadyOpen = opened == id && flyout.IsOpen;
                bool keepOpen = id == CommandIds.Draw && alreadyOpen && !Active(id) && drawingControls.ContainsKey(command);
                if (id != CommandIds.Menu && id != CommandIds.Palette && id != CommandIds.Size)
                    studio.Run(command, keepFlyoutOpen: keepOpen);
                if (alreadyOpen && !keepOpen) HideFlyout();
                else if (Group(id)) ShowFlyout(id, refresh: keepOpen);
            };
        }
        private string Command(string id)
        {
            switch (id) {
                case CommandIds.Pointer: return pointer.ToString();
                case CommandIds.Draw: return pen.ToString();
                case CommandIds.Shape: return shape == Tool.Custom ? studio.SelectedShape.Command : shape.ToString();
                case CommandIds.Board: return studio.Prefs.LastBoard.ToString();
                default: return id;
            }
        }
        private bool Active(string id)
        {
            switch (id) {
                case CommandIds.Shape: return shape == studio.Tool;
                case CommandIds.Pointer: case CommandIds.Draw: case CommandIds.Eraser: return Command(id) == studio.Tool.ToString();
                case CommandIds.Visible: return studio.Visible;
                case CommandIds.Fade: return studio.Prefs.FadeEnabled;
                case CommandIds.Board: return studio.Board != Board.Desktop;
                default: return false;
            }
        }
        internal void RefreshPenWidth()
        {
            penSizeBadge.SetPenWidth(studio.Prefs.Width);
            System.Windows.Automation.AutomationProperties.SetItemStatus(buttons[CommandIds.Size], studio.Prefs.Width + UiText.PixelSuffix);
            flyoutPanels.Remove(CommandIds.Size);
        }
        internal void Refresh(bool shortcutsChanged = false)
        {
            flyoutPanels.Clear();
            if (shortcutsChanged)
                foreach (var id in buttons.Keys.Where(Group).Where(ShowsFlyoutShortcuts)) InvalidateFlyoutSize(id);
            RefreshPenWidth();
            switch (studio.Tool) {
                case Tool.Cursor: case Tool.Spotlight: case Tool.Select: pointer = studio.Tool; break;
                case Tool.Pen: case Tool.Marker: case Tool.Text: case Tool.NumberSteps: pen = studio.Tool; break;
                default:
                    if (Studio.IsShapeTool(studio.Tool)) shape = studio.Tool;
                    break;
            }
            if (shape == Tool.Custom && studio.SelectedShape == null) shape = Defaults.ShapeTool;
            SetExpanded(studio.Visible);
            foreach (var pair in buttons) {
                if (pair.Key == CommandIds.Size) continue;
                string id = pair.Key, command = Command(id);
                bool customIcon = id == CommandIds.Shape && shape == Tool.Custom;
                string name = customIcon ? studio.SelectedShape.Name : Studio.TitleOf(command);
                bool active = Active(id);
                var grid = new Grid();
                if (id == CommandIds.Palette) {
                    var swatch = Theme.Box(new SolidColorBrush(studio.InkColor), ToolbarLayout.SwatchRadius, 0);
                    SizeControl(swatch, ToolbarLayout.SwatchWidth, ToolbarLayout.SwatchHeight);
                    swatch.BorderThickness = ControlLayout.Border;
                    swatch.BorderBrush = ThemeColors.Muted;
                    grid.Children.Add(swatch);
                } else if (customIcon) {
                    grid.Children.Add(CustomShapeIcon(studio.SelectedShape, active ? ThemeColors.Mint : ThemeColors.Ink));
                } else {
                    string glyph = id == CommandIds.Board ? CommandIds.Board : id == CommandIds.Visible && !studio.Visible ? IconPaths.Hidden : command;
                    grid.Children.Add(Theme.Glyph(glyph, active ? ThemeColors.Mint : ThemeColors.Ink, ToolbarLayout.IconSize));
                }
                if (OpensOnHover(id)) {
                    var dot = new Ellipse { Width = ToolbarLayout.GroupDotSize, Height = ToolbarLayout.GroupDotSize, Fill = active ? ThemeColors.Mint : ThemeColors.Muted,
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = ToolbarLayout.GroupDotMargin };
                    grid.Children.Add(dot);
                }
                pair.Value.Content = grid; pair.Value.Background = active ? ThemeColors.Active : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetName(pair.Value, name);
                if (OpensOnHover(id)) continue;
                if (pair.Value.ToolTip == null) Tip(pair.Value, name, studio.ShortcutHint(command));
                else {
                    var stack = (StackPanel)((ToolTip)pair.Value.ToolTip).Content;
                    ((TextBlock)stack.Children[0]).Text = name;
                    SetTipDetail((TextBlock)stack.Children[1], studio.ShortcutHint(command));
                }
            }
        }
        private void SetExpanded(bool value)
        {
            if (expanded == value) return;
            expanded = value;
            var dimension = Horizontal ? WidthProperty : HeightProperty;
            double start = Horizontal ? folding.ActualWidth : folding.ActualHeight;
            folding.Visibility = Visibility.Visible;
            folding.IsEnabled = value;
            tools.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double end = value ? (Horizontal ? tools.DesiredSize.Width : tools.DesiredSize.Height) : 0;
            var slide = new DoubleAnimation(start, end, Timing.CollapseDuration) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            slide.Completed += delegate {
                if (expanded != value) return;
                folding.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                folding.BeginAnimation(dimension, null);
                if (IsVisible) KeepOnScreen();
            };
            folding.BeginAnimation(dimension, slide);
        }
        private void PickCustomColor(Border panel, InkPalette palette)
        {
            HideFlyout();
            var initial = palette.CustomColor == null ? studio.InkColor : Theme.ColorOf(palette.CustomColor);
            var picker = new InkColorPicker(this, initial);
            if (studio.Overlay.ShowColorPicker(picker)) {
                string color = Theme.HexColor(picker.SelectedColor);
                studio.SetColor(color);
                palette.SetCustomColor(color);
                recentCustomColor = palette.CustomColor;
            }
            // Keep the pin draft available if the user reopens the palette.
            flyoutPanels[CommandIds.Palette] = panel;
        }
        private void ApplyQuickColors(string[] colors)
        {
            studio.Prefs.QuickColors = colors;
            for (int i = 0; i < quickDots.Length; i++) quickDots[i].Fill = Theme.Brush(colors[i]);
            studio.SavePreferences();
            HideFlyout();
        }
        internal void HideFlyout()
        {
            hover.Stop(); dismiss.Stop(); pending = null; opened = null;
            CloseShapeMenu();
            flyout.IsOpen = false;
            flyoutPanels.Clear();
        }
        private void InvalidateFlyoutSize(string id)
        {
            flyoutPanels.Remove(id);
            flyoutSizes.Remove(id);
            constrainedFlyoutSizes.Remove(id);
        }
        private void RefreshFlyoutSizes()
        {
            if (!measuredShapes.SequenceEqual(studio.Prefs.CustomShapes)) {
                measuredShapes = studio.Prefs.CustomShapes.ToArray();
                InvalidateFlyoutSize(CommandIds.Shape);
            }
            int? restart = studio.Tool == Tool.NumberSteps ? studio.NumberStepsRestartNumber : (int?)null;
            bool penControls = studio.Tool == Tool.Pen;
            if (measuredStepsRestart != restart || measuredPenControls != penControls) {
                measuredStepsRestart = restart;
                measuredPenControls = penControls;
                InvalidateFlyoutSize(CommandIds.Draw);
            }
        }
        private void ShowFlyout(string id, bool refresh = false)
        {
            CloseHoverHint();
            hover.Stop(); dismiss.Stop(); pending = null;
            if (!refresh && opened == id && flyout.IsOpen) return;
            CloseShapeMenu();
            if (opened == CommandIds.Palette) flyoutPanels.Remove(CommandIds.Palette);
            RefreshFlyoutSizes();
            var panel = FlyoutPanel(id);
            Point center = CenterPixel;
            Rect pixels = Desktop.WorkArea(center);
            Rect work = new Rect(view.PointFromScreen(pixels.TopLeft), view.PointFromScreen(pixels.BottomRight));
            if (!flyout.IsOpen) {
                // Keep one layered window stationary for the hover session. Moving a live
                // popup before WPF has painted its new child can flash its previous image.
                var groups = buttons.Keys.Where(Group).ToArray();
                double largest = groups.Select(FlyoutSize).Max(size => Horizontal ? size.Height : size.Width);
                double after = (Horizontal ? work.Bottom - view.ActualHeight : work.Right - view.ActualWidth) - ToolbarLayout.FlyoutGap;
                double before = (Horizontal ? -work.Top : -work.Left) - ToolbarLayout.FlyoutGap;
                flyoutBeforeRail = Horizontal ? after < largest && before > after : Desktop.OpenLeft(center, before, after, largest);
                double room = Math.Max(0, flyoutBeforeRail ? before : after);
                var limit = Horizontal ? new Size(work.Width, room) : new Size(room, work.Height);
                if (limit != flyoutLimit) {
                    flyoutLimit = limit;
                    constrainedFlyoutSizes.Clear();
                }
                var availableBounds = Rect.Empty;
                foreach (var tool in groups) availableBounds.Union(PanelBounds(tool, FittedFlyoutSize(tool), work));
                SetFlyoutBounds(availableBounds);
            }
            var bounds = PanelBounds(id, FitFlyoutPanel(id, panel), work);
            if (refresh && !flyoutBounds.Contains(bounds)) SetFlyoutBounds(Rect.Union(flyoutBounds, bounds));
            opened = id;
            Canvas.SetLeft(panel, bounds.Left - flyoutBounds.Left);
            Canvas.SetTop(panel, bounds.Top - flyoutBounds.Top);
            flyoutSurface.Children.Clear();
            flyoutSurface.Children.Add(panel);
            flyout.IsOpen = true;
        }
        private void SetFlyoutBounds(Rect bounds)
        {
            flyoutBounds = bounds;
            flyoutSurface.Width = bounds.Width;
            flyoutSurface.Height = bounds.Height;
            flyout.HorizontalOffset = bounds.Left;
            flyout.VerticalOffset = bounds.Top;
        }
        private Rect PanelBounds(string id, Size size, Rect work)
        {
            Point button = buttons[id].TranslatePoint(new Point(), view);
            double x = button.X - ToolbarLayout.FlyoutOffset, y = button.Y - ToolbarLayout.FlyoutOffset;
            if (Horizontal) y = flyoutBeforeRail ? -ToolbarLayout.FlyoutGap - size.Height : view.ActualHeight + ToolbarLayout.FlyoutGap;
            else x = flyoutBeforeRail ? -ToolbarLayout.FlyoutGap - size.Width : view.ActualWidth + ToolbarLayout.FlyoutGap;
            return new Rect(Desktop.Clamp(x, work.Left, work.Right - size.Width),
                Desktop.Clamp(y, work.Top, work.Bottom - size.Height), size.Width, size.Height);
        }
        private Size FlyoutSize(string id)
        {
            Size size;
            return flyoutSizes.TryGetValue(id, out size) ? size : FlyoutPanel(id).DesiredSize;
        }
        private Size FittedFlyoutSize(string id)
        {
            var size = FlyoutSize(id);
            if (size.Width <= flyoutLimit.Width && size.Height <= flyoutLimit.Height) return size;
            if (!constrainedFlyoutSizes.TryGetValue(id, out size))
                constrainedFlyoutSizes[id] = size = FitFlyoutPanel(id, FlyoutPanel(id));
            return size;
        }
        private Size FitFlyoutPanel(string id, Border panel)
        {
            if (flyoutSizes[id].Height > flyoutLimit.Height && !(panel.Child is ScrollViewer)) {
                var content = panel.Child;
                panel.Child = null;
                panel.Child = new ScrollViewer { Content = content, Resources = Theme.ScrollResources() };
                panel.PreviewMouseWheel -= RailWheel;
            }
            panel.MaxWidth = flyoutLimit.Width;
            panel.MaxHeight = flyoutLimit.Height;
            panel.Measure(flyoutLimit);
            return panel.DesiredSize;
        }
        private static bool ShowsFlyoutShortcuts(string id)
        {
            return id != CommandIds.Fade && id != CommandIds.Size && id != CommandIds.Palette;
        }
        private Border FlyoutPanel(string id)
        {
            Border existing;
            if (flyoutPanels.TryGetValue(id, out existing)) return existing;
            var stack = new StackPanel();
            var header = Theme.Label(Studio.TitleOf(id), AppFonts.MenuHeading, ThemeColors.Muted, true);
            header.Margin = ToolbarLayout.FlyoutHeadingMargin; stack.Children.Add(header);
            var wrap = Theme.Box(ThemeColors.Panel, ToolbarLayout.FlyoutRadius, ToolbarLayout.FlyoutPadding);
            wrap.BorderBrush = ThemeColors.Edge;
            wrap.BorderThickness = ControlLayout.Border;
            wrap.Child = stack;
            switch (id) {
                case CommandIds.Pointer: Options(stack, ToolPresets.PointerModes); break;
                case CommandIds.Draw:
                    Options(stack, ToolPresets.DrawingTools);
                    Action<Panel> addControls;
                    if (drawingControls.TryGetValue(studio.Tool.ToString(), out addControls)) addControls(stack);
                    break;
                case CommandIds.Shape:
                    foreach (var command in ToolPresets.Shapes)
                        ShapeOption(stack, command, command == studio.Tool.ToString());
                    if (studio.Prefs.CustomShapes.Count > 0) Divider(stack);
                    foreach (var entry in studio.Prefs.CustomShapes) {
                        var row = ShapeOption(stack, entry.Command, studio.Tool == Tool.Custom && studio.SelectedShape == entry, entry);
                        AttachContextMenu(row, ShapeMenu(entry, wrap, row), () => PlacementMode.MousePoint);
                    }
                    Divider(stack);
                    var fill = Theme.MenuCheckBox("Fill", studio.FillShapes);
                    fill.Name = "FillShapes";
                    RoutedEventHandler toggleFill = delegate { studio.FillShapes = fill.IsChecked == true; };
                    fill.Checked += toggleFill; fill.Unchecked += toggleFill;
                    stack.Children.Add(fill);
                    break;
                case CommandIds.Eraser:
                    Option(stack, UiText.WholeMark, CommandIds.EraseWhole, !studio.Prefs.PartialErase);
                    Option(stack, UiText.PartialErase, CommandIds.ErasePartial, studio.Prefs.PartialErase);
                    break;
                case CommandIds.Board: Options(stack, ToolPresets.Surfaces); break;
                case CommandIds.Camera:
                    var background = Theme.MenuCheckBox(UiText.IncludeBackground, studio.Prefs.IncludeCaptureBackground);
                    RoutedEventHandler toggleBackground = delegate {
                        studio.Prefs.IncludeCaptureBackground = background.IsChecked == true;
                        studio.SavePreferences();
                    };
                    background.Checked += toggleBackground;
                    background.Unchecked += toggleBackground;
                    stack.Children.Add(background);

                    string shortcut = studio.ShortcutHint(CommandIds.Camera);
                    var mode = studio.Prefs.LastScreenshotMode;
                    Option(stack, UiText.CurrentMonitor, CommandIds.CameraMonitor, mode == ScreenshotMode.CurrentMonitor, shortcut);
                    Option(stack, UiText.AllMonitors, CommandIds.CameraAll, mode == ScreenshotMode.AllMonitors, shortcut);
                    Option(stack, UiText.SelectArea, CommandIds.CameraArea, mode == ScreenshotMode.SelectArea, shortcut);
                    break;
                case CommandIds.Menu:
                    var create = Option(stack, CommandIds.CreateShape, CommandIds.CreateShape, false);
                    create.IsEnabled = studio.Prefs.CustomShapes.Count < ShapeSettings.Capacity;
                    if (!create.IsEnabled) {
                        create.Opacity = .55;
                        create.ToolTip = "Delete a custom shape to make room for another.";
                        ToolTipService.SetShowOnDisabled(create, true);
                    }
                    Divider(stack);
                    foreach (string cmd in ToolPresets.MenuItems) {
                        Options(stack, cmd);
                        if (cmd == CommandIds.About) Divider(stack);
                    }
                    break;
                case CommandIds.Fade:
                    Option(stack, UiText.Off, CommandIds.FadeOff, !studio.Prefs.FadeEnabled, "");
                    for (int i = 0; i < ToolPresets.Lifetimes.Length; i++) {
                        Option(stack, ToolPresets.FadeNames[i], CommandIds.Fade+i,
                            studio.Prefs.FadeEnabled && studio.Prefs.FadeIndex == i, ToolPresets.Lifetimes[i]+UiText.SecondsSuffix);
                    }
                    break;
                case CommandIds.Size:
                    for (int i = 0; i < ToolPresets.Widths.Length; i++) {
                        int width = ToolPresets.Widths[i];
                        Option(stack, ToolPresets.SizeNames[i], CommandIds.Size+width, studio.Prefs.Width == width, width+UiText.PixelSuffix);
                    }
                    break;
                case CommandIds.Palette:
                    var palette = new InkPalette(studio.Prefs.QuickColors, recentCustomColor, studio.InkColor);
                    Tip(palette.PinCount, "Right click to pin / unpin colors", null);
                    palette.ColorChosen += color => { HideFlyout(); studio.SetColor(color); };
                    palette.CustomColorRequested += delegate { PickCustomColor(wrap, palette); };
                    palette.QuickColorsApplied += ApplyQuickColors;
                    stack.Children.Add(palette); break;
            }
            wrap.MouseEnter += delegate { dismiss.Stop(); };
            wrap.MouseLeave += delegate { if (opened == id && pending == null) dismiss.Start(); };
            wrap.PreviewMouseWheel += RailWheel;
            VisualTreeHelper.SetRootDpi(wrap, VisualTreeHelper.GetDpi(view));
            var available = new Size(double.PositiveInfinity, double.PositiveInfinity);
            // A SharedSizeGroup can grow after the popup is positioned. Reserve the widest
            // shortcut on every row before using the panel width to anchor its right edge.
            if (ShowsFlyoutShortcuts(id)) {
                var rows = stack.Children.OfType<Button>().Select(b => (Grid)b.Content).ToArray();
                double width = 0;
                foreach (var row in rows) {
                    var hint = row.Children[row.Children.Count - 1];
                    hint.Measure(available);
                    width = Math.Max(width, hint.DesiredSize.Width);
                }
                foreach (var row in rows) row.ColumnDefinitions[row.ColumnDefinitions.Count - 1].Width = new GridLength(width);
            }
            wrap.Measure(available);
            Size previousSize;
            if (flyoutSizes.TryGetValue(id, out previousSize) && previousSize != wrap.DesiredSize)
                constrainedFlyoutSizes.Remove(id);
            flyoutSizes[id] = wrap.DesiredSize;
            flyoutPanels.Add(id, wrap);
            return wrap;
        }
        private void Options(Panel stack, params string[] commands)
        {
            foreach (string cmd in commands)
                Option(stack, Studio.TitleOf(cmd), cmd, cmd == studio.Tool.ToString() || cmd == studio.Board.ToString());
        }
        private void AddPenSmoothnessControls(Panel stack)
        {
            Divider(stack);
            var controls = new StackPanel { Margin = ToolbarLayout.OptionMargin };
            var row = new DockPanel();
            var value = Theme.Label(studio.Prefs.PenSmoothness + "%", AppFonts.MenuHint, ThemeColors.Ink);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(Theme.Label(UiText.Smoothness, AppFonts.MenuLabel, ThemeColors.Ink));
            controls.Children.Add(row);

            var slider = (Slider)Theme.LoadMarkup("MenuSlider.xaml");
            slider.Resources["SliderTrack"] = ThemeColors.Edge;
            slider.Resources["SliderThumb"] = ThemeColors.Mint;
            slider.Maximum = InkSettings.MaximumPenSmoothness;
            slider.TickFrequency = slider.SmallChange = InkSettings.PenSmoothnessStep;
            slider.Value = studio.Prefs.PenSmoothness;
            System.Windows.Automation.AutomationProperties.SetName(slider, UiText.Smoothness);
            bool saveOnRelease = false;
            slider.ValueChanged += delegate {
                studio.Prefs.PenSmoothness = (int)slider.Value;
                value.Text = studio.Prefs.PenSmoothness + "%";
                if (slider.IsMouseCaptureWithin) saveOnRelease = true;
                else studio.SavePreferences();
            };
            slider.IsMouseCaptureWithinChanged += delegate {
                if (slider.IsMouseCaptureWithin || !saveOnRelease) return;
                saveOnRelease = false;
                studio.SavePreferences();
            };
            EnableSmoothnessTrackDrag(slider);
            controls.Children.Add(slider);
            stack.Children.Add(controls);
        }
        private static void EnableSmoothnessTrackDrag(Slider slider)
        {
            Track dragTrack = null;
            slider.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                var track = (Track)slider.Template.FindName("PART_Track", slider);
                if (track == null || track.Thumb.IsMouseOver) return;

                slider.Focus();
                if (slider.CaptureMouse()) dragTrack = track;
                MoveSmoothnessThumb(slider, track, e);
                e.Handled = true;
            };
            slider.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (dragTrack != null) MoveSmoothnessThumb(slider, dragTrack, e);
            };
            slider.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (dragTrack == null) return;
                MoveSmoothnessThumb(slider, dragTrack, e);
                slider.ReleaseMouseCapture();
                e.Handled = true;
            };
            slider.LostMouseCapture += delegate(object sender, MouseEventArgs e) {
                if (e.OriginalSource == slider) dragTrack = null;
            };
        }
        private static void MoveSmoothnessThumb(Slider slider, Track track, MouseEventArgs e)
        {
            double position = track.ValueFromPoint(e.GetPosition(track));
            if (!double.IsNaN(position)) slider.Value = InkSettings.SnapPenSmoothness(position);
        }
        private void AddNumberStepControls(Panel stack)
        {
            Divider(stack);
            var controls = new StackPanel();
            var row = new DockPanel { Margin = ToolbarLayout.OptionMargin, Height = ToolbarLayout.OptionHeight };
            var input = new TextBox {
                Name = "NextStepNumber", Width = 86, TextAlignment = TextAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Foreground = ThemeColors.Ink, Background = ThemeColors.Surface,
                BorderBrush = ThemeColors.Edge, BorderThickness = ControlLayout.Border, CaretBrush = ThemeColors.Ink,
                SelectionBrush = ThemeColors.Active, FontSize = AppFonts.MenuLabel, Padding = new Thickness(5, 2, 5, 2),
                ToolTip = "Enter a number from 0 to " + InkDocument.MaximumStepNumber
            };
            System.Windows.Automation.AutomationProperties.SetName(input, UiText.NextNumber);
            NumericInput.DigitsOnly(input, 4);
            Action refreshNumber = delegate { input.Text = studio.Document.NextStepNumber.ToString(CultureInfo.InvariantCulture); };
            refreshNumber();
            input.TextChanged += delegate {
                int value;
                if (!int.TryParse(input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out value)) return;
                int next = Math.Min(value, InkDocument.MaximumStepNumber);
                if (next == studio.Document.NextStepNumber) return;
                studio.Document.SetNextStepNumber(next);
                studio.Overlay.Redraw();
            };
            input.LostKeyboardFocus += delegate { refreshNumber(); };
            input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                HideFlyout();
            };
            DockPanel.SetDock(input, Dock.Right);
            row.Children.Add(input);
            row.Children.Add(Theme.Label(UiText.NextNumber, AppFonts.MenuLabel, ThemeColors.Ink));
            controls.Children.Add(row);

            string restartLabel = string.Format(UiText.RestartSteps, studio.NumberStepsRestartNumber);
            var label = Theme.Label(restartLabel, AppFonts.MenuLabel, ThemeColors.Ink);
            label.Margin = ToolbarLayout.OptionMargin;
            var restart = Theme.Button(label, restartLabel, Brushes.Transparent);
            restart.Height = ToolbarLayout.OptionHeight;
            restart.Click += delegate { studio.RestartNumberSteps(); };
            controls.Children.Add(restart);
            stack.Children.Add(controls);
        }
        private ContextMenu ShapeMenu(CustomShape shapeToManage, FrameworkElement panel, Button row)
        {
            var menu = Theme.ContextMenu();
            var edit = new MenuItem { Header = "Edit" };
            var delete = new MenuItem { Header = "Delete" };
            edit.Click += delegate { studio.EditShape(shapeToManage); };
            delete.Click += delegate {
                var topRight = panel.PointToScreen(new Point(panel.ActualWidth, 0));
                studio.DeleteShape(shapeToManage, topRight);
            };
            menu.Items.Add(edit); menu.Items.Add(delete);
            var normalBackground = row.Background;
            menu.Opened += delegate {
                if (openShapeMenu != menu) CloseShapeMenu();
                openShapeMenu = menu;
                row.Background = ThemeColors.Hover;
                hover.Stop(); dismiss.Stop();
            };
            menu.Closed += delegate {
                row.Background = normalBackground;
                if (openShapeMenu != menu) return;
                openShapeMenu = null;
                if (opened != null) dismiss.Start();
            };
            return menu;
        }
        private void CloseShapeMenu()
        {
            if (openShapeMenu == null) return;
            var menu = openShapeMenu;
            openShapeMenu = null;
            menu.IsOpen = false;
        }
        private static void AttachContextMenu(FrameworkElement target, ContextMenu menu, Func<PlacementMode> placement)
        {
            target.ContextMenu = menu;
            menu.PlacementTarget = target;
            target.ContextMenuOpening += delegate { menu.Placement = placement(); };
            target.PreviewMouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                menu.Placement = placement();
                menu.IsOpen = true;
                e.Handled = true;
            };
        }
        private static FrameworkElement CustomShapeIcon(CustomShape entry, Brush stroke)
        {
            double size = ToolbarLayout.IconSize;
            var data = CustomShape.Place(entry.Outline, new Point(1, 1), new Point(size - 1, size - 1));
            var bounds = data.Bounds;
            return new Path { Width = size, Height = size, Data = data,
                RenderTransform = new TranslateTransform((size - bounds.Width) / 2 - bounds.Left, (size - bounds.Height) / 2 - bounds.Top),
                Stroke = stroke, StrokeThickness = ControlLayout.GlyphStroke, StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false };
        }
        private Button ShapeOption(Panel stack, string command, bool selected, CustomShape entry = null)
        {
            var stroke = selected ? ThemeColors.Mint : ThemeColors.Ink;
            var icon = entry == null ? Theme.Glyph(command, stroke, ToolbarLayout.IconSize) : CustomShapeIcon(entry, stroke);
            return Option(stack, entry == null ? Studio.TitleOf(command) : entry.Name, command, selected, icon: icon);
        }
        private Button Option(Panel stack, string label, string command, bool selected, string measurement = null, FrameworkElement icon = null)
        {
            var line = new Grid { Margin = ToolbarLayout.OptionMargin };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var check = Theme.Glyph(IconPaths.Check, ThemeColors.Mint, ToolbarLayout.CheckIconSize);
            check.Opacity = selected ? 1 : 0;
            check.Margin = ToolbarLayout.CheckMargin; line.Children.Add(check);
            if (icon != null) {
                icon.Margin = ToolbarLayout.OptionIconMargin;
                Grid.SetColumn(icon, 1); line.Children.Add(icon);
            }
            var title = Theme.Label(label, AppFonts.MenuLabel, selected ? ThemeColors.Mint : ThemeColors.Ink);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.Margin = ToolbarLayout.OptionLabelMargin;
            Grid.SetColumn(title, 2); line.Children.Add(title);
            var hint = Theme.Label(measurement ?? studio.ShortcutHint(command), AppFonts.MenuHint, ThemeColors.Muted);
            Grid.SetColumn(hint, 3); line.Children.Add(hint);
            var button = Theme.Button(line, label, selected ? ThemeColors.Active : Brushes.Transparent);
            button.Height = ToolbarLayout.OptionHeight;
            button.MinWidth = ToolbarLayout.MinimumOptionWidth;
            button.Click += delegate {
                bool keepOpen = flyout.IsOpen && opened == CommandIds.Draw && drawingControls.ContainsKey(command);
                if (!keepOpen) HideFlyout();
                studio.Run(command, keepFlyoutOpen: keepOpen);
                if (keepOpen) ShowFlyout(CommandIds.Draw, refresh: true);
            };
            stack.Children.Add(button);
            return button;
        }
    }
}
