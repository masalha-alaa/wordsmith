using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class InkColorPreview
    {
        private readonly HashSet<Mark> fillTargets;
        private readonly Dictionary<Mark, Mark> recolored = new Dictionary<Mark, Mark>();
        private Color? requestedColor;
        private TimeSpan? lastFrame;
        private double lastUpdate = double.NegativeInfinity;
        private int slowFrames;
        private bool measuringFrame, applyOnly;

        internal InkColorPreview(HashSet<Mark> fillTargets)
        {
            if (fillTargets != null) this.fillTargets = new HashSet<Mark>(fillTargets.Where(mark => mark.CanFill));
        }

        internal bool FillOnly { get { return fillTargets != null; } }
        internal Color? DisplayedColor { get; private set; }
        internal bool NeedsFrames { get { return !applyOnly && (measuringFrame || requestedColor != DisplayedColor); } }

        internal void Request(Color color) { requestedColor = color; }

        internal bool Advance(TimeSpan frame, double now)
        {
            if (!NeedsFrames || frame == lastFrame) return false;
            lastFrame = frame;
            double elapsed = now - lastUpdate;
            if (measuringFrame) {
                // Measure the gap to the next WPF frame, allowing for scheduling jitter.
                measuringFrame = false;
                slowFrames = elapsed > Timing.ColorPreviewSlowFrame ? slowFrames + 1 : 0;
                if (slowFrames >= 2) {
                    applyOnly = true;
                    DisplayedColor = null;
                    recolored.Clear();
                    return true;
                }
            }
            if (requestedColor == DisplayedColor || elapsed < Timing.ColorPreviewInterval) return false;
            DisplayedColor = requestedColor;
            lastUpdate = now;
            measuringFrame = true;
            return true;
        }

        internal Mark ForDrawing(Mark mark, bool selected = false)
        {
            if (!DisplayedColor.HasValue || (FillOnly ? !fillTargets.Contains(mark) : !selected)) return mark;
            Mark previous;
            if (!recolored.TryGetValue(mark, out previous)) previous = mark;
            var color = DisplayedColor.Value;
            var next = FillOnly ? previous.WithFillColor(color) : previous.WithColor(color);
            if (next != previous) recolored[mark] = next;
            return next;
        }
    }
}
