using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Wordsmith
{
    internal static class Desktop
    {
        [DllImport(WindowsApi.User32)] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport(WindowsApi.User32)] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport(WindowsApi.User32, SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport(WindowsApi.User32)] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport(WindowsApi.User32)] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport(WindowsApi.User32)] private static extern short GetAsyncKeyState(int key);
        [DllImport(WindowsApi.DwmApi)] internal static extern int DwmFlush();
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { internal int X, Y; }
        internal static bool ControlHeld { get { return GetAsyncKeyState(KeyInterop.VirtualKeyFromKey(Key.LeftCtrl)) < 0 ||
            GetAsyncKeyState(KeyInterop.VirtualKeyFromKey(Key.RightCtrl)) < 0; } }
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
        [DllImport(WindowsApi.User32)] private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
        [DllImport(WindowsApi.Shcore)] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        [DllImport(WindowsApi.User32, SetLastError = true)] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        internal static readonly double SystemScale = GetSystemScale();
        private static double GetSystemScale()
        {
            using (var desktop = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                return desktop.DpiX / WindowsApi.DipsPerInch;
        }
        internal static double MonitorScale(Point pixel)
        {
            var monitor = MonitorFromPoint(new NativePoint { X = (int)pixel.X, Y = (int)pixel.Y }, WindowsApi.NearestMonitor);
            uint x, y;
            return GetDpiForMonitor(monitor, WindowsApi.EffectiveMonitorDpi, out x, out y) == 0 ? x / WindowsApi.DipsPerInch : SystemScale;
        }
        private static Forms.Screen ScreenAt(Point pixel)
        {
            return Forms.Screen.FromPoint(new System.Drawing.Point((int)pixel.X, (int)pixel.Y));
        }
        internal static Rect WorkArea(Point pixel)
        {
            var area = ScreenAt(pixel).WorkingArea;
            return new Rect(area.X, area.Y, area.Width, area.Height);
        }
        internal static bool OnRightHalf(Point center)
        {
            var bounds = ScreenAt(center).Bounds;
            return center.X > bounds.Left + bounds.Width / 2.0;
        }
        internal static bool OpenLeft(Point center, double leftRoom, double rightRoom, double width)
        {
            // A docked taskbar can make the work area asymmetric around the monitor midpoint.
            if (Math.Min(leftRoom, rightRoom) < width && leftRoom != rightRoom) return leftRoom > rightRoom;
            return OnRightHalf(center);
        }
        internal static void Place(Window window, double x, double y, int width = 0, int height = 0)
        {
            uint flags = WindowsApi.KeepWindowOrder | WindowsApi.KeepWindowFocus;
            if (width == 0) flags |= WindowsApi.KeepWindowSize;
            if (!SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y),
                width, height, flags))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        internal static void PlaceAtSettingsPosition(Window window, Toolbar rail)
        {
            PlaceAtToolbar(window, rail, rail.Horizontal);
        }
        internal static void PlaceAtToolbarEnd(Window window, Toolbar rail)
        {
            PlaceAtToolbar(window, rail, true);
        }
        private static void PlaceAtToolbar(Window window, Toolbar rail, bool alignEnd)
        {
            Point origin = rail.PointToScreen(new Point());
            Point corner = rail.PointToScreen(new Point(rail.ActualWidth, rail.ActualHeight));
            Point center = rail.CenterPixel;
            Rect area = WorkArea(center);
            double scale = MonitorScale(center);
            window.MaxWidth = area.Width / scale;
            window.MaxHeight = area.Height / scale;
            // Settings and confirmations can be positioned before their first layout.
            double width = Math.Min(window.Width * scale, area.Width);
            double height = Math.Min((double.IsNaN(window.Height) ? window.ActualHeight : window.Height) * scale, area.Height);
            double gap = ToolbarLayout.DialogGap * scale;
            double left = origin.X - gap, right = corner.X + gap;
            if (rail.Horizontal) {
                double above = origin.Y - gap - area.Top, below = area.Bottom - corner.Y - gap;
                if (Math.Max(above, below) >= height || Math.Max(left - area.Left, area.Right - right) < width) {
                    double y = below < height && above > below ? origin.Y - gap - height : corner.Y + gap;
                    Place(window, Clamp(corner.X - width, area.Left, area.Right - width), Clamp(y, area.Top, area.Bottom - height));
                    return;
                }
            }
            double x = OpenLeft(center, left - area.Left, area.Right - right, width) ? left - width : right;
            Place(window, Clamp(x, area.Left, area.Right - width), Clamp(alignEnd ? corner.Y - height : origin.Y, area.Top, area.Bottom - height));
        }
        internal static void PlaceBesideSelection(Window window, Rect selection)
        {
            Rect area = WorkArea(selection.TopRight);
            double scale = MonitorScale(selection.TopRight), gap = ToolbarLayout.DialogGap * scale;
            window.MaxWidth = area.Width / scale;
            window.MaxHeight = area.Height / scale;
            double width = Math.Min(window.ActualWidth * scale, area.Width);
            double height = Math.Min(window.ActualHeight * scale, area.Height);
            double right = selection.Right + gap, left = selection.Left - gap;
            double x = left - width;
            if (x < area.Left && left - area.Left < area.Right - right) x = right;
            Place(window, Clamp(x, area.Left, area.Right - width), Clamp(selection.Top, area.Top, area.Bottom - height));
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
        public readonly ModifierKeys Modifiers;
        public Binding(string command, string name, Key key, bool alt = false)
            : this(command, name, key, ModifierKeys.Shift | (alt ? ModifierKeys.Alt : ModifierKeys.Control)) { }
        public Binding(string command, string name, Key key, ModifierKeys modifiers)
        { Command = command; Name = name; Key = key; Modifiers = modifiers; }
        internal bool Matches(Key key, ModifierKeys modifiers)
        {
            return Key == key && Modifiers == modifiers;
        }
        public string Gesture
        {
            get {
                if (Key == Key.None) return "";
                var parts = new System.Collections.Generic.List<string>();
                if ((Modifiers & ModifierKeys.Control) != 0) parts.Add(ShortcutText.Control);
                if ((Modifiers & ModifierKeys.Alt) != 0) parts.Add(ShortcutText.Alt);
                if ((Modifiers & ModifierKeys.Shift) != 0) parts.Add(ShortcutText.Shift);
                if ((Modifiers & ModifierKeys.Windows) != 0) parts.Add(ShortcutText.Windows);
                string keyName = Key >= Key.D0 && Key <= Key.D9 ? ((int)Key - (int)Key.D0).ToString()
                    : Key == Key.Snapshot ? ShortcutText.PrintScreen : new KeyConverter().ConvertToInvariantString(Key);
                parts.Add(keyName);
                return string.Join("+", parts.ToArray());
            }
        }
    }
}
