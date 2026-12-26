using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace Wordsmith
{
    public enum ParagraphDirection { Auto, Ltr, Rtl }
    internal enum HighlightMode { Off, Line, Background }
    public enum ParagraphList { None, Bullets, Numbers }

    // Value types keep saved styles, open drafts and document snapshots independent.
    public struct AnnotationStyle
    {
        internal bool Equation;
        public string Font;
        public ScriptMode Script;
        public bool Bold, Italic, Underline, Strike, Highlight;
        public TextAlignment Alignment;
        public ParagraphDirection Direction;
        public ParagraphList List;
        public Color Background;

        internal HighlightMode HighlightMode {
            get {
                if (Highlight) return HighlightMode.Line;
                return Background == default(Color) ? HighlightMode.Off : HighlightMode.Background;
            }
        }

        internal void CycleHighlight(Color lastColor)
        {
            switch (HighlightMode) {
                case HighlightMode.Off:
                    Background = lastColor;
                    Highlight = true;
                    break;
                case HighlightMode.Line:
                    Highlight = false;
                    break;
                case HighlightMode.Background:
                    ClearBackground();
                    break;
            }
        }

        internal void ClearBackground()
        {
            Highlight = false;
            Background = default(Color);
        }

        private static readonly Lazy<Dictionary<string, FontFamily>> installed =
            new Lazy<Dictionary<string, FontFamily>>(() => Fonts.SystemFontFamilies
                .GroupBy(f => f.Source).ToDictionary(g => g.Key, g => g.First()));
        internal static IEnumerable<string> FontsAvailable { get { return installed.Value.Keys.OrderBy(name => name); } }
        internal FontFamily Family {
            get {
                FontFamily family;
                return Font != null && installed.Value.TryGetValue(Font, out family) ? family : AppFonts.Family;
            }
        }
        internal FontWeight Weight { get { return Bold ? FontWeights.Bold : AppFonts.Regular; } }
        internal FontStyle Slant { get { return Italic ? FontStyles.Italic : FontStyles.Normal; } }
        internal TextDecorationCollection Decorations {
            get {
                var result = new TextDecorationCollection();
                if (Underline) result.Add(TextDecorations.Underline[0]);
                if (Strike) result.Add(TextDecorations.Strikethrough[0]);
                return result;
            }
        }
        internal FlowDirection Flow(string caption)
        {
            if (Direction == ParagraphDirection.Rtl) return FlowDirection.RightToLeft;
            if (Direction == ParagraphDirection.Auto) {
                foreach (char c in caption) {
                    if (!char.IsLetter(c)) continue;
                    if ((c >= '\u0590' && c <= '\u08ff') || (c >= '\ufb1d' && c <= '\ufdff') ||
                        (c >= '\ufe70' && c <= '\ufefc')) return FlowDirection.RightToLeft;
                    break;
                }
            }
            return FlowDirection.LeftToRight;
        }
        internal TextAlignment LogicalAlignment(FlowDirection flow)
        {
            if (Alignment == TextAlignment.Center || flow == FlowDirection.LeftToRight) return Alignment;
            return Alignment == TextAlignment.Left ? TextAlignment.Right : TextAlignment.Left;
        }
    }

    public struct TextPreset
    {
        public AnnotationStyle Style;
        public Color Foreground;
    }

    // The frame is distinct from the painted area. Empty space can anchor a connector
    // without being painted or erased. Lists leave the editable source untouched.
    internal sealed partial class TextLayout
    {
        internal readonly GeometryGroup Letters = new GeometryGroup { FillRule = FillRule.Nonzero };
        internal readonly GeometryGroup Markers = new GeometryGroup { FillRule = FillRule.Nonzero };
        internal readonly Geometry Background;
        internal readonly Rect Frame;
        internal readonly double Gutter;
        internal readonly string EquationError;
        internal readonly string InlineNotice;
        private readonly Typeface face;
        private readonly FlowDirection flow;
        private readonly double size;

        private FormattedText Format(string source)
        {
            return new FormattedText(source, CultureInfo.CurrentUICulture, flow, face, size,
                Brushes.White, AppFonts.GeometryPixelsPerDip) { Trimming = TextTrimming.None };
        }

        internal TextLayout(string caption, AnnotationStyle style, double fontSize, double wrapWidth,
            Point origin, bool editing = false, bool previewInline = false, bool literalDollars = false)
        {
            var highlights = new GeometryGroup { FillRule = FillRule.Nonzero };
            if (style.Equation) {
                if (!editing) {
                    try {
                        Frame = Equation.Layout(caption, style, fontSize, origin, Letters, highlights);
                        if (style.Background.A != 0)
                            Background = style.Highlight ? (Geometry)highlights : new RectangleGeometry(Frame);
                        if (Background != null) Background.Freeze();
                        Letters.Freeze();
                        return;
                    } catch (FormatException ex) {
                        // Incomplete or unsupported source stays visible and editable.
                        EquationError = ex.Message;
                    }
                }
                style.Direction = ParagraphDirection.Ltr;
                style.List = ParagraphList.None;
                wrapWidth = 0;
            }
            flow = style.Flow(caption);
            face = new Typeface(style.Family, style.Slant, style.Weight, FontStretches.Normal);
            size = fontSize;
            var paragraphs = caption.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            bool list = style.List != ParagraphList.None;
            bool bullets = style.List == ParagraphList.Bullets;
            if (list) Gutter = Math.Ceiling(Format(bullets ? "•" : new string('8', paragraphs.Length.ToString().Length) + ".").Width + size * .35);
            bool inline = !editing && !style.Equation && !literalDollars && caption.IndexOf('$') >= 0;
            using (var formatter = inline ? TextFormatter.Create() : null) {
                double width = wrapWidth > 0 ? Math.Max(size, wrapWidth - Gutter) : 1;
                var lines = new FormattedText[paragraphs.Length];
                var mixed = new InlineParagraph[paragraphs.Length];
                for (int i = 0; i < paragraphs.Length; i++) {
                    string text = paragraphs[i];
                    if (inline && text.IndexOf('$') >= 0) {
                        var paragraph = new InlineParagraph(text, style, size, flow, previewInline);
                        if (paragraph.Notice != null) InlineNotice = paragraph.Notice;
                        if (paragraph.HasFormula) {
                            mixed[i] = paragraph;
                            width = Math.Max(width, Math.Ceiling(wrapWidth > 0 ? paragraph.MinimumWidth : paragraph.Measure(formatter)));
                            continue;
                        }
                        text = text.Replace(@"\$", "$");
                    }
                    lines[i] = Format(text.Length == 0 ? " " : text);
                    if (wrapWidth == 0) width = Math.Max(width, Math.Ceiling(lines[i].WidthIncludingTrailingWhitespace));
                }
                double y = origin.Y;
                double x = origin.X + (flow == FlowDirection.RightToLeft ? 0 : Gutter);
                var decorations = style.Decorations;
                var lineFill = style.Highlight && style.Background.A != 0 ? highlights : null;
                for (int i = 0; i < paragraphs.Length; i++) {
                    var start = new Point(x, y);
                    double baseline = 0;
                    if (mixed[i] != null) {
                        y += mixed[i].Draw(formatter, start, width, Letters, lineFill, out baseline);
                    } else {
                        var line = lines[i];
                        line.MaxTextWidth = width;
                        line.TextAlignment = style.LogicalAlignment(flow);
                        if (paragraphs[i].Length != 0 && !editing) {
                            line.SetTextDecorations(decorations);
                            Letters.Children.Add(line.BuildGeometry(start));
                        }
                        if (paragraphs[i].Length != 0 && lineFill != null) {
                            var highlight = line.BuildHighlightGeometry(start);
                            if (highlight != null) lineFill.Children.Add(highlight);
                        }
                        y += line.Height;
                    }
                    if (list) DrawMarker(bullets ? "•" : (i + 1).ToString(CultureInfo.InvariantCulture) + ".",
                        start, width, baseline, lineFill);
                }
                Frame = new Rect(origin, new Size(width + Gutter, y - origin.Y));
            }
            if (list) Letters.Children.Add(Markers);
            if (style.Background.A != 0)
                Background = style.Highlight ? (Geometry)highlights : new RectangleGeometry(Frame);
            if (Background != null) Background.Freeze();
            Letters.Freeze();
        }

        private void DrawMarker(string text, Point start, double width, double baseline, GeometryGroup highlights)
        {
            var label = Format(text);
            // Without a line width WPF positions RTL glyphs to the left of their origin.
            label.MaxTextWidth = Math.Ceiling(label.Width);
            double x = flow == FlowDirection.RightToLeft ? start.X + width + .35 * size : start.X - .35 * size - label.Width;
            var marker = new Point(x, start.Y + (baseline == 0 ? 0 : baseline - label.Baseline));
            Markers.Children.Add(label.BuildGeometry(marker));
            if (highlights != null) highlights.Children.Add(label.BuildHighlightGeometry(marker));
        }
    }
}
