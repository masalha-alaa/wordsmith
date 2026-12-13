using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    // Custom shape files store these values in stroke metadata. Append new tools.
    internal enum Tool { Cursor, Spotlight, Pen, Marker, Text, Line, Ellipse, Rectangle, Arrow, Eraser, Custom, Select, NumberSteps, Triangle }
    public enum Board { Desktop, White, Black }

    internal sealed class Mark
    {
        public Tool Tool;
        public Color Color;
        public Geometry CustomOutline;
        internal CustomShape ShapeTemplate;
        public double Width;
        // Drawing and erasing use the original ink coordinates. Finished marks can be placed as a unit.
        private List<Point> points = new List<Point>();
        private Transform placement = Transform.Identity;
        private object attachmentId;
        private Point[] anchors, openConnectorEnds;
        private static readonly IReadOnlyDictionary<Point, CustomEnd> NoCustomEnds = new Dictionary<Point, CustomEnd>();
        private Dictionary<Point, CustomEnd> customEnds;
        internal IReadOnlyDictionary<Point, CustomEnd> CustomEnds { get { return customEnds ?? NoCustomEnds; } }
        internal bool HasCustomAttachments { get { return customEnds != null && customEnds.Values.Any(end => end.Target != null); } }
        internal EndpointAttachment StartAttachment, EndAttachment;
        internal object AttachmentId { get { return attachmentId ?? (attachmentId = new object()); } }
        internal bool IsConnector { get { return Tool == Tool.Line || Tool == Tool.Arrow; } }
        internal bool HasAttachments { get { return !StartAttachment.IsFree || !EndAttachment.IsFree || HasCustomAttachments; } }
        internal bool IsAttachmentTarget { get { return ShapeDrag.IsClosedShape(Tool) || Tool == Tool.Custom; } }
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
        private Geometry eraseClip, customEraseCuts;
        private Rect? visibleBounds;
        private bool fillOnly;
        private Geometry customFill, placedFill;
        internal Color? FillColor { get; private set; }
        internal bool CanFill {
            get {
                if (Tool == Tool.Custom) return ShapeTemplate != null && !ShapeTemplate.FillRegion(true).IsEmpty();
                if (!ShapeDrag.IsClosedShape(Tool) || points.Count < 2 || points[0] == points[1]) return false;
                Rect bounds = Outline().Bounds;
                return bounds.Width > 0 && bounds.Height > 0;
            }
        }

        internal void UseShapeFill(bool fillNewShapes)
        {
            if (Tool == Tool.Custom && ShapeTemplate != null) {
                customFill = ShapeTemplate.FillRegion(fillNewShapes);
                if (!customFill.IsEmpty()) FillColor = Color;
            } else if (fillNewShapes && ShapeDrag.IsClosedShape(Tool)) FillColor = Color;
        }

        public void Move(Point point)
        {
            if (Tool == Tool.Pen || Tool == Tool.Marker || points.Count < 2) points.Add(point);
            else points[1] = point;
            geometry = null;
            inkArea = null;
            visibleBounds = null;
            anchors = null; openConnectorEnds = null;
            placedFill = null;
        }

        private Point LocalEndpoint(int end) { return points[end == 0 ? 0 : points.Count - 1]; }
        internal Point Endpoint(int end) { return placement.Transform(LocalEndpoint(end)); }
        internal bool HasEndpointInk(int end) { return HasInkAtAnchor(LocalEndpoint(end)); }
        internal EndpointAttachment AttachmentAt(int end) { return end == 0 ? StartAttachment : EndAttachment; }

        internal Point[] AttachmentAnchors
        {
            get {
                if (anchors != null) return anchors;
                if (!IsAttachmentTarget || points.Count < 2 || points[0] == points[1]) return Array.Empty<Point>();
                if (Tool == Tool.Custom) {
                    var stamp = CustomShape.Placement(CustomOutline, points[0], points[1]);
                    return anchors = stamp.HasValue && ShapeTemplate != null
                        ? ShapeTemplate.Anchors.Select(stamp.Value.Transform).ToArray() : Array.Empty<Point>();
                }
                if (Tool == Tool.Triangle)
                    return anchors = ShapeDrag.PolygonAnchors(ShapeDrag.TriangleVertices(points[0], points[1])).ToArray();
                var bounds = new Rect(points[0], points[1]);
                var center = bounds.TopLeft + new Vector(bounds.Width / 2, bounds.Height / 2);
                double diagonal = Tool == Tool.Ellipse ? Math.Sqrt(.5) : 1;
                double x = bounds.Width / 2, y = bounds.Height / 2;
                return anchors = new[] {
                    center + new Vector(0, -y), center + new Vector(x * diagonal, -y * diagonal),
                    center + new Vector(x, 0), center + new Vector(x * diagonal, y * diagonal),
                    center + new Vector(0, y), center + new Vector(-x * diagonal, y * diagonal),
                    center + new Vector(-x, 0), center + new Vector(-x * diagonal, -y * diagonal)
                };
            }
        }
        internal bool HasInkAtAnchor(Point local) { return eraseClip == null || eraseClip.FillContains(local); }
        internal bool HasShapeAnchorInk(Point anchor) { return HasInkAtAnchor(ShapeAnchorLocal(anchor)); }
        internal Point ShapeAnchor(Point anchor) { return placement.Transform(ShapeAnchorLocal(anchor)); }
        internal bool CustomEndIsFree(Point anchor)
        {
            CustomEnd endpoint;
            return customEnds == null || !customEnds.TryGetValue(anchor, out endpoint) || endpoint.Target == null;
        }
        internal bool ShapeAnchorMovesWithStamp(Point anchor)
        {
            if (!HasCustomAttachments) return true;
            if (!CustomEndIsFree(anchor)) return false;
            Point start, end;
            return !TryCustomShaft(anchor, out start, out end) || (CustomEndIsFree(start) && CustomEndIsFree(end));
        }

        internal Point ShapeAnchorLocal(Point anchor)
        {
            if (customEnds == null) return anchor;
            CustomEnd endpoint;
            if (customEnds.TryGetValue(anchor, out endpoint)) return endpoint.Position;
            Point start, end;
            if (!TryCustomShaft(anchor, out start, out end)) return anchor;
            if (customEnds.TryGetValue(start, out endpoint)) start = endpoint.Position;
            if (customEnds.TryGetValue(end, out endpoint)) end = endpoint.Position;
            return start + (end - start) / 2;
        }
        internal bool TryCustomShaft(Point anchor, out Point start, out Point end)
        {
            if (Tool == Tool.Custom && ShapeTemplate != null && points.Count >= 2) {
                var stamp = CustomShape.Placement(CustomOutline, points[0], points[1]);
                if (stamp.HasValue) return ShapeTemplate.TryShaftAt(stamp.Value, anchor, out start, out end);
            }
            start = end = new Point();
            return false;
        }
        internal Mark WithCustomEnds(Dictionary<Point, CustomEnd> endpoints)
        {
            var copy = (Mark)MemberwiseClone();
            copy.customEnds = endpoints;
            copy.geometry = null;
            copy.inkArea = null;
            copy.visibleBounds = null;
            if (customEraseCuts != null) {
                var bounds = copy.InkArea().Bounds;
                bounds.Inflate(1, 1);
                copy.eraseClip = Geometry.Combine(new RectangleGeometry(bounds), customEraseCuts, GeometryCombineMode.Exclude, null);
                copy.eraseClip.Freeze();
            }
            return copy;
        }

        internal Point[] OpenCustomConnectorEnds
        {
            get {
                if (openConnectorEnds != null) return openConnectorEnds;
                if (Tool != Tool.Custom || ShapeTemplate == null || points.Count < 2) return Array.Empty<Point>();
                var stamp = CustomShape.Placement(CustomOutline, points[0], points[1]);
                return openConnectorEnds = stamp.HasValue
                    ? ShapeTemplate.OpenConnectorEnds.Select(stamp.Value.Transform).ToArray() : Array.Empty<Point>();
            }
        }

        internal Mark WithEndpoint(int end, Point position, EndpointAttachment attachment)
        {
            return end == 0 ? WithConnectorEndpoints(position, Endpoint(1), attachment, EndAttachment) :
                WithConnectorEndpoints(Endpoint(0), position, StartAttachment, attachment);
        }

        internal Mark WithConnectorEndpoints(Point start, Point end, EndpointAttachment startAttachment, EndpointAttachment endAttachment)
        {
            bool positionChanged = start != Endpoint(0) || end != Endpoint(1);
            if (!positionChanged && startAttachment.SameAs(StartAttachment) && endAttachment.SameAs(EndAttachment)) return this;
            var copy = (Mark)MemberwiseClone();
            copy.StartAttachment = startAttachment;
            copy.EndAttachment = endAttachment;
            if (positionChanged) {
                var inverse = placement.Value;
                inverse.Invert();
                start = inverse.Transform(start); end = inverse.Transform(end);
                if (eraseClip != null) copy.eraseClip = MoveConnectorClip(start, end);
                copy.points = new List<Point> { start, end };
                copy.geometry = null;
                copy.inkArea = null;
                copy.visibleBounds = null;
            }
            return copy;
        }
        private Geometry MoveConnectorClip(Point start, Point end)
        {
            Vector before = points[points.Count - 1] - points[0], after = end - start;
            var change = Matrix.Identity;
            change.Translate(-points[0].X, -points[0].Y);
            if (before.LengthSquared > 0 && after.LengthSquared > 0) {
                change.Rotate(-Vector.AngleBetween(new Vector(1, 0), before));
                change.Scale(after.Length / before.Length, 1);
                change.Rotate(Vector.AngleBetween(new Vector(1, 0), after));
            }
            change.Translate(start.X, start.Y);
            var clip = Map(eraseClip, change);
            clip.Freeze();
            return clip;
        }

        public void FinishAt(Point end, int clickShapeSize)
        {
            if (end != points[points.Count - 1]) { Move(end); return; }
            if (points.Count != 1) return;

            double half = clickShapeSize / 2.0;
            Vector offset;
            switch (Tool) {
                case Tool.Rectangle: case Tool.Ellipse: offset = new Vector(half, half); break;
                case Tool.Triangle:
                    double halfHeight = half * ShapeDrag.EquilateralHeightRatio;
                    points[0] = end - new Vector(0, halfHeight);
                    Move(end + new Vector(half, halfHeight));
                    return;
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
            fillOnly = false;
            if (Tool == Tool.Text) {
                var text = new FormattedText(Caption ?? "", System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, AppFonts.AnnotationFace, FontSize(Width), Brushes.White, AppFonts.GeometryPixelsPerDip);
                geometry = text.BuildGeometry(start);
                fillOnly = true;
            } else if (Tool == Tool.NumberSteps) {
                numberBadge = new NumberBadge(StepNumber, Width);
                geometry = numberBadge.Outline(start);
                fillOnly = true;
            } else if (points.Count == 1 || (points.Count == 2 && start == end)) {
                geometry = new EllipseGeometry(start, Width / 2, Width / 2);
                fillOnly = true;
            } else if (Tool == Tool.Custom) {
                var stamp = CustomShape.Placement(CustomOutline, start, end);
                geometry = customEnds != null && stamp.HasValue
                    ? ShapeTemplate.StretchOutline(stamp.Value, customEnds) : CustomShape.Place(CustomOutline, stamp);
            }
            else if (Tool == Tool.Rectangle) geometry = new RectangleGeometry(new Rect(start, end));
            else if (Tool == Tool.Ellipse) geometry = new EllipseGeometry(new Rect(start, end));
            else {
                bool closed = Tool == Tool.Triangle;
                IReadOnlyList<Point> pathPoints = closed ? ShapeDrag.TriangleVertices(start, end) : (IReadOnlyList<Point>)points;
                var path = new StreamGeometry();
                using (var ctx = path.Open()) {
                    ctx.BeginFigure(pathPoints[0], closed, closed);
                    for (int i = 1; i < pathPoints.Count; i++) ctx.LineTo(pathPoints[i], true, true);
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
        private Geometry PlaceFill(Geometry region)
        {
            return CustomShape.Place(region, CustomShape.Placement(CustomOutline, points[0], points[points.Count - 1]));
        }
        private Geometry PaintedFill(Geometry outline)
        {
            if (Tool != Tool.Custom) return outline;
            return placedFill ?? (placedFill = PlaceFill(customFill));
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
                if (!fillOnly && FillColor.HasValue) {
                    var fill = new SolidColorBrush(FillColor.Value) { Opacity = alpha };
                    dc.DrawGeometry(fill, null, PaintedFill(path));
                }
                dc.DrawGeometry(fillOnly ? brush : null, fillOnly ? null : Stroke(brush), path);
            }
            if (eraseClip != null) dc.Pop();
            if (!placement.Value.IsIdentity) dc.Pop();
        }
        private Geometry InkArea()
        {
            if (inkArea == null) {
                Geometry path = Outline();
                inkArea = fillOnly ? path : path.GetWidenedPathGeometry(Stroke(Brushes.Black));
                if (!fillOnly && FillColor.HasValue)
                    inkArea = Geometry.Combine(inkArea, PaintedFill(path), GeometryCombineMode.Union, null);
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
            if (CanFill) {
                var local = placement.Inverse.Transform(point);
                if (eraseClip == null || eraseClip.FillContains(local)) {
                    var region = Tool == Tool.Custom ? PlaceFill(ShapeTemplate.FillRegion(true)) : Outline();
                    if (region.FillContains(local)) return true;
                }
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
            copy.attachmentId = null;
            return copy;
        }
        internal Mark WithColor(Color color)
        {
            if (Color == color && (!FillColor.HasValue || FillColor.Value == color)) return this;
            var copy = (Mark)MemberwiseClone();
            copy.Color = color;
            if (copy.FillColor.HasValue) copy.FillColor = color;
            return copy;
        }
        internal Mark WithFillColor(Color color)
        {
            if (FillColor == color || !CanFill) return this;
            var copy = (Mark)MemberwiseClone();
            copy.FillColor = color;
            if (!FillColor.HasValue) {
                if (Tool == Tool.Custom) copy.customFill = ShapeTemplate.FillRegion(true);
                copy.inkArea = null;
                copy.visibleBounds = null;
            }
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
            Geometry localSweep = ToLocal(sweep);
            Geometry remaining = Geometry.Combine(eraseClip ?? new RectangleGeometry(bounds), localSweep, GeometryCombineMode.Exclude, null);
            if (ink.FillContainsWithDetail(remaining) == IntersectionDetail.Empty) return null;
            remaining.Freeze();
            // Completed marks share their original stroke; each undo snapshot keeps its own clip.
            var result = (Mark)MemberwiseClone();
            result.eraseClip = remaining;
            if (Tool == Tool.Custom) {
                result.customEraseCuts = customEraseCuts == null ? localSweep :
                    Geometry.Combine(customEraseCuts, localSweep, GeometryCombineMode.Union, null);
                result.customEraseCuts.Freeze();
            }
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
            internal readonly int NextStep;

            internal Snapshot(List<Mark> marks, object stepSequence, int nextStep)
            {
                Marks = marks; StepSequence = stepSequence; NextStep = nextStep;
            }
        }

        public readonly List<Mark> Marks = new List<Mark>();
        private readonly List<Snapshot> undo = new List<Snapshot>();
        private readonly List<Snapshot> redo = new List<Snapshot>();
        private List<Mark> beforeErase;
        private object stepSequence = new object();
        private int nextStepNumber = 1;
        internal int NextStepNumber { get { return nextStepNumber; } }

        internal void SetNextStepNumber(int number)
        {
            if (number < 0 || number > MaximumStepNumber) throw new ArgumentOutOfRangeException("number");
            nextStepNumber = number;
            stepSequence = new object();
        }

        private void Record(List<Mark> before, object numberSequence = null)
        {
            if (undo.Count >= InkSettings.UndoLimit) undo.RemoveAt(0);
            undo.Add(new Snapshot(before, numberSequence, nextStepNumber));
            redo.Clear();
        }
        public void Add(Mark mark, ShapeAttachments.Anchor? start = null, ShapeAttachments.Anchor? end = null)
        {
            bool isNumberStep = mark.Tool == Tool.NumberSteps;
            Record(new List<Mark>(Marks), isNumberStep ? stepSequence : null);
            if (isNumberStep) {
                mark.StepNumber = nextStepNumber;
                nextStepNumber = Math.Min(nextStepNumber + 1, MaximumStepNumber);
            }
            if ((start.HasValue || end.HasValue) && mark.IsConnector && mark.Points.Count == 2) {
                var adjustments = new Dictionary<Mark, Mark>();
                mark.StartAttachment = AttachDrawnEnd(mark, 0, start, adjustments);
                mark.EndAttachment = AttachDrawnEnd(mark, 1, end, adjustments);
                foreach (var adjustment in adjustments) Marks[Marks.IndexOf(adjustment.Key)] = adjustment.Value;
            }
            Marks.Add(mark);
        }
        private EndpointAttachment AttachDrawnEnd(Mark mark, int end, ShapeAttachments.Anchor? anchor, Dictionary<Mark, Mark> adjustments)
        {
            if (!anchor.HasValue || mark.Endpoint(end) != anchor.Value.Position || !Marks.Contains(anchor.Value.Mark) ||
                anchor.Value.Mark.Alpha(mark.CompletedAt) <= 0) return default(EndpointAttachment);
            return ShapeAttachments.AttachTo(anchor.Value, adjustments);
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
            var source = originals.ToList();
            var copies = new List<Mark>();
            var translation = Matrix.Identity;
            translation.Translate(offset.X, offset.Y);
            var groupCopies = new Dictionary<object, object>();
            Func<object, object> copyGroup = group => {
                object copy;
                if (!groupCopies.TryGetValue(group, out copy)) groupCopies.Add(group, copy = new object());
                return copy;
            };
            foreach (var original in source) copies.Add(original.Copy(translation, now, copyGroup));
            if (copies.Any(mark => mark.HasAttachments)) {
                var targetCopies = new Dictionary<object, object>();
                for (int i = 0; i < source.Count; i++)
                    if (source[i].IsAttachmentTarget) targetCopies[source[i].AttachmentId] = copies[i].AttachmentId;
                var jointCopies = SharedJoints(source).ToDictionary(joint => joint, joint => new object());
                for (int i = 0; i < copies.Count; i++) {
                    var copy = copies[i];
                    if (copy.HasCustomAttachments) copies[i] = copy = copy.WithCustomEnds(copy.CustomEnds.ToDictionary(
                        pair => pair.Key, pair => new CustomEnd(pair.Value.Position,
                            RemapAttachment(pair.Value.Target, targetCopies), pair.Value.TargetAnchor)));
                    copy.StartAttachment = CopyAttachment(copy.StartAttachment, targetCopies, jointCopies);
                    copy.EndAttachment = CopyAttachment(copy.EndAttachment, targetCopies, jointCopies);
                }
            }
            if (copies.Count > 0) {
                Record(new List<Mark>(Marks));
                Marks.AddRange(copies);
            }
            return new HashSet<Mark>(copies);
        }
        private static EndpointAttachment CopyAttachment(EndpointAttachment attachment, Dictionary<object, object> targets,
            Dictionary<object, object> joints)
        {
            object target = RemapAttachment(attachment.Target, targets);
            return new EndpointAttachment(target, RemapAttachment(attachment.Joint, joints), target == null ? null : attachment.AnchorPoint);
        }
        private static object RemapAttachment(object id, Dictionary<object, object> copies)
        {
            object copy;
            return id != null && copies.TryGetValue(id, out copy) ? copy : null;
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
            if (Marks.RemoveAll(selected.Contains) != 0) {
                ReleaseMissingAttachments();
                Record(before);
            }
        }
        public void Erase(Point from, Point to, double radius, bool partial = false)
        {
            Geometry sweep = from == to ? (Geometry)new EllipseGeometry(to, radius, radius) :
                new LineGeometry(from, to).GetWidenedPathGeometry(new Pen(Brushes.Black, radius * 2) {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            bool releasedAttachment = false;
            for (int i = Marks.Count - 1; i >= 0; i--) {
                var mark = Marks[i];
                if (!mark.Intersects(sweep)) continue;
                if (beforeErase == null) beforeErase = new List<Mark>(Marks);
                Mark remaining = partial ? mark.Without(sweep) : null;
                releasedAttachment |= mark.IsAttachmentTarget || mark.HasAttachments;
                if (remaining == null) {
                    Marks.RemoveAt(i);
                } else Marks[i] = remaining;
            }
            if (releasedAttachment) ReleaseMissingAttachments();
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
        public HashSet<Mark> TransformSelected(HashSet<Mark> selected, Matrix change, Dictionary<Mark, Mark> adjustments = null,
            bool endpointEdit = false)
        {
            var updated = ReplaceSelected(selected, mark => change.IsIdentity ? mark : mark.Transformed(change), adjustments);
            if (endpointEdit) ReleaseMissingAttachments();
            return updated;
        }
        internal HashSet<Mark> RecolorSelected(HashSet<Mark> selected, Color color)
        {
            return ReplaceSelected(selected, mark => mark.WithColor(color));
        }
        internal HashSet<Mark> FillSelected(HashSet<Mark> selected, Color color)
        {
            return ReplaceSelected(selected, mark => mark.WithFillColor(color));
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
        private HashSet<Mark> ReplaceSelected(HashSet<Mark> selected, Func<Mark, Mark> replace, Dictionary<Mark, Mark> adjustments = null)
        {
            var updated = new HashSet<Mark>();
            List<Mark> after = null;
            for (int i = 0; i < Marks.Count; i++) {
                var original = Marks[i];
                bool isSelected = selected.Contains(original);
                Mark replacement;
                if (adjustments == null || !adjustments.TryGetValue(original, out replacement)) {
                    if (!isSelected) continue;
                    replacement = replace(original);
                }
                if (replacement != original) {
                    if (after == null) after = new List<Mark>(Marks);
                    after[i] = replacement;
                }
                if (isSelected) updated.Add(replacement);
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
            if (Marks.Count != previous.Marks.Count) ReleaseMissingAttachments();
            // Only a placement in the current sequence can rewind or advance its counter.
            if (previous.StepSequence == stepSequence) nextStepNumber = previous.NextStep;
            from.RemoveAt(last);
        }
        internal bool RemoveExpired(double now)
        {
            if (Marks.RemoveAll(mark => mark.Alpha(now) <= 0) == 0) return false;
            ReleaseMissingAttachments();
            return true;
        }
        private static HashSet<object> SharedJoints(List<Mark> marks)
        {
            var seen = new HashSet<object>();
            var shared = new HashSet<object>();
            foreach (var mark in marks) {
                var start = mark.StartAttachment.Joint;
                var end = mark.EndAttachment.Joint;
                if (start != null && !seen.Add(start)) shared.Add(start);
                if (end != null && !seen.Add(end)) shared.Add(end);
            }
            return shared;
        }
        private static EndpointAttachment LiveAttachment(EndpointAttachment attachment, HashSet<object> targets, HashSet<object> shared)
        {
            bool live = targets.Contains(attachment.Target);
            return new EndpointAttachment(live ? attachment.Target : null,
                shared.Contains(attachment.Joint) ? attachment.Joint : null, live ? attachment.AnchorPoint : null);
        }
        private void ReleaseMissingAttachments()
        {
            if (!Marks.Any(mark => mark.HasAttachments)) return;
            var shapes = Marks.Where(mark => mark.IsAttachmentTarget).ToDictionary(mark => mark.AttachmentId);
            var targets = new HashSet<object>(shapes.Keys);
            var shared = SharedJoints(Marks);
            for (int i = 0; i < Marks.Count; i++) {
                var mark = Marks[i];
                if (!mark.HasAttachments) continue;
                if (mark.HasCustomAttachments) {
                    Dictionary<Point, CustomEnd> ends = null;
                    foreach (var pair in mark.CustomEnds) {
                        var endpoint = pair.Value;
                        Mark target;
                        if (endpoint.Target == null || (shapes.TryGetValue(endpoint.Target, out target) &&
                            mark.HasShapeAnchorInk(pair.Key) && target.HasShapeAnchorInk(endpoint.TargetAnchor))) continue;
                        if (ends == null) ends = mark.CustomEnds.ToDictionary(item => item.Key, item => item.Value);
                        ends[pair.Key] = new CustomEnd(endpoint.Position, null, new Point());
                    }
                    if (ends != null) Marks[i] = mark.WithCustomEnds(ends);
                    continue;
                }
                var start = LiveAttachment(mark.StartAttachment, targets, shared);
                var end = LiveAttachment(mark.EndAttachment, targets, shared);
                Marks[i] = mark.WithConnectorEndpoints(mark.Endpoint(0), mark.Endpoint(1), start, end);
            }
        }
        public void Draw(DrawingContext dc, double now, Mark hidden = null)
        {
            foreach (var mark in Marks)
                if (mark != hidden) mark.Draw(dc, now);
        }
    }
}
