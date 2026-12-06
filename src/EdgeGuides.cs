using System;
using System.Collections.Generic;
using System.Linq;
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
        private Edge lengthMatch, levelMatch;
        private Point from, to;

        internal EdgeGuides() { Width = Height = ShapeSettings.PadSize; IsHitTestVisible = false; }

        internal void Prepare(StrokeCollection strokes, Point start)
        {
            ClearFeedback();
            edges.Clear();
            // A second leg drawn from the same ellipse or rectangle should prefer the first leg.
            var sharedAnchors = strokes.Where(s => ShapeDrawingPad.StrokeTool(s) == Tool.Ellipse ||
                    ShapeDrawingPad.StrokeTool(s) == Tool.Rectangle)
                .Select(s => ShapeDrawingPad.Anchors(s).ToArray())
                .Where(points => Touches(points, start)).SelectMany(points => points).ToArray();
            foreach (var stroke in strokes) {
                var kind = ShapeDrawingPad.StrokeTool(stroke);
                var points = stroke.StylusPoints;
                if (kind == Tool.Rectangle && points.Count == 5) {
                    for (int i = 0; i < 4; i++) Add(points[i].ToPoint(), points[i + 1].ToPoint(), start, sharedAnchors);
                } else if ((kind == Tool.Line || kind == Tool.Arrow) && points.Count >= 2)
                    Add(points[0].ToPoint(), points[1].ToPoint(), start, sharedAnchors);
            }
        }
        private static bool Touches(Point[] anchors, Point point)
        {
            // Saved ink coordinates can round by a fraction of a pixel.
            return anchors.Any(anchor => (anchor - point).LengthSquared <= .25);
        }
        private void Add(Point a, Point b, Point start, Point[] anchors)
        {
            double length = (b - a).Length;
            if (length == 0) return;
            bool attachedA = Touches(anchors, a), attachedB = Touches(anchors, b);
            bool reverse = attachedA != attachedB ? attachedB : (b - start).LengthSquared < (a - start).LengthSquared;
            edges.Add(new Edge { Base = reverse ? b : a, Tip = reverse ? a : b, Length = length,
                SharesOutline = attachedA || attachedB });
        }
        internal Point Match(Point start, Point end, bool onAnchor)
        {
            from = start; to = end;
            lengthMatch = levelMatch = null;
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
            if (lengthMatch == null && levelMatch == null) return;
            lengthMatch = levelMatch = null; InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (levelMatch != null)
                dc.DrawLine(Level, levelMatch.Tip, new Point(to.X, levelMatch.Tip.Y));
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
