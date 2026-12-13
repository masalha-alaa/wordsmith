using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal struct EndpointAttachment
    {
        internal readonly object Target, Joint;
        internal readonly Point? AnchorPoint;
        internal EndpointAttachment(object target, object joint = null, Point? anchorPoint = null)
        { Target = target; Joint = joint; AnchorPoint = anchorPoint; }
        internal bool IsFree { get { return Target == null && Joint == null; } }
        internal bool SameAs(EndpointAttachment other)
        { return Target == other.Target && Joint == other.Joint && AnchorPoint == other.AnchorPoint; }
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
            internal readonly Point? Local;
            internal Anchor(Mark mark, Point position, int end = -1, Point? local = null)
            { Mark = mark; Position = position; End = end; Local = local; }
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
                foreach (Point local in mark.AttachmentAnchors) {
                    var candidate = new Anchor(original, mark.ShapeAnchor(local), local: local);
                    if (IsNearer(candidate, nearest, point, fixedEnd, shift) && mark.HasShapeAnchorInk(local)) nearest = candidate;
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
            if (anchor.End < 0) return new EndpointAttachment(anchor.Mark.AttachmentId, anchorPoint: anchor.Local);
            var peer = Adjusted(anchor.Mark, adjustments);
            var attachment = peer.AttachmentAt(anchor.End);
            if (attachment.Joint == null) {
                attachment = new EndpointAttachment(attachment.Target, new object(), attachment.AnchorPoint);
                adjustments[anchor.Mark] = peer.WithEndpoint(anchor.End, anchor.Position, attachment);
            }
            return attachment;
        }

        internal static void DrawAnchor(DrawingContext dc, Point point)
        {
            dc.DrawEllipse(null, Ring, point, 6, 6);
        }

        internal static Vector SnapShapeMove(List<Mark> marks, Mark moving, Vector drag, double now, List<Anchor> guideAnchors,
            out CustomConnection? connection)
        {
            connection = null;
            if (!moving.IsAttachmentTarget) return drag;
            Rect search = moving.VisibleBounds;
            if (search.IsEmpty) return drag;
            search.Offset(drag);
            search.Inflate(ShapeSettings.SnapDistance, ShapeSettings.SnapDistance);

            var movingEnds = new HashSet<Point>(moving.OpenCustomConnectorEnds.Where(end => moving.CustomEndIsFree(end)));
            var movedAnchors = moving.AttachmentAnchors.Where(point => moving.HasShapeAnchorInk(point) && moving.ShapeAnchorMovesWithStamp(point))
                .Select(point => new { Local = point, Position = moving.ShapeAnchor(point) + drag, IsOpenEnd = movingEnds.Contains(point) }).ToArray();
            Anchor? nearest = null;
            Vector offset = new Vector();
            double best = SnapRadiusSquared;
            for (int i = marks.Count - 1; i >= 0; i--) {
                Mark target = marks[i];
                if (target == moving || !target.IsAttachmentTarget || target.Alpha(now) <= 0 || !search.IntersectsWith(target.VisibleBounds))
                    continue;
                var targetEnds = new HashSet<Point>(target.OpenCustomConnectorEnds.Where(end => target.CustomEndIsFree(end)));
                if (movingEnds.Count == 0 && targetEnds.Count == 0) continue;
                foreach (Point local in target.AttachmentAnchors.Where(target.HasShapeAnchorInk)) {
                    if (CustomConnections.DependsOn(marks, target, local, moving)) continue;
                    bool isOpenEnd = targetEnds.Contains(local);
                    Point anchor = target.ShapeAnchor(local);
                    foreach (var from in movedAnchors) {
                        if (!isOpenEnd && !from.IsOpenEnd) continue;
                        Vector correction = anchor - from.Position;
                        double distance = correction.LengthSquared;
                        if (distance > best || (distance == best && nearest.HasValue)) continue;
                        var link = from.IsOpenEnd ? new CustomConnection(moving, from.Local, target, local) :
                            new CustomConnection(target, local, moving, from.Local);
                        if (CustomConnections.DependsOn(marks, link.Target, link.TargetAnchor, link.Source, link.SourceAnchor)) continue;
                        connection = link;
                        best = distance; offset = correction; nearest = new Anchor(target, anchor);
                    }
                }
            }
            if (nearest.HasValue) guideAnchors.Add(nearest.Value);
            return drag + offset;
        }

        private struct LooseEnd
        {
            internal readonly Mark Connector;
            internal readonly int End;
            internal readonly Point Anchor, Local;
            internal LooseEnd(Mark connector, int end, Point anchor, Point local)
            { Connector = connector; End = end; Anchor = anchor; Local = local; }

            internal bool Includes(Mark connector, int end, EndpointAttachment attachment)
            {
                var joint = Connector.AttachmentAt(End).Joint;
                return joint == null ? connector == Connector && end == End : attachment.Joint == joint;
            }
        }

        private static LooseEnd? FindLooseEnd(List<Mark> marks, Mark shape, double now)
        {
            var anchors = shape.AttachmentAnchors.Where(shape.HasShapeAnchorInk)
                .Select(local => new { Local = local, Position = shape.ShapeAnchor(local) }).ToArray();
            if (anchors.Length == 0) return null;
            double best = SnapRadiusSquared;
            LooseEnd? nearest = null;
            for (int i = marks.Count - 1; i >= 0; i--) {
                var mark = marks[i];
                if (!mark.IsConnector || mark.Alpha(now) <= 0) continue;
                for (int end = 0; end < 2; end++) {
                    if (mark.AttachmentAt(end).Target != null) continue;
                    Point point = mark.Endpoint(end), other = mark.Endpoint(1 - end);
                    foreach (var anchor in anchors) {
                        double distance = (anchor.Position - point).LengthSquared;
                        if (distance > best || (nearest.HasValue && distance == best) || anchor.Position == other || !mark.HasEndpointInk(end)) continue;
                        nearest = new LooseEnd(mark, end, anchor.Position, anchor.Local);
                        best = distance;
                    }
                }
            }
            return nearest;
        }

        // The same replacements are used for the live preview and the document's undoable edit.
        internal static Dictionary<Mark, Mark> Transform(List<Mark> marks, HashSet<Mark> selected, Matrix change,
            bool follow, bool snap, double now, List<Anchor> guideAnchors, CustomConnection? connection)
        {
            if (!follow && !snap) return null;
            var single = selected.Count == 1 ? selected.First() : null;
            var adjustments = CustomConnections.Transform(marks, selected, change, connection);
            var changedShapes = adjustments == null ? null :
                adjustments.ToDictionary(pair => pair.Key.AttachmentId, pair => pair.Value);
            Mark movedShape;
            var looseEnd = snap && single != null && single.IsAttachmentTarget
                ? FindLooseEnd(marks, adjustments != null && adjustments.TryGetValue(single, out movedShape)
                    ? movedShape : single.Transformed(change), now) : null;
            var movedAttachments = new HashSet<object>();
            if (follow) {
                foreach (var mark in selected) {
                    if (mark.IsAttachmentTarget) movedAttachments.Add(mark.AttachmentId);
                    if (mark.StartAttachment.Target == null && mark.StartAttachment.Joint != null) movedAttachments.Add(mark.StartAttachment.Joint);
                    if (mark.EndAttachment.Target == null && mark.EndAttachment.Joint != null) movedAttachments.Add(mark.EndAttachment.Joint);
                }
            }
            object snapTarget = looseEnd.HasValue ? single.AttachmentId : null;
            if (looseEnd.HasValue)
                guideAnchors.Add(new Anchor(looseEnd.Value.Connector, looseEnd.Value.Anchor, looseEnd.Value.End));
            IEnumerable<Mark> candidates = selected;
            if (looseEnd.HasValue || movedAttachments.Count > 0 || changedShapes != null) candidates = marks;
            foreach (var connector in candidates) {
                if (!connector.IsConnector || (!connector.HasAttachments &&
                    (!looseEnd.HasValue || looseEnd.Value.Connector != connector))) continue;
                bool moving = selected.Contains(connector);
                Point start = connector.Endpoint(0), end = connector.Endpoint(1);
                Point movedStart = moving ? change.Transform(start) : start, movedEnd = moving ? change.Transform(end) : end;
                var startAttachment = connector.StartAttachment;
                var endAttachment = connector.EndAttachment;
                Point nextStart = AttachedPosition(start, movedStart, startAttachment, movedAttachments, change, changedShapes);
                Point nextEnd = AttachedPosition(end, movedEnd, endAttachment, movedAttachments, change, changedShapes);
                PinLooseEnd(looseEnd, connector, 0, snapTarget, ref nextStart, ref startAttachment);
                PinLooseEnd(looseEnd, connector, 1, snapTarget, ref nextEnd, ref endAttachment);
                if (nextStart == movedStart && nextEnd == movedEnd && startAttachment.SameAs(connector.StartAttachment) &&
                    endAttachment.SameAs(connector.EndAttachment)) continue;
                if (adjustments == null) adjustments = new Dictionary<Mark, Mark>();
                var basis = moving && (nextStart != start || nextEnd != end) ? connector.Transformed(change) : connector;
                adjustments.Add(connector, basis.WithConnectorEndpoints(nextStart, nextEnd, startAttachment, endAttachment));
            }
            if (snap && single != null && single.IsConnector)
                adjustments = SnapConnector(marks, single, change, now, guideAnchors, adjustments);
            return adjustments;
        }

        private static Point AttachedPosition(Point original, Point moved, EndpointAttachment attachment, HashSet<object> movedAttachments,
            Matrix change, Dictionary<object, Mark> changedShapes)
        {
            if (attachment.IsFree) return moved;
            Mark target;
            if (changedShapes != null && attachment.Target != null && attachment.AnchorPoint.HasValue &&
                changedShapes.TryGetValue(attachment.Target, out target)) return target.ShapeAnchor(attachment.AnchorPoint.Value);
            return movedAttachments.Contains(attachment.Target ?? attachment.Joint) ? change.Transform(original) : original;
        }

        private static void PinLooseEnd(LooseEnd? hit, Mark connector, int end, object target, ref Point point, ref EndpointAttachment attachment)
        {
            if (!hit.HasValue || !hit.Value.Includes(connector, end, attachment)) return;
            point = hit.Value.Anchor;
            attachment = new EndpointAttachment(target, attachment.Joint, hit.Value.Local);
        }

        private static Dictionary<Mark, Mark> SnapConnector(List<Mark> marks, Mark original, Matrix change, double now,
            List<Anchor> guideAnchors, Dictionary<Mark, Mark> adjustments)
        {
            Mark connector;
            if (adjustments == null || !adjustments.TryGetValue(original, out connector)) connector = original.Transformed(change);
            Point start = connector.Endpoint(0), end = connector.Endpoint(1);
            var startAttachment = connector.StartAttachment;
            var endAttachment = connector.EndAttachment;
            var startHit = startAttachment.IsFree && connector.HasEndpointInk(0)
                ? FindAnchor(marks, start, now, end, excluded: original, adjustments: adjustments) : null;
            if (startHit.HasValue) start = startHit.Value.Position;
            var endHit = endAttachment.IsFree && connector.HasEndpointInk(1)
                ? FindAnchor(marks, end, now, start, excluded: original, adjustments: adjustments) : null;
            if (!startHit.HasValue && !endHit.HasValue) return adjustments;
            if (adjustments == null) adjustments = new Dictionary<Mark, Mark>();
            if (startHit.HasValue) {
                startAttachment = AttachTo(startHit.Value, adjustments);
                guideAnchors.Add(startHit.Value);
            }
            if (endHit.HasValue) {
                end = endHit.Value.Position;
                endAttachment = AttachTo(endHit.Value, adjustments);
                guideAnchors.Add(endHit.Value);
            }
            adjustments[original] = connector.WithConnectorEndpoints(start, end, startAttachment, endAttachment);
            return adjustments;
        }
    }
}
