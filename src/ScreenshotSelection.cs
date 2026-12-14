using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Drawing = System.Drawing;

namespace Wordsmith
{
    internal sealed class ScreenshotSelection : Window
    {
        private readonly Drawing.Rectangle bounds;
        private readonly Canvas surface = new Canvas {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = ThemeColors.InputSurface
        };
        private readonly RectangleGeometry opening = new RectangleGeometry();
        private readonly Border hint;
        private Point? start;

        internal Drawing.Rectangle Area { get; private set; }

        internal ScreenshotSelection(Drawing.Rectangle bounds, Drawing.Rectangle toolbarMonitor)
        {
            this.bounds = bounds;
            Title = UiText.SelectArea;
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            Cursor = Cursors.Cross;
            Width = Height = 1;
            surface.Width = bounds.Width;
            surface.Height = bounds.Height;
            Content = surface;

            var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
            shade.Children.Add(new RectangleGeometry(new Rect(0, 0, bounds.Width, bounds.Height)));
            shade.Children.Add(opening);
            surface.Children.Add(new Path { Data = shade, Fill = Theme.Brush("#66000000"), IsHitTestVisible = false });
            surface.Children.Add(new Path { Data = opening, Stroke = ThemeColors.Mint, StrokeThickness = 1, IsHitTestVisible = false });

            hint = Theme.Box(ThemeColors.Panel, ToolbarLayout.FlyoutRadius, 10);
            hint.Child = Theme.Label(CaptureSettings.SelectAreaHint, AppFonts.MenuLabel, ThemeColors.Ink);
            hint.IsHitTestVisible = false;
            hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(hint, toolbarMonitor.Left - bounds.Left + (toolbarMonitor.Width - hint.DesiredSize.Width) / 2);
            Canvas.SetTop(hint, toolbarMonitor.Top - bounds.Top + 24);
            surface.Children.Add(hint);

            Loaded += delegate { FitDesktop(); Focus(); };
            DpiChanged += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (IsVisible) FitDesktop(); })); };
            surface.MouseLeftButtonDown += StartDrag;
            surface.MouseMove += MoveDrag;
            surface.MouseLeftButtonUp += FinishDrag;
            surface.LostMouseCapture += delegate { ResetDrag(); };
            PreviewMouseRightButtonDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; DialogResult = false; };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; DialogResult = false; }
            };
        }

        private void FitDesktop()
        {
            Desktop.Place(this, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            // Use physical desktop pixels for the drag, including across monitors with different DPI.
            var toDip = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            surface.LayoutTransform = new ScaleTransform(toDip.M11, toDip.M22);
        }

        private Point Position(MouseEventArgs e)
        {
            var point = e.GetPosition(surface);
            return new Point(Desktop.Clamp(Math.Round(point.X), 0, bounds.Width),
                Desktop.Clamp(Math.Round(point.Y), 0, bounds.Height));
        }

        private void StartDrag(object sender, MouseButtonEventArgs e)
        {
            if (!surface.CaptureMouse()) return;
            start = Position(e);
            opening.Rect = new Rect(start.Value, start.Value);
            hint.Visibility = Visibility.Collapsed;
            e.Handled = true;
        }

        private void MoveDrag(object sender, MouseEventArgs e)
        {
            if (start.HasValue) opening.Rect = new Rect(start.Value, Position(e));
        }

        private void FinishDrag(object sender, MouseButtonEventArgs e)
        {
            if (!start.HasValue) return;
            var rect = new Rect(start.Value, Position(e));
            ResetDrag();
            surface.ReleaseMouseCapture();
            e.Handled = true;
            if (rect.Width == 0 || rect.Height == 0) return;
            Area = new Drawing.Rectangle(bounds.Left + (int)rect.X, bounds.Top + (int)rect.Y, (int)rect.Width, (int)rect.Height);
            DialogResult = true;
        }

        private void ResetDrag()
        {
            start = null;
            opening.Rect = new Rect();
            hint.Visibility = Visibility.Visible;
        }
    }
}
