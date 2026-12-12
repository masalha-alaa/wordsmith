using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    // An oriented box around the ink. Padding and controls stay the same size on screen.
    internal sealed class SelectionFrame
    {
        internal const int NoHandle = -1, RotationHandle = 8;
        private const double HandleRadius = 4, HitRadius = 6, RotationOffset = 27;
        private static readonly Vector[] Sides = {
            new Vector(-1,-1), new Vector(0,-1), new Vector(1,-1), new Vector(1,0),
            new Vector(1,1), new Vector(0,1), new Vector(-1,1), new Vector(-1,0)
        };
        private static readonly Pen Border = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };
        private static readonly Pen Rim = new Pen(ThemeColors.Panel, 1.5);
        private static readonly Pen KnobRim = new Pen(ThemeColors.Mint, 1);
        private static readonly Pen ArrowPen = new Pen(Brushes.White, 1.6) { LineJoin = PenLineJoin.Round };
        private static readonly Geometry Arrow = Geometry.Parse("M 0,5 A 5,5 0 1 1 5,0 M 2,-2 L 5,1 L 8,-2");
        internal readonly Point Center;
        internal readonly double Angle;
        internal Rect Bounds { get { return Rect.Transform(new Rect(HandlePosition(0), HandlePosition(4)), axes); } }
        private readonly double width, height;
        private readonly Matrix axes, inverse;

        private SelectionFrame(Point center, double width, double height, double angle)
        {
            Center = center; this.width = width; this.height = height; Angle = angle;
            var matrix = Matrix.Identity;
            matrix.Rotate(angle); matrix.Translate(center.X, center.Y);
            axes = matrix;
            matrix.Invert(); inverse = matrix;
        }
        internal static SelectionFrame Around(IEnumerable<Mark> marks, double angle)
        {
            var unrotate = Matrix.Identity; unrotate.Rotate(-angle);
            var bounds = Rect.Empty;
            foreach (var mark in marks) bounds.Union(angle == 0 ? mark.VisibleBounds : mark.BoundsUnder(unrotate));
            if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0) return null;
            var center = bounds.TopLeft + new Vector(bounds.Width / 2, bounds.Height / 2);
            unrotate.Invert();
            return new SelectionFrame(unrotate.Transform(center), bounds.Width, bounds.Height, angle);
        }
        private Point HandlePosition(int handle)
        {
            Vector side = Sides[handle];
            return new Point(side.X * (width / 2 + InkSettings.SelectionPadding),
                side.Y * (height / 2 + InkSettings.SelectionPadding));
        }
        internal bool RotationBelow(Size viewport)
        {
            var screen = new Rect(new Point(), viewport);
            screen.Inflate(-10, -10);
            return !screen.Contains(axes.Transform(RotationPosition(false))) && screen.Contains(axes.Transform(RotationPosition(true)));
        }
        private Point RotationPosition(bool below)
        {
            double distance = height / 2 + InkSettings.SelectionPadding + RotationOffset;
            return new Point(0, below ? distance : -distance);
        }
        internal bool Contains(Point point)
        {
            return new Rect(HandlePosition(0), HandlePosition(4)).Contains(inverse.Transform(point));
        }
        internal int HitHandle(Point point, Size viewport)
        {
            point = inverse.Transform(point);
            if ((point - RotationPosition(RotationBelow(viewport))).LengthSquared <= 100) return RotationHandle;
            int closest = NoHandle;
            double distance = HitRadius * HitRadius;
            for (int i = 0; i < Sides.Length; i++) {
                double candidate = (point - HandlePosition(i)).LengthSquared;
                if (candidate <= distance) { distance = candidate; closest = i; }
            }
            return closest;
        }
        internal Cursor CursorFor(int handle)
        {
            if (handle == RotationHandle) return Cursors.Hand;
            if (handle == NoHandle) return Cursors.Arrow;
            Vector direction = axes.Transform(Sides[handle]);
            int octant = (int)Math.Round(Math.Atan2(direction.Y, direction.X) * 4 / Math.PI);
            switch ((octant + 4) % 4) {
                case 0: return Cursors.SizeWE;
                case 1: return Cursors.SizeNWSE;
                case 2: return Cursors.SizeNS;
                default: return Cursors.SizeNESW;
            }
        }
        internal SelectionFrame Moved(Vector delta)
        {
            return new SelectionFrame(Center + delta, width, height, Angle);
        }
        internal SelectionFrame Rotated(Point start, Point current, bool snap)
        {
            Vector direction = current - Center;
            if (direction.LengthSquared < 1) return this;
            double angle = Angle + Vector.AngleBetween(start - Center, direction);
            if (snap) angle = Math.Round(angle / ShapeSettings.AngleStepDegrees) * ShapeSettings.AngleStepDegrees;
            return new SelectionFrame(Center, width, height, angle);
        }
        internal SelectionFrame Resized(int handle, Vector drag, bool proportional)
        {
            Vector side = Sides[handle], delta = inverse.Transform(drag);
            double sx = 1 + side.X * delta.X / width;
            double sy = 1 + side.Y * delta.Y / height;
            // Keep one pixel of ink so the opposite handle stays fixed and the transform stays invertible.
            if (proportional) {
                // Project the drag onto the original diagonal (or the edge handle's axis).
                var span = new Vector(side.X * width, side.Y * height);
                double scale = 1 + Vector.Multiply(delta, span) / span.LengthSquared;
                sx = sy = Math.Max(scale, Math.Min(1, 1 / Math.Min(width, height)));
            } else {
                sx = Math.Max(sx, Math.Min(1, 1 / width));
                sy = Math.Max(sy, Math.Min(1, 1 / height));
            }
            double w = width * sx, h = height * sy;
            Vector shift = new Vector(side.X * (w - width) / 2, side.Y * (h - height) / 2);
            return new SelectionFrame(Center + axes.Transform(shift), w, h, Angle);
        }
        internal Matrix TransformTo(SelectionFrame next)
        {
            if (width == next.width && height == next.height && Angle == next.Angle) {
                var translation = Matrix.Identity;
                translation.Translate(next.Center.X - Center.X, next.Center.Y - Center.Y);
                return translation;
            }
            var change = inverse;
            change.Scale(next.width / width, next.height / height);
            change.Append(next.axes);
            return change;
        }
        internal void Draw(DrawingContext dc, bool rotationBelow)
        {
            dc.PushTransform(new MatrixTransform(axes));
            dc.DrawRectangle(null, Border, new Rect(HandlePosition(0), HandlePosition(4)));
            Point knob = RotationPosition(rotationBelow);
            dc.DrawLine(Border, HandlePosition(knob.Y < 0 ? 1 : 5), knob);
            for (int i = 0; i < Sides.Length; i++)
                dc.DrawEllipse(Brushes.White, Rim, HandlePosition(i), HandleRadius, HandleRadius);
            dc.DrawEllipse(ThemeColors.Panel, KnobRim, knob, 10, 10);
            dc.PushTransform(new TranslateTransform(knob.X, knob.Y));
            dc.DrawGeometry(null, ArrowPen, Arrow);
            dc.Pop(); dc.Pop();
        }
    }
}
