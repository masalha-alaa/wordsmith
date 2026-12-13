using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Input;

namespace Wordsmith
{
    internal static class ShapePathAnchors
    {
        private sealed class End
        {
            internal readonly Stroke Stroke;
            internal readonly Point Position;
            internal readonly Vector Outward;
            internal readonly double Span;
            internal End Opposite;
            internal End Link;
            private End nearest;
            private double distance = double.PositiveInfinity;
            private double runnerUp = double.PositiveInfinity;

            internal End(Stroke stroke, Point position, Vector outward, double span)
            {
                Stroke = stroke; Position = position; Outward = outward; Span = span;
            }

            private End Choice { get { return runnerUp > distance + ShapeSettings.StrokeWidth ? nearest : null; } }

            internal End MutualChoice
            {
                get {
                    End choice = Choice;
                    return choice != null && choice.Choice == this ? choice : null;
                }
            }

            internal void Consider(End other, double gap)
            {
                if (gap < distance) {
                    runnerUp = distance;
                    distance = gap;
                    nearest = other;
                } else if (gap < runnerUp) runnerUp = gap;
            }
        }

        internal static IEnumerable<ShapeSnapPoint> Collect(IEnumerable<Stroke> strokes)
        {
            var ends = new List<End>();
            var joinable = new List<End>();
            var drawing = new List<Stroke>(strokes);
            foreach (var stroke in drawing) AddEnds(stroke, ends, joinable);
            for (int i = 0; i < joinable.Count; i++) {
                End first = joinable[i];
                for (int j = i + 1; j < joinable.Count; j++) {
                    End second = joinable[j];
                    double gap;
                    if (CanJoin(first, second, out gap)) {
                        first.Consider(second, gap);
                        second.Consider(first, gap);
                    }
                }
            }
            // Only mutual choices count. Ends near a fork or competing strokes keep their own anchors.
            foreach (End end in joinable) {
                End choice = end.MutualChoice;
                if (choice != null && HasPathEvidence(end, choice)) end.Link = choice;
            }

            var paths = new Dictionary<Stroke, ShapeSnapPoint[]>();
            // Start at a free end. Closed loops have no free end and retain their stroke anchors.
            foreach (End first in ends) {
                if (first.Link != null || first.Opposite.Link == null || paths.ContainsKey(first.Stroke)) continue;
                paths.Add(first.Stroke, Array.Empty<ShapeSnapPoint>());
                End last = first.Opposite;
                while (last.Link != null) {
                    last = last.Link.Opposite;
                    paths.Add(last.Stroke, Array.Empty<ShapeSnapPoint>());
                }
                paths[first.Stroke] = new[] {
                    new ShapeSnapPoint(first.Stroke, first.Position),
                    new ShapeSnapPoint(last.Stroke, last.Position, first.Stroke)
                };
            }

            foreach (var stroke in drawing) {
                ShapeSnapPoint[] path;
                if (paths.TryGetValue(stroke, out path)) {
                    foreach (var anchor in path) yield return anchor;
                } else {
                    foreach (Point point in ShapeDrawingPad.Anchors(stroke)) yield return new ShapeSnapPoint(stroke, point);
                }
            }
        }

        private static void AddEnds(Stroke stroke, List<End> ends, List<End> joinable)
        {
            Tool tool = ShapeDrawingPad.StrokeTool(stroke);
            if (tool != Tool.Line && tool != Tool.Arrow && (tool != Tool.Pen || ShapeFill.IsClosed(stroke))) return;
            var points = stroke.StylusPoints;
            if (points.Count < 2) return;
            int tip = tool == Tool.Arrow ? 1 : points.Count - 1;
            Point start = points[0].ToPoint(), finish = points[tip].ToPoint();
            double span = (finish - start).Length;
            if (span == 0) return;
            var first = new End(stroke, start, OutwardDirection(points, 0, tip, 1), span);
            var last = new End(stroke, finish, OutwardDirection(points, tip, 0, -1), span);
            first.Opposite = last; last.Opposite = first;
            ends.Add(first); ends.Add(last);
            joinable.Add(first);
            // The arrow starts at its tail and terminates the path at its tip.
            if (tool != Tool.Arrow) joinable.Add(last);
        }

        private static Vector OutwardDirection(StylusPointCollection points, int from, int toward, int step)
        {
            Point end = points[from].ToPoint();
            Vector outward = end - points[toward].ToPoint();
            for (int i = from + step; i != toward; i += step) {
                Vector local = end - points[i].ToPoint();
                if (local.Length >= ShapeSettings.StrokeWidth) { outward = local; break; }
            }
            outward.Normalize();
            return outward;
        }

        private static bool CanJoin(End first, End second, out double distance)
        {
            Vector gap = second.Position - first.Position;
            distance = gap.Length;
            if (first.Stroke == second.Stroke || distance > 2 * Math.Min(first.Span, second.Span)) return false;
            // Near-touching ends can turn a corner. Across a gap, both ends must also point toward the gap.
            if (first.Outward * second.Outward > .2) return false;
            return distance <= ShapeSettings.StrokeWidth ||
                (first.Outward * gap >= distance * .5 && second.Outward * gap <= -distance * .5);
        }

        private static bool HasPathEvidence(End first, End second)
        {
            double gap = (first.Position - second.Position).Length;
            // A short break is enough for a direct join. Gaps comparable to the strokes themselves need repeated spacing.
            return gap <= Math.Max(ShapeSettings.StrokeWidth, Math.Min(first.Span, second.Span) / 2) ||
                HasSimilarGap(first.Opposite, gap) || HasSimilarGap(second.Opposite, gap);
        }

        private static bool HasSimilarGap(End end, double gap)
        {
            End other = end.MutualChoice;
            if (other == null) return false;
            double neighborGap = (end.Position - other.Position).Length;
            double tolerance = Math.Max(ShapeSettings.StrokeWidth, Math.Max(gap, neighborGap) / 4);
            return Math.Abs(gap - neighborGap) <= tolerance;
        }
    }
}
