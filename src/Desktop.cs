using System;
using System.Collections.Generic;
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
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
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
            int style = GetWindowLong(handle, -20);
            const int flags = 0x20 | 0x08000000; // WS_EX_TRANSPARENT and WS_EX_NOACTIVATE
            SetWindowLong(handle, -20, enabled ? style | flags : style & ~flags);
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
        public string Gesture { get { return (Alt ? "Alt" : "Ctrl") + "+Shift+" +
            (Key >= Key.D0 && Key <= Key.D9 ? ((int)Key - (int)Key.D0).ToString() : Key == Key.Snapshot ? "PrtSc" : Key.ToString()); } }

        public static readonly Binding[] All = {
            new Binding("Visible","Show / hide ink",Key.D1), new Binding("PointerMode","Cursor / highlighted cursor",Key.D2),
            new Binding("Pen","Pen",Key.D3), new Binding("Marker","Highlighter",Key.D4), new Binding("Eraser","Eraser",Key.D5),
            new Binding("Undo","Undo",Key.D6), new Binding("Clear","Clear screen",Key.D7), new Binding("Fade","Fading ink",Key.F),
            new Binding("Text","Text",Key.T), new Binding("Line","Line",Key.L), new Binding("Ellipse","Ellipse",Key.E),
            new Binding("Rectangle","Rectangle",Key.R), new Binding("Arrow","Arrow",Key.A),
            new Binding("White","Whiteboard",Key.W), new Binding("Black","Blackboard",Key.B),
            new Binding("Camera","Take screenshot",Key.Snapshot),
            new Binding("Quick0","Quick color 1",Key.D1,true), new Binding("Quick1","Quick color 2",Key.D2,true),
            new Binding("Quick2","Quick color 3",Key.D3,true), new Binding("Quick3","Quick color 4",Key.D4,true)
        };
        public static string Hint(string command)
        {
            if (command == "Cursor" || command == "Spotlight") command = "PointerMode";
            foreach (var binding in All) if (binding.Command == command) return binding.Gesture;
            return "";
        }
    }
}
