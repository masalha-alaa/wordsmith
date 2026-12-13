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
        internal string Command { get { return "CustomShape/" + Id; } }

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
                    foreach (var stroke in VisibleStrokes(OpenDrawing())) {
                        var points = stroke.StylusPoints;
                        ctx.BeginFigure(points[0].ToPoint(), false, false);
                        for (int i = 1; i < points.Count; i++) ctx.LineTo(points[i].ToPoint(), true, false);
                        if (points.Count == 1) ctx.LineTo(points[0].ToPoint(), true, false);
                    }
                }
                path.Freeze();
                return outline = path;
            }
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
                    anchors = OpenDrawing().SelectMany(ShapeDrawingPad.Anchors).Where(frame.Contains).Distinct().ToArray();
                }
                return anchors;
            }
        }
        internal Point[] OpenConnectorEnds
        {
            get {
                if (openConnectorEnds != null) return openConnectorEnds;
                var drawing = OpenDrawing();
                var frame = new Rect(0, 0, ShapeSettings.PadSize, ShapeSettings.PadSize);
                var ends = new HashSet<Point>();
                foreach (var stroke in drawing) {
                    Tool kind = ShapeDrawingPad.StrokeTool(stroke);
                    if (kind != Tool.Line && kind != Tool.Arrow) continue;
                    foreach (Point end in ShapeDrawingPad.Anchors(stroke).Take(2)) {
                        // Probe the ink to catch ends joined anywhere along another stroke.
                        if (frame.Contains(end) && !drawing.Any(other => other != stroke && other.HitTest(end, 1)))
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
