using System;
using System.Windows;

namespace Wordsmith
{
    internal static class ShapeDrag
    {
        internal static Rect Bounds(Tool tool, Point start, Point end, bool snappedStart, bool snappedEnd)
        {
            if (tool != Tool.Ellipse || (!snappedStart && !snappedEnd)) return new Rect(start, end);
            // A snapped grip lies on the ellipse, at the diagonal of its unit circle.
            // A horizontal or vertical pair of grips instead defines a circle's diameter.
            Vector delta = end - start;
            double first = snappedStart ? 1 / Math.Sqrt(2) : 1;
            double last = snappedEnd ? 1 / Math.Sqrt(2) : 1;
            Vector radius = delta / (first + last);
            Point center = start + radius * first;
            if (delta.X == 0 || delta.Y == 0) {
                center = start + delta / 2;
                radius = new Vector(delta.Length / 2, delta.Length / 2);
            }
            return new Rect(center - radius, center + radius);
        }
        internal static Point Endpoint(Tool tool, Point start, Point end, bool shift)
        {
            if (!shift) return end;
            Vector delta = end - start;
            if (tool == Tool.Rectangle || tool == Tool.Ellipse) {
                double side = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
                return start + new Vector(delta.X < 0 ? -side : side, delta.Y < 0 ? -side : side);
            }
            if (tool == Tool.Line || tool == Tool.Arrow) {
                double step = ShapeSettings.AngleStepDegrees * Math.PI / 180;
                double angle = Math.Round(Math.Atan2(delta.Y, delta.X) / step, MidpointRounding.AwayFromZero) * step;
                return start + delta.Length * new Vector(Math.Cos(angle), Math.Sin(angle));
            }
            return end;
        }
    }
}
