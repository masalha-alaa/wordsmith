using System;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal static class ShapeGrid
    {
        private const double Spacing = 20;
        private const double FirstLine = Spacing / 2;
        internal static readonly Brush Background = CreateBackground();

        internal static Point? Nearest(Point point, Rect limits)
        {
            double x = NearestLine(point.X, limits.Left, limits.Right);
            double y = NearestLine(point.Y, limits.Top, limits.Bottom);
            return double.IsNaN(x) || double.IsNaN(y) ? (Point?)null : new Point(x, y);
        }
        private static double NearestLine(double value, double min, double max)
        {
            double first = Math.Ceiling((min - FirstLine) / Spacing);
            double last = Math.Floor((max - FirstLine) / Spacing);
            if (first > last) return double.NaN;
            double index = Math.Round((value - FirstLine) / Spacing, MidpointRounding.AwayFromZero);
            return FirstLine + Desktop.Clamp(index, first, last) * Spacing;
        }
        private static Brush CreateBackground()
        {
            var tile = new Rect(0, 0, Spacing, Spacing);
            var drawing = new DrawingGroup();
            var line = Theme.Brush("#2A3138");
            using (var dc = drawing.Open()) {
                dc.DrawRectangle(ThemeColors.Surface, null, tile);
                dc.DrawRectangle(line, null, new Rect(0, FirstLine, Spacing, 1));
                dc.DrawRectangle(line, null, new Rect(FirstLine, 0, 1, Spacing));
            }
            var brush = new DrawingBrush(drawing) {
                Viewport = tile, ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.Tile
            };
            brush.Freeze();
            return brush;
        }
    }
}
