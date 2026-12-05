using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Imaging = System.Drawing.Imaging;
using Forms = System.Windows.Forms;

namespace Wordsmith
{
    internal sealed class Studio
    {
        internal static readonly int[] Widths = { 2, 4, 8, 14, 22 };
        internal static readonly string[] SizeNames = { "Fine", "Small", "Medium", "Large", "Very large" };
        internal static readonly double[] Lifetimes = { 2, 5, 10, 20 };
        internal static readonly string[] FadeNames = { "Short", "Medium", "Long", "Very long" };
        internal static readonly string[] Quick = { "#0CBBE4", "#FFF000", "#EC008C", "#000000" };
        internal static readonly string[] Palette = { "#29BF69","#39F334","#286A9D","#0CBBE4",
            "#B61018","#DE4441","#8B005C","#EC008C","#E8BD11","#FFF000","#BA5007","#E28223",
            "#FFFFFF","#585D62","#BAC3C5","#000000" };
        internal readonly Preferences Prefs;
        internal readonly InkDocument Document = new InkDocument();
        internal readonly Toolbar Rail;
        internal readonly Overlay Overlay;
        internal Tool Tool = Tool.Cursor;
        internal Board Board = Board.Desktop;
        internal bool Visible = true;
        internal Color InkColor { get { return Theme.ColorOf(Prefs.Color); } }
        private readonly Stopwatch clock = Stopwatch.StartNew();
        internal double Now { get { return clock.Elapsed.TotalSeconds; } }
        private readonly WheelSizer wheel = new WheelSizer();
        private HwndSource source;
        private readonly List<int> registered = new List<int>();
        internal readonly List<string> Unavailable = new List<string>();
        private Details details;
        private bool capturing, closing;

        internal Studio(Preferences preferences)
        {
            Prefs = preferences;
            Overlay = new Overlay(this);
            Rail = new Toolbar(this);
        }
        internal void Start()
        {
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Application.Current.MainWindow = Rail;
            Overlay.Show();
            Rail.Owner = Overlay;
            Rail.Show();
            Rail.InitialPosition();
            source = HwndSource.FromHwnd(new WindowInteropHelper(Rail).Handle);
            source.AddHook(Messages);
            RegisterKeys();
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            Rail.Closed += delegate { Close(); };
            Application.Current.Exit += delegate { Stop(); };
        }
        private void DisplayChanged(object sender, EventArgs args)
        {
            Rail.Dispatcher.BeginInvoke(new Action(delegate { if (!closing) { Overlay.FitDesktop(); Rail.KeepOnScreen(); } }));
        }
        internal void RegisterKeys()
        {
            if (source == null) return;
            foreach (int id in registered) Desktop.UnregisterHotKey(source.Handle, id);
            registered.Clear(); Unavailable.Clear();
            if (!Prefs.Shortcuts) return;
            for (int i = 0; i < Binding.All.Length; i++) {
                var b = Binding.All[i];
                uint modifiers = 0x4000u | 4u | (b.Alt ? 1u : 2u);
                if (Desktop.RegisterHotKey(source.Handle, i+1, modifiers, (uint)KeyInterop.VirtualKeyFromKey(b.Key))) registered.Add(i+1);
                else Unavailable.Add(b.Gesture);
            }
        }
        private IntPtr Messages(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0312) {
                int index = wParam.ToInt32()-1;
                if (index >= 0 && index < Binding.All.Length) {
                    handled = true;
                    if (!capturing && (details == null || !details.IsActive)) Run(Binding.All[index].Command);
                }
            }
            return IntPtr.Zero;
        }
        internal static string TitleOf(string command)
        {
            switch (command) {
                case "Visible": return "Ink visibility"; case "Pointer": return "Pointer"; case "Spotlight": return "Highlighted cursor";
                case "Draw": return "Drawing tools"; case "Shape": return "Shapes"; case "Marker": return "Highlighter";
                case "Fade": return "Fading ink"; case "Size": return "Pen size"; case "Board": return "Drawing surface";
                case "White": return "Whiteboard"; case "Black": return "Blackboard"; case "Clear": return "Clear screen";
                case "Camera": return "Take screenshot"; case "Menu": return "Wordsmith"; case "Close": return "Close toolbar";
                case "Palette": return "Ink colors"; case "Help": return "Help & shortcuts"; default: return command;
            }
        }
        internal bool Wheel(int delta)
        {
            if (Tool != Tool.Pen || !Visible || capturing) return false;
            int width = wheel.Apply(Prefs.Width, delta);
            if (width != Prefs.Width) { Prefs.Width = width; Overlay.Redraw(); Rail.Refresh(); }
            return true;
        }
        internal IntPtr WheelMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Wheel messages can target the focused HWND even when WPF has no directly-over element.
            if (message == 0x020A) handled = Wheel(unchecked((short)(wParam.ToInt64() >> 16)));
            return IntPtr.Zero;
        }
        internal void SetColor(string hex) { Prefs.Color = hex; Rail.Refresh(); Overlay.Redraw(); }
        internal void Run(string command)
        {
            if (closing || capturing) return;
            Overlay.FinishText(true); Overlay.FinishGesture();
            Tool tool;
            if (command == "PointerMode") command = Tool == Tool.Cursor ? "Spotlight" : "Cursor";
            if (Enum.TryParse<Tool>(command, out tool)) { Tool = tool; Visible = true; wheel.Reset(); }
            else if (command.StartsWith("Quick", StringComparison.Ordinal)) { SetColor(Quick[int.Parse(command.Substring(5))]); }
            else if (command.StartsWith("Size", StringComparison.Ordinal) && command.Length > 4) {
                Prefs.Width = int.Parse(command.Substring(4)); wheel.Reset();
            } else if (command == "FadeOff") Prefs.FadeEnabled = false;
            else if (command.StartsWith("Fade", StringComparison.Ordinal) && command.Length > 4) {
                Prefs.FadeIndex = int.Parse(command.Substring(4)); Prefs.FadeEnabled = true;
            } else switch (command) {
                case "Visible": Visible = !Visible; break;
                case "Fade": Prefs.FadeEnabled = !Prefs.FadeEnabled; break;
                case "Undo": Document.Undo(Now); break;
                case "Clear": Document.Clear(); break;
                case "Desktop": Board = Board.Desktop; break;
                case "White": case "Black":
                    Board target = command == "White" ? Board.White : Board.Black;
                    Board = Board == target ? Board.Desktop : target; Visible = true; break;
                case "Camera": Capture(); return;
                case "Help": case "Settings": case "About": OpenDetails(command); return;
                case "Close": Close(); return;
            }
            Rail.HideFlyout(); Rail.Refresh(); Overlay.RefreshMode();
            if (!Overlay.Passive && (tool == Tool.Pen || tool == Tool.Marker || tool == Tool.Text || tool == Tool.Eraser))
                Overlay.Activate();
            if (Rail.IsLoaded) Rail.KeepOnScreen();
        }
        private void OpenDetails(string page)
        {
            Rail.HideFlyout();
            if (details != null) { details.Select(page); details.Activate(); return; }
            details = new Details(this, page) { Owner = Rail };
            details.Closed += delegate { details = null; SavePreferences(); };
            details.Show();
        }
        internal void SavePreferences()
        {
            try { Prefs.Save(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        internal void Close()
        {
            if (closing) return;
            closing = true;
            Application.Current.Shutdown();
        }
        private void Stop()
        {
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            if (source != null && !source.IsDisposed) {
                foreach (int id in registered) Desktop.UnregisterHotKey(source.Handle, id);
                source.RemoveHook(Messages);
            }
            SavePreferences();
        }
        internal static BitmapSource DesktopPixels(Drawing.Rectangle bounds)
        {
            using (var bmp = new Drawing.Bitmap(bounds.Width, bounds.Height, Imaging.PixelFormat.Format24bppRgb)) {
                using (var g = Drawing.Graphics.FromImage(bmp))
                    g.CopyFromScreen(bounds.Location, Drawing.Point.Empty, bounds.Size, Drawing.CopyPixelOperation.SourceCopy);
                var data = bmp.LockBits(new Drawing.Rectangle(Drawing.Point.Empty, bmp.Size), Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
                try {
                    var frame = BitmapSource.Create(bmp.Width, bmp.Height, 96, 96, PixelFormats.Bgr24, null,
                        data.Scan0, checked(data.Stride*bmp.Height), data.Stride);
                    frame.Freeze(); return frame;
                } finally { bmp.UnlockBits(data); }
            }
        }
        internal BitmapSource Compose(BitmapSource desktop, double dpiX, double dpiY)
        {
            int width = desktop == null ? Forms.SystemInformation.VirtualScreen.Width : desktop.PixelWidth;
            int height = desktop == null ? Forms.SystemInformation.VirtualScreen.Height : desktop.PixelHeight;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) {
                if (desktop != null) dc.DrawImage(desktop, new Rect(0,0,width*96/dpiX,height*96/dpiY));
                Overlay.Paint(dc, false);
            }
            var result = new RenderTargetBitmap(width, height, dpiX, dpiY, PixelFormats.Pbgra32);
            result.Render(visual); result.Freeze(); return result;
        }
        private async void Capture()
        {
            capturing = true; Rail.HideFlyout();
            try {
                BitmapSource desktop = null;
                if (!Visible || Board == Board.Desktop) {
                    try {
                        Rail.Opacity = 0; Overlay.Opacity = 0;
                        if (details != null) details.Opacity = 0;
                        await Rail.Dispatcher.InvokeAsync(delegate {}, DispatcherPriority.ApplicationIdle);
                        await System.Threading.Tasks.Task.Delay(90);
                        Desktop.DwmFlush();
                        desktop = DesktopPixels(Forms.SystemInformation.VirtualScreen);
                    } finally { Overlay.Opacity = 1; Rail.Opacity = 1; if (details != null) details.Opacity = 1; }
                }
                var scale = PresentationSource.FromVisual(Overlay).CompositionTarget.TransformToDevice;
                var result = Compose(desktop,96*scale.M11,96*scale.M22);
                if (Prefs.CopyCapture) {
                    try { Clipboard.SetImage(result); }
                    catch (System.Runtime.InteropServices.ExternalException) {
                        MessageBox.Show(Rail, "The clipboard is busy. You can still save the PNG.", "Wordsmith", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                var save = new SaveFileDialog { Title = "Save annotated screenshot", Filter = "PNG image (*.png)|*.png",
                    AddExtension = true, DefaultExt = ".png", FileName = "Wordsmith " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"),
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
                if (save.ShowDialog(Rail) == true) {
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(result));
                    using (var stream = save.OpenFile()) png.Save(stream);
                }
            } catch (Exception e) {
                MessageBox.Show(Rail, e.Message, "Wordsmith screenshot", MessageBoxButton.OK, MessageBoxImage.Warning);
            } finally { capturing = false; }
        }
    }

    internal static class Program
    {
        [STAThread] private static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\Wordsmith.DesktopInk.1", out first)) {
                if (!first) return;
                var app = new Application();
                var studio = new Studio(Preferences.Load());
                studio.Start();
                app.Run();
                GC.KeepAlive(mutex);
            }
        }
    }
}
