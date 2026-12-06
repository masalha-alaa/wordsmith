using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class InkSelection
    {
        private enum Gesture { None, Marquee, Move }
        private readonly InkDocument document;
        private HashSet<Mark> selected = new HashSet<Mark>();
        private Gesture gesture;
        private Point start, current;
        private static readonly Pen Border = new Pen(ThemeColors.Mint, 1) { DashStyle = DashStyles.Dash };

        internal InkSelection(InkDocument document) { this.document = document; }
        internal bool Active { get { return gesture != Gesture.None; } }
        internal bool HasSelection { get { return selected.Count != 0; } }
        internal void Clear() { selected.Clear(); CancelGesture(); }
        internal void CancelGesture() { gesture = Gesture.None; }
        internal void Prune() { selected.IntersectWith(document.Marks); }

        private Rect Bounds()
        {
            var bounds = Rect.Empty;
            foreach (var mark in selected) bounds.Union(mark.VisibleBounds);
            return bounds;
        }
        internal void Begin(Point point)
        {
            start = current = point;
            var probe = new EllipseGeometry(point, InkSettings.SelectionHitRadius, InkSettings.SelectionHitRadius);
            var hit = document.Marks.FindLast(mark => mark.HitTest(point, probe));
            if (hit != null) {
                if (!selected.Contains(hit)) { selected.Clear(); selected.Add(hit); }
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
            var bounds = Bounds();
            if (!bounds.IsEmpty) {
                bounds.Offset(delta); bounds.Inflate(InkSettings.SelectionPadding, InkSettings.SelectionPadding);
                dc.DrawRectangle(null, Border, bounds);
            }
            if (gesture == Gesture.Marquee)
                dc.DrawRectangle(ThemeColors.SelectionFill, Border, new Rect(start, current));
        }
    }
}
