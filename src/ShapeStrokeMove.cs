using System;
using System.Collections.Generic;
using System.Linq;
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
        private readonly Rect offsets;
        private readonly Tool kind;
        private readonly Point[] handles;
        private readonly ShapeSnapPoint[] fixedLineEnds;
        private readonly ShapeOutline outline;
        private Vector offset;
        internal bool Changed { get { return offset != new Vector(); } }

        internal ShapeStrokeMove(Stroke stroke, Point point, Size frame, IEnumerable<Stroke> others)
        {
            Stroke = stroke; Original = stroke.StylusPoints;
            grab = point; kind = ShapeDrawingPad.StrokeTool(stroke);
            handles = ShapeDrawingPad.Anchors(stroke).Distinct().ToArray();
            Rect bounds = stroke.GetBounds();
            // An already clipped stroke can always move back into the frame.
            offsets = new Rect(new Point(Math.Min(0, -bounds.Left), Math.Min(0, -bounds.Top)),
                new Point(Math.Max(0, frame.Width - bounds.Right), Math.Max(0, frame.Height - bounds.Bottom)));
            if (ShapeDrag.IsClosedShape(kind)) {
                outline = new ShapeOutline(stroke, kind);
                fixedLineEnds = others.Where(s => IsLine(ShapeDrawingPad.StrokeTool(s)))
                    .SelectMany(s => s.StylusPoints.Take(2).Select(p => new ShapeSnapPoint(s, p.ToPoint())))
                    .Where(end => new Rect(frame).Contains(end.Position)).GroupBy(end => end.Position)
                    .Select(group => group.First()).ToArray();
            }
        }
        private static bool IsLine(Tool tool) { return tool == Tool.Line || tool == Tool.Arrow; }
        internal static bool CanGrab(Stroke stroke, Point point)
        {
            if (stroke.HitTest(point, 2 * ShapeSettings.MoveHitRadius)) return true;
            if (!stroke.GetBounds().Contains(point)) return false;
            var kind = ShapeDrawingPad.StrokeTool(stroke);
            var points = stroke.StylusPoints;
            if (kind == Tool.Pen) {
                double width = Math.Min(stroke.DrawingAttributes.Width, stroke.DrawingAttributes.Height);
                if (points.Count < 3 || (points[0].ToPoint() - points[points.Count - 1].ToPoint()).Length > width) return false;
            } else if (!ShapeDrag.IsClosedShape(kind)) return false;
            var inside = new StreamGeometry();
            using (var path = inside.Open()) {
                path.BeginFigure(points[0].ToPoint(), true, true);
                for (int i = 1; i < points.Count; i++) path.LineTo(points[i].ToPoint(), true, false);
            }
            return inside.FillContains(point);
        }
        internal ShapeSnapPoint? Update(Point pointer, List<ShapeSnapPoint> anchors, List<ShapeOutline> outlines, bool guides, bool snapToGrid,
            ShapeSizeGuides sizes, EdgeGuides edges)
        {
            Vector drag = pointer - grab;
            var next = new Vector(Desktop.Clamp(drag.X, offsets.Left, offsets.Right), Desktop.Clamp(drag.Y, offsets.Top, offsets.Bottom));
            if (next == new Vector()) {
                Apply(next); sizes.ClearFeedback(); edges.ClearFeedback(); return null;
            }
            Rect allowed = offsets;
            allowed.Offset(-next.X, -next.Y);
            Contact contact = FindContact(next, allowed, anchors, outlines, guides);
            next += contact.Offset;
            bool locked = contact.Target.HasValue;
            if (!locked && snapToGrid) {
                Point anchor = outline == null ? Original[0].ToPoint() : outline.Bounds.TopLeft;
                Rect limits = offsets;
                limits.Offset(anchor.X, anchor.Y);
                var gridPoint = ShapeGrid.Nearest(anchor + next, limits);
                if (gridPoint.HasValue) { next = gridPoint.Value - anchor; locked = true; }
            }
            if (guides && outline != null) {
                Rect box = outline.Bounds; box.Offset(next);
                next += sizes.AlignMove(kind, box, pointer, allowed, locked);
            } else if (guides && IsLine(kind) && Original.Count >= 2) {
                next += edges.AlignMove(Original[0].ToPoint() + next, Original[1].ToPoint() + next, allowed, locked);
            } else { sizes.ClearFeedback(); edges.ClearFeedback(); }
            Apply(next);
            return contact.Target;
        }
        private struct Contact
        {
            internal ShapeSnapPoint? Target;
            internal Vector Offset;
            internal double Radius { get { return Target.HasValue ? Offset.Length : ShapeSettings.SnapDistance; } }
            internal void Consider(Point from, ShapeSnapPoint to, Rect allowed)
            {
                Vector change = to.Position - from;
                double limit = Target.HasValue ? Offset.LengthSquared : ShapeSettings.SnapDistance * ShapeSettings.SnapDistance;
                if (change.LengthSquared > limit || !allowed.Contains((Point)change)) return;
                Target = to; Offset = change;
            }
        }
        private Contact FindContact(Vector next, Rect allowed, List<ShapeSnapPoint> anchors, List<ShapeOutline> outlines, bool guides)
        {
            var contact = new Contact();
            foreach (Point handle in handles)
                foreach (var anchor in anchors)
                    contact.Consider(handle + next, anchor, allowed);
            // Named anchors take priority over contacts between a shaft end and a continuous outline.
            if (!guides || contact.Target.HasValue) return contact;
            if (IsLine(kind)) {
                foreach (var end in Original.Take(2)) {
                    Point p = end.ToPoint() + next;
                    foreach (var other in outlines) {
                        var near = other.Nearest(p, contact.Radius, null);
                        if (near.HasValue) contact.Consider(p, new ShapeSnapPoint(other.Stroke, near.Value), allowed);
                    }
                }
            } else if (outline != null) {
                var frame = new Rect(-next.X, -next.Y, ShapeSettings.PadSize, ShapeSettings.PadSize);
                foreach (var end in fixedLineEnds) {
                    var near = outline.Nearest(end.Position - next, contact.Radius, null, frame);
                    if (near.HasValue) contact.Consider(near.Value + next, end, allowed);
                }
            }
            return contact;
        }
        private void Apply(Vector next)
        {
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
