using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    // A small, offline TeX subset. Each box has a baseline at y=0, an advance
    // width and vector ink. The same geometry drives the preview and the mark.
    internal sealed class Equation
    {
        private sealed class Box
        {
            internal readonly GeometryGroup Ink = new GeometryGroup { FillRule = FillRule.Nonzero };
            internal double Width;
            internal bool Limits;
            internal double Top { get { return Ink.Bounds.IsEmpty ? 0 : Ink.Bounds.Top; } }
            internal double Bottom { get { return Ink.Bounds.IsEmpty ? 0 : Ink.Bounds.Bottom; } }

            internal void Place(Box child, double x, double y)
            {
                child.Ink.Transform = new TranslateTransform(x, y);
                Ink.Children.Add(child.Ink);
            }
            internal void Append(Box child)
            {
                Place(child, Width, 0);
                Width += child.Width;
            }
            internal void Rule(double x, double y, double width, double thickness)
            {
                Ink.Children.Add(new RectangleGeometry(new Rect(x, y, width, thickness)));
            }
        }

        private readonly string source;
        private readonly AnnotationStyle style;
        private int pos;
        private static readonly FontFamily math = new FontFamily("Cambria Math");
        private static readonly FontFamily variables = new FontFamily("Cambria");
        private static readonly HashSet<string> functions = new HashSet<string>(
            "sin cos tan cot sec csc arcsin arccos arctan sinh cosh tanh log ln exp lim min max det gcd".Split(' '));

        private Equation(string source, AnnotationStyle style)
        {
            this.source = source;
            this.style = style;
        }

        internal static Rect Layout(string source, AnnotationStyle style, double size, Point origin,
            GeometryGroup letters, GeometryGroup highlights)
        {
            double baseline;
            return Layout(source, style, size, origin, letters, highlights, out baseline);
        }

        internal static Rect Layout(string source, AnnotationStyle style, double size, Point origin,
            GeometryGroup letters, GeometryGroup highlights, out double baseline)
        {
            baseline = 0;
            if (source.Length > 4096) throw new FormatException("Equation is too long");
            var lines = new List<Box>();
            foreach (var line in source.Replace("\r\n", "\n").Replace('\r', '\n').Replace(@"\\", "\n").Split('\n')) {
                var reader = new Equation(line, style);
                var box = reader.Sequence(size, 0, '\0');
                if (reader.pos != line.Length) throw new FormatException("Unexpected closing brace");
                if (box.Ink.Bounds.Left < 0) {
                    var padded = new Box { Width = -box.Ink.Bounds.Left };
                    padded.Append(box);
                    box = padded;
                }
                lines.Add(box);
            }
            if (lines.All(b => b.Ink.Bounds.IsEmpty)) throw new FormatException("Enter an equation");
            double width = lines.Max(b => Math.Max(b.Width, b.Ink.Bounds.Right));
            double y = origin.Y;
            foreach (var box in lines) {
                double x = origin.X;
                if (style.Alignment == TextAlignment.Center) x += (width - box.Width) / 2;
                else if (style.Alignment == TextAlignment.Right) x += width - box.Width;
                if (style.Underline) box.Rule(0, box.Bottom + size * .07, box.Width, size * .045);
                if (style.Strike) box.Rule(0, -size * .28, box.Width, size * .045);
                double top = Math.Min(-size * .78, box.Top) - size * .12;
                if (y == origin.Y) baseline = -top;
                double height = Math.Max(size * .22, box.Bottom) + size * .12 - top;
                box.Ink.Transform = new TranslateTransform(x, y - top);
                letters.Children.Add(box.Ink);
                if (style.Highlight) highlights.Children.Add(new RectangleGeometry(new Rect(x, y, box.Width, height)));
                y += height;
            }
            return new Rect(origin, new Size(width, y - origin.Y));
        }

        private char Current { get { return pos < source.Length ? source[pos] : '\0'; } }
        private void Spaces() { while (char.IsWhiteSpace(Current)) pos++; }
        private bool Take(char c)
        {
            if (Current != c) return false;
            pos++;
            return true;
        }

        private Box Sequence(double size, int depth, char stop)
        {
            var row = new Box();
            Spaces();
            while (pos < source.Length && Current != stop && Current != '}') {
                var atom = Atom(size, depth);
                Spaces();
                Box above = null, below = null;
                while (Current == '^' || Current == '_') {
                    bool upper = source[pos++] == '^';
                    if (upper ? above != null : below != null) throw new FormatException("Group repeated scripts in braces");
                    var script = Atom(size * .68, depth + 1);
                    if (upper) above = script; else below = script;
                    Spaces();
                }
                row.Append(above == null && below == null ? atom : Scripts(atom, above, below, size));
            }
            if (stop != '\0' && !Take(stop)) throw new FormatException("Missing " + stop);
            return row;
        }

        private Box Atom(double size, int depth)
        {
            if (depth > 24 || size < .1) throw new FormatException("Too many nested expressions");
            Spaces();
            if (pos >= source.Length || Current == '}' || Current == '^' || Current == '_')
                throw new FormatException("Expected a value or group");
            if (Take('{')) return Sequence(size, depth + 1, '}');
            if (!Take('\\')) {
                string shorthand = MathSymbols.ReadOperator(source, ref pos);
                if (shorthand != null) return Glyph(shorthand, size, false);
                int count = char.IsSurrogatePair(source, pos) ? 2 : 1;
                string value = source.Substring(pos, count);
                pos += count;
                return Glyph(value == "-" ? "−" : value, size, char.IsLetter(value[0]));
            }
            int start = pos;
            while (char.IsLetter(Current)) pos++;
            string name = source.Substring(start, pos - start);
            if (name.Length == 0) {
                if (pos == source.Length) throw new FormatException("Incomplete command");
                char c = source[pos++];
                if (",;: !".IndexOf(c) >= 0) return new Box { Width = size * (c == '!' ? 0 : c == ',' ? .17 : .3) };
                return Glyph(c.ToString(), size, false);
            }
            if (name == "frac" || name == "dfrac" || name == "tfrac") {
                double scale = size * (name == "tfrac" ? .7 : .9);
                var numerator = Atom(scale, depth + 1);
                var denominator = Atom(scale, depth + 1);
                return Fraction(numerator, denominator, size);
            }
            if (name == "sqrt") {
                Spaces();
                var index = Take('[') ? Sequence(size * .5, depth + 1, ']') : null;
                return Root(Atom(size, depth + 1), index, size);
            }
            if (name == "text" || name == "mathrm" || name == "operatorname") {
                Spaces();
                if (!Take('{')) throw new FormatException("Expected { after \\" + name);
                int end = source.IndexOf('}', pos);
                if (end < 0) throw new FormatException("Missing }");
                string label = source.Substring(pos, end - pos);
                pos = end + 1;
                return Glyph(label, size, false);
            }
            if (name == "left" || name == "right") return Atom(size, depth + 1);
            if (name == "quad" || name == "qquad") return new Box { Width = size * (name == "quad" ? 1 : 2) };
            if (functions.Contains(name)) {
                var function = Glyph(name, size, false);
                function.Limits = name == "lim" || name == "max" || name == "min";
                function.Width += .1 * size;
                return function;
            }
            string symbol = MathSymbols.Symbol(name);
            if (symbol == null) throw new FormatException("Unknown command \\" + name);
            return Glyph(symbol, size, false);
        }

        private Box Glyph(string value, double size, bool variable)
        {
            bool limits = value == "∑" || value == "∏";
            bool large = limits || "∫∬∭∮".Contains(value);
            bool spaced = value.Length == 1 && "+−=<>±∓×÷⋅≠≈≤≥≡→←↔⇒⇔∈∉∪∩".Contains(value);
            double gap = spaced ? size * .15 : 0;
            bool italic = !large && (style.Italic || (variable && value[0] < 128));
            var face = new Typeface(italic ? variables : math, italic ? FontStyles.Italic : FontStyles.Normal,
                style.Weight, FontStretches.Normal);
            var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face,
                size * (large ? 1.48 : 1), Brushes.White, AppFonts.GeometryPixelsPerDip);
            var ink = text.BuildGeometry(new Point(0, -text.Baseline));
            var bounds = ink.Bounds;
            var box = new Box { Width = text.WidthIncludingTrailingWhitespace, Limits = limits };
            if (!bounds.IsEmpty) {
                if (large) gap = size * .09;
                double x = gap + Math.Max(0, -bounds.Left);
                double y = large ? -size * .26 - (bounds.Top + bounds.Bottom) / 2 : 0;
                var placed = new GeometryGroup { Transform = new TranslateTransform(x, y) };
                placed.Children.Add(ink);
                box.Ink.Children.Add(placed);
                box.Width = x + Math.Max(bounds.Right, box.Width) + gap;
            }
            return box;
        }

        private static Box Scripts(Box basis, Box upper, Box lower, double size)
        {
            var result = new Box();
            double width = Math.Max(upper == null ? 0 : upper.Width, lower == null ? 0 : lower.Width);
            if (basis.Limits) {
                result.Width = Math.Max(width, basis.Width) + .12 * size;
                double top = basis.Top, bottom = basis.Bottom;
                result.Place(basis, (result.Width - basis.Width) / 2, 0);
                if (upper != null) result.Place(upper, (result.Width - upper.Width) / 2, top - .1 * size - upper.Bottom);
                if (lower != null) result.Place(lower, (result.Width - lower.Width) / 2, bottom + .1 * size - lower.Top);
            } else {
                double x = basis.Width + .05 * size;
                result.Width = x + width + .05 * size;
                result.Place(basis, 0, 0);
                if (upper != null) result.Place(upper, x, Math.Min(-.42 * size, basis.Top * .66) - Math.Max(0, upper.Bottom));
                if (lower != null) result.Place(lower, x, Math.Max(.24 * size, basis.Bottom * .8) + Math.Max(0, -lower.Top - .48 * size));
            }
            return result;
        }

        private static Box Fraction(Box numerator, Box denominator, double size)
        {
            var box = new Box { Width = Math.Max(numerator.Width, denominator.Width) + size * .36 };
            double axis = -.26 * size;
            box.Place(numerator, (box.Width - numerator.Width) / 2, axis - size * .18 - numerator.Bottom);
            box.Place(denominator, (box.Width - denominator.Width) / 2, axis + size * .18 - denominator.Top);
            box.Rule(size * .05, axis - size * .023, box.Width - size * .1, size * .046);
            return box;
        }

        private static Box Root(Box value, Box index, double size)
        {
            double top = Math.Min(-size * .68, value.Top) - size * .13;
            double bottom = Math.Max(0, value.Bottom) + size * .05;
            double pad = index == null ? 0 : Math.Max(0, index.Width - size * .25);
            double x = pad + size * .66;
            var box = new Box { Width = x + value.Width + size * .12 };
            var path = new StreamGeometry();
            using (var pen = path.Open()) {
                pen.BeginFigure(new Point(pad, bottom - .32 * size), false, false);
                pen.LineTo(new Point(pad + .14 * size, bottom - .4 * size), true, false);
                pen.LineTo(new Point(pad + .3 * size, bottom), true, false);
                pen.LineTo(new Point(x - size * .06, top), true, false);
                pen.LineTo(new Point(box.Width - .04 * size, top), true, false);
            }
            box.Ink.Children.Add(path.GetWidenedPathGeometry(new Pen(Brushes.White, size * .055) { LineJoin = PenLineJoin.Round }));
            if (index != null) box.Place(index, 0, bottom - .5 * size - index.Bottom);
            box.Place(value, x, 0);
            return box;
        }
    }
}
