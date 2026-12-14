using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Wordsmith
{
    // Opening the native save dialog can stall the main dispatcher for the entire fade-in.
    internal sealed class CopyNotice
    {
        private TaskCompletionSource<Dispatcher> ready;
        internal Dispatcher Dispatcher { get { return ready.Task.GetAwaiter().GetResult(); } }
        internal Window Window { get; private set; }
        private Border pill;
        private readonly Stopwatch fade = new Stopwatch();
        private DispatcherTimer hold;
        private bool fadingOut;

        internal void Show(System.Drawing.Rectangle workArea, bool bottom)
        {
            Action show = delegate { Present(workArea, bottom); };
            if (ready != null) {
                Dispatcher.BeginInvoke(show);
                return;
            }
            // Queue the first notice on the new thread without waiting to open Save.
            ready = new TaskCompletionSource<Dispatcher>();
            var thread = new Thread(delegate() {
                Dispatcher.CurrentDispatcher.BeginInvoke(show);
                ready.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }) { IsBackground = true, Name = "Screenshot confirmation" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private void Present(System.Drawing.Rectangle workArea, bool bottom)
        {
            if (Window == null) CreateWindow();
            int width = (int)Math.Ceiling(pill.DesiredSize.Width);
            int height = (int)Math.Ceiling(pill.DesiredSize.Height);
            int x = workArea.Left + (workArea.Width - width) / 2;
            int y = bottom ? workArea.Bottom - 24 - height : workArea.Top + 24;
            // Let WPF switch monitors before applying the overlay's physical pixel size.
            Desktop.Place(Window, x, y);
            Desktop.Place(Window, x, y, width, height);
            pill.Opacity = 0;
            Window.Show();
            BeginFade(false);
        }

        private void CreateWindow()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var check = Theme.Box(ThemeColors.Surface, 12, 0);
            check.Width = check.Height = 24;
            check.Child = Theme.Glyph(IconPaths.Check, ThemeColors.Mint, ToolbarLayout.IconSize);
            check.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(check);
            row.Children.Add(Theme.Label(CaptureSettings.DrawingCopied, AppFonts.CopyNotice, ThemeColors.Surface, true));
            pill = Theme.Box(ThemeColors.Active, ToolbarLayout.FlyoutRadius, 12);
            pill.Padding = new Thickness(12, 12, 16, 12);
            pill.Child = row;
            pill.BorderBrush = ThemeColors.Surface;
            pill.BorderThickness = ControlLayout.Border;
            pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Window = new Window {
                Width = 1, Height = 1,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
                Background = Brushes.Transparent, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
                WindowStartupLocation = WindowStartupLocation.Manual, IsHitTestVisible = false,
                Content = new Viewbox { Child = pill }
            };
            new WindowInteropHelper(Window).EnsureHandle();
            Desktop.SetPassThrough(Window, true);
            hold = new DispatcherTimer { Interval = Timing.CopyNoticeHold };
            hold.Tick += delegate { BeginFade(true); };
        }

        private void BeginFade(bool fadeOut)
        {
            hold.Stop();
            fadingOut = fadeOut;
            fade.Reset();
            CompositionTarget.Rendering -= RenderFade;
            CompositionTarget.Rendering += RenderFade;
        }

        private void RenderFade(object sender, EventArgs args)
        {
            // Measure from the first frame, excluding window creation and layout.
            if (!fade.IsRunning) fade.Start();
            double progress = Math.Min(1, fade.Elapsed.TotalMilliseconds / Timing.CopyNoticeFade.TotalMilliseconds);
            pill.Opacity = fadingOut ? 1 - progress : progress;
            if (progress < 1) return;
            CompositionTarget.Rendering -= RenderFade;
            if (fadingOut) Window.Hide();
            else hold.Start();
        }

        internal void Hide()
        {
            // Drain a pending Show before the next capture can read the desktop.
            Dispatcher.Invoke(DispatcherPriority.Normal, new Action(delegate {
                hold.Stop();
                CompositionTarget.Rendering -= RenderFade;
                Window.Hide();
            }));
        }

        internal void Stop()
        {
            Dispatcher.BeginInvoke(new Action(delegate {
                hold.Stop();
                CompositionTarget.Rendering -= RenderFade;
                Window.Close();
                Dispatcher.InvokeShutdown();
            }));
        }
    }
}
