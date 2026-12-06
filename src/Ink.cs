using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal enum Tool { Cursor, Spotlight, Pen, Marker, Text, Line, Ellipse, Rectangle, Arrow, Eraser, Custom }
    internal enum Board { Desktop, White, Black }

    internal sealed class Mark
    {
        public Tool Tool;
        public Color Color;
        public Geometry CustomOutline;
        public double Width;
        public readonly List<Point> Points = new List<Point>();
        public string Caption;
        public double CompletedAt;
        public double Lifetime;
        private Geometry geometry;
        private Geometry inkArea;
        private Geometry eraseClip;
        private bool filled;

        public void Move(Point point)
        {
            if (Tool == Tool.Pen || Tool == Tool.Marker || Points.Count < 2) Points.Add(point);
            else Points[1] = point;
            geometry = null;
            inkArea = null;
        }

        public void FinishAt(Point end, int clickShapeSize)
        {
            if (end != Points[Points.Count - 1]) { Move(end); return; }
            if (Points.Count != 1) return;

            double half = clickShapeSize / 2.0;
            Vector offset;
            switch (Tool) {
                case Tool.Rectangle: case Tool.Ellipse: case Tool.Custom: offset = new Vector(half, half); break;
                case Tool.Line: case Tool.Arrow: offset = new Vector(half, 0); break;
                default: return;
            }
            Points[0] = end - offset;
            Move(end + offset);
        }

        public double Alpha(double time)
        {
            if (Lifetime <= 0) return 1;
            double remaining = Lifetime - (time - CompletedAt);
            return Math.Max(0, Math.Min(1, remaining / Math.Min(InkSettings.MaxFadeSeconds, Lifetime * InkSettings.FadeFraction)));
        }

        private Geometry Outline()
        {
            if (geometry != null) return geometry;
            Point start = Points[0], end = Points[Points.Count - 1];
            filled = false;
            if (Tool == Tool.Text) {
                var text = new FormattedText(Caption ?? "", System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, AppFonts.AnnotationFace, FontSize(Width), Brushes.White, AppFonts.GeometryPixelsPerDip);
                geometry = text.BuildGeometry(start);
                filled = true;
            } else if (Points.Count == 1 || (Points.Count == 2 && start == end)) {
                geometry = new EllipseGeometry(start, Width / 2, Width / 2);
                filled = true;
            } else if (Tool == Tool.Custom) geometry = CustomShape.Place(CustomOutline, start, end);
            else if (Tool == Tool.Rectangle) geometry = new RectangleGeometry(new Rect(start, end));
            else if (Tool == Tool.Ellipse) geometry = new EllipseGeometry(new Rect(start, end));
            else {
                var path = new StreamGeometry();
                using (var ctx = path.Open()) {
                    ctx.BeginFigure(start, false, false);
                    for (int i = 1; i < Points.Count; i++) ctx.LineTo(Points[i], true, true);
                    if (Tool == Tool.Arrow && (end-start).Length > InkSettings.MinimumArrowLength) {
                        Point left, right;
                        ArrowWings(start, end, Width, out left, out right);
                        ctx.BeginFigure(left, false, false);
                        ctx.LineTo(end, true, true);
                        ctx.LineTo(right, true, true);
                    }
                }
                geometry = path;
            }
            geometry.Freeze();
            return geometry;
        }

        public static double FontSize(double width) { return Math.Min(AppFonts.AnnotationMaximum, AppFonts.AnnotationBase + width * AppFonts.AnnotationWidthFactor); }
        internal static void ArrowWings(Point start, Point end, double width, out Point left, out Point right)
        {
            Vector direction = start - end;
            double length = Math.Min(direction.Length * InkSettings.ArrowHeadLengthFraction,
                Math.Max(InkSettings.MinimumArrowHeadLength, width * InkSettings.ArrowHeadWidthFactor));
            direction.Normalize();
            Vector wing = new Vector(-direction.Y, direction.X) * length * InkSettings.ArrowWingFactor;
            Point basePoint = end + direction * length;
            left = basePoint + wing; right = basePoint - wing;
        }
        private Pen Stroke(Brush brush)
        {
            return new Pen(brush, Width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }
        public void Draw(DrawingContext dc, double time)
        {
            double alpha = Alpha(time) * (Tool == Tool.Marker ? InkSettings.HighlighterOpacity : 1);
            if (alpha <= 0 || Points.Count == 0) return;
            var brush = new SolidColorBrush(Color) { Opacity = alpha };
            Geometry path = Outline();
            if (eraseClip != null) dc.PushClip(eraseClip);
            dc.DrawGeometry(filled ? brush : null, filled ? null : Stroke(brush), path);
            if (eraseClip != null) dc.Pop();
        }
        private Geometry InkArea()
        {
            if (inkArea == null) {
                Geometry path = Outline();
                inkArea = filled ? path : path.GetWidenedPathGeometry(Stroke(Brushes.Black));
                inkArea.Freeze();
            }
            return inkArea;
        }
        public bool Intersects(Geometry sweep)
        {
            Geometry path = Outline();
            var bounds = path.Bounds;
            bounds.Inflate(Width, Width);
            if (!bounds.IntersectsWith(sweep.Bounds)) return false;
            if (eraseClip != null) sweep = Geometry.Combine(sweep, eraseClip, GeometryCombineMode.Intersect, null);
            return InkArea().FillContainsWithDetail(sweep) != IntersectionDetail.Empty;
        }
        public Mark Without(Geometry sweep)
        {
            Geometry ink = InkArea();
            var bounds = ink.Bounds;
            bounds.Inflate(1, 1); // Include the original antialiased edges in the first clip.
            Geometry remaining = Geometry.Combine(eraseClip ?? new RectangleGeometry(bounds), sweep, GeometryCombineMode.Exclude, null);
            if (ink.FillContainsWithDetail(remaining) == IntersectionDetail.Empty) return null;
            remaining.Freeze();
            // Completed marks share their original stroke; each undo snapshot keeps its own clip.
            var result = (Mark)MemberwiseClone();
            result.eraseClip = remaining;
            return result;
        }
    }

    internal sealed class InkDocument
    {
        public readonly List<Mark> Marks = new List<Mark>();
        private readonly List<List<Mark>> undo = new List<List<Mark>>();
        private readonly List<List<Mark>> redo = new List<List<Mark>>();
        private List<Mark> beforeErase;
        private void Record(List<Mark> before)
        {
            if (undo.Count >= InkSettings.UndoLimit) undo.RemoveAt(0);
            undo.Add(before);
            redo.Clear();
        }
        public void Add(Mark mark)
        {
            Record(new List<Mark>(Marks));
            Marks.Add(mark);
        }
        public void Erase(Point from, Point to, double radius, bool partial = false)
        {
            Geometry sweep = from == to ? (Geometry)new EllipseGeometry(to, radius, radius) :
                new LineGeometry(from, to).GetWidenedPathGeometry(new Pen(Brushes.Black, radius * 2) {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            for (int i = Marks.Count - 1; i >= 0; i--) {
                if (!Marks[i].Intersects(sweep)) continue;
                if (beforeErase == null) beforeErase = new List<Mark>(Marks);
                Mark remaining = partial ? Marks[i].Without(sweep) : null;
                if (remaining == null) Marks.RemoveAt(i);
                else Marks[i] = remaining;
            }
        }
        public void EndErase()
        {
            if (beforeErase == null) return;
            Record(beforeErase);
            beforeErase = null;
        }
        public void Clear()
        {
            if (Marks.Count == 0) return;
            Record(new List<Mark>(Marks));
            Marks.Clear();
        }
        public void Undo(double now)
        {
            Restore(undo, redo, now);
        }
        public void Redo(double now)
        {
            Restore(redo, undo, now);
        }
        private void Restore(List<List<Mark>> from, List<List<Mark>> to, double now)
        {
            if (from.Count == 0) return;
            to.Add(new List<Mark>(Marks));
            int last = from.Count - 1;
            Marks.Clear();
            Marks.AddRange(from[last].Where(m => m.Alpha(now) > 0));
            from.RemoveAt(last);
        }
        public void Draw(DrawingContext dc, double now)
        {
            foreach (var mark in Marks) mark.Draw(dc, now);
        }
    }
}
