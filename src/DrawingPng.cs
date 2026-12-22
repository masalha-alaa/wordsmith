using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Wordsmith
{
    internal static class DrawingPng
    {
        // A standard PNG text entry keeps the preview readable in ordinary image viewers.
        private const string Query = "/tEXt/{str=Wordsmith}";
        private const int MaxReadableVersion = 6;
        private const int MaxBytes = 32 * 1024 * 1024;
        private const int MaxMarks = 50000;

        internal static PngBitmapEncoder Encode(BitmapSource image, BitmapMetadata metadata = null)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image, null, metadata, null));
            return encoder;
        }

        internal static PngBitmapEncoder Export(InkDocument document, double now, int width, int height)
        {
            var marks = document.Marks.Where(mark => mark.Alpha(now) > 0).ToList();
            if (marks.Count == 0) return null;
            if (marks.Count > MaxMarks) throw new InvalidDataException("This drawing is too large to export.");

            // Snapshot the ink and its preview at the same instant, before the save dialog opens.
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) document.Draw(dc, now);
            var image = new RenderTargetBitmap(width, height, WindowsApi.DipsPerInch, WindowsApi.DipsPerInch, PixelFormats.Pbgra32);
            image.Render(visual);
            image.Freeze();
            var metadata = new BitmapMetadata("png");
            using (var data = new MemoryStream()) {
                using (var writer = new BinaryWriter(data, System.Text.Encoding.UTF8, true)) {
                    // Keep drawings without text readable in earlier builds.
                    int version = marks.Any(m => m.Rich != null) ? 6 :
                        marks.Any(m => m.Tool == Tool.Text && !m.Style.Equation && !m.LiteralDollars &&
                        InlineMath.HasMarkup(m.Caption)) ? 5 :
                        marks.Any(m => m.Tool == Tool.Text && m.Style.Equation) ? 4 :
                        marks.Any(m => m.Tool == Tool.Text) ? 2 : 1;
                    writer.Write(version);
                    writer.Write(document.NextStepNumber);
                    // Store only templates used on this canvas, once per distinct stamp design.
                    var shapes = marks.Where(m => m.Tool == Tool.Custom).Select(m => m.ShapeTemplate).Distinct().ToList();
                    writer.Write(shapes.Count);
                    foreach (var shape in shapes) {
                        writer.Write(shape.Ink.Length);
                        writer.Write(shape.Ink);
                    }
                    var ids = new Dictionary<object, int>();
                    Func<object, int> id = key => {
                        if (key == null) return 0;
                        int value;
                        if (!ids.TryGetValue(key, out value)) ids.Add(key, value = ids.Count + 1);
                        return value;
                    };
                    writer.Write(marks.Count);
                    foreach (var mark in marks) {
                        mark.WriteDrawing(writer, shapes, id, now, version);
                        if (data.Length > MaxBytes) throw new InvalidDataException("This drawing is too large to export.");
                    }
                }
                using (var packed = new MemoryStream()) {
                    using (var gzip = new GZipStream(packed, CompressionMode.Compress, true)) data.WriteTo(gzip);
                    metadata.SetQuery(Query, Convert.ToBase64String(packed.ToArray()));
                }
            }
            return Encode(image, metadata);
        }

        internal static InkDocument Read(Stream stream, int width, int height)
        {
            try {
                // Only read metadata. The PNG pixels are never used as a replacement for missing ink.
                var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                var metadata = frame.Metadata as BitmapMetadata;
                var entry = metadata == null ? null : metadata.GetQuery(Query) as string;
                if (entry == null) return null;
                if (entry.Length > MaxBytes * 2) throw new InvalidDataException();
                double scale = Math.Min(1, Math.Min((double)width / frame.PixelWidth, (double)height / frame.PixelHeight));
                using (var packed = new MemoryStream(Convert.FromBase64String(entry)))
                using (var gzip = new GZipStream(packed, CompressionMode.Decompress))
                using (var data = new MemoryStream()) {
                    var buffer = new byte[8192];
                    int count;
                    while ((count = gzip.Read(buffer, 0, buffer.Length)) > 0) {
                        if (data.Length + count > MaxBytes) throw new InvalidDataException();
                        data.Write(buffer, 0, count);
                    }
                    data.Position = 0;
                    using (var reader = new BinaryReader(data)) return ReadDrawing(reader, scale);
                }
            } catch (Exception e) {
                throw new InvalidDataException(CaptureSettings.InvalidDrawing, e);
            }
        }

        private static InkDocument ReadDrawing(BinaryReader reader, double scale)
        {
            int version = reader.ReadInt32();
            if (version < 1 || version > MaxReadableVersion) throw new InvalidDataException();
            var drawing = new InkDocument();
            drawing.SetNextStepNumber(reader.ReadInt32());
            int shapeCount = reader.ReadInt32();
            if (shapeCount < 0 || shapeCount > MaxMarks) throw new InvalidDataException();
            var shapes = new List<CustomShape>();
            for (int i = 0; i < shapeCount; i++) {
                int size = reader.ReadInt32();
                if (size <= 0 || size > ShapeSettings.MaxPoints * 64) throw new InvalidDataException();
                var shape = new CustomShape { Id = Guid.NewGuid().ToString("N"), Name = "Imported", Ink = reader.ReadBytes(size) };
                if (!shape.Valid()) throw new InvalidDataException();
                shapes.Add(shape);
            }
            // Rebuild shared identities locally, without referring to the current canvas or shape library.
            var ids = new Dictionary<int, object>();
            Func<int, object> resolve = key => {
                if (key == 0) return null;
                object value;
                if (!ids.TryGetValue(key, out value)) ids.Add(key, value = new object());
                return value;
            };
            int count = reader.ReadInt32();
            if (count < 1 || count > MaxMarks) throw new InvalidDataException();
            var fit = Matrix.Identity;
            fit.Scale(scale, scale);
            for (int i = 0; i < count; i++) {
                var mark = Mark.ReadDrawing(reader, shapes, resolve, version);
                drawing.Marks.Add(fit.IsIdentity ? mark : mark.Transformed(fit));
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException();
            return drawing;
        }
    }

    internal sealed partial class Mark
    {
        private const int MaxGroupDepth = 50000;

        private static double Coordinate(double value)
        {
            if (double.IsNaN(value) || Math.Abs(value) > 1000000)
                throw new InvalidDataException("This drawing exceeds the coordinate range for editable PNGs.");
            return value;
        }

        // Save original coordinates and the separate placement so text and connectors stay editable.
        internal void WriteDrawing(BinaryWriter writer, List<CustomShape> shapes, Func<object, int> id, double now, int version)
        {
            var transform = Placement;
            if (!transform.HasInverse || groups.Length > MaxGroupDepth)
                throw new InvalidDataException("This drawing exceeds the limits for editable PNGs.");
            writer.Write((byte)Tool);
            writer.Write(Width);
            WriteColor(writer, Color, Alpha(now));
            writer.Write(FillColor.HasValue);
            if (FillColor.HasValue) WriteColor(writer, FillColor.Value, Alpha(now));
            writer.Write(points.Count);
            foreach (var point in points) { writer.Write(Coordinate(point.X)); writer.Write(Coordinate(point.Y)); }
            writer.Write(Coordinate(transform.M11)); writer.Write(Coordinate(transform.M12));
            writer.Write(Coordinate(transform.M21)); writer.Write(Coordinate(transform.M22));
            writer.Write(Coordinate(transform.OffsetX)); writer.Write(Coordinate(transform.OffsetY));
            writer.Write(eraseClip == null ? "" : PathGeometry.CreateFromGeometry(eraseClip).ToString(CultureInfo.InvariantCulture));
            writer.Write(groups.Length);
            foreach (var group in groups) writer.Write(id(group));
            if (IsAttachmentTarget) writer.Write(id(attachmentId));
            if (IsConnector) {
                writer.Write(id(StartAttachment.Target)); writer.Write(id(StartAttachment.Joint));
                writer.Write(id(EndAttachment.Target)); writer.Write(id(EndAttachment.Joint));
            }
            if (Tool == Tool.Text) {
                writer.Write(Caption);
                writer.Write(Style.Font ?? "");
                writer.Write(Style.Bold); writer.Write(Style.Italic);
                writer.Write(Style.Underline); writer.Write(Style.Strike);
                writer.Write((byte)Style.Alignment); writer.Write((byte)Style.Direction);
                writer.Write((byte)Style.List); writer.Write(Style.Highlight);
                WriteColor(writer, Style.Background, Alpha(now));
                writer.Write(Coordinate(WrapWidth));
                if (version >= 4) writer.Write(Style.Equation);
                if (version >= 5) writer.Write(LiteralDollars);
                if (version >= 6) {
                    writer.Write(Rich != null);
                    if (Rich != null) Rich.Write(writer, Alpha(now));
                }
            }
            if (Tool == Tool.NumberSteps) writer.Write(StepNumber);
            if (Tool == Tool.Custom) {
                writer.Write(shapes.IndexOf(ShapeTemplate));
                writer.Write(FillColor.HasValue && customFill == ShapeTemplate.FillRegion(true));
            }
        }

        internal static void WriteColor(BinaryWriter writer, Color color, double alpha)
        {
            // Restored ink keeps its visible opacity without resuming a session's fade timer.
            writer.Write((byte)Math.Round(color.A * alpha));
            writer.Write(color.R); writer.Write(color.G); writer.Write(color.B);
        }
        internal static Color ReadColor(BinaryReader reader)
        {
            return Color.FromArgb(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
        }
        internal static Mark ReadDrawing(BinaryReader reader, List<CustomShape> shapes, Func<int, object> resolve, int version)
        {
            var mark = new Mark { Tool = (Tool)reader.ReadByte(), Width = reader.ReadDouble(), Color = ReadColor(reader) };
            if (!(mark.Width > 0 && mark.Width <= InkSettings.MaximumWidth * InkSettings.MarkerWidthFactor) ||
                (!mark.IsConnector && !mark.IsAttachmentTarget && mark.Tool != Tool.Pen && mark.Tool != Tool.Marker &&
                mark.Tool != Tool.Text && mark.Tool != Tool.NumberSteps)) throw new InvalidDataException();
            if (reader.ReadBoolean()) {
                if (!mark.IsAttachmentTarget || mark.Tool == Tool.Text) throw new InvalidDataException();
                mark.FillColor = ReadColor(reader);
            }
            int count = reader.ReadInt32();
            if (count < 1 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / (2 * sizeof(double)) ||
                (count > 2 && mark.Tool != Tool.Pen && mark.Tool != Tool.Marker))
                throw new InvalidDataException();
            for (int i = 0; i < count; i++) mark.points.Add(new Point(Coordinate(reader.ReadDouble()), Coordinate(reader.ReadDouble())));
            var transform = new Matrix(Coordinate(reader.ReadDouble()), Coordinate(reader.ReadDouble()), Coordinate(reader.ReadDouble()),
                Coordinate(reader.ReadDouble()), Coordinate(reader.ReadDouble()), Coordinate(reader.ReadDouble()));
            if (!transform.HasInverse) throw new InvalidDataException();
            mark.placement = new MatrixTransform(transform);
            mark.placement.Freeze();
            string clip = reader.ReadString();
            if (clip.Length != 0) {
                mark.eraseClip = Geometry.Parse(clip);
                mark.eraseClip.Freeze();
            }
            int depth = reader.ReadInt32();
            if (depth < 0 || depth > MaxGroupDepth) throw new InvalidDataException();
            mark.groups = new object[depth];
            for (int i = 0; i < depth; i++) mark.groups[i] = resolve(reader.ReadInt32());
            if (mark.IsAttachmentTarget && (mark.Tool != Tool.Text || version >= 2)) mark.attachmentId = resolve(reader.ReadInt32());
            if (mark.IsConnector) {
                mark.StartAttachment = new EndpointAttachment(resolve(reader.ReadInt32()), resolve(reader.ReadInt32()));
                mark.EndAttachment = new EndpointAttachment(resolve(reader.ReadInt32()), resolve(reader.ReadInt32()));
            }
            if (mark.Tool == Tool.Text) {
                mark.Caption = reader.ReadString();
                if (version >= 2) {
                    var font = reader.ReadString();
                    mark.Style = new AnnotationStyle {
                        Font = font.Length == 0 ? null : font,
                        Bold = reader.ReadBoolean(), Italic = reader.ReadBoolean(),
                        Underline = reader.ReadBoolean(), Strike = reader.ReadBoolean(),
                        Alignment = (TextAlignment)reader.ReadByte(), Direction = (ParagraphDirection)reader.ReadByte(),
                        List = (ParagraphList)reader.ReadByte(), Highlight = reader.ReadBoolean(), Background = ReadColor(reader)
                    };
                    mark.WrapWidth = Coordinate(reader.ReadDouble());
                    if (version >= 4) mark.Style.Equation = reader.ReadBoolean();
                    if (version == 3) ReadColor(reader); // Discard the former pre-highlight background.
                    if (mark.WrapWidth < 0 || mark.Style.Alignment > TextAlignment.Center ||
                        mark.Style.Direction > ParagraphDirection.Rtl || mark.Style.List > ParagraphList.Numbers)
                        throw new InvalidDataException();
                } else mark.Style.Direction = ParagraphDirection.Ltr;
                // Earlier builds displayed dollar signs verbatim, even around valid TeX.
                mark.LiteralDollars = version >= 5 ? reader.ReadBoolean() :
                    !mark.Style.Equation && InlineMath.HasMarkup(mark.Caption);
                if (version >= 6 && reader.ReadBoolean()) {
                    mark.Rich = RichCaption.Read(reader, mark.Caption);
                    mark.Style.Script = mark.Rich.At(0).Style.Script;
                }
            }
            if (mark.Tool == Tool.NumberSteps) {
                mark.StepNumber = reader.ReadInt32();
                if (mark.StepNumber < 0 || mark.StepNumber > InkDocument.MaximumStepNumber) throw new InvalidDataException();
            }
            if (mark.Tool == Tool.Custom) {
                mark.ShapeTemplate = shapes[reader.ReadInt32()];
                mark.CustomOutline = mark.ShapeTemplate.Outline;
                bool includeUnmarked = reader.ReadBoolean();
                if (mark.FillColor.HasValue) mark.customFill = mark.ShapeTemplate.FillRegion(includeUnmarked);
            }
            return mark;
        }
    }
}
