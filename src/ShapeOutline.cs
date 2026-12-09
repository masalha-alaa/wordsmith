using System;
using System.Linq;
using System.Windows;
using System.Windows.Ink;

namespace Wordsmith
{
    // Use the recorded centerline, including the actual segments of a saved ellipse.
    internal sealed class ShapeOutline
    {
        internal readonly Stroke Stroke;
        internal readonly Tool Kind;
        internal readonly Rect Bounds;
        private readonly Point[] points;
        internal ShapeOutline(Stroke stroke, Tool kind)
        {
            Stroke = stroke; Kind = kind;
            points = stroke.StylusPoints.Select(p => p.ToPoint()).ToArray();
            var bounds = Rect.Empty;
            foreach (Point p in points) bounds.Union(p);
            Bounds = bounds;
        }
        internal Point? Nearest(Point point, double radius, Point? rayStart, Rect? frame = null)
        {
            var search = Bounds;
            search.Inflate(radius, radius);
            if (!search.Contains(point)) return null;
            Vector ray = rayStart.HasValue ? point - rayStart.Value : new Vector();
            double best = radius * radius;
            Point? hit = null;
            var pad = frame ?? new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
            for (int i = 1; i < points.Length; i++) {
                Point a = points[i - 1];
                Vector segment = points[i] - a;
                if (segment.LengthSquared == 0) continue;
                double t;
                double cross = Vector.CrossProduct(segment, ray);
                if (ray.LengthSquared > 0 && Math.Abs(cross) > 1e-8) {
                    // Intersect the outline with the Shift-locked ray.
                    t = Vector.CrossProduct(point - a, ray) / cross;
                    if (t < 0 || t > 1) continue;
                } else {
                    if (ray.LengthSquared > 0 && Math.Abs(Vector.CrossProduct(point - a, ray)) > 1e-8) continue;
                    t = Desktop.Clamp(Vector.Multiply(point - a, segment) / segment.LengthSquared, 0, 1);
                }
                Point candidate = a + segment * t;
                if (!pad.Contains(candidate) || (rayStart.HasValue && Vector.Multiply(candidate - rayStart.Value, ray) < 0)) continue;
                double distance = (point - candidate).LengthSquared;
                if (distance <= best) { best = distance; hit = candidate; }
            }
            return hit;
        }
    }
}
