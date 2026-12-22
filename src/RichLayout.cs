using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace Wordsmith
{
    internal sealed partial class TextLayout
    {
        internal readonly DrawingGroup Painted;

        internal static FormattedText Marker(ParagraphList list, int number, TextPreset preset, double size)
        {
            var s = preset.Style;
            return new FormattedText(list == ParagraphList.Bullets ? "•" : number.ToString(CultureInfo.InvariantCulture) + ".",
                CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(s.Family, s.Slant, s.Weight, FontStretches.Normal), size,
                new SolidColorBrush(preset.Foreground), AppFonts.GeometryPixelsPerDip);
        }
        internal TextLayout(RichCaption caption, double fontSize, double wrap, Point origin,
            bool preview = false, bool literal = false)
        {
            Painted = new DrawingGroup();
            var paragraphs = caption.Text.Split('\n');
            var rows = new InlineParagraph[paragraphs.Length];
            var labels = new FormattedText[rows.Length];
            var inks = new Color[rows.Length];
            var rtl = new bool[rows.Length];
            int position = 0, number = 0;
            double width = wrap > 0 ? Math.Max(fontSize, wrap) : 1;
            using (var formatter = TextFormatter.Create()) {
                for (int i = 0; i < rows.Length; i++) {
                    var p = caption.At(position);
                    string text = paragraphs[i].TrimEnd('\r');
                    var direction = p.Style.Flow(text);
                    rtl[i] = direction == FlowDirection.RightToLeft;
                    var row = rows[i] = new InlineParagraph(text, p.Style, fontSize, direction, preview,
                        caption, position, literal);
                    if (row.Notice != null) InlineNotice = row.Notice;
                    number = p.Style.List == ParagraphList.Numbers ? number + 1 : 0;
                    if (p.Style.List != ParagraphList.None) {
                        inks[i] = p.Foreground;
                        labels[i] = Marker(p.Style.List, number, p, fontSize);
                        Gutter = Math.Max(Gutter, Math.Ceiling(labels[i].Width + fontSize * .35));
                    }
                    position += paragraphs[i].Length + 1;
                }
                for (int i = 0; i < rows.Length; i++) {
                    double reserve = labels[i] == null ? 0 : Gutter;
                    width = Math.Max(width, reserve + (wrap > 0 ?
                        Math.Max(fontSize, rows[i].MinimumWidth) : Math.Ceiling(rows[i].Measure(formatter))));
                }
                double y = origin.Y;
                for (int i = 0; i < rows.Length; i++) {
                    var label = labels[i];
                    double reserve = label == null ? 0 : Gutter;
                    var start = new Point(origin.X + (rtl[i] ? 0 : reserve), y);
                    double baseline;
                    // Only committed ink needs glyph outlines for selection and erasure.
                    y += rows[i].Draw(formatter, start, width - reserve, preview ? null : Letters, null, out baseline, Painted);
                    if (label == null) continue;
                    double x = rtl[i] ? origin.X + width - reserve + fontSize * .35 : start.X - fontSize * .35 - label.Width;
                    var path = label.BuildGeometry(new Point(x, start.Y + baseline - label.Baseline));
                    Markers.Children.Add(path);
                    Painted.Children.Add(new GeometryDrawing(new SolidColorBrush(inks[i]), null, path));
                }
                Frame = new Rect(origin, new Size(width, y - origin.Y));
            }
            Letters.Children.Add(Markers);
            if (caption.Paper.A > 0) {
                Background = new RectangleGeometry(Frame);
                Background.Freeze();
            }
            Letters.Freeze();
            Painted.Freeze();
        }
    }
}
