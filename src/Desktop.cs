using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Wordsmith
{
    internal static class Desktop
    {
        [DllImport(WindowsApi.User32)] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport(WindowsApi.User32)] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport(WindowsApi.User32)] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport(WindowsApi.User32)] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport(WindowsApi.User32)] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport(WindowsApi.DwmApi)] internal static extern int DwmFlush();
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
        internal static Point Pointer()
        {
            NativePoint p;
            GetCursorPos(out p);
            return new Point(p.X, p.Y);
        }
        internal static void SetPassThrough(Window window, bool enabled)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            int style = GetWindowLong(handle, WindowsApi.ExtendedStyleIndex);
            SetWindowLong(handle, WindowsApi.ExtendedStyleIndex, enabled ? style | WindowsApi.PassThroughStyles : style & ~WindowsApi.PassThroughStyles);
        }
        internal static Rect WorkArea(Visual visual, Point screenDip)
        {
            var source = PresentationSource.FromVisual(visual);
            Matrix toPixels = source == null ? Matrix.Identity : source.CompositionTarget.TransformToDevice;
            return WorkAreaAtPixel(visual, toPixels.Transform(screenDip));
        }
        internal static Rect WorkAreaAtPixel(Visual visual, Point point)
        {
            var source = PresentationSource.FromVisual(visual);
            Matrix toDip = source == null ? Matrix.Identity : source.CompositionTarget.TransformFromDevice;
            var area = Forms.Screen.FromPoint(new System.Drawing.Point((int)point.X, (int)point.Y)).WorkingArea;
            return new Rect(toDip.Transform(new Point(area.Left, area.Top)), toDip.Transform(new Point(area.Right, area.Bottom)));
        }
        internal static double Clamp(double value, double low, double high)
        {
            return Math.Max(low, Math.Min(Math.Max(high, low), value));
        }
    }

    internal sealed class Binding
    {
        public readonly string Name, Command;
        public readonly Key Key;
        public readonly bool Alt;
        public Binding(string command, string name, Key key, bool alt = false)
        { Command = command; Name = name; Key = key; Alt = alt; }
        public string Gesture { get { return (Alt ? ShortcutText.Alt : ShortcutText.Control) + ShortcutText.ShiftJoiner +
            (Key >= Key.D0 && Key <= Key.D9 ? ((int)Key - (int)Key.D0).ToString() : Key == Key.Snapshot ? ShortcutText.PrintScreen : Key.ToString()); } }

        public static string Hint(string command)
        {
            if (command == CommandIds.Cursor || command == CommandIds.Spotlight) command = CommandIds.PointerMode;
            foreach (var binding in Shortcuts.All) if (binding.Command == command) return binding.Gesture;
            return "";
        }
    }
}
