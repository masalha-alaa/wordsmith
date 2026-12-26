using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace Wordsmith
{
    // Let WPF shape and wrap the prose. Each formula occupies one indivisible,
    // baseline-aligned character in this temporary rendering of the paragraph.
    internal sealed class InlineParagraph : TextSource
    {
        private readonly Dictionary<int, Formula> formulas = new Dictionary<int, Formula>();
        private readonly Paragraph properties;
        private readonly string text;
        internal double MinimumWidth { get; private set; }
        internal string Notice { get; private set; }
        internal bool HasFormula { get { return formulas.Count != 0; } }

        private readonly List<int> starts = new List<int>();
        private readonly List<FontProperties> fonts = new List<FontProperties>();

        internal InlineParagraph(string source, AnnotationStyle style, double size, FlowDirection flow, bool preview,
            RichCaption rich = null, int position = 0, bool literal = false)
        {
            var font = new FontProperties(style, size, true, rich == null ? (Color?)null : rich.At(position).Foreground);
            properties = new Paragraph(font, flow, style.LogicalAlignment(flow));
            // Equation.Layout positions its own rules below tall denominators.
            var formulaFont = style.Underline || style.Strike ? new FontProperties(style, size, false) : font;
            var buffer = new StringBuilder();
            int offset = 0;
            Action<int, int> append = (from, end) => {
                if (rich == null) {
                    buffer.Append(source.Substring(from, end - from).Replace(@"\$", "$"));
                    return;
                }
                while (from < end) {
                    int index = rich.Index(position + from);
                    var p = rich[index].Format;
                    starts.Add(buffer.Length);
                    fonts.Add(new FontProperties(p.Style, size, true, p.Foreground));
                    int stop = Math.Min(end, rich.End(index) - position);
                    while (from < stop) {
                        if (!literal && source[from] == '\\' && from + 1 < end && source[from + 1] == '$') from++;
                        buffer.Append(source[from++]);
                    }
                }
            };
            if (!literal) foreach (var span in InlineMath.Scan(source)) {
                if (!span.Closed && !preview) continue;
                string expression = source.Substring(span.Start + 1, span.End - span.Start - (span.Closed ? 2 : 1));
                try {
                    var p = rich == null ? new TextPreset { Style = style } : rich.At(position + span.Start);
                    var formula = new Formula(expression, p.Style, size, rich == null ? formulaFont :
                        new FontProperties(p.Style, size, false, p.Foreground));
                    append(offset, span.Start);
                    formulas.Add(buffer.Length, formula);
                    MinimumWidth = Math.Max(MinimumWidth, formula.Metrics.Width);
                    buffer.Append('\uFFFC');
                    offset = span.End;
                    if (!span.Closed) Notice = "Add a closing $ to render the equation";
                } catch (FormatException ex) {
                    // Leave this fragment in the prose. Other equations can still render.
                    Notice = ex.Message + "   ·   Shows as source until corrected";
                }
            }
            append(offset, source.Length);
            text = buffer.ToString();
        }

        public override TextRun GetTextRun(int index)
        {
            if (index >= text.Length) return new TextEndOfParagraph(1);
            Formula formula;
            if (formulas.TryGetValue(index, out formula)) return formula;
            if (starts.Count != 0) {
                int i = starts.BinarySearch(index);
                if (i < 0) i = ~i - 1;
                int limit = i + 1 < starts.Count ? starts[i + 1] : text.Length;
                int next = text.IndexOf('\uFFFC', index + 1, limit - index - 1);
                return new TextCharacters(text, index, (next < 0 ? limit : next) - index, fonts[i]);
            }
            int end = text.IndexOf('\uFFFC', index + 1);
            return new TextCharacters(text, index, (end < 0 ? text.Length : end) - index, properties.DefaultTextRunProperties);
        }
        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int limit)
        {
            return new TextSpan<CultureSpecificCharacterBufferRange>(limit,
                new CultureSpecificCharacterBufferRange(CultureInfo.CurrentUICulture, new CharacterBufferRange(text, 0, limit)));
        }
        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int index) { return index; }

        internal double Measure(TextFormatter formatter)
        {
            properties.Wrap = false;
            using (var line = formatter.FormatLine(this, 0, 0, properties, null))
                return line.WidthIncludingTrailingWhitespace;
        }

        internal double Draw(TextFormatter formatter, Point origin, double width, GeometryGroup letters,
            GeometryGroup highlights, out double baseline, DrawingGroup painted = null)
        {
            properties.Wrap = true;
            double y = origin.Y;
            baseline = 0;
            int offset = 0;
            bool rtl = properties.FlowDirection == FlowDirection.RightToLeft;
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open()) {
                do {
                    using (var line = formatter.FormatLine(this, offset, width, properties, null)) {
                        if (offset == 0) baseline = line.Baseline;
                        line.Draw(dc, new Point(origin.X, y), InvertAxes.None);
                        if (highlights != null) {
                            double x = rtl ? width - line.Start - line.Width : line.Start;
                            highlights.Children.Add(new RectangleGeometry(new Rect(origin.X + x, y, line.Width, line.Height)));
                        }
                        y += line.Height;
                        offset += line.Length;
                    }
                } while (offset < text.Length);
            }
            if (painted != null) painted.Children.Add(drawing);
            if (letters != null) AppendInk(drawing, letters);
            return y - origin.Y;
        }

        // Marks use vector outlines for hit testing, erasure, transforms and PNG export.
        private static void AppendInk(Drawing drawing, GeometryGroup ink)
        {
            var group = drawing as DrawingGroup;
            if (group != null) {
                var target = ink;
                if (group.Transform != null && !group.Transform.Value.IsIdentity) {
                    target = new GeometryGroup { Transform = group.Transform, FillRule = FillRule.Nonzero };
                    ink.Children.Add(target);
                }
                foreach (var child in group.Children) AppendInk(child, target);
            } else if (drawing is GlyphRunDrawing) {
                ink.Children.Add(((GlyphRunDrawing)drawing).GlyphRun.BuildGeometry());
            } else if (drawing is GeometryDrawing) {
                var shape = (GeometryDrawing)drawing;
                if (shape.Brush != null) ink.Children.Add(shape.Geometry);
                if (shape.Pen != null) ink.Children.Add(shape.Geometry.GetWidenedPathGeometry(shape.Pen));
            }
        }

        private sealed class Formula : TextEmbeddedObject
        {
            private readonly GeometryGroup ink = new GeometryGroup { FillRule = FillRule.Nonzero };
            private readonly FontProperties font;
            internal readonly TextEmbeddedObjectMetrics Metrics;

            internal Formula(string source, AnnotationStyle style, double size, FontProperties font)
            {
                this.font = font;
                double baseline;
                style.Highlight = false;
                var frame = Equation.Layout(source, style, size, new Point(), ink, new GeometryGroup(), out baseline);
                Metrics = new TextEmbeddedObjectMetrics(frame.Width, frame.Height, baseline);
            }
            public override TextRunProperties Properties { get { return font; } }
            public override CharacterBufferReference CharacterBufferReference { get { return new CharacterBufferReference("\uFFFC", 0); } }
            public override int Length { get { return 1; } }
            public override LineBreakCondition BreakBefore { get { return LineBreakCondition.BreakPossible; } }
            public override LineBreakCondition BreakAfter { get { return LineBreakCondition.BreakPossible; } }
            public override bool HasFixedSize { get { return true; } }
            public override TextEmbeddedObjectMetrics Format(double remainingWidth) { return Metrics; }
            public override Rect ComputeBoundingBox(bool rtl, bool sideways)
            {
                return new Rect(rtl ? -Metrics.Width : 0, -Metrics.Baseline, Metrics.Width, Metrics.Height);
            }
            public override void Draw(DrawingContext dc, Point origin, bool rtl, bool sideways)
            {
                // The origin is the leading edge. Math itself always reads left to right.
                dc.PushTransform(new TranslateTransform(origin.X - (rtl ? Metrics.Width : 0), origin.Y - Metrics.Baseline));
                if (font.BackgroundBrush != null)
                    dc.DrawRectangle(font.BackgroundBrush, null, new Rect(0, 0, Metrics.Width, Metrics.Height));
                dc.DrawGeometry(font.ForegroundBrush, null, ink);
                dc.Pop();
            }
        }

        private sealed class FontProperties : TextRunProperties
        {
            private readonly Typeface face;
            private readonly double size;
            private readonly TextDecorationCollection decorations;
            private readonly Brush ink, fill;
            private readonly BaselineAlignment alignment;
            internal FontProperties(AnnotationStyle style, double size, bool decorate = true, Color? color = null)
            {
                face = new Typeface(style.Family, style.Slant, style.Weight, FontStretches.Normal);
                ink = color.HasValue ? (Brush)new SolidColorBrush(color.Value) : Brushes.White;
                if (color.HasValue && style.Highlight && style.Background.A != 0) fill = new SolidColorBrush(style.Background);
                alignment = style.Script == ScriptMode.Normal ? BaselineAlignment.Baseline :
                    style.Script == ScriptMode.Superscript ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
                this.size = size * (style.Script == ScriptMode.Normal ? 1 : .72);
                decorations = decorate ? style.Decorations : null;
            }
            public override Typeface Typeface { get { return face; } }
            public override double FontRenderingEmSize { get { return size; } }
            public override double FontHintingEmSize { get { return size; } }
            public override TextDecorationCollection TextDecorations { get { return decorations; } }
            public override BaselineAlignment BaselineAlignment { get { return alignment; } }
            public override Brush ForegroundBrush { get { return ink; } }
            public override Brush BackgroundBrush { get { return fill; } }
            public override CultureInfo CultureInfo { get { return CultureInfo.CurrentUICulture; } }
            public override TextEffectCollection TextEffects { get { return null; } }
        }
        private sealed class Paragraph : TextParagraphProperties
        {
            private readonly FontProperties font;
            private readonly FlowDirection flow;
            private readonly TextAlignment alignment;
            internal bool Wrap;
            internal Paragraph(FontProperties font, FlowDirection flow, TextAlignment alignment)
            {
                this.font = font;
                this.flow = flow;
                this.alignment = alignment;
            }
            public override FlowDirection FlowDirection { get { return flow; } }
            public override TextAlignment TextAlignment { get { return Wrap ? alignment : TextAlignment.Left; } }
            public override double LineHeight { get { return 0; } }
            public override bool FirstLineInParagraph { get { return true; } }
            public override TextRunProperties DefaultTextRunProperties { get { return font; } }
            public override TextWrapping TextWrapping { get { return Wrap ? TextWrapping.Wrap : TextWrapping.NoWrap; } }
            public override TextMarkerProperties TextMarkerProperties { get { return null; } }
            public override double Indent { get { return 0; } }
        }
    }
}
