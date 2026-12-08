using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    // Custom shape files store these values in stroke metadata. Append new tools.
    internal enum Tool { Cursor, Spotlight, Pen, Marker, Text, Line, Ellipse, Rectangle, Arrow, Eraser, Custom, Select, NumberSteps }
    internal enum Board { Desktop, White, Black }

    internal sealed class Mark
    {
        public Tool Tool;
        public Color Color;
        public Geometry CustomOutline;
        public double Width;
        // Drawing and erasing use the original ink coordinates. Finished marks can be placed as a unit.
        private readonly List<Point> points = new List<Point>();
        private Transform placement = Transform.Identity;
        // Membership runs from the innermost group to the outermost and is shared by undo snapshots.
        private object[] groups = Array.Empty<object>();
        public IReadOnlyList<Point> Points { get { return placement.Value.IsIdentity ? points : points.ConvertAll(placement.Transform); } }
        internal Point TextOrigin { get { return points[0]; } }
        internal Matrix Placement { get { return placement.Value; } }
        internal object GroupId { get { return groups.LastOrDefault(); } }
        public string Caption;
        internal int StepNumber;
        public double CompletedAt;
        public double Lifetime;
        private NumberBadge numberBadge;
        private Geometry geometry;
        private Geometry inkArea;
        private Geometry eraseClip;
        private Rect? visibleBounds;
        private bool filled;

        public void Move(Point point)
        {
            if (Tool == Tool.Pen || Tool == Tool.Marker || points.Count < 2) points.Add(point);
            else points[1] = point;
            geometry = null;
            inkArea = null;
            visibleBounds = null;
        }

        public void FinishAt(Point end, int clickShapeSize)
        {
            if (end != points[points.Count - 1]) { Move(end); return; }
            if (points.Count != 1) return;

            double half = clickShapeSize / 2.0;
            Vector offset;
            switch (Tool) {
                case Tool.Rectangle: case Tool.Ellipse: offset = new Vector(half, half); break;
                case Tool.Custom:
                    Rect bounds = CustomOutline.Bounds;
                    double span = Math.Max(bounds.Width, bounds.Height);
                    if (span <= 0) return;
                    offset = new Vector(bounds.Width, bounds.Height) * (half / span);
                    break;
                case Tool.Line: case Tool.Arrow: offset = new Vector(half, 0); break;
                default: return;
            }
            points[0] = end - offset;
            Move(end + offset);
        }

        public double Alpha(double time)
        {
            if (Lifetime <= 0) return 1;
            double fadingFor = time - (CompletedAt + Lifetime);
            return Math.Max(0, Math.Min(1, 1 - fadingFor / InkSettings.FadeSeconds));
        }

        private Geometry Outline()
        {
            if (geometry != null) return geometry;
            Point start = points[0], end = points[points.Count - 1];
            filled = false;
            if (Tool == Tool.Text) {
                var text = new FormattedText(Caption ?? "", System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, AppFonts.AnnotationFace, FontSize(Width), Brushes.White, AppFonts.GeometryPixelsPerDip);
                geometry = text.BuildGeometry(start);
                filled = true;
            } else if (Tool == Tool.NumberSteps) {
                numberBadge = new NumberBadge(StepNumber, Width);
                geometry = numberBadge.Outline(start);
                filled = true;
            } else if (points.Count == 1 || (points.Count == 2 && start == end)) {
                geometry = new EllipseGeometry(start, Width / 2, Width / 2);
                filled = true;
            } else if (Tool == Tool.Custom) geometry = CustomShape.Place(CustomOutline, start, end);
            else if (Tool == Tool.Rectangle) geometry = new RectangleGeometry(new Rect(start, end));
            else if (Tool == Tool.Ellipse) geometry = new EllipseGeometry(new Rect(start, end));
            else {
                var path = new StreamGeometry();
                using (var ctx = path.Open()) {
                    ctx.BeginFigure(start, false, false);
                    for (int i = 1; i < points.Count; i++) ctx.LineTo(points[i], true, true);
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
            if (alpha <= 0 || points.Count == 0) return;
            Geometry path = Outline();
            if (!placement.Value.IsIdentity) dc.PushTransform(placement);
            if (eraseClip != null) dc.PushClip(eraseClip);
            if (numberBadge != null) numberBadge.Draw(dc, path, points[0], Color, alpha);
            else {
                var brush = new SolidColorBrush(Color) { Opacity = alpha };
                dc.DrawGeometry(filled ? brush : null, filled ? null : Stroke(brush), path);
            }
            if (eraseClip != null) dc.Pop();
            if (!placement.Value.IsIdentity) dc.Pop();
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
            if (!VisibleBounds.IntersectsWith(sweep.Bounds)) return false;
            sweep = ToLocal(sweep);
            if (eraseClip != null) sweep = Geometry.Combine(sweep, eraseClip, GeometryCombineMode.Intersect, null);
            return InkArea().FillContainsWithDetail(sweep) != IntersectionDetail.Empty;
        }
        public Rect VisibleBounds
        {
            get {
                if (!visibleBounds.HasValue) visibleBounds = BoundsUnder(Matrix.Identity);
                return visibleBounds.Value;
            }
        }
        internal Rect BoundsUnder(Matrix worldToFrame)
        {
            Geometry visible = eraseClip == null ? InkArea() : Geometry.Combine(InkArea(), eraseClip, GeometryCombineMode.Intersect, null);
            return Map(visible, placement.Value * worldToFrame).Bounds;
        }
        internal double Angle { get { return Math.Atan2(placement.Value.M12, placement.Value.M11) * 180 / Math.PI; } }
        private static Geometry Map(Geometry geometry, Matrix matrix)
        {
            if (matrix.IsIdentity) return geometry;
            var group = new GeometryGroup { Transform = new MatrixTransform(matrix) };
            group.Children.Add(geometry);
            return group;
        }
        private Geometry ToLocal(Geometry geometry)
        {
            var inverse = placement.Value;
            inverse.Invert();
            return Map(geometry, inverse);
        }
        public bool HitTest(Point point, Geometry probe)
        {
            if (!VisibleBounds.IntersectsWith(probe.Bounds)) return false;
            if (Tool == Tool.Rectangle || Tool == Tool.Ellipse) {
                var local = placement.Inverse.Transform(point);
                if (Outline().FillContains(local) && (eraseClip == null || eraseClip.FillContains(local))) return true;
            }
            return Intersects(probe);
        }
        public Mark Transformed(Matrix change)
        {
            var copy = (Mark)MemberwiseClone();
            copy.placement = new MatrixTransform(placement.Value * change);
            copy.placement.Freeze();
            copy.visibleBounds = null;
            return copy;
        }
        internal Mark WithGroup(object group)
        {
            var copy = (Mark)MemberwiseClone();
            copy.groups = group == null ? groups.Take(groups.Length - 1).ToArray() : groups.Concat(new[] { group }).ToArray();
            return copy;
        }
        internal Mark Copy(Matrix change, double now, Func<object, object> copyGroup)
        {
            var copy = Transformed(change);
            copy.CompletedAt = now;
            copy.groups = groups.Select(copyGroup).ToArray();
            return copy;
        }
        internal Mark WithColor(Color color)
        {
            var copy = (Mark)MemberwiseClone();
            copy.Color = color;
            return copy;
        }
        internal Mark WithCaption(string caption)
        {
            var copy = (Mark)MemberwiseClone();
            copy.Caption = caption;
            copy.geometry = null;
            copy.inkArea = null;
            copy.visibleBounds = null;
            // Erasures on the old letters do not apply to the replacement text.
            copy.eraseClip = null;
            return copy;
        }
        public Mark Without(Geometry sweep)
        {
            Geometry ink = InkArea();
            var bounds = ink.Bounds;
            bounds.Inflate(1, 1); // Include the original antialiased edges in the first clip.
            Geometry remaining = Geometry.Combine(eraseClip ?? new RectangleGeometry(bounds), ToLocal(sweep), GeometryCombineMode.Exclude, null);
            if (ink.FillContainsWithDetail(remaining) == IntersectionDetail.Empty) return null;
            remaining.Freeze();
            // Completed marks share their original stroke; each undo snapshot keeps its own clip.
            var result = (Mark)MemberwiseClone();
            result.eraseClip = remaining;
            result.visibleBounds = null;
            return result;
        }
    }

    internal sealed class InkDocument
    {
        internal const int MaximumStepNumber = 1000;

        private sealed class Snapshot
        {
            internal readonly List<Mark> Marks;
            internal readonly object StepSequence;
            internal readonly int? NextStep;

            internal Snapshot(List<Mark> marks, object stepSequence, int? nextStep)
            {
                Marks = marks; StepSequence = stepSequence; NextStep = nextStep;
            }
        }

        public readonly List<Mark> Marks = new List<Mark>();
        private readonly List<Snapshot> undo = new List<Snapshot>();
        private readonly List<Snapshot> redo = new List<Snapshot>();
        private List<Mark> beforeErase;
        private object stepSequence = new object();
        private int? nextStepNumber = 1;
        internal int? NextStepNumber { get { return nextStepNumber; } }

        internal void SetNextStepNumber(int number)
        {
            if (number < 1 || number > MaximumStepNumber) throw new ArgumentOutOfRangeException("number");
            nextStepNumber = number;
            stepSequence = new object();
        }

        private void Record(List<Mark> before, object numberSequence = null)
        {
            if (undo.Count >= InkSettings.UndoLimit) undo.RemoveAt(0);
            undo.Add(new Snapshot(before, numberSequence, nextStepNumber));
            redo.Clear();
        }
        public void Add(Mark mark)
        {
            bool isNumberStep = mark.Tool == Tool.NumberSteps;
            if (isNumberStep && !nextStepNumber.HasValue) return;
            Record(new List<Mark>(Marks), isNumberStep ? stepSequence : null);
            if (isNumberStep) {
                mark.StepNumber = nextStepNumber.Value;
                nextStepNumber = mark.StepNumber < MaximumStepNumber ? mark.StepNumber + 1 : (int?)null;
            }
            Marks.Add(mark);
        }
        internal Mark EditText(Mark original, string caption)
        {
            int index = Marks.IndexOf(original);
            if (index < 0) return null;
            if (caption == original.Caption || string.IsNullOrWhiteSpace(caption)) return original;
            var edited = original.WithCaption(caption);
            Record(new List<Mark>(Marks));
            Marks[index] = edited;
            return edited;
        }
        public HashSet<Mark> AddCopies(IEnumerable<Mark> originals, Vector offset, double now)
        {
            var copies = new List<Mark>();
            var translation = Matrix.Identity;
            translation.Translate(offset.X, offset.Y);
            var groupCopies = new Dictionary<object, object>();
            Func<object, object> copyGroup = group => {
                object copy;
                if (!groupCopies.TryGetValue(group, out copy)) groupCopies.Add(group, copy = new object());
                return copy;
            };
            foreach (var original in originals) copies.Add(original.Copy(translation, now, copyGroup));
            if (copies.Count > 0) {
                Record(new List<Mark>(Marks));
                Marks.AddRange(copies);
            }
            return new HashSet<Mark>(copies);
        }
        private bool CanMoveLayerAt(HashSet<Mark> selected, int index, int neighbor)
        {
            return selected.Contains(Marks[index]) && !selected.Contains(Marks[neighbor]);
        }
        public bool CanMoveLayer(HashSet<Mark> selected, bool forward)
        {
            for (int i = 1; i < Marks.Count; i++)
                if (CanMoveLayerAt(selected, forward ? i - 1 : i, forward ? i : i - 1)) return true;
            return false;
        }
        public void MoveLayer(HashSet<Mark> selected, bool forward)
        {
            List<Mark> before = null;
            int step = forward ? 1 : -1;
            // Visit the leading mark first so each selected mark advances only once.
            for (int i = forward ? Marks.Count - 2 : 1; i >= 0 && i < Marks.Count; i -= step) {
                int neighbor = i + step;
                if (neighbor < 0 || neighbor >= Marks.Count || !CanMoveLayerAt(selected, i, neighbor)) continue;
                if (before == null) before = new List<Mark>(Marks);
                var mark = Marks[i];
                Marks[i] = Marks[neighbor];
                Marks[neighbor] = mark;
            }
            if (before != null) Record(before);
        }
        public void DeleteSelected(HashSet<Mark> selected)
        {
            if (selected.Count == 0) return;
            var before = new List<Mark>(Marks);
            if (Marks.RemoveAll(selected.Contains) != 0) Record(before);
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
        public HashSet<Mark> TransformSelected(HashSet<Mark> selected, Matrix change)
        {
            return ReplaceSelected(selected, mark => mark.Transformed(change));
        }
        internal HashSet<Mark> RecolorSelected(HashSet<Mark> selected, Color color)
        {
            return ReplaceSelected(selected, mark => mark.Color == color ? mark : mark.WithColor(color));
        }
        internal HashSet<Mark> GroupSelected(HashSet<Mark> selected)
        {
            var group = new object();
            return ReplaceSelected(selected, mark => mark.WithGroup(group));
        }
        internal void UngroupSelected(HashSet<Mark> selected)
        {
            ReplaceSelected(selected, mark => mark.WithGroup(null));
        }
        private HashSet<Mark> ReplaceSelected(HashSet<Mark> selected, Func<Mark, Mark> replace)
        {
            var updated = new HashSet<Mark>();
            List<Mark> after = null;
            for (int i = 0; i < Marks.Count; i++) {
                var original = Marks[i];
                if (!selected.Contains(original)) continue;
                var replacement = replace(original);
                if (replacement != original) {
                    if (after == null) after = new List<Mark>(Marks);
                    after[i] = replacement;
                }
                updated.Add(replacement);
            }
            if (after != null) {
                Record(new List<Mark>(Marks));
                Marks.Clear(); Marks.AddRange(after);
            }
            return updated;
        }
        public void Undo(double now)
        {
            Restore(undo, redo, now);
        }
        public void Redo(double now)
        {
            Restore(redo, undo, now);
        }
        private void Restore(List<Snapshot> from, List<Snapshot> to, double now)
        {
            if (from.Count == 0) return;
            int last = from.Count - 1;
            var previous = from[last];
            to.Add(new Snapshot(new List<Mark>(Marks), previous.StepSequence, nextStepNumber));
            Marks.Clear();
            Marks.AddRange(previous.Marks.Where(m => m.Alpha(now) > 0));
            // Only a placement in the current sequence can rewind or advance its counter.
            if (previous.StepSequence == stepSequence) nextStepNumber = previous.NextStep;
            from.RemoveAt(last);
        }
        public void Draw(DrawingContext dc, double now, Mark hidden = null)
        {
            foreach (var mark in Marks)
                if (mark != hidden) mark.Draw(dc, now);
        }
    }
}
