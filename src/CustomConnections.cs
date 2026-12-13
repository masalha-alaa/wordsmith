using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal struct CustomEnd
    {
        internal readonly Point Position, TargetAnchor;
        internal readonly object Target;
        internal CustomEnd(Point position, object target, Point targetAnchor)
        {
            Position = position; Target = target; TargetAnchor = targetAnchor;
        }
    }

    internal struct CustomConnection
    {
        internal readonly Mark Source, Target;
        internal readonly Point SourceAnchor, TargetAnchor;
        internal CustomConnection(Mark source, Point sourceAnchor, Mark target, Point targetAnchor)
        {
            Source = source; SourceAnchor = sourceAnchor; Target = target; TargetAnchor = targetAnchor;
        }
    }

    internal static class CustomConnections
    {
        // Check the anchor, since a rectangle on a connected stamp can still accept a connection.
        internal static bool DependsOn(List<Mark> marks, Mark mark, Point anchor, Mark source, Point? sourceAnchor = null)
        {
            if (mark == source && (!sourceAnchor.HasValue || anchor == sourceAnchor.Value)) return true;
            if (mark != source && !mark.HasCustomAttachments) return false;
            CustomEnd endpoint;
            if (mark.CustomEnds.TryGetValue(anchor, out endpoint)) {
                if (endpoint.Target == null) return false;
                var target = marks.Find(candidate => candidate.IsAttachmentTarget && candidate.AttachmentId == endpoint.Target);
                return target != null && DependsOn(marks, target, endpoint.TargetAnchor, source, sourceAnchor);
            }
            Point start, end;
            return mark.TryCustomShaft(anchor, out start, out end) &&
                (DependsOn(marks, mark, start, source, sourceAnchor) || DependsOn(marks, mark, end, source, sourceAnchor));
        }

        internal static Dictionary<Mark, Mark> Transform(List<Mark> marks, HashSet<Mark> selected, Matrix change,
            CustomConnection? connection)
        {
            if (!connection.HasValue && !marks.Any(mark => mark.HasCustomAttachments)) return null;
            var targets = new Dictionary<object, Mark>();
            foreach (var mark in marks.Where(mark => mark.IsAttachmentTarget))
                targets.Add(mark.AttachmentId, selected.Contains(mark) ? mark.Transformed(change) : mark);

            Dictionary<Mark, Mark> updates = null;
            if (connection.HasValue) {
                var link = connection.Value;
                var source = targets[link.Source.AttachmentId];
                var endpoints = source.CustomEnds.ToDictionary(pair => pair.Key, pair => pair.Value);
                endpoints[link.SourceAnchor] = new CustomEnd(source.ShapeAnchorLocal(link.SourceAnchor),
                    link.Target.AttachmentId, link.TargetAnchor);
                source = source.WithCustomEnds(endpoints);
                targets[link.Source.AttachmentId] = source;
                updates = new Dictionary<Mark, Mark> { { link.Source, source } };
            }

            var resolved = new Dictionary<Tuple<Mark, Point>, Point>();
            foreach (var mark in marks.Where(mark => mark.IsAttachmentTarget)) {
                var placed = targets[mark.AttachmentId];
                if (!placed.HasCustomAttachments) continue;
                Matrix toLocal = placed.Placement;
                toLocal.Invert();
                Dictionary<Point, CustomEnd> moved = null;
                foreach (var pair in placed.CustomEnds) {
                    CustomEnd endpoint = pair.Value;
                    if (endpoint.Target == null || !targets.ContainsKey(endpoint.Target)) continue;
                    Point position = toLocal.Transform(Resolve(placed, pair.Key, targets, resolved));
                    if ((position - endpoint.Position).LengthSquared <= 1e-12) continue;
                    if (moved == null) moved = placed.CustomEnds.ToDictionary(item => item.Key, item => item.Value);
                    moved[pair.Key] = new CustomEnd(position, endpoint.Target, endpoint.TargetAnchor);
                }
                if (moved == null) continue;
                if (updates == null) updates = new Dictionary<Mark, Mark>();
                updates[mark] = placed.WithCustomEnds(moved);
            }
            return updates;
        }

        private static Point Resolve(Mark mark, Point anchor, Dictionary<object, Mark> targets,
            Dictionary<Tuple<Mark, Point>, Point> resolved)
        {
            var key = Tuple.Create(mark, anchor);
            Point position;
            if (resolved.TryGetValue(key, out position)) return position;
            CustomEnd endpoint;
            Mark target;
            Point start, end;
            if (mark.CustomEnds.TryGetValue(anchor, out endpoint)) {
                position = endpoint.Target != null && targets.TryGetValue(endpoint.Target, out target)
                    ? Resolve(target, endpoint.TargetAnchor, targets, resolved) : mark.Placement.Transform(endpoint.Position);
            } else if (mark.HasCustomAttachments && mark.TryCustomShaft(anchor, out start, out end)) {
                Point first = Resolve(mark, start, targets, resolved);
                position = first + (Resolve(mark, end, targets, resolved) - first) / 2;
            } else position = mark.ShapeAnchor(anchor);
            resolved.Add(key, position);
            return position;
        }
    }
}
