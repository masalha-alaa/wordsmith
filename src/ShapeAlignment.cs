using System;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal struct ShapeAlignment
    {
        private static readonly Pen Guide = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };
        private Rect? target;
        private double position;
        private bool usesCenter;
        internal double Offset { get; private set; }

        internal void Consider(double low, double high, Rect bounds, bool x,
            double min = double.NegativeInfinity, double max = double.PositiveInfinity, bool includeCenter = false)
        {
            double first = x ? bounds.Left : bounds.Top, last = x ? bounds.Right : bounds.Bottom;
            Consider(low, first, bounds, min, max);
            Consider(low, last, bounds, min, max);
            Consider(high, first, bounds, min, max);
            Consider(high, last, bounds, min, max);
            if (!includeCenter) return;
            double center = (low + high) / 2, targetCenter = (first + last) / 2;
            Consider(center, targetCenter, bounds, min, max, centerMatch: true);
            Consider(center, first, bounds, min, max, centerMatch: true);
            Consider(center, last, bounds, min, max, centerMatch: true);
            Consider(low, targetCenter, bounds, min, max, centerMatch: true);
            Consider(high, targetCenter, bounds, min, max, centerMatch: true);
        }

        private void Consider(double from, double to, Rect bounds, double min, double max, bool centerMatch = false)
        {
            double change = to - from, distance = Math.Abs(change);
            if (change < min || change > max || distance > ShapeSettings.SnapDistance) return;
            double best = Math.Abs(Offset);
            if (target.HasValue && (distance > best || (distance == best && (centerMatch || !usesCenter)))) return;
            target = bounds; position = to; Offset = change; usesCenter = centerMatch;
        }

        internal void Draw(DrawingContext dc, Rect box, bool x)
        {
            if (target.HasValue) DrawGuide(dc, box, target.Value, position, x);
        }

        internal static void DrawGuide(DrawingContext dc, Rect box, Rect other, double position, bool x)
        {
            Rect span = Rect.Union(box, other);
            if (x) dc.DrawLine(Guide, new Point(position, span.Top), new Point(position, span.Bottom));
            else dc.DrawLine(Guide, new Point(span.Left, position), new Point(span.Right, position));
        }
    }
}
