using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private readonly Studio studio;
        private readonly Canvas layer;
        private readonly AnnotationBox input;
        private readonly string literalCaption;
        private readonly Border bar = Theme.Box(ThemeColors.Panel, 7, 5);
        private readonly Border grip = Theme.Box(ThemeColors.Mint, 3, 0);
        private readonly Canvas preview = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        private readonly Path background = new Path();
        private readonly Image markers = new Image();
        private readonly Point origin;
        private readonly Matrix placement;
        private readonly Rect workArea;
        private AnnotationStyle style;
        private Color color;
        private double wrap;
        private const double Inset = EditorLayout.TextInset;
        internal RichCaption Rich { get { return input.Value.NeedsRanges ? input.Value : null; } }
        internal AnnotationStyle Style {
            get {
                var result = input.Value.At(0).Style;
                result.Equation = input.Equation;
                if (!result.Highlight) result.Background = input.Value.Paper;
                return result;
            }
        }
        internal Color Color { get { return input.Value.At(0).Foreground; } }
        internal double WrapWidth { get { return wrap; } }

        internal TextEditor(Studio studio, Canvas layer, AnnotationBox input, Mark mark)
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
            input.Changed += Sync;
            input.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(delegate {
                if (spelling != null) spelling.InvalidateVisual();
                preview.Children[0].RenderTransform = preview.Children[1].RenderTransform =
                    new TranslateTransform(-input.HorizontalOffset, -input.VerticalOffset);
            }));
            Key alignmentKey = Key.None;
            input.PreviewKeyUp += delegate(object sender, KeyEventArgs e) {
                if (alignmentKey == Key.None) return;
                if (e.Key == alignmentKey || e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl) {
                    SetAlignment(alignmentKey == Key.LeftShift ? TextAlignment.Left : TextAlignment.Right);
                    alignmentKey = Key.None;
                    e.Handled = true;
                }
            };
            input.LostKeyboardFocus += delegate { alignmentKey = Key.None; };
            input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                alignmentKey = Key.None;
                if ((e.Key == Key.Back || e.Key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None &&
                    DeleteListMarker(e.Key)) {
                    e.Handled = true;
                    return;
                }
                // WPF can insert a space as an editing command without raising TextInput.
                if (e.Key == Key.Space && (Keyboard.Modifiers & ~ModifierKeys.Shift) == 0) {
                    e.Handled = MathSpace();
                    return;
                }
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) {
                    input.SelectedText = "\r\n";
                    e.Handled = true;
                    return;
                }
                if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) {
                    if (e.Key == Key.LeftShift || e.Key == Key.RightShift) {
                        alignmentKey = e.Key;
                        e.Handled = true;
                    } else if (e.Key == Key.Z) { input.Redo(); e.Handled = true; }
                    return;
                }
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                if (e.Key == Key.B || e.Key == Key.I || e.Key == Key.S || e.Key == Key.U)
                    Emphasis(e.Key.ToString()[0]);
                else if (e.Key == Key.Z) input.Undo();
                else if (e.Key == Key.Y) input.Redo();
                else return;
                e.Handled = true;
            };
            Sync();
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

        // Formatting creates new paragraphs. Ordinary typing keeps existing
        // blocks, so their unchanged measured widths are safe to reuse.
        private sealed class LineMeasure
        {
            internal string Text;
            internal double Width, Gutter;
            internal bool Equation;
        }
        private void UpdateLayout()
        {
            var value = input.Value;
            bool math = input.Equation;
            double width = math ? 0 : wrap;
            grip.Visibility = math ? Visibility.Collapsed : Visibility.Visible;
            double size = input.FontSize, gutter = 0;
            int number = 0, offset = 0;
            var labels = new System.Collections.Generic.List<FormattedText>();
            var parts = value.Text.Split('\n');
            if (!math && (value.Count > 1 || value.At(0).Style.List != ParagraphList.None)) foreach (var part in parts) {
                var p = value.At(offset);
                number = p.Style.List == ParagraphList.Numbers ? number + 1 : 0;
                var label = p.Style.List == ParagraphList.None ? null : TextLayout.Marker(p.Style.List, number, p, size);
                labels.Add(label);
                if (label != null) gutter = Math.Max(gutter, Math.Ceiling(label.Width + size * .35));
                offset += part.Length + 1;
            }
            offset = 0;
            int i = 0;
            double natural = 1;
            foreach (Paragraph paragraph in input.Document.Blocks) {
                string text = parts[i].TrimEnd('\r');
                var cache = paragraph.Tag as LineMeasure;
                if (width == 0 && cache != null && cache.Text == text && cache.Equation == math && cache.Gutter == gutter) {
                    natural = Math.Max(natural, cache.Width);
                    offset += parts[i++].Length + 1;
                    continue;
                }
                var s = value.At(offset).Style;
                var flow = math ? FlowDirection.LeftToRight : s.Flow(text);
                bool list = labels.Count > 0 && labels[i] != null;
                double reserve = list ? gutter : 0;
                paragraph.FlowDirection = flow;
                paragraph.TextAlignment = s.LogicalAlignment(flow);
                paragraph.Margin = flow == FlowDirection.RightToLeft ? new Thickness(0, 0, reserve, 0) :
                    new Thickness(reserve, 0, 0, 0);
                if (width == 0 && text.Length > 0) {
                    var line = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, flow,
                        new Typeface(s.Family, s.Slant, s.Weight, FontStretches.Normal), size, Brushes.White,
                        AppFonts.GeometryPixelsPerDip);
                    for (int j = value.Index(offset); j < value.Count && value[j].Start < offset + text.Length; j++) {
                        var run = value[j].Format.Style;
                        int start = Math.Max(value[j].Start, offset);
                        int count = Math.Min(value.End(j), offset + text.Length) - start;
                        if (run.Font != s.Font || run.Bold != s.Bold || run.Italic != s.Italic)
                            line.SetFontTypeface(new Typeface(run.Family, run.Slant, run.Weight, FontStretches.Normal), start - offset, count);
                        if (run.Script != ScriptMode.Normal) line.SetFontSize(size * .72, start - offset, count);
                    }
                    cache = new LineMeasure { Text = text, Equation = math, Gutter = gutter,
                        Width = Math.Ceiling(line.WidthIncludingTrailingWhitespace) + reserve };
                    paragraph.Tag = cache;
                    natural = Math.Max(natural, cache.Width);
                }
                offset += parts[i++].Length + 1;
            }
            double page = width > 0 ? Math.Max(size + gutter, width) : natural;
            if (width == 0 && (value.Text.Length == 0 || value.At(0).Style.Alignment == TextAlignment.Left))
                page = Math.Max(page, EditorLayout.MinimumWidth - 2 * Inset);
            input.MaxWidth = width > 0 ? double.PositiveInfinity : Math.Max(EditorLayout.MinimumAvailableWidth, layer.Width - origin.X);
            input.Width = page + 2 * Inset;
            if (input.Document.PageWidth != page) {
                input.Document.PageWidth = Math.Min(1000000, page);
                // Setting PageWidth restores RichTextBox's five-pixel horizontal padding.
                input.Document.PagePadding = new Thickness(0);
            }
            if (value.Paper.A == 0) background.Data = null;
            else background.Fill = new SolidColorBrush(value.Paper);
            markers.Source = null;
            if (gutter > 0 || value.Paper.A != 0) {
                input.UpdateLayout();
                if (value.Paper.A != 0) background.Data = new RectangleGeometry(new Rect(0, 0, page, input.ExtentHeight));
                if (gutter > 0) {
                    var group = new DrawingGroup();
                    using (var dc = group.Open()) {
                        i = 0;
                        foreach (Paragraph paragraph in input.Document.Blocks) {
                            var label = labels[i++];
                            if (label == null) continue;
                            var pos = paragraph.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                            if (pos.IsEmpty) continue;
                            double x = paragraph.FlowDirection == FlowDirection.RightToLeft ?
                                page - gutter + size * .35 : gutter - label.Width - size * .35;
                            dc.DrawText(label, new Point(x, pos.Top - Inset + input.VerticalOffset));
                        }
                    }
                    if (!group.Bounds.IsEmpty) {
                        group.Freeze();
                        Canvas.SetLeft(markers, group.Bounds.X);
                        Canvas.SetTop(markers, group.Bounds.Y);
                        markers.Source = new DrawingImage(group);
                    }
                }
            }
            UpdateEquationPreview();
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
