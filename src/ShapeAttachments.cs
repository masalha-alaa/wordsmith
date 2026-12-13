using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal struct EndpointAttachment
    {
        internal readonly object Target, Joint;
        internal EndpointAttachment(object target, object joint = null) { Target = target; Joint = joint; }
        internal bool IsFree { get { return Target == null && Joint == null; } }
        internal bool SameAs(EndpointAttachment other) { return Target == other.Target && Joint == other.Joint; }
    }

    internal static class ShapeAttachments
    {
        private const double SnapRadiusSquared = ShapeSettings.SnapDistance * ShapeSettings.SnapDistance;
        private static readonly Pen Ring = new Pen(ThemeColors.Mint, 1.5);

        internal struct Anchor
        {
            internal readonly Mark Mark;
            internal readonly Point Position;
            internal readonly int End;
            internal Anchor(Mark mark, Point position, int end = -1) { Mark = mark; Position = position; End = end; }
        }

        internal static Anchor? FindAnchor(List<Mark> marks, Point point, double now, Point? fixedEnd = null, bool shift = false,
            Mark excluded = null, Dictionary<Mark, Mark> adjustments = null)
        {
            Anchor? nearest = null;
            for (int i = marks.Count - 1; i >= 0; i--) {
                var original = marks[i];
                if (original == excluded || (!original.IsConnector && !original.IsAttachmentTarget) || original.Alpha(now) <= 0) continue;
                var mark = Adjusted(original, adjustments);
                if (mark.IsConnector) {
                    for (int end = 0; end < 2; end++) {
                        var candidate = new Anchor(original, mark.Endpoint(end), end);
                        if (IsNearer(candidate, nearest, point, fixedEnd, shift) && mark.HasEndpointInk(end)) nearest = candidate;
                    }
                    continue;
                }
                var bounds = mark.VisibleBounds;
                if (bounds.IsEmpty) continue;
                bounds.Inflate(ShapeSettings.SnapDistance, ShapeSettings.SnapDistance);
                if (!bounds.Contains(point)) continue;
                Matrix placement = mark.Placement;
                foreach (Point local in mark.AttachmentAnchors) {
                    var candidate = new Anchor(original, placement.Transform(local));
                    if (IsNearer(candidate, nearest, point, fixedEnd, shift) && mark.HasInkAtAnchor(local)) nearest = candidate;
                }
            }
            return nearest;
        }

        private static bool IsNearer(Anchor candidate, Anchor? nearest, Point point, Point? fixedEnd, bool shift)
        {
            double distance = (candidate.Position - point).LengthSquared;
            if (distance > SnapRadiusSquared) return false;
            if (nearest.HasValue) {
                double best = (nearest.Value.Position - point).LengthSquared;
                // Prefer joining the existing endpoint when it coincides with a shape anchor.
                if (distance > best || (distance == best && (candidate.End < 0 || nearest.Value.End >= 0))) return false;
            }
            return !fixedEnd.HasValue || ((candidate.Position - fixedEnd.Value).LengthSquared > .000001 &&
                (!shift || (ShapeDrag.Endpoint(Tool.Line, fixedEnd.Value, candidate.Position, true) - candidate.Position).LengthSquared <= .000001));
        }

        private static Mark Adjusted(Mark original, Dictionary<Mark, Mark> adjustments)
        {
            Mark updated;
            return adjustments != null && adjustments.TryGetValue(original, out updated) ? updated : original;
        }

        internal static EndpointAttachment AttachTo(Anchor anchor, Dictionary<Mark, Mark> adjustments)
        {
            if (anchor.End < 0) return new EndpointAttachment(anchor.Mark.AttachmentId);
            var peer = Adjusted(anchor.Mark, adjustments);
            var attachment = peer.AttachmentAt(anchor.End);
            if (attachment.Joint == null) {
                attachment = new EndpointAttachment(attachment.Target, new object());
                adjustments[anchor.Mark] = peer.WithEndpoint(anchor.End, anchor.Position, attachment);
            }
            return attachment;
        }

        internal static void DrawAnchor(DrawingContext dc, Point point)
        {
            dc.DrawEllipse(null, Ring, point, 6, 6);
        }

        internal static void DrawAnchors(DrawingContext dc, Mark mark)
        {
            if (mark.IsConnector) {
                for (int end = 0; end < 2; end++)
                    if (mark.HasEndpointInk(end)) DrawAnchor(dc, mark.Endpoint(end));
                return;
            }
            Matrix placement = mark.Placement;
            foreach (Point local in mark.AttachmentAnchors.Distinct())
                if (mark.HasInkAtAnchor(local)) DrawAnchor(dc, placement.Transform(local));
        }

        internal static Vector SnapShapeMove(List<Mark> marks, Mark moving, Vector drag, double now, HashSet<Mark> guideTargets)
        {
            if (!moving.IsAttachmentTarget) return drag;
            Rect search = moving.VisibleBounds;
            if (search.IsEmpty) return drag;
            search.Offset(drag);
            search.Inflate(ShapeSettings.SnapDistance, ShapeSettings.SnapDistance);

            Matrix moved = moving.Placement;
            moved.Translate(drag.X, drag.Y);
            var movingEnds = new HashSet<Point>(moving.OpenCustomConnectorEnds);
            var movedAnchors = moving.AttachmentAnchors.Where(moving.HasInkAtAnchor)
                .Select(point => new { Position = moved.Transform(point), IsOpenEnd = movingEnds.Contains(point) }).ToArray();
            Mark nearest = null;
            Vector offset = new Vector();
            double best = SnapRadiusSquared;
            for (int i = marks.Count - 1; i >= 0; i--) {
                Mark target = marks[i];
                if (target == moving || !target.IsAttachmentTarget || target.Alpha(now) <= 0 || !search.IntersectsWith(target.VisibleBounds))
                    continue;
                var targetEnds = new HashSet<Point>(target.OpenCustomConnectorEnds);
                if (movingEnds.Count == 0 && targetEnds.Count == 0) continue;
                Matrix placement = target.Placement;
                foreach (Point local in target.AttachmentAnchors.Where(target.HasInkAtAnchor)) {
                    bool isOpenEnd = targetEnds.Contains(local);
                    Point anchor = placement.Transform(local);
                    foreach (var from in movedAnchors) {
                        if (!isOpenEnd && !from.IsOpenEnd) continue;
                        Vector correction = anchor - from.Position;
                        double distance = correction.LengthSquared;
                        if (distance > best || (distance == best && nearest != null)) continue;
                        best = distance; offset = correction; nearest = target;
                    }
                }
            }
            if (nearest != null) guideTargets.Add(nearest);
            return drag + offset;
        }

        private struct LooseEnd
        {
            internal readonly Mark Connector;
            internal readonly int End;
            internal readonly Point Anchor;
            internal LooseEnd(Mark connector, int end, Point anchor) { Connector = connector; End = end; Anchor = anchor; }

            internal bool Includes(Mark connector, int end, EndpointAttachment attachment)
            {
                var joint = Connector.AttachmentAt(End).Joint;
                return joint == null ? connector == Connector && end == End : attachment.Joint == joint;
            }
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
                    if (mark.AttachmentAt(end).Target != null) continue;
                    Point point = mark.Endpoint(end), other = mark.Endpoint(1 - end);
                    foreach (Point anchor in anchors) {
                        double distance = (anchor - point).LengthSquared;
                        if (distance > best || (nearest.HasValue && distance == best) || anchor == other || !mark.HasEndpointInk(end)) continue;
                        nearest = new LooseEnd(mark, end, anchor);
                        best = distance;
                    }
                }
            }
            return nearest;
        }

        // The same replacements are used for the live preview and the document's undoable edit.
        internal static Dictionary<Mark, Mark> Transform(List<Mark> marks, HashSet<Mark> selected, Matrix change,
            bool follow, bool snap, double now, HashSet<Mark> guideTargets)
        {
            if (!follow && !snap) return null;
            var single = selected.Count == 1 ? selected.First() : null;
            var looseEnd = snap && single != null && single.IsAttachmentTarget ? FindLooseEnd(marks, single, change, now) : null;
            var movedAttachments = new HashSet<object>();
            if (follow) {
                foreach (var mark in selected) {
                    if (mark.IsAttachmentTarget) movedAttachments.Add(mark.AttachmentId);
                    if (mark.StartAttachment.Target == null && mark.StartAttachment.Joint != null) movedAttachments.Add(mark.StartAttachment.Joint);
                    if (mark.EndAttachment.Target == null && mark.EndAttachment.Joint != null) movedAttachments.Add(mark.EndAttachment.Joint);
                }
            }
            object snapTarget = looseEnd.HasValue ? single.AttachmentId : null;
            if (looseEnd.HasValue) guideTargets.Add(looseEnd.Value.Connector);
            Dictionary<Mark, Mark> adjustments = null;
            IEnumerable<Mark> candidates = selected;
            if (looseEnd.HasValue || movedAttachments.Count > 0) candidates = marks;
            foreach (var connector in candidates) {
                if (!connector.IsConnector || (!connector.HasAttachments &&
                    (!looseEnd.HasValue || looseEnd.Value.Connector != connector))) continue;
                bool moving = selected.Contains(connector);
                Point start = connector.Endpoint(0), end = connector.Endpoint(1);
                Point movedStart = moving ? change.Transform(start) : start, movedEnd = moving ? change.Transform(end) : end;
                var startAttachment = connector.StartAttachment;
                var endAttachment = connector.EndAttachment;
                Point nextStart = AttachedPosition(start, movedStart, startAttachment, movedAttachments, change);
                Point nextEnd = AttachedPosition(end, movedEnd, endAttachment, movedAttachments, change);
                PinLooseEnd(looseEnd, connector, 0, snapTarget, ref nextStart, ref startAttachment);
                PinLooseEnd(looseEnd, connector, 1, snapTarget, ref nextEnd, ref endAttachment);
                if (nextStart == movedStart && nextEnd == movedEnd && startAttachment.SameAs(connector.StartAttachment) &&
                    endAttachment.SameAs(connector.EndAttachment)) continue;
                if (adjustments == null) adjustments = new Dictionary<Mark, Mark>();
                var basis = moving && (nextStart != start || nextEnd != end) ? connector.Transformed(change) : connector;
                adjustments.Add(connector, basis.WithConnectorEndpoints(nextStart, nextEnd, startAttachment, endAttachment));
            }
            if (snap && single != null && single.IsConnector)
                adjustments = SnapConnector(marks, single, change, now, guideTargets, adjustments);
            return adjustments;
        }

        private static Point AttachedPosition(Point original, Point moved, EndpointAttachment attachment, HashSet<object> movedAttachments, Matrix change)
        {
            if (attachment.IsFree) return moved;
            return movedAttachments.Contains(attachment.Target ?? attachment.Joint) ? change.Transform(original) : original;
        }

        private static void PinLooseEnd(LooseEnd? hit, Mark connector, int end, object target, ref Point point, ref EndpointAttachment attachment)
        {
            if (!hit.HasValue || !hit.Value.Includes(connector, end, attachment)) return;
            point = hit.Value.Anchor;
            attachment = new EndpointAttachment(target, attachment.Joint);
        }

        private static Dictionary<Mark, Mark> SnapConnector(List<Mark> marks, Mark original, Matrix change, double now,
            HashSet<Mark> guideTargets, Dictionary<Mark, Mark> adjustments)
        {
            Mark connector;
            if (adjustments == null || !adjustments.TryGetValue(original, out connector)) connector = original.Transformed(change);
            Point start = connector.Endpoint(0), end = connector.Endpoint(1);
            var startAttachment = connector.StartAttachment;
            var endAttachment = connector.EndAttachment;
            var startHit = startAttachment.IsFree
                ? FindAnchor(marks, start, now, end, excluded: original, adjustments: adjustments) : null;
            if (startHit.HasValue) start = startHit.Value.Position;
            var endHit = endAttachment.IsFree
                ? FindAnchor(marks, end, now, start, excluded: original, adjustments: adjustments) : null;
            if (!startHit.HasValue && !endHit.HasValue) return adjustments;
            if (adjustments == null) adjustments = new Dictionary<Mark, Mark>();
            if (startHit.HasValue) {
                startAttachment = AttachTo(startHit.Value, adjustments);
                guideTargets.Add(startHit.Value.Mark);
            }
            if (endHit.HasValue) {
                end = endHit.Value.Position;
                endAttachment = AttachTo(endHit.Value, adjustments);
                guideTargets.Add(endHit.Value.Mark);
            }
            adjustments[original] = connector.WithConnectorEndpoints(start, end, startAttachment, endAttachment);
            return adjustments;
        }
    }
}
