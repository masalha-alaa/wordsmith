using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class InkSelection
    {
        private enum Gesture { None, Marquee, Move }
        private readonly InkDocument document;
        private HashSet<Mark> selected = new HashSet<Mark>();
        private Mark[] copied = new Mark[0];
        private Gesture gesture;
        private Mark clickTarget;
        private Point start, current;
        private static readonly Pen Border = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };

        internal InkSelection(InkDocument document) { this.document = document; }
        internal bool Active { get { return gesture != Gesture.None; } }
        internal bool HasSelection { get { return selected.Count != 0; } }
        internal void Clear() { selected.Clear(); CancelGesture(); }
        internal void CancelGesture() { gesture = Gesture.None; clickTarget = null; }
        internal bool Prune()
        {
            int previousCount = selected.Count;
            selected.IntersectWith(document.Marks);
            if (clickTarget != null && !document.Marks.Contains(clickTarget)) clickTarget = null;
            return selected.Count != previousCount;
        }

        private static Rect Bounds(IEnumerable<Mark> marks)
        {
            var bounds = Rect.Empty;
            foreach (var mark in marks) bounds.Union(mark.VisibleBounds);
            return bounds;
        }
        private Rect HighlightBounds()
        {
            var bounds = Bounds(selected);
            if (!bounds.IsEmpty) bounds.Inflate(InkSettings.SelectionPadding, InkSettings.SelectionPadding);
            return bounds;
        }
        internal bool Contains(Point point) { return HighlightBounds().Contains(point); }
        internal bool CanPaste { get { return copied.Length != 0; } }
        internal void Copy()
        {
            // Completed marks are replaced on edit, so these references keep the copied drawing intact.
            if (HasSelection) copied = document.Marks.Where(selected.Contains).ToArray();
        }
        internal void Duplicate(double now)
        {
            selected = document.AddCopies(document.Marks.Where(selected.Contains), InkSettings.DuplicateOffset, now);
        }
        internal void Paste(Point point, double now)
        {
            if (CanPaste) selected = document.AddCopies(copied, point - Bounds(copied).TopLeft, now);
        }
        internal void Begin(Point point)
        {
            start = current = point;
            var probe = new EllipseGeometry(point, InkSettings.SelectionHitRadius, InkSettings.SelectionHitRadius);
            var hit = document.Marks.FindLast(mark => mark.HitTest(point, probe));
            if (Contains(point)) {
                // A drag moves the selection. A plain click can still pick another overlapping mark.
                clickTarget = hit;
                gesture = Gesture.Move;
            } else if (hit != null) {
                selected.Clear(); selected.Add(hit);
                gesture = Gesture.Move;
            } else {
                selected.Clear(); gesture = Gesture.Marquee;
            }
        }
        internal void Update(Point point)
        {
            current = point;
            if (gesture != Gesture.Marquee) return;
            var region = new Rect(start, current);
            selected.Clear();
            foreach (var mark in document.Marks)
                if (region.Contains(mark.VisibleBounds)) selected.Add(mark);
        }
        internal void Complete(Point point)
        {
            Update(point);
            if (gesture == Gesture.Move && current != start)
                selected = document.MoveSelected(selected, current - start);
            else if (gesture == Gesture.Move && clickTarget != null && !selected.Contains(clickTarget)) {
                selected.Clear(); selected.Add(clickTarget);
            }
            CancelGesture();
        }
        internal void Draw(DrawingContext dc, double now)
        {
            Vector delta = gesture == Gesture.Move ? current - start : new Vector();
            if (delta.LengthSquared == 0) document.Draw(dc, now);
            else {
                var translation = new TranslateTransform(delta.X, delta.Y);
                foreach (var mark in document.Marks) {
                    bool moving = selected.Contains(mark);
                    if (moving) dc.PushTransform(translation);
                    mark.Draw(dc, now);
                    if (moving) dc.Pop();
                }
            }
            var bounds = HighlightBounds();
            if (!bounds.IsEmpty) {
                bounds.Offset(delta);
                dc.DrawRectangle(null, Border, bounds);
            }
            if (gesture == Gesture.Marquee)
                dc.DrawRectangle(ThemeColors.SelectionFill, Border, new Rect(start, current));
        }
    }
}
