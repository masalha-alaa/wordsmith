using System;
using System.Windows;

namespace Wordsmith
{
    internal static class ShapeDrag
    {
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
