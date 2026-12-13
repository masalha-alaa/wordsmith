using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal struct ShapeSnapPoint
    {
        internal readonly Stroke Stroke;
        internal readonly Point Position;
        internal readonly Stroke Group;
        internal ShapeSnapPoint(Stroke stroke, Point position, Stroke group = null)
        {
            Stroke = stroke; Position = position; Group = group ?? stroke;
        }
    }

    internal sealed class ShapeDrawingPad : InkCanvas
    {
        // ISF stores this tag with the stroke. Untagged strokes from older drawings are freehand.
        private static readonly Guid toolTag = new Guid("fc5deee6-3487-462d-a328-8d291638a93a");
        private const double FillGuideOpacity = .25;
        private static readonly Brush fillGuide = new SolidColorBrush(Colors.White) { Opacity = FillGuideOpacity };
        internal readonly Canvas Guides = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        private readonly Canvas fillLayer = new Canvas { Opacity = FillGuideOpacity };
        private readonly Dictionary<Stroke, Path> fills = new Dictionary<Stroke, Path>();
        private readonly Polyline preview = new Polyline { Stroke = Brushes.White, StrokeThickness = ShapeSettings.StrokeWidth,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        private readonly Ellipse target = new Ellipse { Width = 12, Height = 12, Stroke = ThemeColors.Mint,
            StrokeThickness = 2, Fill = ThemeColors.Active, Visibility = Visibility.Hidden };
        private readonly Path snapPoints = new Path { Stroke = ThemeColors.Mint, StrokeThickness = 1.5 };
        private readonly List<ShapeSnapPoint> anchors = new List<ShapeSnapPoint>();
        private ShapeSnapPoint[] anchorGroups;
        private readonly List<ShapeOutline> outlines = new List<ShapeOutline>();
        private readonly ShapeSizeGuides sizeGuides;
        private readonly EdgeGuides edgeGuides = new EdgeGuides();
        private bool snappingEnabled;
        internal bool SnappingEnabled {
            get { return snappingEnabled; }
            set { snappingEnabled = value; if (move != null || drawing || IsMouseOver) UpdateGuide(); else sizeGuides.ClearFeedback(); }
        }
        internal bool GridSnapping { get; set; }
        internal bool FillNewStrokes { get; set; }
        private Tool tool;
        private Point start, pressedAt, rawPointer;
        private bool drawing, snappedStart;
        private ShapeStrokeMove move;
        private sealed class Edit
        {
            internal Stroke Stroke;
            internal StylusPointCollection BeforeMove;
        }
        private readonly List<Edit> edits = new List<Edit>();

        internal ShapeDrawingPad(StrokeCollection strokes)
        {
            Width = Height = ShapeSettings.PadSize;
            Background = ShapeGrid.Background; ClipToBounds = true; Strokes = strokes;
            DefaultDrawingAttributes = new DrawingAttributes { Width = ShapeSettings.StrokeWidth, Height = ShapeSettings.StrokeWidth,
                Color = Colors.White, IgnorePressure = true };
            EditingModeInverted = InkCanvasEditingMode.EraseByStroke;
            sizeGuides = new ShapeSizeGuides(outlines);
            Guides.Children.Add(fillLayer); Guides.Children.Add(preview); Guides.Children.Add(sizeGuides);
            Guides.Children.Add(edgeGuides); Guides.Children.Add(snapPoints); Guides.Children.Add(target);
            foreach (var stroke in strokes) ShowFill(stroke);
            edits.AddRange(strokes.Select(s => new Edit { Stroke = s }));
            Strokes.StrokesChanged += delegate(object sender, StrokeCollectionChangedEventArgs e) {
                if (e.Removed.Count > 0) edits.RemoveAll(edit => e.Removed.Contains(edit.Stroke));
                foreach (var stroke in e.Removed) RemoveFill(stroke);
                foreach (var stroke in e.Added) ShowFill(stroke);
                edits.AddRange(e.Added.Select(s => new Edit { Stroke = s }));
                RebuildAnchors(move == null ? null : move.Stroke);
                RefreshMoveCursor();
            };
            RebuildAnchors();
            SelectTool(Tool.Pen);
        }
        private void ShowFill(Stroke stroke)
        {
            if (!ShapeFill.IsMarked(stroke)) return;
            var path = new Path { Fill = Brushes.White, Data = ShapeFill.Region(stroke) };
            fills.Add(stroke, path);
            fillLayer.Children.Add(path);
            stroke.Invalidated += RefreshFill;
        }
        private void RefreshFill(object sender, EventArgs e)
        {
            var stroke = (Stroke)sender;
            fills[stroke].Data = ShapeFill.Region(stroke);
        }
        private void RemoveFill(Stroke stroke)
        {
            Path path;
            if (!fills.TryGetValue(stroke, out path)) return;
            stroke.Invalidated -= RefreshFill;
            fillLayer.Children.Remove(path);
            fills.Remove(stroke);
        }
        internal void SelectTool(Tool next)
        {
            CancelDrag();
            tool = next;
            EditingMode = next == Tool.Pen ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.None;
            RefreshMoveCursor();
        }
        internal static Tool StrokeTool(Stroke stroke)
        {
            return stroke.ContainsPropertyData(toolTag) ? (Tool)(int)stroke.GetPropertyData(toolTag) : Tool.Pen;
        }
        internal static bool IsPolygonStroke(Tool kind, int pointCount)
        {
            return (kind == Tool.Rectangle && pointCount == 5) || (kind == Tool.Triangle && pointCount == 4);
        }
        internal void UndoStroke()
        {
            CancelDrag();
            if (edits.Count == 0) return;
            var edit = edits[edits.Count - 1];
            edits.RemoveAt(edits.Count - 1);
            if (edit.BeforeMove == null) Strokes.Remove(edit.Stroke);
            else {
                edit.Stroke.StylusPoints = edit.BeforeMove;
                RebuildAnchors();
            }
        }
        internal static IEnumerable<Point> Anchors(Stroke stroke)
        {
            var p = stroke.StylusPoints;
            var kind = StrokeTool(stroke);
            if (IsPolygonStroke(kind, p.Count)) {
                var vertices = p.Take(p.Count - 1).Select(point => point.ToPoint()).ToArray();
                foreach (Point anchor in ShapeDrag.PolygonAnchors(vertices)) yield return anchor;
            } else if (kind == Tool.Ellipse && p.Count == ShapeSettings.EllipseSegments + 1) {
                for (int i = 0; i < ShapeSettings.EllipseSegments; i += ShapeSettings.EllipseSegments / 8)
                    yield return p[i].ToPoint();
            } else {
                Point first = p[0].ToPoint(), last = p[kind == Tool.Arrow && p.Count >= 2 ? 1 : p.Count - 1].ToPoint();
                yield return first; yield return last;
                if (kind == Tool.Line || kind == Tool.Arrow) yield return first + (last - first) / 2;
            }
        }
        private void RebuildAnchors(Stroke exclude = null)
        {
            anchors.Clear();
            var frame = new Rect(0, 0, Width, Height);
            var positions = new HashSet<Point>();
            var strokes = Strokes.Where(s => s != exclude).ToArray();
            anchorGroups = ShapePathAnchors.Collect(strokes).Where(anchor => frame.Contains(anchor.Position)).ToArray();
            foreach (var anchor in anchorGroups)
                if (positions.Add(anchor.Position)) anchors.Add(anchor);
            outlines.Clear();
            foreach (var stroke in strokes) {
                Tool kind = StrokeTool(stroke);
                if (ShapeDrag.IsClosedShape(kind)) outlines.Add(new ShapeOutline(stroke, kind));
            }
            sizeGuides.ClearFeedback();
            ShowTarget(null);
        }
        private ShapeSnapPoint? Nearest(Point point, bool constrain = false, Rect? limits = null)
        {
            double best = ShapeSettings.SnapDistance * ShapeSettings.SnapDistance;
            ShapeSnapPoint? hit = null;
            foreach (var anchor in anchors) {
                Point position = anchor.Position;
                if (limits.HasValue && !limits.Value.Contains(position)) continue;
                if (constrain && (ShapeDrag.Endpoint(tool, start, position, true) - position).LengthSquared > .000001) continue;
                double distance = (position - point).LengthSquared;
                if (distance <= best) { best = distance; hit = anchor; }
            }
            return hit;
        }
        private Point Guide(Point point, out bool snapped)
        {
            if (drawing && point == pressedAt) {
                snapped = snappedStart;
                sizeGuides.ClearFeedback(); edgeGuides.ClearFeedback();
                ShowTarget(null);
                return start;
            }
            var limits = new Rect(0, 0, Width, Height);
            Rect? triangleFrame = null;
            if (drawing && tool == Tool.Triangle) {
                // Both ends of the base have to fit on either side of the pinned apex.
                double halfWidth = Math.Min(start.X, Width - start.X);
                limits = new Rect(start.X - halfWidth, 0, 2 * halfWidth, Height);
                triangleFrame = limits;
            }
            point = new Point(Desktop.Clamp(point.X, limits.Left, limits.Right), Desktop.Clamp(point.Y, limits.Top, limits.Bottom));
            bool constrain = drawing && (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            Point raw = point;
            point = ShapeDrag.Endpoint(tool, start, point, constrain, triangleFrame);
            var hit = Nearest(point, constrain, triangleFrame);
            bool line = tool == Tool.Line || tool == Tool.Arrow;
            if (!hit.HasValue && SnappingEnabled && line) {
                double best = ShapeSettings.SnapDistance;
                foreach (var outline in outlines) {
                    var candidate = outline.Nearest(point, best, constrain ? (Point?)start : null);
                    if (candidate.HasValue) {
                        hit = new ShapeSnapPoint(outline.Stroke, candidate.Value);
                        best = (point - candidate.Value).Length;
                    }
                }
            }
            snapped = hit.HasValue;
            bool gridLocked = false;
            if (!snapped && GridSnapping && tool != Tool.Pen) {
                var gridPoint = ShapeGrid.Nearest(raw, limits);
                if (gridPoint.HasValue) {
                    Point candidate = ShapeDrag.Endpoint(tool, start, gridPoint.Value, constrain, triangleFrame);
                    if (limits.Contains(candidate)) { point = candidate; gridLocked = true; }
                }
            }
            ShowTarget(hit);
            if (snapped) point = hit.Value.Position;
            if (SnappingEnabled && ShapeDrag.IsClosedShape(tool))
                return drawing ? sizeGuides.Match(tool, start, point, snappedStart, snapped, constrain, gridLocked) :
                    sizeGuides.AlignStart(tool, point, snapped || gridLocked);
            sizeGuides.ClearFeedback();
            if (drawing && SnappingEnabled && line)
                return edgeGuides.Match(start, point, snapped || gridLocked);
            edgeGuides.ClearFeedback();
            return point;
        }
        private void ShowTarget(ShapeSnapPoint? hit)
        {
            target.Visibility = hit.HasValue ? Visibility.Visible : Visibility.Hidden;
            if (!hit.HasValue) { snapPoints.Data = null; return; }
            Point contact = hit.Value.Position;
            Canvas.SetLeft(target, contact.X - target.Width / 2);
            Canvas.SetTop(target, contact.Y - target.Height / 2);
            var rings = new GeometryGroup();
            foreach (Point point in anchorGroups.Where(anchor => anchor.Group == hit.Value.Group).Select(anchor => anchor.Position).Distinct())
                if (point != contact) rings.Children.Add(new EllipseGeometry(point, 6, 6));
            snapPoints.Data = rings;
        }
        private Stroke GrabAt(Point point) { return Strokes.LastOrDefault(s => ShapeStrokeMove.CanGrab(s, point)); }
        private void RefreshMoveCursor()
        {
            bool available = move != null || (!drawing && IsMouseOver &&
                (Keyboard.Modifiers & ModifierKeys.Control) != 0 && GrabAt(rawPointer) != null);
            var cursor = available ? Cursors.SizeAll : Cursors.Cross;
            bool custom = available || tool != Tool.Pen;
            if (Cursor == cursor && UseCustomCursor == custom) return;
            Cursor = cursor; UseCustomCursor = custom;
            Mouse.UpdateCursor();
        }
        internal void OnControlChanged(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl) && IsMouseOver && move == null && !drawing)
                UpdateGuide();
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            if (e.StylusDevice != null && e.StylusDevice.Inverted) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) {
                rawPointer = e.GetPosition(this);
                var stroke = GrabAt(rawPointer);
                CancelDrag();
                if (stroke != null) {
                    Focus();
                    if (CaptureMouse()) {
                        var others = Strokes.Where(s => s != stroke);
                        RebuildAnchors(stroke);
                        move = new ShapeStrokeMove(stroke, rawPointer, RenderSize, anchorGroups);
                        Tool kind = StrokeTool(stroke);
                        if (kind == Tool.Line || kind == Tool.Arrow)
                            edgeGuides.Prepare(others, outlines, stroke.StylusPoints[0].ToPoint());
                        RefreshMoveCursor();
                    }
                }
                e.Handled = true;
                return;
            }
            if (tool == Tool.Pen) return;
            rawPointer = pressedAt = e.GetPosition(this);
            start = Guide(rawPointer, out snappedStart);
            if (tool == Tool.Line || tool == Tool.Arrow) edgeGuides.Prepare(Strokes, outlines, start);
            Focus();
            drawing = CaptureMouse(); e.Handled = true;
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            rawPointer = e.GetPosition(this); UpdateGuide();
        }
        private void UpdateGuide()
        {
            if (move != null) {
                ShowTarget(move.Update(rawPointer, anchors, outlines, SnappingEnabled, GridSnapping, sizeGuides, edgeGuides));
                return;
            }
            RefreshMoveCursor();
            if (!drawing && (Keyboard.Modifiers & ModifierKeys.Control) != 0) {
                ShowTarget(null);
                sizeGuides.ClearFeedback(); edgeGuides.ClearFeedback();
                return;
            }
            bool snapped;
            Point end = Guide(rawPointer, out snapped);
            if (drawing) {
                preview.Points = new PointCollection(PointsFor(end, snapped));
                preview.Fill = FillNewStrokes && ShapeDrag.IsClosedShape(tool) ? fillGuide : null;
            }
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (move != null && e.Key == Key.Escape) { CancelDrag(); e.Handled = true; }
            if (drawing && (e.Key == Key.LeftShift || e.Key == Key.RightShift)) UpdateGuide();
        }
        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            base.OnPreviewKeyUp(e);
            if (drawing && (e.Key == Key.LeftShift || e.Key == Key.RightShift)) UpdateGuide();
        }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            if (move != null) {
                rawPointer = e.GetPosition(this); UpdateGuide();
                if (move.Changed) edits.Add(new Edit { Stroke = move.Stroke, BeforeMove = move.Original });
                EndMove();
                ReleaseMouseCapture(); e.Handled = true;
                return;
            }
            if (!drawing) return;
            bool snapped;
            Point end = Guide(e.GetPosition(this), out snapped);
            if (end != start) {
                var points = new StylusPointCollection(PointsFor(end, snapped));
                var stroke = new Stroke(points, DefaultDrawingAttributes.Clone());
                stroke.AddPropertyData(toolTag, (int)tool);
                if (FillNewStrokes && ShapeFill.IsClosed(stroke)) ShapeFill.MarkFilled(stroke);
                Strokes.Add(stroke);
            }
            CancelDrag(); e.Handled = true;
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (move != null) {
                move.Stroke.StylusPoints = move.Original;
                EndMove();
            }
            drawing = false; preview.Points.Clear();
            ShowTarget(null);
            edgeGuides.ClearFeedback(); sizeGuides.ClearFeedback();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            RefreshMoveCursor();
            ShowTarget(null);
            edgeGuides.ClearFeedback(); sizeGuides.ClearFeedback();
        }
        private void CancelDrag()
        {
            if ((drawing || move != null) && IsMouseCaptured) ReleaseMouseCapture();
            drawing = false; preview.Points.Clear();
            ShowTarget(null);
            sizeGuides.ClearFeedback(); edgeGuides.ClearFeedback();
        }
        private void EndMove()
        {
            move = null;
            RebuildAnchors();
            RefreshMoveCursor();
        }
        protected override void OnStrokeCollected(InkCanvasStrokeCollectedEventArgs e)
        {
            // InkCanvas has already inserted this stroke. Its own endpoints must not attract it.
            RebuildAnchors(e.Stroke);
            var points = e.Stroke.StylusPoints;
            foreach (int i in new[] { 0, points.Count - 1 }) {
                var point = points[i];
                var anchor = Nearest(point.ToPoint());
                Point? hit = anchor.HasValue ? (Point?)anchor.Value.Position : null;
                if (!hit.HasValue && GridSnapping) hit = ShapeGrid.Nearest(point.ToPoint(), new Rect(0, 0, Width, Height));
                if (hit.HasValue) { point.X = hit.Value.X; point.Y = hit.Value.Y; points[i] = point; }
            }
            if (FillNewStrokes && ShapeFill.IsClosed(e.Stroke)) {
                ShapeFill.MarkFilled(e.Stroke);
                ShowFill(e.Stroke);
            }
            RebuildAnchors();
            base.OnStrokeCollected(e);
        }
        private IEnumerable<Point> PointsFor(Point end, bool snappedEnd)
        {
            if (tool == Tool.Ellipse) return EllipsePoints(end, snappedEnd);
            if (tool == Tool.Rectangle)
                return new[] { start, new Point(end.X, start.Y), end, new Point(start.X, end.Y), start };
            if (tool == Tool.Triangle) {
                var vertices = ShapeDrag.TriangleVertices(start, end);
                return new[] { vertices[0], vertices[1], vertices[2], vertices[0] };
            }
            if (tool == Tool.Arrow && (end - start).Length > InkSettings.MinimumArrowLength) {
                Point left, right;
                Mark.ArrowWings(start, end, ShapeSettings.StrokeWidth, out left, out right);
                return new[] { start, end, left, end, right };
            }
            return new[] { start, end };
        }
        private IEnumerable<Point> EllipsePoints(Point end, bool snappedEnd)
        {
            Rect box = ShapeDrag.Bounds(Tool.Ellipse, start, end, snappedStart, snappedEnd);
            var radius = new Vector(box.Width / 2, box.Height / 2);
            Point center = box.TopLeft + radius;
            for (int i = 0; i <= ShapeSettings.EllipseSegments; i++) {
                double angle = 2 * Math.PI * (i % ShapeSettings.EllipseSegments) / ShapeSettings.EllipseSegments;
                yield return new Point(center.X + radius.X * Math.Cos(angle), center.Y + radius.Y * Math.Sin(angle));
            }
        }
    }
}
