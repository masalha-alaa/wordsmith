using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class PenSizeBadge : FrameworkElement
    {
        private static readonly Typeface Face = new Typeface(AppFonts.Family, FontStyles.Normal, AppFonts.Emphasis, FontStretches.Normal);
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
            // A logarithmic scale leaves room for the label while the circle grows with every wheel step.
            double progress = Math.Log((double)penWidth / InkSettings.MinimumWidth)
                / Math.Log((double)InkSettings.MaximumWidth / InkSettings.MinimumWidth);
            double diameter = ToolbarLayout.MinimumPenCircle + progress * (ToolbarLayout.MaximumPenCircle - ToolbarLayout.MinimumPenCircle);
            double radius = (diameter - Ring.Thickness) / 2;
            context.DrawEllipse(ThemeColors.Edge, Ring, center, radius, radius);

            var text = new FormattedText(penWidth.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                Face, AppFonts.PenWidthReadout, ThemeColors.Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            Geometry digits = text.BuildGeometry(new Point());
            Rect ink = digits.Bounds;
            context.PushTransform(new TranslateTransform(center.X - (ink.Left + ink.Width / 2), center.Y - (ink.Top + ink.Height / 2)));
            context.DrawGeometry(ThemeColors.Ink, null, digits);
            context.Pop();
        }
    }
}
