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
    internal sealed class ShapeDrawingPad : InkCanvas
    {
        // ISF stores this tag with the stroke. Untagged strokes from older drawings are freehand.
        private static readonly Guid toolTag = new Guid("fc5deee6-3487-462d-a328-8d291638a93a");
        internal readonly Canvas Guides = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
        private readonly Polyline preview = new Polyline { Stroke = Brushes.White, StrokeThickness = ShapeSettings.StrokeWidth,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        private readonly Ellipse target = new Ellipse { Width = 12, Height = 12, Stroke = ThemeColors.Mint,
            StrokeThickness = 2, Fill = ThemeColors.Active, Visibility = Visibility.Hidden };
        private readonly List<Point> anchors = new List<Point>();
        private readonly EdgeGuides edgeGuides = new EdgeGuides();
        private bool lengthSnapping;
        internal bool LengthSnapping {
            get { return lengthSnapping; }
            set { lengthSnapping = value; if (drawing) UpdateGuide(); }
        }
        private Tool tool;
        private Point start, rawPointer;
        private bool drawing, snappedStart;

        internal ShapeDrawingPad(StrokeCollection strokes)
        {
            Width = Height = ShapeSettings.PadSize;
            Background = ThemeColors.Surface; ClipToBounds = true; Strokes = strokes;
            DefaultDrawingAttributes = new DrawingAttributes { Width = ShapeSettings.StrokeWidth, Height = ShapeSettings.StrokeWidth,
                Color = Colors.White, IgnorePressure = true };
            EditingModeInverted = InkCanvasEditingMode.EraseByStroke;
            Guides.Children.Add(preview); Guides.Children.Add(edgeGuides); Guides.Children.Add(target);
            Strokes.StrokesChanged += delegate { RebuildAnchors(); };
            RebuildAnchors();
            SelectTool(Tool.Pen);
        }
        internal void SelectTool(Tool next)
        {
            CancelDrag();
            target.Visibility = Visibility.Hidden;
            tool = next;
            EditingMode = next == Tool.Pen ? InkCanvasEditingMode.Ink : InkCanvasEditingMode.None;
            UseCustomCursor = next != Tool.Pen;
            Cursor = Cursors.Cross;
        }
        internal static Tool StrokeTool(Stroke stroke)
        {
            return stroke.ContainsPropertyData(toolTag) ? (Tool)(int)stroke.GetPropertyData(toolTag) : Tool.Pen;
        }
        internal static IEnumerable<Point> Anchors(Stroke stroke)
        {
            var p = stroke.StylusPoints;
            var kind = StrokeTool(stroke);
            if (kind == Tool.Rectangle && p.Count == 5) {
                for (int i = 0; i < 4; i++) {
                    Point corner = p[i].ToPoint();
                    yield return corner;
                    yield return corner + (p[i + 1].ToPoint() - corner) / 2;
                }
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
            anchors.AddRange(Strokes.Where(s => s != exclude).SelectMany(Anchors).Where(frame.Contains).Distinct());
            target.Visibility = Visibility.Hidden;
        }
        private Point? Nearest(Point point, bool constrain = false)
        {
            double best = ShapeSettings.SnapDistance * ShapeSettings.SnapDistance;
            Point? hit = null;
            foreach (var anchor in anchors) {
                if (constrain && (ShapeDrag.Endpoint(tool, start, anchor, true) - anchor).LengthSquared > .000001) continue;
                double distance = (anchor - point).LengthSquared;
                if (distance <= best) { best = distance; hit = anchor; }
            }
            return hit;
        }
        private Point Guide(Point point, out bool snapped)
        {
            point = new Point(Desktop.Clamp(point.X, 0, Width), Desktop.Clamp(point.Y, 0, Height));
            bool constrain = drawing && (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            point = ShapeDrag.Endpoint(tool, start, point, constrain);
            var hit = Nearest(point, constrain);
            snapped = hit.HasValue;
            target.Visibility = snapped ? Visibility.Visible : Visibility.Hidden;
            if (snapped) {
                point = hit.Value;
                Canvas.SetLeft(target, point.X - target.Width / 2);
                Canvas.SetTop(target, point.Y - target.Height / 2);
            }
            if (drawing && LengthSnapping && (tool == Tool.Line || tool == Tool.Arrow))
                return edgeGuides.Match(start, point, snapped);
            edgeGuides.ClearFeedback();
            return point;
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            if (tool == Tool.Pen || (e.StylusDevice != null && e.StylusDevice.Inverted)) return;
            start = Guide(e.GetPosition(this), out snappedStart);
            if (tool == Tool.Line || tool == Tool.Arrow) edgeGuides.Prepare(Strokes, start);
            Focus(); rawPointer = start;
            drawing = CaptureMouse(); e.Handled = true;
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            rawPointer = e.GetPosition(this); UpdateGuide();
        }
        private void UpdateGuide()
        {
            bool snapped;
            Point end = Guide(rawPointer, out snapped);
            if (drawing) preview.Points = new PointCollection(PointsFor(end, snapped));
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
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
            if (!drawing) return;
            bool snapped;
            Point end = Guide(e.GetPosition(this), out snapped);
            if (end != start) {
                var points = new StylusPointCollection(PointsFor(end, snapped));
                var stroke = new Stroke(points, DefaultDrawingAttributes.Clone());
                stroke.AddPropertyData(toolTag, (int)tool);
                Strokes.Add(stroke);
            }
            CancelDrag(); e.Handled = true;
        }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            drawing = false; preview.Points.Clear();
            edgeGuides.ClearFeedback();
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            target.Visibility = Visibility.Hidden;
            edgeGuides.ClearFeedback();
        }
        private void CancelDrag()
        {
            if (drawing && IsMouseCaptured) ReleaseMouseCapture();
            drawing = false; preview.Points.Clear();
        }
        protected override void OnStrokeCollected(InkCanvasStrokeCollectedEventArgs e)
        {
            // InkCanvas has already inserted this stroke. Its own endpoints must not attract it.
            RebuildAnchors(e.Stroke);
            var points = e.Stroke.StylusPoints;
            foreach (int i in new[] { 0, points.Count - 1 }) {
                var point = points[i];
                var hit = Nearest(point.ToPoint());
                if (hit.HasValue) { point.X = hit.Value.X; point.Y = hit.Value.Y; points[i] = point; }
            }
            RebuildAnchors();
            base.OnStrokeCollected(e);
        }
        private IEnumerable<Point> PointsFor(Point end, bool snappedEnd)
        {
            if (tool == Tool.Ellipse) return EllipsePoints(end, snappedEnd);
            if (tool == Tool.Rectangle)
                return new[] { start, new Point(end.X, start.Y), end, new Point(start.X, end.Y), start };
            if (tool == Tool.Arrow && (end - start).Length > InkSettings.MinimumArrowLength) {
                Point left, right;
                Mark.ArrowWings(start, end, ShapeSettings.StrokeWidth, out left, out right);
                return new[] { start, end, left, end, right };
            }
            return new[] { start, end };
        }
        private IEnumerable<Point> EllipsePoints(Point end, bool snappedEnd)
        {
            // An ordinary drag defines two box corners. A snapped grip instead lies on the
            // ellipse itself, at the diagonal of its unit circle (1/sqrt(2) on each axis).
            Vector delta = end - start;
            double first = snappedStart ? 1 / Math.Sqrt(2) : 1;
            double last = snappedEnd ? 1 / Math.Sqrt(2) : 1;
            Vector radius = delta / (first + last);
            Point center = start + radius * first;
            if ((snappedStart || snappedEnd) && (delta.X == 0 || delta.Y == 0)) {
                center = start + delta / 2;
                radius = new Vector(delta.Length / 2, delta.Length / 2);
            }
            for (int i = 0; i <= ShapeSettings.EllipseSegments; i++) {
                double angle = 2 * Math.PI * (i % ShapeSettings.EllipseSegments) / ShapeSettings.EllipseSegments;
                yield return new Point(center.X + Math.Abs(radius.X) * Math.Cos(angle), center.Y + Math.Abs(radius.Y) * Math.Sin(angle));
            }
        }
    }
}
