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
        internal double Offset { get; private set; }

        internal void Consider(double low, double high, Rect bounds, bool x,
            double min = double.NegativeInfinity, double max = double.PositiveInfinity)
        {
            double first = x ? bounds.Left : bounds.Top, last = x ? bounds.Right : bounds.Bottom;
            Consider(low, first, bounds, min, max);
            Consider(low, last, bounds, min, max);
            Consider(high, first, bounds, min, max);
            Consider(high, last, bounds, min, max);
        }

        private void Consider(double edge, double other, Rect bounds, double min, double max)
        {
            double change = other - edge;
            if (change < min || change > max || Math.Abs(change) > ShapeSettings.SnapDistance ||
                (target.HasValue && Math.Abs(change) >= Math.Abs(Offset))) return;
            target = bounds; position = other; Offset = change;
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
