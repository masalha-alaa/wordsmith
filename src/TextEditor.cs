using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private readonly Studio studio;
        private readonly Canvas layer;
        private readonly TextBox input;
        private readonly string literalCaption;
        private readonly Border bar = Theme.Box(ThemeColors.Panel, 7, 5);
        private readonly Border grip = Theme.Box(ThemeColors.Mint, 3, 0);
        private readonly Canvas preview = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        private readonly Path background = new Path(), markers = new Path();
        private readonly Point origin;
        private readonly Matrix placement;
        private readonly Rect workArea;
        private AnnotationStyle style;
        private Color color;
        private double wrap;
        private const double Inset = EditorLayout.TextInset;
        internal AnnotationStyle Style { get { return style; } }
        internal Color Color { get { return color; } }
        internal double WrapWidth { get { return wrap; } }

        internal TextEditor(Studio studio, Canvas layer, TextBox input, Mark mark)
        {
            this.studio = studio;
            this.layer = layer;
            this.input = input;
            literalCaption = mark.LiteralDollars ? mark.Caption : null;
            style = mark.Style;
            color = mark.Color;
            wrap = mark.WrapWidth;
            origin = mark.TextOrigin;
            placement = mark.Placement;
            var screen = Desktop.WorkArea(layer.PointToScreen(placement.Transform(origin)));
            workArea = new Rect(layer.PointFromScreen(screen.TopLeft), layer.PointFromScreen(screen.BottomRight));
            preview.Children.Add(background);
            preview.Children.Add(markers);
            Place(preview, origin);
            layer.Children.Add(preview);
            Place(input, origin - new Vector(Inset, Inset));
            layer.Children.Add(input);
            grip.Width = 7;
            grip.Height = 24;
            grip.Cursor = Cursors.SizeWE;
            Hint(grip, "Drag to wrap text. Double-click for automatic width");
            grip.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                e.Handled = true;
                if (e.ClickCount == 2) { wrap = 0; UpdateLayout(); }
                else grip.CaptureMouse();
            };
            grip.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (!grip.IsMouseCaptured) return;
                var inverse = placement;
                inverse.Invert();
                wrap = Math.Min(1000000, Math.Max(input.FontSize, inverse.Transform(e.GetPosition(layer)).X - origin.X));
                UpdateLayout();
            };
            grip.MouseLeftButtonUp += delegate { grip.ReleaseMouseCapture(); input.Focus(); };
            layer.Children.Add(grip);
            BuildToolbar();
            input.PreviewTextInput += MathInput;
            SetSpellCheck(studio.Prefs.SpellCheck);
            layer.Children.Add(bar);
            input.SizeChanged += delegate { PositionControls(); };
            input.TextChanged += delegate { UpdateLayout(); };
            input.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(delegate {
                if (spelling != null) spelling.InvalidateVisual();
                preview.Children[0].RenderTransform = preview.Children[1].RenderTransform =
                    new TranslateTransform(-input.HorizontalOffset, -input.VerticalOffset);
            }));
            input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                // WPF can insert a space as an editing command without raising TextInput.
                if (e.Key == Key.Space && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0) {
                    e.Handled = MathSpace();
                    return;
                }
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                if (e.Key == Key.B) style.Bold = !style.Bold;
                else if (e.Key == Key.I) style.Italic = !style.Italic;
                else if (e.Key == Key.S) style.Strike = !style.Strike;
                else if (e.Key == Key.U) style.Underline = !style.Underline;
                else return;
                e.Handled = true;
                Apply();
            };
            Apply();
            PositionControls();
        }

        private void Place(FrameworkElement element, Point local)
        {
            var transform = placement;
            var point = placement.Transform(local);
            transform.OffsetX = transform.OffsetY = 0;
            element.RenderTransform = new MatrixTransform(transform);
            Canvas.SetLeft(element, point.X);
            Canvas.SetTop(element, point.Y);
        }

        private void PositionControls()
        {
            double width = input.ActualWidth, height = input.ActualHeight;
            preview.Width = Math.Max(0, width - 2 * Inset);
            preview.Height = Math.Max(0, height - 2 * Inset);
            Place(grip, origin + new Vector(width - Inset - grip.Width / 2, (height - grip.Height) / 2 - Inset));
            bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = bar.DesiredSize;
            var box = new MatrixTransform(placement).TransformBounds(new Rect(origin, new Size(width, height)));
            double top = box.Top - size.Height - 10;
            if (top < workArea.Top) top = box.Bottom + 10;
            Canvas.SetLeft(bar, Math.Max(workArea.Left, Math.Min(box.Left, workArea.Right - size.Width)));
            Canvas.SetTop(bar, Math.Max(workArea.Top, Math.Min(top, workArea.Bottom - size.Height)));
        }

        private void Apply()
        {
            input.FontFamily = style.Family;
            input.FontWeight = style.Weight;
            input.FontStyle = style.Slant;
            input.TextDecorations = style.Decorations;
            ApplyColors();
            RefreshButtons();
        }

        private void ApplyColors()
        {
            input.Foreground = markers.Fill = new SolidColorBrush(color);
            background.Fill = new SolidColorBrush(style.Background);
            UpdateLayout();
        }

        private void UpdateLayout()
        {
            double width = style.Equation ? 0 : wrap;
            grip.Visibility = style.Equation ? Visibility.Collapsed : Visibility.Visible;
            var flow = style.Equation ? FlowDirection.LeftToRight : style.Flow(input.Text);
            input.FlowDirection = flow;
            input.TextAlignment = style.LogicalAlignment(flow);
            var layout = new TextLayout(input.Text, style, input.FontSize, wrap, new Point(), true);
            // WPF TextBoxView already reserves two pixels on each horizontal edge.
            input.Padding = new Thickness(layout.Gutter, EditorLayout.Padding, 0, EditorLayout.Padding);
            input.TextWrapping = width > 0 ? TextWrapping.Wrap : TextWrapping.NoWrap;
            input.MinWidth = width == 0 && (input.Text.Length == 0 || style.Alignment == TextAlignment.Left)
                ? EditorLayout.MinimumWidth : 0;
            input.MaxWidth = width > 0 ? double.PositiveInfinity : Math.Max(EditorLayout.MinimumAvailableWidth, layer.Width - origin.X);
            input.Width = width > 0 ? layout.Frame.Width + 2 * Inset : double.NaN;
            background.Data = layout.Background;
            markers.Data = layout.Markers;
            UpdateEquationPreview();
            // Text decorations invalidate TextBoxView. Redraw after line metrics
            // become available again, without waiting for a change of focus.
            if (spelling != null) input.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(spelling.InvalidateVisual));
        }

        internal bool DismissMenu()
        {
            if (!popup.IsOpen) return false;
            popup.IsOpen = false;
            input.Focus();
            return true;
        }

        internal void Close()
        {
            SetSpellCheck(false);
            layer.PreviewMouseDown -= OutsideMenu;
            studio.Overlay.Deactivated -= HideMenu;
            popup.IsOpen = false;
            if (grip.IsMouseCaptured) grip.ReleaseMouseCapture();
            layer.Children.Remove(bar);
            layer.Children.Remove(grip);
            layer.Children.Remove(input);
            layer.Children.Remove(preview);
        }
    }
}
