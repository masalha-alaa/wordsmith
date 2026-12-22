using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class InkSelection
    {
        private enum Gesture { None, Marquee, Move, Resize, Rotate, ConnectorEnd }
        private readonly InkDocument document;
        private HashSet<Mark> selected = new HashSet<Mark>();
        private Mark[] copied = new Mark[0];
        private double copiedAngle;
        private SelectionFrame frame, preview, adjustedFrame;
        private Dictionary<Mark, Mark> adjustments;
        private readonly HashSet<Mark> attachmentGuideTargets = new HashSet<Mark>();
        private ShapeAlignment columnAlignment, rowAlignment;
        private Rect alignedBounds = Rect.Empty;
        private bool followAttachments;
        private int connectorEnd;
        private int handle;
        private bool rotationBelow;
        internal Size Viewport { get; set; }
        internal bool SnapAttachments { get; set; }
        private Gesture gesture;
        private Mark clickTarget;
        private Point start, current;
        private static readonly Pen Border = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };

        internal InkSelection(InkDocument document) { this.document = document; }
        internal bool Active { get { return gesture != Gesture.None; } }
        internal bool Moving { get { return gesture == Gesture.Move; } }
        internal bool HasSelection { get { return selected.Count != 0; } }
        internal bool HasMultipleMarks { get { return selected.Count > 1; } }
        internal void Clear() { selected.Clear(); frame = null; CancelGesture(); }
        internal void CancelGesture()
        {
            gesture = Gesture.None; clickTarget = null; preview = null; adjustedFrame = null; adjustments = null;
            attachmentGuideTargets.Clear();
            alignedBounds = Rect.Empty;
        }
        internal bool Prune()
        {
            int previousCount = selected.Count;
            selected.IntersectWith(document.Marks);
            bool removed = selected.Count != previousCount;
            ExpandGroups();
            if (clickTarget != null && !document.Marks.Contains(clickTarget)) clickTarget = null;
            if (!removed && selected.Count == previousCount) return false;
            CancelGesture();
            Reframe(); return true;
        }

        private void Reframe()
        {
            frame = SelectionFrame.Around(selected, selected.Count == 1 ? selected.First().Angle : 0);
        }
        internal Cursor CursorAt(Point point)
        {
            if (frame == null) return Cursors.Arrow;
            if (gesture == Gesture.Resize || gesture == Gesture.Rotate) return frame.CursorFor(handle);
            if (gesture == Gesture.ConnectorEnd || (!Active && ConnectorEndAt(point) >= 0)) return Cursors.Cross;
            if (Active) return Cursors.Arrow;
            return frame.CursorFor(frame.HitHandle(point, Viewport));
        }
        internal bool Contains(Point point) { return frame != null && frame.Contains(point); }
        internal Rect Bounds { get { return frame == null ? Rect.Empty : frame.Bounds; } }
        internal string LayerLabel
        {
            get {
                if (selected.Count != 1) return selected.Count + " layers selected";
                int layer = document.Marks.IndexOf(selected.First()) + 1;
                return "Layer " + layer + " of " + document.Marks.Count;
            }
        }
        internal Mark SelectedText
        {
            get {
                if (selected.Count != 1) return null;
                var mark = selected.First();
                return mark.Tool == Tool.Text ? mark : null;
            }
        }
        internal void SelectMark(Mark mark)
        {
            selected.Clear();
            if (mark != null) selected.Add(mark);
            ExpandGroups();
            Reframe();
        }
        internal void SelectAll()
        {
            selected = new HashSet<Mark>(document.Marks);
            Reframe();
        }
        private void ExpandGroups()
        {
            var groups = new HashSet<object>(selected.Select(mark => mark.GroupId).Where(group => group != null));
            if (groups.Count != 0) selected.UnionWith(document.Marks.Where(mark => groups.Contains(mark.GroupId)));
        }
        internal Mark HitAt(Point point)
        {
            var probe = new EllipseGeometry(point, InkSettings.SelectionHitRadius, InkSettings.SelectionHitRadius);
            Mark fallback = null;
            for (int i = document.Marks.Count - 1; i >= 0; i--) {
                var mark = document.Marks[i];
                var hit = mark.HitTest(point, probe);
                if (hit == SelectionHit.Ink) return mark;
                if (hit == SelectionHit.EmptyInterior && fallback == null) fallback = mark;
            }
            return fallback;
        }
        internal bool CanPaste { get { return copied.Length != 0; } }
        internal bool CanUngroup
        {
            get {
                if (!HasMultipleMarks) return false;
                var group = selected.First().GroupId;
                return group != null && selected.All(mark => mark.GroupId == group);
            }
        }
        internal void Group() { selected = document.GroupSelected(selected); }
        internal void Ungroup()
        {
            document.UngroupSelected(selected);
            Clear();
        }
        internal bool CanMoveLayer(bool forward) { return document.CanMoveLayer(selected, forward); }
        internal void MoveLayer(bool forward) { document.MoveLayer(selected, forward); }
        internal void Recolor(Color color) { selected = document.RecolorSelected(selected, color); }
        internal HashSet<Mark> FillTargets()
        {
            return selected.Any(mark => mark.CanFill) ? new HashSet<Mark>(selected) : null;
        }
        internal void Fill(HashSet<Mark> targets, Color? color)
        {
            var updated = document.FillSelected(targets, color);
            if (!selected.Overlaps(targets)) return;
            selected = updated;
            Reframe();
        }
        internal void Delete()
        {
            document.DeleteSelected(selected);
            Clear();
        }
        internal void Copy()
        {
            // Completed marks are replaced on edit, so these references keep the copied drawing intact.
            if (frame == null) return;
            copied = document.Marks.Where(selected.Contains).ToArray();
            copiedAngle = frame.Angle;
        }
        internal void Duplicate(double now)
        {
            if (frame == null) return;
            selected = document.AddCopies(document.Marks.Where(selected.Contains), InkSettings.DuplicateOffset, now);
            frame = frame.Moved(InkSettings.DuplicateOffset);
        }
        internal void Paste(Point point, double now)
        {
            if (!CanPaste) return;
            var bounds = Rect.Empty;
            foreach (var mark in copied) bounds.Union(mark.VisibleBounds);
            selected = document.AddCopies(copied, point - bounds.TopLeft, now);
            frame = SelectionFrame.Around(selected, copiedAngle);
        }
        internal void Begin(Point point)
        {
            Prune();
            start = current = point;
            connectorEnd = ConnectorEndAt(point);
            if (connectorEnd >= 0) { gesture = Gesture.ConnectorEnd; return; }
            followAttachments = document.Marks.Any(mark => mark.HasAttachments);
            handle = frame == null ? SelectionFrame.NoHandle : frame.HitHandle(point, Viewport);
            if (handle != SelectionFrame.NoHandle) {
                gesture = handle == SelectionFrame.RotationHandle ? Gesture.Rotate : Gesture.Resize;
                rotationBelow = frame.RotationBelow(Viewport);
                return;
            }
            var hit = HitAt(point);
            if (Contains(point)) {
                // A drag moves the selection. A plain click can still pick another overlapping mark.
                clickTarget = hit;
                gesture = Gesture.Move;
            } else if (hit != null) {
                SelectMark(hit);
                gesture = Gesture.Move;
            } else {
                selected.Clear(); frame = null; gesture = Gesture.Marquee;
            }
        }
        private int ConnectorEndAt(Point point)
        {
            if (!SnapAttachments || selected.Count != 1) return -1;
            var mark = selected.First();
            if (!mark.IsConnector) return -1;
            double first = (mark.Endpoint(0) - point).LengthSquared, last = (mark.Endpoint(1) - point).LengthSquared;
            if (first <= last && first <= 36) return 0;
            return last <= 36 ? 1 : -1;
        }
        private void UpdateConnectorEnd(Point point, bool shift, double now)
        {
            var mark = selected.First();
            var other = mark.Endpoint(1 - connectorEnd);
            var end = ShapeDrag.Endpoint(mark.Tool, other, mark.Endpoint(connectorEnd) + (point - start), shift);
            var hit = ShapeAttachments.FindAnchor(document.Marks, end, now, other, shift, excluded: mark);
            adjustments = new Dictionary<Mark, Mark>();
            var attachment = default(EndpointAttachment);
            if (hit.HasValue) {
                end = hit.Value.Position;
                attachment = ShapeAttachments.AttachTo(hit.Value, adjustments);
                attachmentGuideTargets.Add(hit.Value.Mark);
            }
            var updated = mark.WithEndpoint(connectorEnd, end, attachment);
            adjustments[mark] = updated;
            adjustedFrame = SelectionFrame.Around(new[] { updated }, frame.Angle);
        }
        internal void Update(Point point, bool shift, bool align, double now)
        {
            current = point;
            attachmentGuideTargets.Clear(); adjustments = null; adjustedFrame = null;
            alignedBounds = Rect.Empty;
            if (gesture == Gesture.Marquee) {
                var region = new Rect(start, current);
                selected.Clear();
                foreach (var mark in document.Marks)
                    if (region.Contains(mark.VisibleBounds)) selected.Add(mark);
                ExpandGroups();
                Reframe();
            } else if (point == start) preview = null;
            else if (gesture == Gesture.Move) preview = frame.Moved(point - start);
            else if (gesture == Gesture.Resize) preview = frame.Resized(handle, point - start, shift);
            else if (gesture == Gesture.Rotate) preview = frame.Rotated(start, point, shift);
            else if (gesture == Gesture.ConnectorEnd) UpdateConnectorEnd(point, shift, now);
            bool snap = SnapAttachments && Moving && selected.Count == 1;
            UpdateAttachments(snap, now);
            if (align && Moving && preview != null && attachmentGuideTargets.Count == 0 &&
                !SelectedInkAdjusted && selected.All(CanAlign))
                AlignMove(point - start, now);
        }
        private static bool CanAlign(Mark mark)
        {
            return mark.Tool == Tool.Text || mark.Tool == Tool.NumberSteps || Studio.IsShapeTool(mark.Tool);
        }
        private bool SelectedInkAdjusted { get { return adjustments != null && selected.Any(adjustments.ContainsKey); } }
        private void UpdateAttachments(bool snap, double now)
        {
            if (preview == null || (!followAttachments && !snap)) return;
            Matrix change = frame.TransformTo(preview);
            adjustments = ShapeAttachments.Transform(document.Marks, selected, change, followAttachments, snap, now, attachmentGuideTargets);
            if (SelectedInkAdjusted) {
                adjustedFrame = SelectionFrame.Around(selected.Select(mark => {
                    Mark updated;
                    return adjustments.TryGetValue(mark, out updated) ? updated : mark.Transformed(change);
                }), preview.Angle);
            }
        }
        private void AlignMove(Vector drag, double now)
        {
            Rect bounds = Rect.Empty;
            foreach (var mark in selected) bounds.Union(mark.VisibleBounds);
            if (bounds.IsEmpty) return;
            bounds.Offset(drag);
            columnAlignment = new ShapeAlignment(); rowAlignment = new ShapeAlignment();
            foreach (var mark in document.Marks) {
                if (selected.Contains(mark) || !CanAlign(mark) || mark.Alpha(now) <= 0) continue;
                if (adjustments != null && adjustments.ContainsKey(mark)) continue;
                Rect target = mark.VisibleBounds;
                if (target.IsEmpty) continue;
                columnAlignment.Consider(bounds.Left, bounds.Right, target, true, includeCenter: true);
                rowAlignment.Consider(bounds.Top, bounds.Bottom, target, false, includeCenter: true);
            }
            var correction = new Vector(columnAlignment.Offset, rowAlignment.Offset);
            if (correction != new Vector()) {
                preview = frame.Moved(drag + correction);
                // Only the raw drag can form new connections. Existing connections follow the aligned move.
                UpdateAttachments(false, now);
                bounds.Offset(correction);
            }
            if (!SelectedInkAdjusted) alignedBounds = bounds;
        }
        internal void Complete(Point point, bool shift, bool align, double now)
        {
            Update(point, shift, align, now);
            if (preview != null || adjustments != null) {
                Matrix change = preview == null ? Matrix.Identity : frame.TransformTo(preview);
                selected = document.TransformSelected(selected, change, adjustments, gesture == Gesture.ConnectorEnd);
                frame = adjustedFrame ?? preview ?? frame;
            } else if (gesture == Gesture.Move && clickTarget != null && !selected.Contains(clickTarget)) {
                SelectMark(clickTarget);
            }
            CancelGesture();
        }
        internal void Draw(DrawingContext dc, double now, InkColorPreview colors = null)
        {
            if (preview == null && adjustments == null && (colors == null || colors.FillOnly))
                document.Draw(dc, now, colors: colors);
            else {
                var transform = preview == null ? null : new MatrixTransform(frame.TransformTo(preview));
                foreach (var mark in document.Marks) {
                    Mark adjusted;
                    if (adjustments != null && adjustments.TryGetValue(mark, out adjusted)) {
                        adjusted.Draw(dc, now);
                        continue;
                    }
                    bool isSelected = (transform != null || colors != null) && selected.Contains(mark);
                    bool moving = transform != null && isSelected;
                    if (moving) dc.PushTransform(transform);
                    (colors == null ? mark : colors.ForDrawing(mark, isSelected)).Draw(dc, now);
                    if (moving) dc.Pop();
                }
            }
            var display = adjustedFrame ?? preview ?? frame;
            if (display != null) display.Draw(dc, gesture == Gesture.Rotate ? rotationBelow : display.RotationBelow(Viewport));
            if (!alignedBounds.IsEmpty) {
                columnAlignment.Draw(dc, alignedBounds, true);
                rowAlignment.Draw(dc, alignedBounds, false);
            }
            if (gesture == Gesture.Marquee)
                dc.DrawRectangle(ThemeColors.SelectionFill, Border, new Rect(start, current));
            if (SnapAttachments && !Active && selected.Count == 1 && selected.First().IsConnector) {
                var connector = selected.First();
                ShapeAttachments.DrawAnchor(dc, connector.Endpoint(0));
                ShapeAttachments.DrawAnchor(dc, connector.Endpoint(1));
            }
            foreach (var target in attachmentGuideTargets) {
                Mark adjusted;
                if (target.Alpha(now) > 0)
                    ShapeAttachments.DrawAnchors(dc, adjustments != null && adjustments.TryGetValue(target, out adjusted) ? adjusted : target);
            }
        }
    }
}
