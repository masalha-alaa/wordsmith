using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal static class ShapeAttachments
    {
        private const double SnapRadiusSquared = ShapeSettings.SnapDistance * ShapeSettings.SnapDistance;
        private static readonly Pen Ring = new Pen(ThemeColors.Mint, 1.5);

        internal struct Anchor
        {
            internal readonly Mark Shape;
            internal readonly Point Position;
            internal Anchor(Mark shape, Point position) { Shape = shape; Position = position; }
        }

        internal static Anchor? FindAnchor(List<Mark> marks, Point point, double now, Point? fixedEnd = null, bool shift = false)
        {
            Anchor? nearest = null;
            double best = SnapRadiusSquared;
            for (int i = marks.Count - 1; i >= 0; i--) {
                var shape = marks[i];
                if (!shape.IsAttachmentTarget || shape.Alpha(now) <= 0) continue;
                var bounds = shape.VisibleBounds;
                if (bounds.IsEmpty) continue;
                bounds.Inflate(ShapeSettings.SnapDistance, ShapeSettings.SnapDistance);
                if (!bounds.Contains(point)) continue;
                Matrix placement = shape.Placement;
                foreach (Point local in shape.AttachmentAnchors) {
                    Point anchor = placement.Transform(local);
                    double distance = (anchor - point).LengthSquared;
                    if (distance > best || (nearest.HasValue && distance == best) || !shape.HasInkAtAnchor(local)) continue;
                    if (fixedEnd.HasValue && (anchor == fixedEnd.Value ||
                        (shift && (ShapeDrag.Endpoint(Tool.Line, fixedEnd.Value, anchor, true) - anchor).LengthSquared > .000001))) continue;
                    nearest = new Anchor(shape, anchor);
                    best = distance;
                }
            }
            return nearest;
        }

        internal static void DrawAnchor(DrawingContext dc, Point point)
        {
            dc.DrawEllipse(null, Ring, point, 6, 6);
        }

        private struct LooseEnd
        {
            internal readonly Mark Connector;
            internal readonly int End;
            internal readonly Point Anchor;
            internal LooseEnd(Mark connector, int end, Point anchor) { Connector = connector; End = end; Anchor = anchor; }
        }

        private static LooseEnd? FindLooseEnd(List<Mark> marks, Mark shape, Matrix change, double now)
        {
            Matrix placement = shape.Placement * change;
            var anchors = shape.AttachmentAnchors.Where(shape.HasInkAtAnchor).Select(placement.Transform).ToArray();
            if (anchors.Length == 0) return null;
            double best = SnapRadiusSquared;
            LooseEnd? nearest = null;
            for (int i = marks.Count - 1; i >= 0; i--) {
                var mark = marks[i];
                if (!mark.IsConnector || mark.Alpha(now) <= 0) continue;
                for (int end = 0; end < 2; end++) {
                    if ((end == 0 ? mark.StartTarget : mark.EndTarget) != null) continue;
                    Point point = mark.Endpoint(end), other = mark.Endpoint(1 - end);
                    foreach (Point anchor in anchors) {
                        double distance = (anchor - point).LengthSquared;
                        if (distance > best || (nearest.HasValue && distance == best) || anchor == other) continue;
                        nearest = new LooseEnd(mark, end, anchor);
                        best = distance;
                    }
                }
            }
            return nearest;
        }

        // The same replacements are used for the live preview and the document's undoable edit.
        internal static Dictionary<Mark, Mark> Transform(List<Mark> marks, HashSet<Mark> selected, Matrix change,
            bool follow, bool snap, double now, List<Point> guides)
        {
            if (!follow && !snap) return null;
            var single = selected.Count == 1 ? selected.First() : null;
            var looseEnd = snap && single != null && single.IsAttachmentTarget ? FindLooseEnd(marks, single, change, now) : null;
            var movedTargets = follow
                ? new HashSet<object>(selected.Where(mark => mark.IsAttachmentTarget).Select(mark => mark.AttachmentId))
                : null;
            Dictionary<Mark, Mark> adjustments = null;
            IEnumerable<Mark> candidates = selected;
            if (looseEnd.HasValue || (movedTargets != null && movedTargets.Count > 0)) candidates = marks;
            foreach (var connector in candidates) {
                if (!connector.IsConnector) continue;
                bool moving = selected.Contains(connector);
                bool matchLooseEnd = looseEnd.HasValue && looseEnd.Value.Connector == connector;
                bool snapMoving = snap && connector == single;
                if (!moving && !matchLooseEnd && !connector.HasAttachments) continue;
                Point start = connector.Endpoint(0), end = connector.Endpoint(1);
                Point movedStart = moving ? change.Transform(start) : start, movedEnd = moving ? change.Transform(end) : end;
                object startTarget = connector.StartTarget, endTarget = connector.EndTarget;
                Point nextStart = AttachedPosition(start, movedStart, startTarget, movedTargets, change);
                Point nextEnd = AttachedPosition(end, movedEnd, endTarget, movedTargets, change);
                if (matchLooseEnd) {
                    var hit = looseEnd.Value;
                    if (hit.End == 0) { nextStart = hit.Anchor; startTarget = single.AttachmentId; }
                    else { nextEnd = hit.Anchor; endTarget = single.AttachmentId; }
                    guides.Add(hit.Anchor);
                } else if (snapMoving) {
                    SnapEnd(marks, now, nextEnd, guides, ref nextStart, ref startTarget);
                    SnapEnd(marks, now, nextStart, guides, ref nextEnd, ref endTarget);
                }
                if (nextStart == movedStart && nextEnd == movedEnd &&
                    startTarget == connector.StartTarget && endTarget == connector.EndTarget) continue;
                if (adjustments == null) adjustments = new Dictionary<Mark, Mark>();
                var basis = moving && (nextStart != start || nextEnd != end) ? connector.Transformed(change) : connector;
                adjustments.Add(connector, basis.WithConnectorEndpoints(nextStart, nextEnd, startTarget, endTarget));
            }
            return adjustments;
        }

        private static Point AttachedPosition(Point original, Point moved, object target, HashSet<object> movedTargets, Matrix change)
        {
            if (target == null || movedTargets == null) return moved;
            return movedTargets.Contains(target) ? change.Transform(original) : original;
        }

        private static void SnapEnd(List<Mark> marks, double now, Point other, List<Point> guides, ref Point point, ref object target)
        {
            if (target != null) return;
            var anchor = FindAnchor(marks, point, now, other);
            if (!anchor.HasValue) return;
            point = anchor.Value.Position;
            target = anchor.Value.Shape.AttachmentId;
            guides.Add(point);
        }
    }
}
