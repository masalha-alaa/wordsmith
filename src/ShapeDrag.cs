using System;
using System.Collections.Generic;
using System.Windows;

namespace Wordsmith
{
    internal static class ShapeDrag
    {
        internal static readonly double EquilateralHeightRatio = Math.Sqrt(3) / 2;

        internal static bool IsClosedShape(Tool tool)
        {
            return tool == Tool.Rectangle || tool == Tool.Ellipse || tool == Tool.Triangle;
        }

        internal static Point[] TriangleVertices(Point apex, Point baseCorner)
        {
            return new[] { apex, baseCorner, OtherBaseCorner(apex, baseCorner) };
        }

        private static Point OtherBaseCorner(Point apex, Point baseCorner)
        {
            return new Point(apex.X - (baseCorner.X - apex.X), baseCorner.Y);
        }

        internal static IEnumerable<Point> PolygonAnchors(IReadOnlyList<Point> vertices)
        {
            for (int i = 0; i < vertices.Count; i++) {
                Point corner = vertices[i];
                Point next = vertices[(i + 1) % vertices.Count];
                yield return corner;
                yield return corner + (next - corner) / 2;
            }
        }

        internal static Rect Bounds(Tool tool, Point start, Point end, bool snappedStart, bool snappedEnd)
        {
            if (tool == Tool.Triangle)
                return new Rect(end, new Point(OtherBaseCorner(start, end).X, start.Y));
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
        internal static Point Endpoint(Tool tool, Point start, Point end, bool shift, Rect? triangleFrame = null)
        {
            if (!shift) return end;
            Vector delta = end - start;
            if (tool == Tool.Rectangle || tool == Tool.Ellipse) {
                double side = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
                return start + new Vector(delta.X < 0 ? -side : side, delta.Y < 0 ? -side : side);
            }
            if (tool == Tool.Triangle) {
                double heightPerHalfWidth = 2 * EquilateralHeightRatio;
                double halfWidth = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y) / heightPerHalfWidth);
                if (triangleFrame.HasValue) {
                    Rect frame = triangleFrame.Value;
                    double availableWidth = Math.Min(start.X - frame.Left, frame.Right - start.X);
                    double availableHeight = delta.Y < 0 ? start.Y - frame.Top : frame.Bottom - start.Y;
                    halfWidth = Math.Min(halfWidth, Math.Min(availableWidth, availableHeight / heightPerHalfWidth));
                }
                double height = halfWidth * heightPerHalfWidth;
                return start + new Vector(delta.X < 0 ? -halfWidth : halfWidth, delta.Y < 0 ? -height : height);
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
