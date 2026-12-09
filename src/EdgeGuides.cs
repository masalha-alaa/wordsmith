using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class EdgeGuides : FrameworkElement
    {
        private sealed class Edge
        {
            public Point Base, Tip;
            public double Length;
            public bool SharesOutline;
        }
        private readonly List<Edge> edges = new List<Edge>();
        private static readonly Pen Tick = new Pen(ThemeColors.Mint, 2);
        private static readonly Pen Level = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };
        private Edge lengthMatch;
        private Point? levelTip;
        private Point from, to;

        internal EdgeGuides() { Width = Height = ShapeSettings.PadSize; IsHitTestVisible = false; }

        internal void Prepare(IEnumerable<Stroke> strokes, List<ShapeOutline> outlines, Point start)
        {
            ClearFeedback();
            edges.Clear();
            // A second leg drawn from the same outline should prefer the first leg.
            var shared = outlines.FindAll(outline => outline.Nearest(start, .5, null).HasValue);
            foreach (var stroke in strokes) {
                var kind = ShapeDrawingPad.StrokeTool(stroke);
                var points = stroke.StylusPoints;
                if (ShapeDrawingPad.IsPolygonStroke(kind, points.Count)) {
                    for (int i = 0; i < points.Count - 1; i++) Add(points[i].ToPoint(), points[i + 1].ToPoint(), start, shared);
                } else if ((kind == Tool.Line || kind == Tool.Arrow) && points.Count >= 2)
                    Add(points[0].ToPoint(), points[1].ToPoint(), start, shared);
            }
        }
        private void Add(Point a, Point b, Point start, List<ShapeOutline> shared)
        {
            double length = (b - a).Length;
            if (length == 0) return;
            bool attachedA = shared.Exists(outline => outline.Nearest(a, .5, null).HasValue);
            bool attachedB = shared.Exists(outline => outline.Nearest(b, .5, null).HasValue);
            bool reverse = attachedA != attachedB ? attachedB : (b - start).LengthSquared < (a - start).LengthSquared;
            edges.Add(new Edge { Base = reverse ? b : a, Tip = reverse ? a : b, Length = length,
                SharesOutline = attachedA || attachedB });
        }
        internal Vector AlignMove(Point start, Point end, Rect allowed, bool locked)
        {
            double dy = 0, best = locked ? 1 : ShapeSettings.SnapDistance, nearestX = double.PositiveInfinity;
            levelTip = null;
            Point movingTip = end;
            foreach (Point tip in new[] { end, start }) {
                foreach (var edge in edges) {
                    for (int i = 0; i < 2; i++) {
                        Point other = i == 0 ? edge.Tip : edge.Base;
                        double y = other.Y - tip.Y, x = Math.Abs(other.X - tip.X);
                        if (x <= 1 || Math.Abs(y) > best || (Math.Abs(y) == best && x >= nearestX)) continue;
                        if (!locked && (y < allowed.Top || y > allowed.Bottom)) continue;
                        best = Math.Abs(y); nearestX = x; dy = locked ? 0 : y;
                        movingTip = tip; levelTip = other;
                    }
                }
            }
            var shift = new Vector(0, dy);
            MatchLength((movingTip == end ? start : end) + shift, movingTip + shift, true);
            InvalidateVisual();
            return shift;
        }
        private void MatchLength(Point start, Point end, bool onAnchor)
        {
            from = start; to = end;
            lengthMatch = null;
            Vector drag = end - start;
            if (drag.Length > 0) {
                double length = drag.Length;
                Vector direction = drag / length;
                var frame = new Rect(0, 0, Width, Height);
                double best = double.PositiveInfinity;
                foreach (var edge in edges) {
                    double error = Math.Abs(edge.Length - length);
                    // A point snap takes priority. Only mark it equal if it is already the right length.
                    if (error > (onAnchor ? .01 : ShapeSettings.SnapDistance)) continue;
                    Point candidate = onAnchor ? end : start + direction * edge.Length;
                    if (!frame.Contains(candidate)) continue;
                    if (Prefer(edge, error, lengthMatch, best)) {
                        lengthMatch = edge; best = error; to = candidate;
                    }
                }
            }
        }
        internal Point Match(Point start, Point end, bool onAnchor)
        {
            MatchLength(start, end, onAnchor);
            Edge levelMatch = null;
            if (start != end) {
                if (lengthMatch != null && LevelWith(lengthMatch.Tip)) levelMatch = lengthMatch;
                else {
                    double nearest = double.PositiveInfinity;
                    foreach (var edge in edges) {
                        double distance = (edge.Tip - to).LengthSquared;
                        if (LevelWith(edge.Tip) && Prefer(edge, distance, levelMatch, nearest)) {
                            levelMatch = edge; nearest = distance;
                        }
                    }
                }
            }
            levelTip = levelMatch != null ? (Point?)levelMatch.Tip : null;
            InvalidateVisual();
            return to;
        }
        private static bool Prefer(Edge candidate, double error, Edge best, double bestError)
        {
            if (best == null) return true;
            return candidate.SharesOutline != best.SharesOutline ? candidate.SharesOutline : error < bestError;
        }
        private bool LevelWith(Point tip)
        {
            return Math.Abs(tip.Y - to.Y) <= 1 && Math.Abs(tip.X - to.X) > 1;
        }
        internal void ClearFeedback()
        {
            if (lengthMatch == null && !levelTip.HasValue) return;
            lengthMatch = null; levelTip = null; InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (levelTip.HasValue)
                dc.DrawLine(Level, levelTip.Value, new Point(to.X, levelTip.Value.Y));
            if (lengthMatch != null) {
                DrawTick(dc, lengthMatch.Base, lengthMatch.Tip);
                DrawTick(dc, from, to);
            }
        }
        private static void DrawTick(DrawingContext dc, Point a, Point b)
        {
            Vector edge = b - a;
            Point middle = a + edge / 2;
            Vector normal = new Vector(-edge.Y, edge.X) * (5 / edge.Length);
            dc.DrawLine(Tick, middle - normal, middle + normal);
        }
    }
}
