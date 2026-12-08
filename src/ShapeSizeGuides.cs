using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class ShapeSizeGuides : FrameworkElement
    {
        private readonly List<ShapeOutline> outlines;
        private static readonly Pen Dimension = new Pen(ThemeColors.Mint, 1.5);
        private static readonly Pen Alignment = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };
        private Rect preview = Rect.Empty;
        private Tool kind;
        private Point grip;

        internal ShapeSizeGuides(List<ShapeOutline> outlines)
        {
            this.outlines = outlines;
            Width = Height = ShapeSettings.PadSize; IsHitTestVisible = false;
        }
        private static double Low(Rect box, bool x) { return x ? box.Left : box.Top; }
        private static double High(Rect box, bool x) { return x ? box.Right : box.Bottom; }
        private static double Span(Rect box, bool x) { return x ? box.Width : box.Height; }
        private static Point Position(double along, double across, bool x)
        {
            return x ? new Point(along, across) : new Point(across, along);
        }
        internal Point AlignStart(Tool tool, Point point, bool locked)
        {
            if (!locked) point = new Point(NearestEdge(point.X, true), NearestEdge(point.Y, false));
            Show(new Rect(point, point), point, tool);
            return point;
        }
        private double NearestEdge(double value, bool x)
        {
            double change = EdgeOffset(value, value, x, -value, ShapeSettings.PadSize - value);
            return value + change;
        }
        private double EdgeOffset(double low, double high, bool x, double min, double max)
        {
            double best = double.PositiveInfinity;
            foreach (var outline in outlines) {
                double a = Low(outline.Bounds, x), b = High(outline.Bounds, x);
                Consider(a - low, min, max, ref best); Consider(b - low, min, max, ref best);
                Consider(a - high, min, max, ref best); Consider(b - high, min, max, ref best);
            }
            return double.IsInfinity(best) ? 0 : best;
        }
        internal Vector AlignMove(Tool tool, Rect box, Point pointer, Rect allowed, bool locked)
        {
            Vector shift = new Vector();
            if (!locked) {
                shift.X = EdgeOffset(box.Left, box.Right, true, allowed.Left, allowed.Right);
                shift.Y = EdgeOffset(box.Top, box.Bottom, false, allowed.Top, allowed.Bottom);
                box.Offset(shift);
            }
            Show(box, pointer, tool);
            return shift;
        }
        // Both dimension and edge candidates are expressed as changes to the actual ink span.
        private static void Consider(double change, double min, double max, ref double best)
        {
            if (change < min || change > max || Math.Abs(change) > ShapeSettings.SnapDistance) return;
            if (Math.Abs(change) < Math.Abs(best)) best = change;
        }
        private static double ScaleLimit(double origin, double low, double high)
        {
            double limit = double.PositiveInfinity;
            if (low < origin) limit = origin / (origin - low);
            if (high > origin) limit = Math.Min(limit, (ShapeSettings.PadSize - origin) / (high - origin));
            return limit;
        }
        private double BestChange(Rect box, double origin, bool x, double limit)
        {
            double size = Span(box, x), best = double.PositiveInfinity;
            if (size == 0) return best;
            double min = .01 - size, max = size * (limit - 1);
            foreach (var outline in outlines) {
                Rect reference = outline.Bounds;
                Consider(Span(reference, x) - size, min, max, ref best);
                AlignSide(Low(box, x), origin, size, Low(reference, x), High(reference, x), min, max, ref best);
                AlignSide(High(box, x), origin, size, Low(reference, x), High(reference, x), min, max, ref best);
            }
            return best;
        }
        private static void AlignSide(double side, double origin, double size, double low, double high,
            double min, double max, ref double best)
        {
            if (Math.Abs(side - origin) < .000001) return; // The stationary side cannot move onto a guide.
            double scale = size / (side - origin);
            Consider((low - side) * scale, min, max, ref best);
            Consider((high - side) * scale, min, max, ref best);
        }
        internal Point Match(Tool tool, Point start, Point end, bool startOnAnchor, bool endOnAnchor, bool shift, bool gridLocked)
        {
            Rect box = ShapeDrag.Bounds(tool, start, end, startOnAnchor, endOnAnchor);
            Vector drag = end - start;
            if (!endOnAnchor && !gridLocked && drag.LengthSquared > 0) {
                // An ellipse started on an anchor and dragged along one axis uses the drag as a diameter.
                bool uniform = shift || (tool == Tool.Ellipse && startOnAnchor && (drag.X == 0 || drag.Y == 0));
                double limitX = ScaleLimit(start.X, box.Left, box.Right);
                double limitY = ScaleLimit(start.Y, box.Top, box.Bottom);
                if (uniform) limitX = limitY = Math.Min(limitX, limitY);
                double dx = BestChange(box, start.X, true, limitX), dy = BestChange(box, start.Y, false, limitY);
                if (uniform) dx = dy = Math.Abs(dx) <= Math.Abs(dy) ? dx : dy;
                if (!double.IsInfinity(dx)) drag.X *= 1 + dx / box.Width;
                if (!double.IsInfinity(dy)) drag.Y *= 1 + dy / box.Height;
                end = start + drag;
                box = ShapeDrag.Bounds(tool, start, end, startOnAnchor, false);
            }
            Show(box, end, tool);
            return end;
        }
        private void Show(Rect box, Point end, Tool tool)
        {
            preview = box; grip = end; kind = tool;
            InvalidateVisual();
        }
        internal void ClearFeedback()
        {
            if (!preview.IsEmpty) { preview = Rect.Empty; InvalidateVisual(); }
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (preview.IsEmpty) return;
            DrawAxis(dc, true); DrawAxis(dc, false);
        }
        private void DrawAxis(DrawingContext dc, bool x)
        {
            double lowSide = Low(preview, x), highSide = High(preview, x);
            double pointer = x ? grip.X : grip.Y;
            bool gripAtLow = Math.Abs(pointer - lowSide) < Math.Abs(pointer - highSide);
            double guide = gripAtLow ? lowSide : highSide;
            var aligned = NearestMatch(x, guide, false);
            if (aligned == null && lowSide != highSide) {
                guide = gripAtLow ? highSide : lowSide;
                aligned = NearestMatch(x, guide, false);
            }
            if (aligned != null) {
                double low = Math.Min(Low(preview, !x), Low(aligned.Bounds, !x));
                double high = Math.Max(High(preview, !x), High(aligned.Bounds, !x));
                dc.DrawLine(Alignment, Position(guide, low, x), Position(guide, high, x));
            }
            var sizeMatch = NearestMatch(x, Span(preview, x), true);
            if (sizeMatch != null && Span(preview, x) > 0) {
                DrawDimension(dc, preview, kind, x);
                DrawDimension(dc, sizeMatch.Bounds, sizeMatch.Kind, x);
            }
        }
        private ShapeOutline NearestMatch(bool x, double value, bool dimension)
        {
            ShapeOutline nearest = null;
            double best = double.PositiveInfinity;
            foreach (var outline in outlines) {
                Rect b = outline.Bounds;
                double error = dimension ? Math.Abs(value - Span(b, x)) :
                    Math.Min(Math.Abs(value - Low(b, x)), Math.Abs(value - High(b, x)));
                double distance = (preview.Location - b.Location).LengthSquared;
                if (error < .01 && distance < best) { nearest = outline; best = distance; }
            }
            return nearest;
        }
        private static void DrawDimension(DrawingContext dc, Rect box, Tool tool, bool x)
        {
            double low = Low(box, x), high = High(box, x);
            if (tool == Tool.Rectangle) {
                double side = x ? box.Top : box.Right, mid = (low + high) / 2;
                dc.DrawLine(Dimension, Position(mid, side - 5, x), Position(mid, side + 5, x));
            } else {
                double center = (Low(box, !x) + High(box, !x)) / 2;
                dc.DrawLine(Dimension, Position(low, center, x), Position(high, center, x));
                dc.DrawLine(Dimension, Position(low, center - 3, x), Position(low, center + 3, x));
                dc.DrawLine(Dimension, Position(high, center - 3, x), Position(high, center + 3, x));
            }
        }
    }
}
