using System;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class ShapeStrokeMove
    {
        internal readonly Stroke Stroke;
        internal readonly StylusPointCollection Original;
        private readonly Point grab;
        private readonly Rect bounds;
        private Vector offset;
        internal bool Changed { get { return offset != new Vector(); } }

        internal ShapeStrokeMove(Stroke stroke, Point point)
        {
            Stroke = stroke; Original = stroke.StylusPoints;
            grab = point; bounds = stroke.GetBounds();
        }
        internal static bool CanGrab(Stroke stroke, Point point)
        {
            if (stroke.HitTest(point, 2 * InkSettings.SelectionHitRadius)) return true;
            if (!stroke.GetBounds().Contains(point)) return false;
            var kind = ShapeDrawingPad.StrokeTool(stroke);
            var points = stroke.StylusPoints;
            if (kind == Tool.Pen) {
                double width = Math.Min(stroke.DrawingAttributes.Width, stroke.DrawingAttributes.Height);
                if (points.Count < 3 || (points[0].ToPoint() - points[points.Count - 1].ToPoint()).Length > width) return false;
            } else if (kind != Tool.Rectangle && kind != Tool.Ellipse) return false;
            var inside = new StreamGeometry();
            using (var path = inside.Open()) {
                path.BeginFigure(points[0].ToPoint(), true, true);
                for (int i = 1; i < points.Count; i++) path.LineTo(points[i].ToPoint(), true, false);
            }
            return inside.FillContains(point);
        }
        internal void Update(Point pointer, Size frame)
        {
            Vector next = pointer - grab;
            // Strokes already touching or crossing a border can still move back into the frame.
            next.X = Desktop.Clamp(next.X, Math.Min(0, -bounds.Left), Math.Max(0, frame.Width - bounds.Right));
            next.Y = Desktop.Clamp(next.Y, Math.Min(0, -bounds.Top), Math.Max(0, frame.Height - bounds.Bottom));
            if (next == offset) return;
            offset = next;
            if (!Changed) { Stroke.StylusPoints = Original; return; }
            var points = Original.Clone();
            for (int i = 0; i < points.Count; i++) {
                var p = points[i]; p.X += next.X; p.Y += next.Y; points[i] = p;
            }
            Stroke.StylusPoints = points;
        }
    }
}
