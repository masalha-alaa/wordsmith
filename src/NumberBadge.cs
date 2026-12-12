using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class NumberBadge
    {
        private static readonly Typeface Face = new Typeface(AppFonts.Family, FontStyles.Normal, AppFonts.Emphasis, FontStretches.Normal);
        internal readonly int Number;
        internal readonly double PenWidth;
        private readonly double radius;
        private readonly Geometry digits;

        internal NumberBadge(int number, double penWidth)
        {
            Number = number;
            PenWidth = penWidth;
            double fontSize = 14 + penWidth;
            var text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Face, fontSize, Brushes.Black, AppFonts.GeometryPixelsPerDip);
            Geometry glyph = text.BuildGeometry(new Point());
            Rect bounds = glyph.Bounds;
            var offset = new TranslateTransform(-bounds.Left - bounds.Width / 2, -bounds.Top - bounds.Height / 2);
            var centered = new GeometryGroup { Transform = offset };
            centered.Children.Add(glyph);
            centered.Freeze();
            digits = centered;
            double textRadius = new Vector(text.Width / 2, bounds.Height / 2).Length;
            radius = Math.Ceiling(Math.Max(11 + penWidth, textRadius + 4 + fontSize * .12));
        }

        internal Geometry Outline(Point center) { return new EllipseGeometry(center, radius, radius); }

        internal void Draw(DrawingContext dc, Geometry outline, Point center, Color color, double opacity)
        {
            opacity *= color.A / (double)byte.MaxValue;
            if (opacity <= 0) return;
            color.A = byte.MaxValue;
            // ScRGB channels are linear. This threshold selects the higher contrast against the fill.
            double luminance = .2126 * color.ScR + .7152 * color.ScG + .0722 * color.ScB;
            var foreground = luminance < .179 ? Brushes.White : Brushes.Black;
            var rim = new SolidColorBrush(foreground.Color) { Opacity = .28 };
            if (opacity < 1) dc.PushOpacity(opacity);
            dc.DrawGeometry(new SolidColorBrush(color), null, outline);
            dc.DrawEllipse(null, new Pen(rim, 1), center, radius - .5, radius - .5);
            dc.PushTransform(new TranslateTransform(center.X, center.Y));
            dc.DrawGeometry(foreground, null, digits);
            dc.Pop();
            if (opacity < 1) dc.Pop();
        }
    }
}
