using System;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class PenSizeBadge : FrameworkElement
    {
        private static readonly Pen Ring = new Pen(ThemeColors.SwatchOutline, ControlLayout.BorderWidth);
        private int penWidth = Defaults.PenWidth;

        internal void SetPenWidth(int width)
        {
            if (penWidth == width) return;
            penWidth = width;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            var center = new Point(RenderSize.Width / 2, RenderSize.Height / 2);
            double progress = Math.Log((double)penWidth / InkSettings.MinimumWidth)
                / Math.Log((double)InkSettings.MaximumWidth / InkSettings.MinimumWidth);
            double diameter = ToolbarLayout.MinimumPenCircle + progress * (ToolbarLayout.MaximumPenCircle - ToolbarLayout.MinimumPenCircle);
            double radius = (diameter - Ring.Thickness) / 2;
            context.DrawEllipse(ThemeColors.Edge, Ring, center, radius, radius);
        }
    }
}
