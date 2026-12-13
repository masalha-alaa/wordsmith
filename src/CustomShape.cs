using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Media;

namespace Wordsmith
{
    public sealed class CustomShape
    {
        public string Id, Name;
        public byte[] Ink;
        private Geometry outline, fill, savedFill;
        private Point[] anchors, openConnectorEnds;
        private StrokeCollection drawing;
        private Dictionary<Stroke, Geometry> strokeOutlines;
        private Stroke[] connectorStrokes;
        internal string Command { get { return "CustomShape/" + Id; } }
        private StrokeCollection Drawing { get { return drawing ?? (drawing = OpenDrawing()); } }

        internal StrokeCollection OpenDrawing()
        {
            using (var stream = new MemoryStream(Ink, false)) return new StrokeCollection(stream);
        }
        internal static CustomShape Create(string id, string name, StrokeCollection strokes)
        {
            using (var stream = new MemoryStream()) {
                strokes.Save(stream);
                return new CustomShape { Id = id, Name = name.Trim(), Ink = stream.ToArray() };
            }
        }
        private static StrokeCollection VisibleStrokes(StrokeCollection drawing)
        {
            // Clip the stamp, keeping original editor strokes and snap points intact for the next edit.
            var frame = new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
            var visible = new StrokeCollection();
            foreach (var stroke in drawing) {
                if (stroke.StylusPoints.All(p => frame.Contains(p.ToPoint()))) visible.Add(stroke);
                else visible.Add(stroke.GetClipResult(frame));
            }
            return visible;
        }
        internal Geometry Outline
        {
            get {
                if (outline != null) return outline;
                var path = new StreamGeometry();
                using (var ctx = path.Open()) {
                    foreach (var stroke in VisibleStrokes(Drawing)) WriteStroke(ctx, stroke);
                }
                path.Freeze();
                return outline = path;
            }
        }
        private Stroke[] ConnectorStrokes
        {
            get {
                return connectorStrokes ?? (connectorStrokes = Drawing.Where(stroke => {
                    Tool kind = ShapeDrawingPad.StrokeTool(stroke);
                    return stroke.StylusPoints.Count >= 2 && (kind == Tool.Line || kind == Tool.Arrow);
                }).ToArray());
            }
        }
        internal bool TryShaftAt(Matrix stamp, Point midpoint, out Point start, out Point end)
        {
            Point? shaftStart = null, shaftEnd = null;
            foreach (var stroke in ConnectorStrokes) {
                var ends = ShapeDrawingPad.Anchors(stroke).ToArray();
                start = stamp.Transform(ends[0]); end = stamp.Transform(ends[1]);
                if (start == midpoint || end == midpoint) return false;
                if (stamp.Transform(ends[2]) == midpoint) {
                    shaftStart = start; shaftEnd = end;
                }
            }
            start = shaftStart.GetValueOrDefault(); end = shaftEnd.GetValueOrDefault();
            return shaftStart.HasValue;
        }
        internal Geometry StretchOutline(Matrix stamp, IReadOnlyDictionary<Point, CustomEnd> endpoints)
        {
            if (strokeOutlines == null) {
                strokeOutlines = new Dictionary<Stroke, Geometry>();
                foreach (var stroke in Drawing)
                    strokeOutlines.Add(stroke, StrokeOutline(stroke));
            }
            var result = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var stroke in Drawing) {
                Geometry stretched;
                if (TryStretchStroke(stroke, stamp, endpoints, out stretched)) result.Children.Add(stretched);
                else result.Children.Add(Place(strokeOutlines[stroke], stamp));
            }
            result.Freeze();
            return result;
        }
        private static Geometry StrokeOutline(Stroke stroke)
        {
            var path = new StreamGeometry();
            using (var ctx = path.Open()) {
                foreach (var visible in VisibleStrokes(new StrokeCollection { stroke })) WriteStroke(ctx, visible);
            }
            path.Freeze();
            return path;
        }
        private static void WriteStroke(StreamGeometryContext context, Stroke stroke)
        {
            var points = stroke.StylusPoints;
            context.BeginFigure(points[0].ToPoint(), false, false);
            for (int i = 1; i < points.Count; i++) context.LineTo(points[i].ToPoint(), true, false);
            if (points.Count == 1) context.LineTo(points[0].ToPoint(), true, false);
        }
        private static bool TryStretchStroke(Stroke stroke, Matrix stamp, IReadOnlyDictionary<Point, CustomEnd> endpoints, out Geometry geometry)
        {
            geometry = null;
            Tool kind = ShapeDrawingPad.StrokeTool(stroke);
            if (stroke.StylusPoints.Count < 2 || (kind != Tool.Line && kind != Tool.Arrow)) return false;
            var nominal = ShapeDrawingPad.Anchors(stroke).Take(2).ToArray();
            Point originalStart = stamp.Transform(nominal[0]), originalEnd = stamp.Transform(nominal[1]);
            CustomEnd first, last;
            Point start = endpoints.TryGetValue(originalStart, out first) ? first.Position : originalStart;
            Point end = endpoints.TryGetValue(originalEnd, out last) ? last.Position : originalEnd;
            if (start == originalStart && end == originalEnd) return false;
            var frame = new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
            bool tipVisible = frame.Contains(nominal[1]);
            if (!frame.Contains(nominal[0])) start = stamp.Transform(ClipShaftEnd(nominal[1], nominal[0], frame));
            if (!tipVisible) end = stamp.Transform(ClipShaftEnd(nominal[0], nominal[1], frame));
            var path = new StreamGeometry();
            using (var ctx = path.Open()) {
                ctx.BeginFigure(start, false, false);
                ctx.LineTo(end, true, false);
                if (kind == Tool.Arrow && tipVisible && (end - start).Length > stamp.M11 * InkSettings.MinimumArrowLength) {
                    Matrix editor = stamp;
                    editor.Invert();
                    Point left, right;
                    Mark.ArrowWings(editor.Transform(start), editor.Transform(end), ShapeSettings.StrokeWidth, out left, out right);
                    ctx.BeginFigure(stamp.Transform(left), false, false);
                    ctx.LineTo(end, true, false);
                    ctx.LineTo(stamp.Transform(right), true, false);
                }
            }
            path.Freeze();
            geometry = path;
            return true;
        }
        private static Point ClipShaftEnd(Point inside, Point outside, Rect frame)
        {
            Vector direction = outside - inside;
            double t = 1;
            if (outside.X < frame.Left) t = Math.Min(t, (frame.Left - inside.X) / direction.X);
            if (outside.X > frame.Right) t = Math.Min(t, (frame.Right - inside.X) / direction.X);
            if (outside.Y < frame.Top) t = Math.Min(t, (frame.Top - inside.Y) / direction.Y);
            if (outside.Y > frame.Bottom) t = Math.Min(t, (frame.Bottom - inside.Y) / direction.Y);
            return inside + direction * t;
        }
        internal static Geometry Place(Geometry outline, Point start, Point end)
        {
            return Place(outline, Placement(outline, start, end));
        }
        internal Geometry FillRegion(bool includeUnmarked)
        {
            if (includeUnmarked) return fill ?? (fill = BuildFill(true));
            return savedFill ?? (savedFill = BuildFill(false));
        }
        private Geometry BuildFill(bool includeUnmarked)
        {
            // The fill follows the original contour, even when clipping breaks its outline into open strokes.
            var frame = new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
            Geometry region = Geometry.Empty;
            foreach (var stroke in OpenDrawing()) {
                if (!includeUnmarked && !ShapeFill.IsMarked(stroke)) continue;
                var part = ShapeFill.Region(stroke);
                if (part.IsEmpty()) continue;
                if (!frame.Contains(part.Bounds))
                    part = Geometry.Combine(part, new RectangleGeometry(frame), GeometryCombineMode.Intersect, null);
                if (part.GetArea() > 0)
                    region = region.IsEmpty() ? part : Geometry.Combine(region, part, GeometryCombineMode.Union, null);
            }
            region.Freeze();
            return region;
        }
        internal static Geometry Place(Geometry geometry, Matrix? placement)
        {
            if (!placement.HasValue || geometry.IsEmpty()) return Geometry.Empty;
            var placed = new GeometryGroup { Transform = new MatrixTransform(placement.Value) };
            placed.Children.Add(geometry);
            placed.Freeze();
            return placed;
        }
        internal Point[] Anchors
        {
            get {
                if (anchors == null) {
                    var frame = new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
                    anchors = Drawing.SelectMany(ShapeDrawingPad.Anchors).Where(frame.Contains).Distinct().ToArray();
                }
                return anchors;
            }
        }
        internal Point[] OpenConnectorEnds
        {
            get {
                if (openConnectorEnds != null) return openConnectorEnds;
                var frame = new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
                var ends = new HashSet<Point>();
                foreach (var stroke in ConnectorStrokes) {
                    foreach (Point end in ShapeDrawingPad.Anchors(stroke).Take(2)) {
                        // Probe the ink to catch ends joined anywhere along another stroke.
                        if (frame.Contains(end) && !Drawing.Any(other => other != stroke && other.HitTest(end, 1)))
                            ends.Add(end);
                    }
                }
                return openConnectorEnds = ends.ToArray();
            }
        }
        internal static Matrix? Placement(Geometry outline, Point start, Point end)
        {
            var bounds = outline.Bounds;
            var span = Math.Max(bounds.Width, bounds.Height);
            var size = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y));
            if (bounds.IsEmpty || span <= 0 || size <= 0) return null;
            double scale = size / span;
            Point anchor = new Point(end.X < start.X ? bounds.Right : bounds.Left,
                end.Y < start.Y ? bounds.Bottom : bounds.Top);
            return new Matrix(scale, 0, 0, scale,
                start.X - anchor.X * scale, start.Y - anchor.Y * scale);
        }
        internal bool Valid()
        {
            Guid id;
            if (!Guid.TryParseExact(Id, "N", out id) || string.IsNullOrWhiteSpace(Name) || Name.Length > ShapeSettings.NameLength ||
                Ink == null || Ink.Length == 0 || Ink.Length > ShapeSettings.MaxPoints * 64) return false;
            try {
                var strokes = OpenDrawing();
                return strokes.Count <= ShapeSettings.MaxStrokes && strokes.Sum(s => s.StylusPoints.Count) <= ShapeSettings.MaxPoints &&
                    !Outline.Bounds.IsEmpty && Math.Max(Outline.Bounds.Width, Outline.Bounds.Height) > 0;
            } catch (ArgumentException) { return false; }
              catch (IOException) { return false; }
        }
    }
}
