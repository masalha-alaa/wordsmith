using System;
using System.Windows.Ink;
using System.Windows.Media;

namespace Wordsmith
{
    internal static class ShapeFill
    {
        internal const double Opacity = .25;
        private static readonly Guid fillTag = new Guid("ecd4ce32-3c04-4a15-a6b5-414c17b0f5c4");

        internal static Brush Brush(Color color, double alpha = 1)
        {
            var brush = new SolidColorBrush(color) { Opacity = Opacity * alpha };
            brush.Freeze();
            return brush;
        }

        internal static bool IsClosed(Stroke stroke)
        {
            var points = stroke.StylusPoints;
            if (points.Count < 3) return false;
            Tool kind = ShapeDrawingPad.StrokeTool(stroke);
            if (kind != Tool.Pen) return ShapeDrag.IsClosedShape(kind);
            double width = Math.Min(stroke.DrawingAttributes.Width, stroke.DrawingAttributes.Height);
            return (points[0].ToPoint() - points[points.Count - 1].ToPoint()).Length <= width;
        }

        internal static void MarkFilled(Stroke stroke) { stroke.AddPropertyData(fillTag, true); }
        internal static bool IsMarked(Stroke stroke) { return stroke.ContainsPropertyData(fillTag); }

        internal static Geometry Region(Stroke stroke)
        {
            if (!IsClosed(stroke)) return Geometry.Empty;
            var points = stroke.StylusPoints;
            var region = new StreamGeometry();
            using (var path = region.Open()) {
                path.BeginFigure(points[0].ToPoint(), true, true);
                for (int i = 1; i < points.Count; i++) path.LineTo(points[i].ToPoint(), true, false);
            }
            region.Freeze();
            return region;
        }
    }
}
