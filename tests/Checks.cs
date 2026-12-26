using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfMouse = System.Windows.Input.Mouse;

namespace Wordsmith
{
    internal static class Checks
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
        [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartupInfo
        {
            public int Size; public string Reserved, Desktop, Title;
            public int X, Y, Width, Height, CharsX, CharsY, Color, Flags;
            public short Show, Bytes; public IntPtr Reserved2, Input, Output, Error;
        }
        [StructLayout(LayoutKind.Sequential)] private struct ProcessInfo { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        private static extern bool CreateProcess(string app, System.Text.StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
            bool inherit, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo info);
        [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
        [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr process, out int code);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int id);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr handle, int index);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
        [StructLayout(LayoutKind.Sequential)] private struct WindowRect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out WindowRect rect);
        [DllImport("user32.dll")] private static extern bool GetKeyboardState([Out] byte[] state);
        [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet=CharSet.Unicode, EntryPoint="SendMessageW")] private static extern IntPtr SetText(IntPtr handle, int msg, IntPtr w, string text);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder text, int length);
        private delegate bool EnumChild(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumChild callback, IntPtr parameter);
        private static int count;
        private static void Check(bool pass, string name)
        {
            if (!pass) throw new InvalidOperationException(name);
            count++; Console.WriteLine("PASS  " + name);
        }
        [STAThread] private static int Main(string[] args)
        {
            try {
                // Exercise real windows on a private, non-input desktop without taking over the user's screen or keyboard.
                if (args.Length == 0) return OnPrivateDesktop();
                Run();
                Console.WriteLine(count + " checks passed.");
                return 0;
            } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
        private static int OnPrivateDesktop()
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            var pixel = Studio.DesktopPixels(new System.Drawing.Rectangle(screen.Left, screen.Top, 1, 1));
            Check(pixel.PixelWidth == 1, "Windows desktop capture reads a pixel on the active display");
            string name = "WordsmithTests-"+Guid.NewGuid().ToString("N");
            IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x01FF, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try {
                var startup = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)), Desktop = name, Flags = 0x100,
                    Input = GetStdHandle(-10), Output = GetStdHandle(-11), Error = GetStdHandle(-12) };
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                var command = new System.Text.StringBuilder("\"" + exe + "\" --private-desktop");
                ProcessInfo child;
                if (!CreateProcess(exe, command, IntPtr.Zero, IntPtr.Zero,true,0,IntPtr.Zero,null,ref startup,out child))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                try {
                    WaitForSingleObject(child.Process, 0xffffffff);
                    int code; GetExitCodeProcess(child.Process, out code); return code;
                } finally { CloseHandle(child.Thread); CloseHandle(child.Process); }
            } finally { CloseDesktop(desktop); }
        }
        private static void Run()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var prefs = new Preferences { Shortcuts = false, StoragePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-preferences.xml") };
            var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            var saved = new Point(area.Left + 32, area.Top + 20);
            prefs.RailLeft = saved.X / Desktop.SystemScale;
            prefs.RailTop = saved.Y / Desktop.SystemScale;
            var studio = new Studio(prefs);
            Point? firstVisible = null;
            studio.Rail.SourceInitialized += delegate {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(studio.Rail).Handle);
                source.AddHook(delegate(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled) {
                    // WM_WINDOWPOSCHANGED observes the first native show, before Start returns.
                    if (!firstVisible.HasValue && message == 0x0047 && IsWindowVisible(handle))
                        firstVisible = studio.Rail.PointToScreen(new Point());
                    return IntPtr.Zero;
                });
            };
            studio.Start(); Pump();
            Check(firstVisible == saved && studio.Rail.PointToScreen(new Point()) == saved,
                "Toolbar first appears at its saved position");
            var toolbar = ((Viewbox)studio.Rail.Content).Child;
            var settings = new Details(studio, CommandIds.Settings) { Owner = studio.Rail };
            settings.Show(); Pump();
            double toolbarRight = toolbar.PointToScreen(new Point(toolbar.RenderSize.Width, 0)).X;
            double gap = settings.PointToScreen(new Point()).X - toolbarRight;
            Check(Math.Abs(gap - ToolbarLayout.DialogGap * Desktop.MonitorScale(saved)) <= 1,
                "Settings opens beside the visible toolbar on startup (gap " + gap + " px)");
            var menu = FindButton(studio.Rail, AppInfo.Name);
            double menuBottom = menu.PointToScreen(new Point(0, menu.ActualHeight)).Y;
            foreach (var page in ToolPresets.DetailsTabs) {
                settings.Select(page);
                Pump();
                Check(Math.Abs(settings.PointToScreen(new Point(0, settings.ActualHeight)).Y - menuBottom) <= 1,
                    page + " reaches the bottom of the vertical toolbar menu button");
            }
            settings.Close();
            IntPtr hwnd = new WindowInteropHelper(studio.Overlay).Handle;
            Check((GetWindowLong(hwnd, -20) & 0x20) != 0, "Cursor passes mouse input through the layered overlay");
            Check(studio.Rail.Icon != null && Theme.Logo.PixelWidth == 256, "Embedded high-resolution icon loads");
            VerifyTextLayout();
            VerifyRichLayout();
            VerifyDrawingPng(studio);
            VerifyScreenshotOutputSettings(studio);
            VerifyCopyNotice(studio);
            VerifyFlyoutLayoutCache(studio.Rail);
            VerifyToolbarRotation(studio);
            VerifyShapeEditorMonitors(studio);
            VerifyCustomPathAnchors(studio);
            VerifyBoards(studio);
            Save(Render(studio.Rail), "toolbar-check.png");
            var penButton = FindButton(studio.Rail, "Pen");
            penButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(studio.Tool == Tool.Pen && (GetWindowLong(hwnd,-20) & 0x20) == 0, "Pen button enables desktop ink input");
            int startWidth = studio.Prefs.Width;
            Wheel(hwnd, 60); Wheel(hwnd, 60);
            Check(studio.Prefs.Width == startWidth+1, "Two high-resolution half-detents increase Pen by one pixel");
            Wheel(hwnd,-240);
            Check(studio.Prefs.Width == startWidth-1, "Reverse wheel detents decrease Pen by two pixels");
            studio.Wheel(120*100); Check(studio.Prefs.Width == 64, "Maximum pen width is 64 px");
            studio.Wheel(-120*100); Check(studio.Prefs.Width == 1, "Minimum pen width is 1 px");
            bool snapShapeAttachments = prefs.SnapShapeAttachments;
            prefs.SnapShapeAttachments = false;
            VerifyPenSmoothness(studio, hwnd);
            VerifyClickShapes(studio, hwnd);
            VerifyShapeFill(studio, hwnd);
            VerifyNumberSteps(studio, hwnd);
            VerifyShapeAttachments(studio, hwnd);
            VerifyShapeSelection(studio, hwnd);
            prefs.SnapShapeAttachments = snapShapeAttachments;
            VerifyDrawingHistoryShortcuts(studio, hwnd);
            studio.Run("Pen");
            Click(FindButton(studio.Rail, "Pen size"));
            Check(Math.Abs(HintEdge("Fine", "2 px", true) - HintEdge("Very large", "22 px", true)) < 1,
                "Size measurements share their right edge in the side window");
            Click(PopupButton("Medium"));
            Check(studio.Prefs.Width == 8, "Size flyout selects its medium preset");
            Wheel(hwnd,120);
            Mouse(hwnd, 0x0200, 0, 30, 30); Mouse(hwnd, 0x0201, 1, 30, 30);
            Mouse(hwnd, 0x0200, 1, 50, 30); Mouse(hwnd, 0x0202, 0, 60, 30);
            Check(studio.Document.Marks.Count == 1 && studio.Document.Marks[0].Width == 9 && studio.Document.Marks[0].Points.Count >= 2,
                "Native mouse drag commits a stroke at the wheel-selected width");
            studio.Run("Eraser"); Mouse(hwnd,0x0200,0,30,30); Mouse(hwnd,0x0201,1,30,30); Mouse(hwnd,0x0202,0,30,30);
            Check(studio.Document.Marks.Count == 0, "Eraser removes the stroke through the live overlay");
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x5A, 0x002C0001));
            Check(studio.Document.Marks.Count == 1 && studio.Tool == Tool.Eraser, "Ctrl+Z restores erased ink with Eraser active");
            var eraserButton = FindButton(studio.Rail, "Eraser");
            HoverEvent(eraserButton, WpfMouse.MouseEnterEvent);
            WaitForUi(Timing.HoverDelay);
            Check(FindText(PopupButton("Whole mark"), "Ctrl+Shift+5") && FindText(PopupButton("Partial erase"), "Ctrl+Shift+6"),
                "Both eraser modes display their own shortcuts in the side window");
            Click(PopupButton("Partial erase"));
            studio.Run("Pen"); studio.Run("Eraser");
            Wheel(hwnd, 120);
            Check(studio.Prefs.Width == 10 && AutomationProperties.GetItemStatus(FindButton(studio.Rail, "Pen size")) == "10 px",
                "Partial erase wheel input updates the shared size and toolbar badge");
            Mouse(hwnd,0x0201,1,45,10); Mouse(hwnd,0x0200,1,45,55); Mouse(hwnd,0x0202,0,45,55);
            var cut = studio.Document.Marks.Single();
            Check(studio.Prefs.PartialErase && !cut.Intersects(new EllipseGeometry(new Point(45,30),2,2)) &&
                cut.Intersects(new EllipseGeometry(new Point(60,30),2,2)), "Eraser remembers partial mode and cuts a fast native drag");
            Click(eraserButton); Click(PopupButton("Whole mark"));
            Check(!studio.Prefs.PartialErase && studio.Tool == Tool.Eraser, "Whole mark can be selected again");
            Wheel(hwnd, -120);
            Check(studio.Prefs.Width == 10, "Whole mark ignores the wheel");
            // A running copy of Wordsmith or another app may own the default numeric chords.
            Check(studio.ChangeShortcut(CommandIds.EraseWhole, Key.F18, ModifierKeys.None) == null &&
                studio.ChangeShortcut(CommandIds.ErasePartial, Key.F19, ModifierKeys.None) == null,
                "Both eraser modes can be rebound independently");
            studio.Prefs.Shortcuts = true;
            studio.RegisterKeys();
            foreach (Key key in new[] { Key.F19, Key.F18 }) {
                int id = Array.FindIndex(studio.Bindings, b => b.Key == key && b.Modifiers == ModifierKeys.None) + 1;
                studio.Run("Pen");
                SendMessage(new WindowInteropHelper(studio.Rail).Handle, WindowsApi.HotkeyMessage, new IntPtr(id),
                    new IntPtr(KeyInterop.VirtualKeyFromKey(key) << 16));
                Check(studio.Tool == Tool.Eraser && studio.Prefs.PartialErase == (key == Key.F19),
                    "Eraser shortcut selects its mode regardless of the last mode: " + key);
            }
            studio.Prefs.Shortcuts = false;
            studio.RegisterKeys();
            studio.ToggleShortcut(CommandIds.EraseWhole);
            Click(eraserButton);
            Check(FindText(PopupButton("Partial erase"), "F19") && !FindText(PopupButton("Whole mark"), "F18"),
                "The eraser side window reflects edited and disabled shortcuts");
            Click(eraserButton);
            studio.ResetShortcuts();
            studio.Run("Undo");
            studio.Run("Undo");
            VerifyEquations(studio, hwnd);
            VerifyAutomaticTextWidth(studio, hwnd);
            studio.Run("Size8"); studio.Run("Text");
            var railHandle = new WindowInteropHelper(studio.Rail).Handle;
            Wheel(hwnd, 120);
            Check(studio.Prefs.Width == 9 && AutomationProperties.GetItemStatus(FindButton(studio.Rail, "Pen size")) == "9 px",
                "The Text tool adjusts the shared pen size with the wheel while idle");
            DragOnOverlay(hwnd, 25, 25, 25, 25);
            var edit = Keyboard.FocusedElement as AnnotationBox;
            Check(edit != null && edit.FontSize == Mark.FontSize(9), "Text tool opens the inline editor at the wheel-adjusted size");
            Wheel(hwnd, 120); Wheel(railHandle, 120);
            Check(studio.Prefs.Width == 9 && edit.FontSize == Mark.FontSize(9) && !studio.Wheel(120),
                "Wheel input is available to the editor and leaves the shared size alone while a text box is open");
            VerifyMixedEditing(studio, hwnd, edit);
            VerifyListDeletion(studio, hwnd, edit);
            VerifyFormattingBar(studio, hwnd, edit);
            VerifySpelling(studio, hwnd, edit);
            PressKey(hwnd, 0x1B, 0x00010001);
            Wheel(railHandle, -120);
            Check(studio.Tool == Tool.Text && studio.Prefs.Width == 8,
                "Wheel sizing resumes on the toolbar after closing the text box");
            studio.Prefs.Tooltips = false;
            DragOnOverlay(hwnd, 25, 25, 25, 25);
            Check(FindButton(studio.Overlay, "Text direction").ToolTip == null &&
                FindButton(studio.Overlay, "Highlight mode").ToolTip == null,
                "The inline text toolbar respects disabled tooltips");
            studio.Prefs.Tooltips = true;
            edit = (AnnotationBox)Keyboard.FocusedElement;
            edit.Text = "Live note";
            edit.SelectAll(); edit.SelectedText = "Temporary";
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x5A, 0x002C0001));
            Check(studio.Overlay.HasTextEditor && edit.Text == "Live note", "Ctrl+Z edits the inline text box while typing");
            studio.Run("Pen");
            Check(studio.Document.Marks.Last().Caption == "Live note", "Changing tools commits the text in place");
            studio.Run("Undo");
            VerifyMonitors(studio, hwnd);
            studio.Run("Pen"); studio.Run("Size8");
            Click(FindButton(studio.Rail, "Ink colors")); Click(PopupButton("#E28223"));
            var stroke = Draw(Tool.Pen, new Point(10,10), new Point(50,10), 8);
            studio.Document.Add(stroke);
            studio.Run("Marker");
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            surface.CaptureMouse();
            Mouse(hwnd, 0x0200, 0, 20, 50);
            var firstRing = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>()
                .Select(d => d.Geometry).OfType<EllipseGeometry>().LastOrDefault();
            Check(firstRing != null && firstRing.Center == new Point(20, 50) && firstRing.RadiusX == 8 * InkSettings.MarkerWidthFactor / 2,
                "Highlighter shows a stroke-width circle centered on the pointer");
            Wheel(hwnd, 120);
            Check(studio.Prefs.Width == 9 && AutomationProperties.GetItemStatus(FindButton(studio.Rail, "Pen size")) == "9 px",
                "Highlighter wheel input updates the shared size and toolbar badge");
            Mouse(hwnd, 0x0200, 0, 60, 50);
            var nextRing = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>()
                .Select(d => d.Geometry).OfType<EllipseGeometry>().LastOrDefault();
            Check(nextRing != null && nextRing.Center == new Point(60, 50) && nextRing.RadiusX == 9 * InkSettings.MarkerWidthFactor / 2,
                "The highlighter circle follows the pointer and reflects the wheel-adjusted width");
            surface.ReleaseMouseCapture();
            Mouse(hwnd,0x0201,1,20,50); Mouse(hwnd,0x0202,0,60,50);
            var highlight = studio.Document.Marks.Last();
            Check(highlight.Tool == Tool.Marker && highlight.Width == 9 * InkSettings.MarkerWidthFactor,
                "Highlighter draws at the wheel-adjusted width");
            studio.Run("Undo");
            Wheel(new WindowInteropHelper(studio.Rail).Handle, -120);
            Check(studio.Prefs.Width == 8, "Scrolling down over the toolbar reduces the Highlighter size");
            Check(studio.ChangeShortcut(CommandIds.Pen, Key.F20, ModifierKeys.None) == null, "Assign a short Pen shortcut");
            Click(FindButton(studio.Rail, "Highlighter"));
            Check(Math.Abs(HintEdge("Pen", "F20", false) - HintEdge("Highlighter", "Ctrl+Shift+4", false)) < 1,
                "Short and long keyboard shortcuts share their left edge in the side window");
            studio.Rail.HideFlyout();
            studio.ResetShortcuts();
            studio.Run("Quick2");
            Check(studio.InkColor == Theme.ColorOf(ToolPresets.Quick[2]), "Recorded quick-color command selects magenta");
            studio.Run("Fade3"); Check(studio.Prefs.FadeEnabled && studio.Prefs.FadeIndex == 3, "Very long fading-ink preset");
            studio.Run("FadeOff");
            var paper = NewFrame();
            var composite = studio.Compose(paper);
            Check(Pixel(composite,30,10)[2] == 255 && Pixel(composite,30,10)[1] == 0, "Screenshot composition includes opaque red pen ink");
            studio.Run("Visible"); Check(studio.Overlay.Passive && studio.Document.Marks.Count == 1, "Hiding ink preserves strokes and passes input through");
            Check(Pixel(studio.Compose(paper),30,10)[2] == 23, "Hidden ink is absent from screenshots");
            studio.Run("Visible");
            var monitor = Forms.Screen.FromHandle(new WindowInteropHelper(studio.Rail).Handle).Bounds;
            var boardSample = new Drawing.Rectangle(monitor.Location, new Drawing.Size(paper.PixelWidth, paper.PixelHeight));
            studio.Run("White"); Check(Pixel(studio.Compose(paper, boardSample),2,2)[0] == 255, "Whiteboard appears in the capture");
            studio.Run("Black"); Check(Pixel(studio.Compose(paper, boardSample),2,2)[2] == 18, "Blackboard appears in the capture");
            studio.Run("Black"); Check(studio.Board == Board.Desktop, "Choosing the active board returns to desktop");
            studio.Run("Spotlight"); Check(studio.Overlay.Passive, "Highlighted cursor keeps desktop interaction available");
            studio.Run("Clear"); studio.Run("Undo"); Check(studio.Document.Marks.Count == 1, "Undo restores cleared ink");
            var marker = Draw(Tool.Marker, new Point(10,40), new Point(50,40), 12);
            studio.Document.Add(marker);
            byte[] pixel = Pixel(studio.Compose(paper),30,40);
            Check(pixel[2] > 75 && pixel[2] < 150, "Highlighter blends with content underneath");
            var multiline = Draw(Tool.Text, new Point(3,3), new Point(3,3), 4);
            multiline.Caption = "Ink\nText";
            studio.Document.Add(multiline);
            Check(multiline.Intersects(new RectangleGeometry(new Rect(0,22,55,50))), "Multiline text produces erasable glyph geometry");
            studio.Document.Clear();
            foreach (var tool in new[] { Tool.Pen, Tool.Marker, Tool.Line, Tool.Arrow, Tool.Rectangle, Tool.Ellipse, Tool.Triangle }) {
                var mark = Draw(tool, new Point(tool == Tool.Triangle ? 27.5 : 10, 10), new Point(45,45), 3);
                var doc = new InkDocument(); doc.Add(mark);
                if (tool == Tool.Rectangle || tool == Tool.Ellipse || tool == Tool.Triangle) {
                    doc.Erase(new Point(27,27),new Point(27,27),1);
                    Check(doc.Marks.Count == 1, tool+" keeps its hollow center");
                }
                doc.Erase(new Point(0,27), new Point(60,27),2); doc.EndErase();
                Check(doc.Marks.Count == 0, "Swept eraser hits "+tool);
                doc.Undo(0); Check(doc.Marks.Count == 1, "Undo restores "+tool);
            }
            var fading = Draw(Tool.Line, new Point(2,2),new Point(20,20),4); fading.CompletedAt = 5; fading.Lifetime = 2;
            studio.Document.Add(fading);
            int alpha = (10 * 120 + 10) * 4 + 3;
            foreach (double delay in ToolPresets.Lifetimes) {
                fading.Lifetime = delay;
                double start = fading.CompletedAt + delay;
                byte early = InkPixels(studio.Document, start + .25)[alpha];
                byte late = InkPixels(studio.Document, start + .75)[alpha];
                Check(InkPixels(studio.Document, start)[alpha] == 255 && 255 > early && early > late && late > 0 &&
                    InkPixels(studio.Document, start + 1)[alpha] == 0, "Ink fades over one second after the " + delay + " second timer");
            }
            studio.Document.Clear(); studio.Document.Undo(fading.CompletedAt + fading.Lifetime + 1);
            Check(studio.Document.Marks.Count == 0, "Undo does not revive expired ink");
            VerifyPartialErase();
            VerifyToolbarChanges(studio);
            // The toolbar palette checks above expect the first use of its custom color swatch.
            var previousTool = studio.Tool;
            VerifyColorPreviewPacing();
            VerifyFillColorPreview(studio, hwnd);
            VerifyCustomColorPreview(studio, hwnd);
            studio.Run(previousTool.ToString());
            VerifyTips(studio);
            var dialog = new Details(studio, "Settings") { Owner = studio.Rail }; dialog.Show(); Pump();
            CheckFocusFrame(FindButton(dialog, "Tooltips on"));
            CheckFocusFrame(FindButton(dialog, "About"));
            Save(Render((FrameworkElement)dialog.Content), "settings-check.png");
            var shapeSize = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ClickShapeSize");
            Check(shapeSize.Text == "32", "Settings starts with a 32 px click shape size");
            var spell = FindButton(dialog, "Spell check off");
            Check(spell != null && !studio.Prefs.SpellCheck, "Spell check is off by default in Ink settings");
            Click(spell);
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var spellPrefs = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(spellPrefs.SpellCheck && FindButton(dialog, "Spell check on") == spell, "Settings saves the spell check preference in place");
            }
            Click(spell);
            var attachments = FindButton(dialog, "Attach shapes on");
            Check(attachments != null && studio.Prefs.SnapShapeAttachments, "Shape attachment snapping is on by default");
            Click(attachments);
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var storedPrefs = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(!storedPrefs.SnapShapeAttachments, "Settings preserves an explicit choice to turn shape snapping off");
            }
            Click(attachments);
            var sizeBox = (Border)((Panel)shapeSize.Parent).Parent;
            foreach (string value in new[] { "4", "40", "512" }) {
                shapeSize.Text = value; dialog.UpdateLayout();
                var first = shapeSize.GetRectFromCharacterIndex(0);
                var last = shapeSize.GetRectFromCharacterIndex(value.Length - 1, true);
                var center = shapeSize.TranslatePoint(new Point((first.Left + last.Right) / 2, 0), sizeBox);
                Check(Math.Abs(center.X - sizeBox.ActualWidth / 2) < 1,
                    value + " is centered across the full click shape size box");
            }
            shapeSize.Text = "32";
            Check(shapeSize.Focus(), "Click shape size accepts keyboard focus");
            var settingsHandle = new WindowInteropHelper(dialog).Handle;
            shapeSize.SelectAll();
            foreach (char character in "-a ") SendMessage(settingsHandle, 0x0102, new IntPtr(character), new IntPtr(1));
            Pump();
            Check(shapeSize.Text == "32", "Click shape size blocks non-digits while typing");
            foreach (char character in "1234") SendMessage(settingsHandle, 0x0102, new IntPtr(character), new IntPtr(1));
            Pump();
            Check(shapeSize.Text == "123", "Click shape size limits typing to three digits");
            shapeSize.SelectAll();
            foreach (string text in new[] { "1a2", "1234", "123" }) {
                var paste = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText);
                shapeSize.RaiseEvent(paste);
                Check(paste.CommandCancelled == (text != "123"), "Click shape size validates pasted text: " + text);
            }
            shapeSize.Text = "32";
            Click(FindButton(dialog, "Increase click shape size"));
            Check(shapeSize.Text == "33" && studio.Prefs.ClickShapeSize == 33, "Size up arrow increases by one pixel");
            Click(FindButton(dialog, "Decrease click shape size"));
            Check(shapeSize.Text == "32" && studio.Prefs.ClickShapeSize == 32, "Size down arrow decreases by one pixel");
            shapeSize.Text = "45";
            shapeSize.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog), 0, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent });
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var storedPrefs = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(studio.Prefs.ClickShapeSize == 45 && storedPrefs.ClickShapeSize == 45, "Editing click shape size applies immediately and persists");
            }
            Click(FindButton(dialog, "Shortcuts"));
            Check(FindText(dialog, "Keyboard shortcuts"), "Shortcuts opens directly to key assignments");
            Pump();
            var layout = (DockPanel)((Border)dialog.Content).Child;
            var viewer = layout.Children.OfType<ScrollViewer>().Single();
            var bar = (ScrollBar)viewer.Template.FindName("PART_VerticalScrollBar",viewer);
            var track = (Track)bar.Template.FindName("PART_Track",bar);
            Check(track.Thumb.Template.FindName("Handle",track.Thumb) != null && bar.IsVisible,
                "Shortcuts uses the dark scrollbar when its contents overflow");
            var reset = FindButton(dialog, UiText.ResetShortcuts);
            var heading = (DockPanel)reset.Parent;
            var subtitle = ((StackPanel)heading.Parent).Children.OfType<TextBlock>().Single(label => label.Text == UiText.EditShortcuts);
            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch");
            var headerControls = new FrameworkElement[] { heading, reset, subtitle, search };
            var headerPositions = headerControls.Select(control => control.PointToScreen(new Point())).ToArray();
            var shortcut = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen);
            double shortcutTop = shortcut.PointToScreen(new Point()).Y;
            viewer.PageDown(); Pump();
            Check(viewer.VerticalOffset > 0, "Dark scrollbar supports paging");
            Check(shortcut.PointToScreen(new Point()).Y < shortcutTop &&
                headerControls.Select(control => control.PointToScreen(new Point())).SequenceEqual(headerPositions),
                "Shortcuts keeps the title, reset, subtitle, and search fixed while rows scroll");
            double offset = viewer.VerticalOffset;
            search.RaiseEvent(new MouseWheelEventArgs(WpfMouse.PrimaryDevice, 0, -120) { RoutedEvent = WpfMouse.MouseWheelEvent });
            Pump();
            Check(viewer.VerticalOffset > offset, "Mouse wheel over the pinned search field scrolls the shortcut list");
            VerifyShortcutSearch(dialog, track);
            VerifyShortcutEditor(studio, dialog);
            VerifyHiddenShortcuts(studio, dialog);
            VerifyInternalShortcutWarnings(studio, dialog);
            VerifyShortcutColumnStability(studio, dialog);
            Click(FindButton(dialog, CommandIds.About));
            Check(FindText(dialog, AppInfo.DisplayVersion), "About shows the current version");
            Check(LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch") == null, "Leaving Shortcuts removes the pinned header");
            VerifyDetailsTabReuse(studio, dialog, viewer);
            dialog.Close();
            VerifyCustomShapes(studio);
            var tray = studio.TrayIcon;
            var trayActions = tray.ContextMenu.MenuItems;
            Check(tray.Visible && tray.Icon != null && tray.Text == "Wordsmith", "Wordsmith publishes its notification area icon");
            Check(trayActions.Count == 1 && trayActions[0].Text == "Exit Wordsmith", "Tray menu offers only Exit Wordsmith");
            VerifyHideToTray(studio);
            trayActions[0].PerformClick(); Pump();
            Check(!tray.Visible && !studio.Rail.IsVisible && !studio.Overlay.IsVisible, "Tray Exit removes the icon and closes Wordsmith");
            Check(studio.Notice.Dispatcher.Thread.Join(2000), "Tray Exit stops the copy confirmation thread");
            GC.KeepAlive(app);
        }
        private static void VerifyDetailsTabReuse(Studio studio, Details dialog, ScrollViewer viewer)
        {
            var bodies = ToolPresets.DetailsTabs.Select(tab => {
                Click(FindButton(dialog, tab));
                return viewer.Content;
            }).ToArray();
            for (int i = 0; i < ToolPresets.DetailsTabs.Length; i++) {
                string tab = ToolPresets.DetailsTabs[i];
                var tabButton = FindButton(dialog, tab);
                Click(tabButton);
                Check(ReferenceEquals(viewer.Content, bodies[i]) && tabButton.Background == ThemeColors.Active,
                    tab + " reuses its content and shows its selected state");
            }

            Click(FindButton(dialog, CommandIds.Shortcuts));
            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch");
            var pen = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen);
            viewer.ScrollToBottom(); Pump();
            Check(viewer.VerticalOffset > 0, "The shortcut list scrolls before switching tabs");
            Click(FindButton(dialog, CommandIds.About));
            Click(FindButton(dialog, CommandIds.Shortcuts));
            Check(ReferenceEquals(pen, FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen)) &&
                viewer.VerticalOffset == 0, "Returning to Shortcuts reuses its rows and resets the scroll position");

            search.Text = "Pen";
            Click(FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen));
            Check(FindText(dialog, UiText.PressShortcut), "Opening the shortcut editor starts recording");
            Click(FindButton(dialog, CommandIds.Settings));
            Check(studio.ChangeShortcut(CommandIds.Pen, Key.F18, ModifierKeys.None) == null,
                "Wordsmith can change a binding while Shortcuts is hidden");
            Click(FindButton(dialog, CommandIds.Shortcuts));
            pen = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen);
            Check(ReferenceEquals(search, LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch")) &&
                search.Text.Length == 0 && FindText(pen, "F18") && FindText(dialog, UiText.EditShortcuts),
                "Returning to Shortcuts clears search and recording and shows the new binding");
            Click(FindButton(dialog, UiText.ResetShortcuts));
        }
        private static void VerifyTips(Studio studio)
        {
            Click(FindButton(studio.Rail, AppInfo.Name));
            Click(PopupButton(CommandIds.Tips));
            var dialog = Application.Current.Windows.OfType<Details>().Single();
            var tipTab = FindButton(dialog, CommandIds.Tips);
            var tabs = ((Panel)tipTab.Parent).Children.OfType<Button>().Select(AutomationProperties.GetName);
            Check(tabs.SequenceEqual(new[] { CommandIds.Settings, CommandIds.Shortcuts, CommandIds.Tips, CommandIds.About }),
                "Tips appears between Shortcuts and About");
            Check(tipTab.Background == ThemeColors.Active, "The main menu opens with Tips selected");
            var layout = (DockPanel)((Border)dialog.Content).Child;
            var viewer = layout.Children.OfType<ScrollViewer>().Single();
            var tips = ((StackPanel)viewer.Content).Children.OfType<StackPanel>().ToArray();
            Check(tips.Select(row => ((TextBlock)row.Children[0]).Text).SequenceEqual(new[] { "Temporary selection",
                "Select all shapes", "Shape alignment", "Proportional scaling", "Recolor existing ink", "Selection context menu",
                "Edit text in place", "Mixed formatting", "Automatic replacement", "Inline equations", "Undo and redo", "Mouse-wheel sizing", "Pen smoothness",
                "Number-step restart", "Custom-shape management",
                "Import and export PNG drawings", "Rotate toolbar", "Hide toolbar in the tray" }),
                "Tips lists the topics in order");
            Func<StackPanel, string> tipText = row => {
                var description = (TextBlock)row.Children[1];
                return new TextRange(description.ContentStart, description.ContentEnd).Text;
            };
            string drawingTip = tipText(tips[tips.Length - 3]);
            Check(drawingTip == "Right-click the toolbar icon and choose Export to save an editable PNG without the background. " +
                "Choose Import to restore it.", "Tips explains how to export and restore an editable PNG");
            Check(tipText(tips[tips.Length - 2]) ==
                "Right-click the toolbar icon and choose Horizontal toolbar to arrange the tools in a row, or Vertical toolbar to stack them in a column.",
                "Tips explains how to rotate the toolbar in either direction");
            Check(tipText(tips.Last()) ==
                "Right-click the toolbar icon and choose Hide toolbar. Click the Wordsmith icon in the system tray to bring the toolbar back.",
                "Tips explains how to hide the toolbar and restore it from the tray");
            var keyCaps = tips.SelectMany(row => ((TextBlock)row.Children[1]).Inlines.OfType<InlineUIContainer>())
                .Select(inline => ((TextBlock)((Border)inline.Child).Child).Text);
            Check(keyCaps.SequenceEqual(new[] { "Ctrl", "Ctrl", "Ctrl+A", "Alt", "Shift", "Enter", "Shift+Enter",
                "Esc", "Ctrl+A", "Space", "Enter", "Ctrl+Z", "Ctrl+Y", "Ctrl+Shift+Z" }), "Tips renders every keyboard shortcut as a keycap");
            var menuNames = tips.SelectMany(row => ((TextBlock)row.Children[1]).Inlines.OfType<Run>())
                .Where(run => run.FontWeight == FontWeights.Bold && run.Foreground == ThemeColors.Muted).Select(run => run.Text);
            Check(menuNames.SequenceEqual(new[] { "Select shapes", "Number steps", "Select shapes", "Math", "Ω", "Tooltips",
                "Select shapes", "Partial Erase", "Pen", "Smoothness", "Drawing tools", "Number steps", "Shapes", "Export", "Import",
                "Horizontal toolbar", "Vertical toolbar", "Hide toolbar" }), "Tips shows menu and control names in bold");
            Check(AutomationProperties.GetName(tips[1].Children[1]) ==
                "With Select shapes active, press Ctrl+A to select all drawings on the canvas.",
                "The select-all tip exposes its keycap text to assistive technology");
            Save(Render((FrameworkElement)dialog.Content), "tips-check.png");

            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "TipSearch");
            var clearSearch = FindButton(dialog, UiText.ClearTipSearch);
            Check(AutomationProperties.GetName(search) == UiText.SearchTips && !clearSearch.IsVisible,
                "Tips search has an accessible name and hides its clear button when empty");
            var searchPosition = search.PointToScreen(new Point());
            search.RaiseEvent(new MouseWheelEventArgs(WpfMouse.PrimaryDevice, 0, -120) { RoutedEvent = WpfMouse.MouseWheelEvent });
            Pump();
            Check(viewer.VerticalOffset > 0 && search.PointToScreen(new Point()) == searchPosition,
                "The wheel scrolls the tips without moving the search field");
            search.Text = "replacement";
            Pump();
            var replacement = (TextBlock)tips.Single(row => row.IsVisible).Children[1];
            Check(AutomationProperties.GetName(replacement).Contains(@"\alpha or >= and press Space to get α or ≥"),
                "Searching for replacement finds the symbol shortcuts and their Space trigger");
            Check(replacement.Inlines.OfType<Run>().Where(run => run.FontFamily.Source == "Consolas")
                .Select(run => run.Text).SequenceEqual(new[] { @"\alpha", ">=", "α", "≥" }),
                "The replacement tip formats both shortcuts and both symbols as inline code");
            Save(Render((FrameworkElement)dialog.Content), "replacement-tip-check.png");
            Click(FindButton(dialog, "See all"));
            var list = (StackPanel)viewer.Content;
            var cells = list.Children.OfType<UniformGrid>().SelectMany(grid => grid.Children.OfType<DockPanel>()).ToArray();
            Check(list.Children.OfType<UniformGrid>().Count() == 6 && cells.Length == 136 && cells.All(cell => {
                int start;
                string code = ((TextBlock)cell.Children[1]).Text;
                return MathSymbols.Replacement(code, code.Length, out start) == ((TextBlock)cell.Children[0]).Text && start == 0;
            }), "See all lists every shortcut and alias with its actual replacement in six categories");
            Save(Render((FrameworkElement)dialog.Content), "replacements-check.png");
            var lookup = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ReplacementSearch");
            lookup.Text = "≥"; Pump();
            Check(FindText(list, ">=") && FindText(list, @"\ge") && FindText(list, @"\geq") && !FindText(list, @"\alpha"),
                "Symbol search finds shorthand, commands and aliases across categories");
            Click(FindButton(dialog, "Back"));
            Check(search.Text == "replacement" && replacement.IsVisible && FindButton(dialog, "See all") != null,
                "Back restores the filtered Tips list");
            search.Text = "inline"; Pump();
            Check(AutomationProperties.GetName(tips.Single(row => row.IsVisible).Children[1]).Contains(@"$\frac{a}{b}$"),
                "Tips shows how to enter inline equations in ordinary text");
            Save(Render((FrameworkElement)dialog.Content), "inline-equations-tip.png");
            search.Text = "export";
            Pump();
            Check(tips.Where(row => row.IsVisible).SequenceEqual(new[] { tips[tips.Length - 3] }),
                "Searching for Export finds the editable PNG tip");
            Save(Render((FrameworkElement)dialog.Content), "drawing-tip-check.png");
            search.Text = " TRAY ";
            Pump();
            Check(tips.Where(row => row.IsVisible).SequenceEqual(new[] { tips.Last() }) && viewer.VerticalOffset == 0 &&
                search.PointToScreen(new Point()) == searchPosition,
                "Tips search trims and ignores case, filters the titles, and keeps its position");
            var hideTitle = (TextBlock)tips.Last().Children[0];
            Check(hideTitle.Inlines.OfType<Run>().Any(run => run.Text == "tray" && run.Background == ThemeColors.Active),
                "Tips search highlights the matching part of the title");
            search.Text = "no such tip";
            Pump();
            Check(tips.All(row => !row.IsVisible) &&
                ((StackPanel)viewer.Content).Children.OfType<TextBlock>().Single().IsVisible,
                "Tips search shows an empty state when no titles match");
            Click(clearSearch);
            Check(search.Text.Length == 0 && search.IsKeyboardFocused && !clearSearch.IsVisible &&
                tips.All(row => row.IsVisible) && hideTitle.Inlines.OfType<Run>().All(run => run.Background != ThemeColors.Active),
                "Clearing Tips search restores the full list and returns focus without highlights");

            Click(FindButton(dialog, CommandIds.Settings));
            Check(LogicalTreeHelper.FindLogicalNode(dialog, "TipSearch") == null, "Leaving Tips removes the search field");
            Check(!FindText(dialog, "Pen width and ink color are remembered when you close the toolbar.") &&
                !FindText(dialog, "Mouse-wheel sizing"), "Settings omits the ink preference note and leaves wheel sizing to Tips");
            Click(FindButton(dialog, CommandIds.Tips));
            Check(tips.Any(row => row.IsVisible && tipText(row) ==
                "Roll the mouse wheel to adjust the shared pen size while a drawing tool, a shape tool, or Partial Erase is active."),
                "The Tips tab shows wheel sizing help");
            dialog.Close();
        }
        private static void VerifyHideToTray(Studio studio)
        {
            var rail = studio.Rail;
            var handle = new WindowInteropHelper(rail).Handle;
            var panel = (Border)((Viewbox)rail.Content).Child;
            var grip = (Border)((Panel)panel.Child).Children[0];
            var tray = studio.TrayIcon;
            // The isolated desktop has no Explorer notification area. Raise the same WinForms mouse event Explorer delivers.
            var notifyClick = tray.GetType().GetMethod("OnMouseClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Action<System.Windows.Forms.MouseButtons> trayClick = button => {
                notifyClick.Invoke(tray, new object[] { new System.Windows.Forms.MouseEventArgs(button, 1, 0, 0, 0) }); Pump();
            };
            studio.Run("Pen"); rail.KeepOnScreen(); Pump();
            Point position = rail.PointToScreen(new Point());
            var marks = studio.Document.Marks.ToArray();
            Check(studio.ChangeShortcut(CommandIds.Visible, Key.F21, ModifierKeys.None) == null, "Set a test shortcut for tray suspension");
            studio.Prefs.Shortcuts = true; studio.RegisterKeys();
            studio.Run(CommandIds.Settings);
            var settings = Application.Current.Windows.OfType<Details>().Single();
            grip.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
            Pump();
            var menu = grip.ContextMenu;
            var hide = SelectionAction(menu, "Hide toolbar");
            Check(menu.IsOpen && menu.Items.Count == 5 && Equals(((MenuItem)menu.Items[0]).Header, "Import") &&
                Equals(((MenuItem)menu.Items[1]).Header, "Export") && menu.Items[2] is Separator &&
                Equals(((MenuItem)menu.Items[3]).Header, "Horizontal toolbar") && menu.Items[4] == hide,
                "Right-clicking the nib offers Import and Export above Horizontal toolbar and Hide toolbar");
            Save(RenderPopup(menu), "toolbar-menu-check.png");
            VerifyMenuHoverWithCtrl((MenuItem)menu.Items[0], hide, Key.LeftCtrl);
            VerifyMenuHoverWithCtrl(SelectionAction(menu, "Horizontal toolbar"), hide, Key.LeftCtrl);
            menu.IsOpen = false;
            studio.ShowCopyNotice();
            hide.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Pump();
            Check(!rail.IsVisible && !studio.Overlay.IsVisible && !settings.IsVisible && tray.Visible &&
                !studio.Notice.Dispatcher.Invoke(() => studio.Notice.Window.IsVisible), "Hide toolbar leaves only the tray icon");
            uint key = (uint)KeyInterop.VirtualKeyFromKey(Key.F21);
            Check(Desktop.RegisterHotKey(handle, 200, 0, key), "Hiding to tray releases the global shortcut");
            Desktop.UnregisterHotKey(handle, 200);
            trayClick(System.Windows.Forms.MouseButtons.Right);
            Check(!rail.IsVisible, "A right tray click keeps the toolbar hidden");
            trayClick(System.Windows.Forms.MouseButtons.Left);
            Check(rail.IsVisible && studio.Overlay.IsVisible && rail.PointToScreen(new Point()) == position && studio.Tool == Tool.Pen &&
                studio.Document.Marks.SequenceEqual(marks), "One left tray click restores position, drawing tool and ink");
            Check(!Desktop.RegisterHotKey(handle, 200, 0, key), "Restoring from tray reclaims the shortcut");
            studio.Run(CommandIds.Visible);
            studio.HideToTray(); trayClick(System.Windows.Forms.MouseButtons.Left);
            Check(rail.IsVisible && !studio.Visible && studio.Overlay.Passive, "Restoring a collapsed toolbar preserves hidden ink");
            studio.HideToTray();
        }
        private static void WithShapeEditor(Action open, Action<ShapeEditor, InkCanvas, TextBox> exercise)
        {
            Exception failure = null;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var editor = Application.Current.Windows.OfType<ShapeEditor>().Single();
                try {
                    exercise(editor, (InkCanvas)LogicalTreeHelper.FindLogicalNode(editor, "DrawingArea"),
                        (TextBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeName"));
                } catch (Exception e) { failure = e; }
                finally { if (editor.IsVisible) editor.Close(); }
            }), DispatcherPriority.ApplicationIdle);
            open();
            if (failure != null) throw new InvalidOperationException("Custom shape editor check failed", failure);
        }
        private static System.Collections.Generic.List<Drawing.Rectangle> TrackVisibleBounds(Window window)
        {
            var bounds = new System.Collections.Generic.List<Drawing.Rectangle>();
            window.SourceInitialized += delegate {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                source.AddHook(delegate(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled) {
                    WindowRect rect;
                    if (message == 0x0047 && IsWindowVisible(handle) && GetWindowRect(handle, out rect))
                        bounds.Add(Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
                    return IntPtr.Zero;
                });
            };
            return bounds;
        }
        private static void VerifyTipsOpening(Studio studio, Forms.Screen screen)
        {
            var tips = new Details(studio, CommandIds.Tips) { Owner = studio.Rail };
            var bounds = TrackVisibleBounds(tips);
            tips.Show(); Pump();
            Check(bounds.Count > 0 && screen.WorkingArea.Contains(bounds[0]) && bounds.All(rect => rect == bounds[0]) &&
                VisualTreeHelper.GetDpi(tips).DpiScaleX == VisualTreeHelper.GetDpi(studio.Rail).DpiScaleX,
                "Tips opens at its final size and position beside the " + (studio.Rail.Horizontal ? "horizontal" : "vertical") +
                " toolbar on " + screen.DeviceName + " (visible bounds " + string.Join(", ", bounds) + ")");
            tips.Close();
        }
        private static void VerifyShapeEditorMonitors(Studio studio)
        {
            var shape = CustomShape.Create(Guid.NewGuid().ToString("N"), "Monitor check",
                new StrokeCollection { new Stroke(new StylusPointCollection(new[] { new Point(10, 10), new Point(40, 20) })) });
            Point previous = studio.Rail.PointToScreen(new Point());
            var screens = Forms.Screen.AllScreens;
            studio.Prefs.CustomShapes.Add(shape);
            try {
                foreach (var screen in screens) {
                    var area = screen.WorkingArea;
                    Desktop.Place(studio.Rail, area.Left + 40, area.Top + 40); Pump();
                    var topLeft = new Point(area.Left, area.Top);
                    var bottomRight = new Point(area.Right, area.Bottom);
                    double scale = Desktop.MonitorScale(topLeft);
                    var other = screens.FirstOrDefault(s => Desktop.MonitorScale(new Point(s.Bounds.Left, s.Bounds.Top)) != scale);
                    var window = new ShapeEditor(studio, shape);
                    var openingBounds = TrackVisibleBounds(window);
                    WithShapeEditor(() => window.ShowInWorkArea(), (editor, pad, name) => {
                        Check(openingBounds.Count > 0 && openingBounds.All(rect => rect == area),
                            "Edit Custom Shape has full-size native bounds from first show on " + screen.DeviceName +
                            " (visible bounds " + string.Join(", ", openingBounds) + ", work area " + area + ")");
                        Action<string> verifyBounds = description => {
                            Point editorStart = editor.PointToScreen(new Point());
                            Point editorEnd = editor.PointToScreen(new Point(editor.ActualWidth, editor.ActualHeight));
                            Check((editorStart - topLeft).Length <= 1 && (editorEnd - bottomRight).Length <= 2 &&
                                VisualTreeHelper.GetDpi(editor).DpiScaleX == scale,
                                description + " at " + scale * 100 + "% on " + screen.DeviceName +
                                " (editor " + editorStart + " to " + editorEnd + ", work area " + area + ")");
                        };
                        verifyBounds("Edit Custom Shape fills the work area");
                        if (other != null) {
                            // A native move to a differently scaled monitor makes Windows send a real DPI change.
                            Desktop.Place(editor, other.Bounds.Left + 40, other.Bounds.Top + 40, 200, 200); Pump();
                            verifyBounds("Edit Custom Shape refits the toolbar monitor after a DPI change");
                        }
                    });
                }
            } finally {
                studio.Prefs.CustomShapes.Remove(shape);
                Desktop.Place(studio.Rail, previous.X, previous.Y); Pump();
            }
        }
        private static void VerifyCustomPathAnchors(Studio studio)
        {
            Point start = new Point(35, 90), middle = new Point(65, 90), finish = new Point(86, 90);
            Func<Point, Point, Stroke> segment = (from, to) => new Stroke(new StylusPointCollection(new[] { from, to }));
            var dashes = new StrokeCollection {
                segment(start, new Point(45, 90)), segment(middle, new Point(54, 90)), segment(new Point(75, 90), finish)
            };
            var shape = CustomShape.Create(Guid.NewGuid().ToString("N"), "Dashes", dashes);
            var reopened = shape.OpenDrawing();
            start = reopened[0].StylusPoints[0].ToPoint(); finish = reopened[2].StylusPoints[1].ToPoint();
            Check(shape.Anchors.SequenceEqual(new[] { start, finish }), "A saved dashed path exposes only its outside endpoints");

            var stamp = Draw(Tool.Custom, new Point(100, 130), new Point(202, 130), 3);
            stamp.CustomOutline = shape.Outline;
            stamp.ShapeTemplate = shape;
            var marks = new System.Collections.Generic.List<Mark> { stamp };
            var nearStart = ShapeAttachments.FindAnchor(marks, new Point(102, 131), 0);
            var nearFinish = ShapeAttachments.FindAnchor(marks, new Point(200, 131), 0);
            Check(nearStart.HasValue && (nearStart.Value.Position - stamp.Points[0]).Length < .01 &&
                nearFinish.HasValue && (nearFinish.Value.Position - stamp.Points[1]).Length < .01 &&
                !ShapeAttachments.FindAnchor(marks, new Point(160, 130), 0).HasValue,
                "A placed dashed path accepts attachments at its scaled ends and skips its internal dash junctions");

            var editorWindow = new ShapeEditor(studio, shape);
            WithShapeEditor(() => editorWindow.ShowInWorkArea(), (editor, pad, name) => {
                var drawing = (ShapeDrawingPad)pad;
                drawing.SelectTool(Tool.Line);
                var guides = drawing.Guides.Children.OfType<System.Windows.Shapes.Path>().Single();
                var pressed = new Point(45, 170);
                EditorMouse(editor, pad, 0x0201, 1, pressed);
                EditorMouse(editor, pad, 0x0200, 1, start + new Vector(2, 1));
                var rings = guides.Data as GeometryGroup;
                Check(rings != null && rings.Children.OfType<EllipseGeometry>().Select(ring => ring.Center).SequenceEqual(new[] { finish }),
                    "Snapping to one end of a reopened path reveals the other end");
                EditorMouse(editor, pad, 0x0200, 1, middle);
                Check(guides.Data == null, "The editor does not show snap guides at interior dashes");
                EditorMouse(editor, pad, 0x0202, 0, pressed);

                drawing.SelectTool(Tool.Arrow);
                EditorDrag(editor, pad, finish, new Point(133, 118));
                var tip = pad.Strokes.Last().StylusPoints[1].ToPoint();
                drawing.SelectTool(Tool.Rectangle);
                EditorDrag(editor, pad, new Point(180, 60), new Point(240, 145));
                var rectangle = ShapeDrawingPad.Anchors(pad.Strokes.Last()).ToArray();
                var composite = CustomShape.Create(shape.Id, shape.Name, pad.Strokes);
                var expected = new[] { start, tip }.Concat(rectangle).ToArray();
                Check(composite.Anchors.Length == expected.Length &&
                    composite.Anchors.Zip(expected, (actual, anchor) => (actual - anchor).Length < .1).All(match => match),
                    "A dashed path that bends into an arrow shares two anchors and a separate rectangle keeps its anchors");

                // Reproduce the reported drawing, including the reversed strokes and drawing order.
                pad.Strokes.Clear();
                drawing.SnappingEnabled = false;
                drawing.SelectTool(Tool.Line);
                foreach (int from in new[] { 90, 130, 170, 210, 250, 70, 30, 290, 330 }) {
                    int to = from + (from == 70 || from == 30 ? -20 : 20);
                    EditorDrag(editor, pad, new Point(from, 70), new Point(to, 70));
                }
                var patterned = CustomShape.Create(shape.Id, shape.Name, pad.Strokes);
                Check(pad.Strokes.Count == 9 && patterned.Anchors.Length == 2 &&
                    Math.Abs(patterned.Anchors.Min(anchor => anchor.X) - 10) < 1 &&
                    Math.Abs(patterned.Anchors.Max(anchor => anchor.X) - 350) < 1,
                    "Nine 20-unit line strokes with matching gaps expose only the two outside endpoints");

                var pair = new StrokeCollection { pad.Strokes[0], pad.Strokes[1] };
                var separate = CustomShape.Create(shape.Id, shape.Name, pair);
                var separateEnds = separate.OpenDrawing().SelectMany(stroke => stroke.StylusPoints.Select(point => point.ToPoint()));
                Check(separate.Anchors.SequenceEqual(separateEnds), "Two spaced line strokes expose both endpoints of each stroke");

                pad.Strokes.Clear(); pad.Strokes.Add(pair);
                drawing.SelectTool(Tool.Arrow);
                EditorDrag(editor, pad, new Point(170, 70), new Point(215, 105));
                var standaloneArrow = CustomShape.Create(shape.Id, shape.Name, new StrokeCollection { pad.Strokes.Last() });
                var arrowShaft = standaloneArrow.OpenDrawing()[0].StylusPoints.Take(2).Select(point => point.ToPoint());
                Check(standaloneArrow.Anchors.SequenceEqual(arrowShaft), "A standalone custom arrow exposes just its tail and tip");
                var pointed = CustomShape.Create(shape.Id, shape.Name, pad.Strokes);
                Check(pointed.Anchors.Length == 2 && pointed.Anchors.Any(anchor => (anchor - new Point(215, 105)).Length < 1),
                    "A repeated gap leading into an arrow makes the tip the path's far anchor");
            });

            var fork = new Point(150, 150);
            var branches = new StrokeCollection {
                segment(new Point(110, 150), fork), segment(fork, new Point(190, 150)), segment(fork, new Point(150, 190))
            };
            Check(ShapePathAnchors.Collect(branches).Count() == 6,
                "A fork keeps its stroke endpoints when there are competing continuations");
        }
        private static void VerifyCustomShapes(Studio studio)
        {
            var before = studio.Document.Marks.ToArray();
            Click(FindButton(studio.Rail, AppInfo.Name));
            var items = ((Panel)PopupButton(CommandIds.CreateShape).Parent).Children.Cast<UIElement>().Skip(1)
                .Select(child => child is Button ? AutomationProperties.GetName(child) : "|");
            Check(items.SequenceEqual(new[] { CommandIds.CreateShape, "|", "Settings", "Shortcuts", "Tips", "About", "|", UiText.CloseToolbar }),
                "Main menu separates creation, settings pages and closing");
            WithShapeEditor(() => Click(PopupButton(CommandIds.CreateShape)), (editor, pad, name) => {
                var save = FindButton(editor, "Save");
                Check(!save.IsEnabled && editor.Background == ThemeColors.Blackboard, "New shapes open on a blank blackboard");
                var grid = Render(pad);
                var line = Pixel(grid, 10, 15);
                Check(!line.SequenceEqual(Pixel(grid, 15, 15)) && line.SequenceEqual(Pixel(grid, 30, 15)) &&
                    line.SequenceEqual(Pixel(grid, 15, 10)) && line.SequenceEqual(Pixel(grid, 15, 30)),
                    "The empty custom shape pad shows a repeating horizontal and vertical grid");
                Check(FindText(editor, "Hold Shift to draw circles, squares, and equilateral triangles, or snap lines and arrows to 15\u00B0 steps."),
                    "The shape editor displays its Shift drawing hint");
                var workArea = Desktop.WorkArea(studio.Rail.PointToScreen(new Point()));
                Check((editor.PointToScreen(new Point()) - workArea.TopLeft).Length <= 1 &&
                    (editor.PointToScreen(new Point(editor.ActualWidth, editor.ActualHeight)) - workArea.BottomRight).Length <= 2,
                    "Shape editor fills the toolbar monitor's work area");
                var points = new StylusPointCollection(new[] { new Point(20,20), new Point(100,20), new Point(100,60) });
                IntPtr handle = new WindowInteropHelper(editor).Handle;
                Vector pos = pad.PointToScreen(new Point(20,20)) - editor.PointToScreen(new Point());
                int x = (int)pos.X, y = (int)pos.Y;
                Mouse(handle, 0x0200, 0, x, y); Mouse(handle, 0x0201, 1, x, y);
                Mouse(handle, 0x0200, 1, x + 80, y); Mouse(handle, 0x0202, 0, x + 80, y + 40);
                Check(pad.Strokes.Count == 1 && save.IsEnabled, "Pointer input draws directly inside the blackboard frame");
                Click(FindButton(editor, "Undo stroke"));
                Check(!save.IsEnabled, "Undoing the last editor stroke prevents saving an empty shape");
                VerifyEditorTools(editor, pad);
                VerifyLengthSnapping(editor, (ShapeDrawingPad)pad);
                VerifyShapeSnapping(editor, (ShapeDrawingPad)pad);
                VerifyEditorMoves(editor, (ShapeDrawingPad)pad);
                VerifyMoveCursor(editor, (ShapeDrawingPad)pad, name);
                VerifyMoveSnapping(editor, (ShapeDrawingPad)pad);
                VerifyEditorGrid(editor, pad, name);
                pad.Strokes.Add(new System.Windows.Ink.Stroke(points));
                name.Text = "Line";
                Check(!save.IsEnabled, "Custom names cannot shadow built-in shapes");
                name.Text = new string('A', 19);
                Check(name.MaxLength == 18 && !save.IsEnabled, "The shape editor rejects names longer than 18 characters");
                name.Text = new string('A', 18);
                Check(save.IsEnabled, "The shape editor accepts an 18-character name");
                name.Text = "Corner";
                Check(save.IsEnabled, "A named freehand drawing is ready to save");
                Click(save);
            });
            var entry = studio.Prefs.CustomShapes.Single();
            Check(studio.Document.Marks.SequenceEqual(before) && studio.ShortcutHint(entry.Command) == "",
                "Saving a custom shape preserves board ink and starts without a shortcut");
            studio.Run(CommandIds.Shortcuts);
            var shortcuts = Application.Current.Windows.OfType<Details>().Single();
            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(shortcuts, "ShortcutSearch");
            search.Text = "corner";
            shortcuts.UpdateLayout();
            var assign = FindButton(shortcuts, UiText.EditShortcutFor + "Corner");
            Check(FindText(shortcuts, UiText.CustomShapes) && FindText(assign, "Assign") &&
                FindButton(shortcuts, UiText.EditShortcutFor + CommandIds.Line) == null,
                "Shortcut search finds the unassigned custom shape by name");
            search.Clear();
            var shortcutScroll = ((DockPanel)((Border)shortcuts.Content).Child).Children.OfType<ScrollViewer>().Single();
            shortcutScroll.ScrollToBottom(); Pump();
            assign = FindButton(shortcuts, UiText.EditShortcutFor + "Corner");
            double offset = shortcutScroll.VerticalOffset, extent = shortcutScroll.ExtentHeight;
            double rowTop = assign.PointToScreen(new Point()).Y;
            Click(assign);
            Check(offset > 0 && shortcutScroll.VerticalOffset == offset && shortcutScroll.ExtentHeight == extent &&
                assign.PointToScreen(new Point()).Y == rowTop,
                string.Format("Editing a custom shortcut keeps the scroll position and row stable (offset {0} to {1}, extent {2} to {3}, row Y {4} to {5})",
                    offset, shortcutScroll.VerticalOffset, extent, shortcutScroll.ExtentHeight, rowTop, assign.PointToScreen(new Point()).Y));
            assign.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(shortcuts), 0, Key.F19)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Pump();
            Check(shortcutScroll.VerticalOffset == offset && shortcutScroll.ExtentHeight == extent &&
                assign.PointToScreen(new Point()).Y == rowTop, "Assigning a custom shortcut keeps the scroll position and row stable");
            shortcuts.Close();
            studio.Run(CommandIds.Cursor);
            studio.Run("Line");
            Click(FindButton(studio.Rail, "Line"));
            var row = PopupButton("Corner");
            Check(FindText(row, "F19") && row.ContextMenu.Items.Count == 2, "Shape row shows its assigned shortcut and edit/delete actions");
            Check(Math.Abs(HintEdge("Corner", "F19", false) - HintEdge("Line", "Ctrl+Shift+L", false)) <= 2,
                "Custom and preset shape shortcuts start at the same column");
            var rowIcon = ((Grid)row.Content).Children.OfType<System.Windows.Shapes.Path>().Single();
            var normalBackground = row.Background;
            var frame = (Border)row.Template.FindName(ControlLayout.ButtonFrame, row);
            row.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
            WaitForUi(Timing.DismissDelay);
            Check(row.ContextMenu.IsOpen && PopupButton("Corner") == row, "Right-click keeps the custom shape menu open past the flyout dismissal delay");
            Check(row.ContextMenu.Placement == PlacementMode.MousePoint, "The custom shape menu opens at the cursor");
            VerifyMenuHoverWithCtrl(SelectionAction(row.ContextMenu, "Edit"), SelectionAction(row.ContextMenu, "Delete"), Key.RightCtrl);
            Check(frame.Background == ThemeColors.Hover, "The custom shape row stays highlighted while hovering the Edit/Delete menu");
            row.ContextMenu.IsOpen = false;
            WaitForUi(Timing.DismissDelay);
            Check(row.Background == normalBackground, "Closing the Edit/Delete menu restores the custom shape row background");
            Click(row);
            var railButton = FindButton(studio.Rail, "Corner");
            Check(studio.Tool == Tool.Custom && studio.SelectedShape == entry && railButton != null, "Selecting the shape activates its toolbar icon");
            var railIcon = ((Grid)railButton.Content).Children.OfType<System.Windows.Shapes.Path>().Single();
            Check(!rowIcon.Data.IsEmpty() && rowIcon.Data.Bounds == railIcon.Data.Bounds && rowIcon.Stroke == ThemeColors.Ink &&
                railIcon.Stroke == ThemeColors.Mint, "The custom shape row previews the same outline as the toolbar");
            studio.Run("Pen");
            studio.Prefs.Shortcuts = true; studio.RegisterKeys();
            int hotkey = Array.FindIndex(studio.Bindings, b => b.Command == entry.Command) + 1;
            SendMessage(new WindowInteropHelper(studio.Rail).Handle, WindowsApi.HotkeyMessage, new IntPtr(hotkey),
                new IntPtr(KeyInterop.VirtualKeyFromKey(Key.F19) << 16));
            Check(studio.Tool == Tool.Custom && studio.SelectedShape == entry, "The registered shortcut selects its custom shape");
            studio.Prefs.Shortcuts = false; studio.RegisterKeys();
            var overlay = new WindowInteropHelper(studio.Overlay).Handle;
            int originalWidth = studio.Prefs.Width;
            Wheel(overlay, 120);
            Mouse(overlay, 0x0200, 0, 30, 30); Mouse(overlay, 0x0201, 1, 30, 30); Mouse(overlay, 0x0202, 0, 30, 30);
            var mark = studio.Document.Marks.Last();
            Check(mark.Tool == Tool.Custom && mark.CustomOutline == entry.Outline && mark.Width == originalWidth + 1,
                "Overlay click commits the selected custom outline at the wheel-adjusted width");
            Wheel(overlay, -120);
            var placed = CustomShape.Place(entry.Outline, mark.Points.First(), mark.Points.Last()).Bounds;
            Check(Math.Abs(placed.Width - studio.Prefs.ClickShapeSize) < .01 && Math.Abs(placed.Height / placed.Width - .5) < .01 &&
                ((placed.TopLeft + (placed.BottomRight - placed.TopLeft) / 2) - new Point(30, 30)).Length < .01 &&
                mark.Intersects(new EllipseGeometry(placed.TopRight, 2, 2)), "Clicking centers the proportional custom shape at its configured size");
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            Mouse(overlay, 0x0201, 1, 30, 30); Mouse(overlay, 0x0200, 1, 100, 42);
            var firstFrame = (GeometryDrawing)VisualTreeHelper.GetDrawing(surface).Children.Last();
            Mouse(overlay, 0x0200, 1, 100, 85);
            var nextFrame = (GeometryDrawing)VisualTreeHelper.GetDrawing(surface).Children.Last();
            Check((firstFrame.Geometry.Bounds.TopLeft - new Point(30, 30)).Length < .01 &&
                firstFrame.Geometry.Bounds == nextFrame.Geometry.Bounds, "Moving the pointer vertically keeps a width-driven custom shape anchored");
            Mouse(overlay, 0x0202, 0, 100, 85);
            var dragged = studio.Document.Marks.Last();
            Check(dragged != mark && dragged.Tool == Tool.Custom && dragged.Points.SequenceEqual(new[] { new Point(30,30), new Point(100,85) }) &&
                dragged.Intersects(new EllipseGeometry(nextFrame.Geometry.Bounds.TopRight, 2, 2)), "Releasing the custom shape commits the preview in place");
            var start = new Point(100, 100);
            double aspect = entry.Outline.Bounds.Height / entry.Outline.Bounds.Width;
            foreach (int dx in new[] { -15, 15 })
                foreach (int dy in new[] { -80, 80 }) {
                    Rect bounds = CustomShape.Place(entry.Outline, start, start + new Vector(dx, dy)).Bounds;
                    var opposite = start + new Vector(Math.Sign(dx) * 80, dy * aspect);
                    var expected = new Rect(start, opposite);
                    Check((bounds.TopLeft - expected.TopLeft).Length < .01 && (bounds.BottomRight - expected.BottomRight).Length < .01,
                        "A height-driven custom shape grows from the pressed corner toward " + dx + ", " + dy);
                }
            studio.Run("Undo");
            Action edit = delegate {
                var shapeRow = PopupButton(studio.SelectedShape.Name);
                shapeRow.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                    { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
                var menu = shapeRow.ContextMenu;
                Check(menu.IsOpen, "Right-click opens the custom shape menu for editing");
                SelectionAction(menu, "Edit").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(!menu.IsOpen, "Editing closes the custom shape context menu");

                var pointer = FindButton(studio.Rail, CommandIds.Cursor);
                HoverEvent(pointer, WpfMouse.MouseEnterEvent);
                WaitForUi(Timing.HoverDelay);
                Check(PopupButton(UiText.HighlightedCursor) != null, "Pointer opens on hover after closing the shape editor");
                HoverEvent(pointer, WpfMouse.MouseLeaveEvent);
                WaitForUi(Timing.DismissDelay);
                Check(PopupButton(UiText.HighlightedCursor) == null, "Pointer dismisses on mouse leave after closing the shape editor");
            };
            Click(FindButton(studio.Rail, studio.SelectedShape.Name));
            WithShapeEditor(edit, (editor, pad, name) => {
                Check(((CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeLengthSnapping")).IsChecked == false,
                    "The editor remembers that length snapping was turned off");
                Check(((CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeGridSnapping")).IsChecked == true,
                    "The editor remembers that grid snapping was turned on");
                Click(FindButton(editor, "Clear")); name.Text = "Unsaved"; Click(FindButton(editor, "Cancel"));
            });
            Check(studio.SelectedShape == entry && entry.OpenDrawing().Count == 1, "Canceling an edit discards drawing and name changes");
            Click(FindButton(studio.Rail, studio.SelectedShape.Name));
            WithShapeEditor(edit, (editor, pad, name) => {
                name.Text = "Elbow"; Click(FindButton(editor, "Save"));
            });
            Check(studio.SelectedShape.Id == entry.Id && studio.SelectedShape.Name == "Elbow" &&
                studio.ShortcutHint(entry.Command) == "F19" && mark.CustomOutline == entry.Outline, "Editing preserves shortcut identity and existing ink");
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(!saved.ShapeLengthSnapping, "The length snapping preference survives serialization");
                Check(saved.ShapeGridSnapping, "The grid snapping preference survives serialization");
                Check(saved.CustomShapes.Single().Valid() && saved.CustomShapes[0].Name == "Elbow" &&
                    saved.ShortcutOverrides.Any(o => o.Command == entry.Command && o.Key == Key.F19), "Custom shape drawing, name and shortcut survive serialization");
            }
            for (int i = 1; i < ShapeSettings.Capacity; i++) {
                WithShapeEditor(() => studio.Run(CommandIds.CreateShape), (editor, pad, name) => {
                    pad.Strokes.Add(entry.OpenDrawing()[0]); Click(FindButton(editor, "Save"));
                });
            }
            Click(FindButton(studio.Rail, AppInfo.Name));
            Check(!PopupButton(CommandIds.CreateShape).IsEnabled && studio.Prefs.CustomShapes.Count == 5, "Five saved shapes disable creation");
            studio.Rail.HideFlyout();
            foreach (bool confirm in new[] { false, true }) {
                Click(FindButton(studio.Rail, "Elbow"));
                var shapeRow = PopupButton("Elbow");
                shapeRow.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                    { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
                var menu = shapeRow.ContextMenu;
                Check(menu.IsOpen, "Right-click opens the custom shape menu for deletion");
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var prompt = Application.Current.Windows.OfType<ConfirmationDialog>().Single();
                    Check(FindText(prompt, "Remove \"Elbow\" from Shapes?"), "Confirmation identifies the shape");
                    Click(FindButton(prompt, confirm ? "Delete" : "Cancel"));
                }), DispatcherPriority.ApplicationIdle);
                SelectionAction(menu, "Delete").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Check(!menu.IsOpen, "Deleting closes the custom shape context menu");
                Check(studio.Prefs.CustomShapes.Count == (confirm ? 4 : 5), confirm ? "Confirming deletes the custom shape" : "Canceling deletion keeps the custom shape");
            }
            Check(studio.Tool == Defaults.ShapeTool && !studio.Bindings.Any(b => b.Command == entry.Command) &&
                !studio.Prefs.ShortcutOverrides.Any(o => o.Command == entry.Command) && mark.Intersects(new EllipseGeometry(placed.TopRight, 2, 2)),
                "Deleting the active shape releases its binding and preserves placed ink");
        }
        private static void EditorMouse(ShapeEditor editor, InkCanvas pad, int message, int flags, Point point)
        {
            var p = pad.PointToScreen(point) - editor.PointToScreen(new Point());
            Mouse(new WindowInteropHelper(editor).Handle, message, flags, (int)Math.Round(p.X), (int)Math.Round(p.Y));
        }
        private static void EditorDrag(ShapeEditor editor, InkCanvas pad, params Point[] points)
        {
            EditorMouse(editor, pad, 0x0200, 0, points[0]); EditorMouse(editor, pad, 0x0201, 1, points[0]);
            foreach (var p in points.Skip(1)) EditorMouse(editor, pad, 0x0200, 1, p);
            EditorMouse(editor, pad, 0x0202, 0, points.Last());
        }
        private static void VerifyEditorGrid(ShapeEditor editor, InkCanvas pad, TextBox name)
        {
            var checkbox = (CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeGridSnapping");
            var hwnd = new WindowInteropHelper(editor).Handle;
            Action undo = () => WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x5A, 0x002C0001));
            Check(checkbox.IsChecked == false, "Snap to grid starts unchecked");
            Click(FindButton(editor, "Rectangle"));
            var from = new Point(27, 33);
            var to = new Point(87, 75);
            EditorDrag(editor, pad, from, to);
            Check((pad.Strokes[0].StylusPoints[0].ToPoint() - from).Length < 1.2, "The grid starts as a visual guide");
            name.Focus(); undo();
            Check(pad.Strokes.Count == 1, "Ctrl+Z in the name field leaves drawing history alone");
            pad.Focus(); undo();
            Check(pad.Strokes.Count == 0, "Ctrl+Z removes the last drawn shape");

            checkbox.IsChecked = true;
            EditorDrag(editor, pad, from, to);
            var box = new Rect(new Point(30, 30), new Point(90, 70));
            Check(PointBounds(pad.Strokes[0].StylusPoints) == box, "Rectangle corners snap to grid intersections");
            WithModifier(0x11, 0xA2, () => EditorDrag(editor, pad, new Point(55, 50), new Point(72, 75)));
            var moved = PointBounds(pad.Strokes[0].StylusPoints);
            Check(moved.Location == new Point(50, 50) && moved.Size == box.Size, "Ctrl-drag snaps a shape to the grid without resizing it");
            undo();
            Check(PointBounds(pad.Strokes[0].StylusPoints) == box, "Ctrl+Z restores the original position of a moved shape");
            undo();

            Click(FindButton(editor, "Ellipse"));
            WithShift(() => EditorDrag(editor, pad, new Point(125, 122), new Point(179, 155)));
            box = PointBounds(pad.Strokes.Single().StylusPoints);
            Check(box == new Rect(130, 130, 40, 40), "Shift still draws a circle while snapping its bounding box to the grid");
            undo();

            Click(FindButton(editor, "Arrow"));
            WithShift(() => EditorDrag(editor, pad, new Point(32, 30), new Point(96, 76)));
            var shaft = pad.Strokes.Single().StylusPoints;
            Vector direction = shaft[1].ToPoint() - shaft[0].ToPoint();
            Check(shaft[0].ToPoint() == new Point(30, 30) && Math.Abs(Math.Atan2(direction.Y, direction.X) * 180 / Math.PI - 30) < .01,
                "Shift keeps the arrow at a 15-degree increment even when its tip falls between grid points");
            undo();

            Click(FindButton(editor, "Pen"));
            EditorDrag(editor, pad, new Point(25, 27), new Point(55, 58), new Point(84, 88));
            var pen = pad.Strokes.Single().StylusPoints;
            Check(pen[0].ToPoint() == new Point(30, 30) && pen[pen.Count - 1].ToPoint() == new Point(90, 90) &&
                pen.Skip(1).Take(pen.Count - 2).Any(p => (p.ToPoint() - new Point(55, 58)).Length < 1.2),
                "Pen endpoints snap while the middle of the stroke stays freehand");
            undo();

            checkbox.IsChecked = false;
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, new Point(60, 58), new Point(83, 58));
            Point anchor = pad.Strokes[0].StylusPoints[0].ToPoint();
            checkbox.IsChecked = true;
            EditorDrag(editor, pad, anchor + new Vector(2, 1), new Point(60, 120));
            Check(pad.Strokes[1].StylusPoints[0].ToPoint() == anchor, "Shape anchors take priority over grid snapping");
            Click(FindButton(editor, "Clear"));
        }
        private static void VerifyEditorMoves(ShapeEditor editor, ShapeDrawingPad pad)
        {
            var delta = new Vector(24, 16);
            Action<Point> move = p => WithModifier(0x11, 0xA2, () => EditorDrag(editor, pad, p, p + delta));
            foreach (var tool in new[] { "Rectangle", "Ellipse", "Triangle", "Line", "Arrow", "Pen" }) {
                Click(FindButton(editor, tool));
                var start = new Point(tool == "Triangle" ? 110 : 60, 60);
                EditorDrag(editor, pad, start, new Point(110, 90), new Point(160, 120));
                var stroke = pad.Strokes.Single();
                var before = stroke.StylusPoints;
                Point first = before[0].ToPoint();
                Click(FindButton(editor, "Pen"));
                if (tool != "Rectangle") {
                    move(tool == "Triangle" ? new Point(66, 66) : new Point(66, 114));
                    Check(pad.Strokes.Count == 1 && stroke.StylusPoints == before,
                        "Ctrl-drag misses empty space inside the " + tool + " bounding box");
                }
                move(new Point(110, 90));
                Check(pad.Strokes.Count == 1 && stroke.StylusPoints.Zip(before,
                    (a,b) => (a.ToPoint() - b.ToPoint() - delta).Length < 1.5).All(match => match),
                    "Ctrl-drag translates the whole " + tool + " with the Pen tool active");
                var saved = CustomShape.Create(Guid.NewGuid().ToString("N"), "Moved", pad.Strokes).OpenDrawing().Single();
                Check(ShapeDrawingPad.StrokeTool(saved) == ShapeDrawingPad.StrokeTool(stroke) &&
                    (saved.StylusPoints[0].ToPoint() - first - delta).Length < 1.5, tool + " retains its position and tool after saving");
                Click(FindButton(editor, "Undo stroke"));
                Check(pad.Strokes.Single() == stroke && stroke.StylusPoints == before, "One Undo restores the " + tool + " position");
                if (tool == "Rectangle" || tool == "Ellipse" || tool == "Triangle" || tool == "Arrow") {
                    Point edge = tool == "Arrow" ? before[2].ToPoint() : first;
                    move(edge);
                    Check((stroke.StylusPoints[0].ToPoint() - first - delta).Length < 1.5, tool + " can be moved by its outline or wing");
                }
                Click(FindButton(editor, "Clear"));
            }
            Click(FindButton(editor, "Pen"));
            var tip = new Point(90, 40);
            EditorDrag(editor, pad, tip, new Point(140, 130), new Point(40, 130), tip);
            var loop = pad.Strokes.Single();
            var originalLoop = loop.StylusPoints;
            var interior = new Point(90, 100);
            move(interior);
            Check((loop.StylusPoints[0].ToPoint() - originalLoop[0].ToPoint() - delta).Length < 1.5,
                "A closed freehand loop can be grabbed inside");
            WithModifier(0x11, 0xA2, () => EditorDrag(editor, pad, interior + delta, new Point(-50, -50)));
            var bounds = loop.GetBounds();
            Vector shift = loop.StylusPoints[0].ToPoint() - originalLoop[0].ToPoint();
            Check(Math.Abs(bounds.Left) < .01 && Math.Abs(bounds.Top) < .01 &&
                loop.StylusPoints.Zip(originalLoop, (a,b) => (a.ToPoint() - b.ToPoint() - shift).Length < .01).All(same => same),
                "Dragging past the frame stops at its edges and preserves the whole loop");
            Click(FindButton(editor, "Clear"));
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(40, 40), new Point(140, 140));
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(65, 65), new Point(115, 115));
            var lower = pad.Strokes[0].StylusPoints;
            var upper = pad.Strokes[1].StylusPoints;
            move(new Point(90, 90));
            Check(pad.Strokes[0].StylusPoints == lower && pad.Strokes[1].StylusPoints != upper,
                "Ctrl-drag grabs the topmost overlapping shape and preserves stacking order");
            Point anchor = pad.Strokes[1].StylusPoints[0].ToPoint();
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, anchor + new Vector(3, 1), new Point(230, 180));
            Check((pad.Strokes[2].StylusPoints[0].ToPoint() - anchor).Length < .01, "Drawing snaps to the translated ellipse anchor");
            Click(FindButton(editor, "Undo stroke")); Click(FindButton(editor, "Undo stroke"));
            Check(pad.Strokes.Count == 2 && pad.Strokes[1].StylusPoints == upper, "Undo removes a later drawing before reverting the move");
            WithModifier(0x11, 0xA2, delegate {
                EditorMouse(editor, pad, 0x0201, 1, new Point(90, 90));
                EditorMouse(editor, pad, 0x0200, 1, new Point(325, 330));
                Check(pad.Strokes[1].StylusPoints != upper, "The shape follows the pointer before release");
                pad.ReleaseMouseCapture();
                EditorMouse(editor, pad, 0x0202, 0, new Point(325, 330));
            });
            Check(pad.Strokes.Count == 2 && pad.Strokes[1].StylusPoints == upper, "Losing capture cancels the move");
            Click(FindButton(editor, "Clear"));
        }
        private static void VerifyMoveCursor(ShapeEditor editor, ShapeDrawingPad pad, TextBox name)
        {
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(50, 50), new Point(150, 130));
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, new Point(200, 180), new Point(260, 240));
            Click(FindButton(editor, "Pen"));
            name.Focus();
            var center = new Point(100, 90);
            // Dispatch hover and key transitions together, before Windows reconciles the
            // synthetic hover with the system pointer outside this private desktop.
            Action<Point> hover = p => {
                Vector pos = pad.PointToScreen(p) - editor.PointToScreen(new Point());
                SendMessage(new WindowInteropHelper(editor).Handle, 0x0200, IntPtr.Zero,
                    new IntPtr((int)Math.Round(pos.X) | ((int)Math.Round(pos.Y) << 16)));
            };
            hover(center);
            Action<RoutedEvent> controlEvent = ev => name.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(name), 0, Key.LeftCtrl) { RoutedEvent = ev });
            WithModifier(0x11, 0xA2, delegate {
                controlEvent(Keyboard.PreviewKeyDownEvent);
                Check(pad.UseCustomCursor && pad.Cursor == Cursors.SizeAll && name.IsKeyboardFocused,
                    "Pressing Ctrl over a stationary ellipse shows the move cursor while the name field has focus");
                hover(new Point(53, 53));
                Check(!pad.UseCustomCursor, "The ellipse bounding-box corner restores the pen cursor");
                hover(new Point(230, 210));
                Check(pad.Cursor == Cursors.SizeAll, "Hovering directly over a line with Ctrl held shows the move cursor");
                hover(new Point(230, 185));
                Check(!pad.UseCustomCursor, "Leaving the line itself clears the move cursor");
                hover(center);
            });
            controlEvent(Keyboard.PreviewKeyUpEvent);
            Check(!pad.UseCustomCursor && pad.Cursor == Cursors.Cross, "Releasing Ctrl restores the drawing cursor without pointer motion");
            Click(FindButton(editor, "Clear"));
        }
        private static void VerifyMoveSnapping(ShapeEditor editor, ShapeDrawingPad pad)
        {
            var checkbox = (CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeLengthSnapping");
            var sizeGuides = pad.Guides.Children.OfType<ShapeSizeGuides>().Single();
            Func<bool> showingGuide = () => {
                var drawing = VisualTreeHelper.GetDrawing(sizeGuides);
                return drawing != null && drawing.Children.Count > 0;
            };
            var ring = pad.Guides.Children.OfType<System.Windows.Shapes.Ellipse>().Single();
            var snapPoints = pad.Guides.Children.OfType<System.Windows.Shapes.Path>().Single();
            var rectangleAnchors = new System.Collections.Generic.HashSet<Point>();
            Action<Point, Point> move = (grab, drop) => WithModifier(0x11, 0xA2, () => EditorDrag(editor, pad, grab, drop));
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(40, 45), new Point(140, 120));
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(200, 210), new Point(260, 260));
            var reference = PointBounds(pad.Strokes[0].StylusPoints);
            rectangleAnchors.UnionWith(ShapeDrawingPad.Anchors(pad.Strokes[0]));
            var ellipse = pad.Strokes[1];
            var original = PointBounds(ellipse.StylusPoints);
            var grabAt = new Point(230, 235);
            Point align = grabAt + new Vector(reference.Right - original.Left + 4, 40);
            checkbox.IsChecked = true;
            WithModifier(0x11, 0xA2, delegate {
                EditorMouse(editor, pad, 0x0201, 1, grabAt);
                EditorMouse(editor, pad, 0x0200, 1, align);
                Rect preview = PointBounds(ellipse.StylusPoints);
                Check(Math.Abs(preview.Left - reference.Right) < .01 && preview.Size == original.Size &&
                    showingGuide(), "Moving an ellipse aligns to a rectangle edge with a live guide and preserves size");
                EditorMouse(editor, pad, 0x0200, 1, align + new Vector(18, 0));
                Check(PointBounds(ellipse.StylusPoints).Left > reference.Right + 15 &&
                    !showingGuide(), "Moving away releases the alignment and its guide");
                EditorMouse(editor, pad, 0x0202, 0, align);
            });
            Check(Math.Abs(PointBounds(ellipse.StylusPoints).Left - reference.Right) < .01, "Release commits the snapped position");
            Click(FindButton(editor, "Undo stroke"));
            checkbox.IsChecked = false;
            move(grabAt, align);
            Check(Math.Abs(PointBounds(ellipse.StylusPoints).Left - reference.Right - 4) < 1,
                "Turning guides off allows a free move near an aligned edge");
            Click(FindButton(editor, "Undo stroke"));
            var anchor = new Point(reference.Left + reference.Width / 2, reference.Bottom);
            var top = new Point(original.Left + original.Width / 2, original.Top);
            Point nearAnchor = grabAt + (anchor - top) + new Vector(3, 4);
            WithModifier(0x11, 0xA2, delegate {
                EditorMouse(editor, pad, 0x0201, 1, grabAt);
                EditorMouse(editor, pad, 0x0200, 1, nearAnchor);
                var guides = snapPoints.Data as GeometryGroup;
                Check(ring.Visibility == Visibility.Visible && guides != null &&
                    new System.Collections.Generic.HashSet<Point>(guides.Children.OfType<EllipseGeometry>().Select(g => g.Center))
                        .SetEquals(rectangleAnchors.Where(point => point != anchor)),
                    "Snapping to a rectangle midpoint reveals every other rectangle anchor");
                EditorMouse(editor, pad, 0x0200, 1, nearAnchor + new Vector(0, 25));
                Check(ring.Visibility != Visibility.Visible && snapPoints.Data == null,
                    "Moving away hides all rectangle anchor guides");
                EditorMouse(editor, pad, 0x0202, 0, nearAnchor);
            });
            Check((ellipse.StylusPoints[3 * ShapeSettings.EllipseSegments / 4].ToPoint() - anchor).Length < .01,
                "An ellipse anchor snaps to a rectangle midpoint with guides off");
            pad.Strokes.Remove(ellipse);
            Click(FindButton(editor, "Arrow"));
            EditorDrag(editor, pad, new Point(200, 200), new Point(250, 235));
            var arrow = pad.Strokes[1];
            var shaft = arrow.StylusPoints;
            Point tail = shaft[0].ToPoint(), head = shaft[1].ToPoint();
            grabAt = tail + (head - tail) / 2;
            Point nearSide = new Point(reference.Right + 3, reference.Top + 20);
            checkbox.IsChecked = true;
            WithModifier(0x11, 0xA2, delegate {
                EditorMouse(editor, pad, 0x0201, 1, grabAt);
                EditorMouse(editor, pad, 0x0200, 1, grabAt + (nearSide - tail));
                var guides = snapPoints.Data as GeometryGroup;
                Check(ring.Visibility == Visibility.Visible && Math.Abs(arrow.StylusPoints[0].X - reference.Right) < .01 &&
                    guides != null && rectangleAnchors.SetEquals(guides.Children.OfType<EllipseGeometry>().Select(g => g.Center)),
                    "Moving an arrow onto a rectangle edge shows the contact ring and all rectangle anchors");
                EditorMouse(editor, pad, 0x0202, 0, grabAt + (nearSide - tail));
            });
            Check((arrow.StylusPoints[1].ToPoint() - arrow.StylusPoints[0].ToPoint() - (head - tail)).Length < .01 &&
                ring.Visibility != Visibility.Visible && snapPoints.Data == null,
                "A snapped arrow keeps its direction and length and clears all snap guides on release");
            Click(FindButton(editor, "Undo stroke"));
            grabAt = new Point(90, 80);
            move(grabAt, grabAt + new Vector(tail.X - reference.Right - 3, tail.Y - reference.Top - 20));
            Check(Math.Abs(PointBounds(pad.Strokes[0].StylusPoints).Right - tail.X) < .01,
                "Moving the rectangle can attach its outline to the stationary arrow tail");
            Click(FindButton(editor, "Undo stroke"));
            grabAt = tail + (head - tail) / 2;
            move(grabAt, grabAt + new Vector(0, reference.Bottom - head.Y + 3));
            Check(Math.Abs(arrow.StylusPoints[1].Y - reference.Bottom) < .01,
                "Moving an arrow levels its tip with a distant rectangle corner");
            checkbox.IsChecked = false;
            Click(FindButton(editor, "Clear"));
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(30, 30), new Point(150, 130));
            var oval = pad.Strokes[0];
            checkbox.IsChecked = true;
            Point first = oval.StylusPoints[0].ToPoint();
            move(new Point(90, 80), new Point(93, 83));
            Check((oval.StylusPoints[0].ToPoint() - first - new Vector(3, 3)).Length < 1.2,
                "A small move with guides on does not snap the only shape to itself");
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, new Point(220, 155), new Point(280, 175));
            var line = pad.Strokes[1];
            tail = line.StylusPoints[0].ToPoint(); head = line.StylusPoints[1].ToPoint();
            grabAt = tail + (head - tail) / 2;
            Point curvePoint = oval.StylusPoints[5].ToPoint();
            move(grabAt, grabAt + (curvePoint - tail) + new Vector(3, 1));
            Point attached = line.StylusPoints[0].ToPoint();
            var curve = new ShapeOutline(oval, Tool.Ellipse);
            Check(curve.Nearest(attached, .01, null).HasValue && (attached - curvePoint).Length < 3,
                "A moved line endpoint connects to the ellipse curve between adjacent anchors");
            checkbox.IsChecked = false;
            Click(FindButton(editor, "Clear"));
        }
        private static void VerifyLengthSnapping(ShapeEditor editor, ShapeDrawingPad pad)
        {
            var checkbox = (CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeLengthSnapping");
            Check(checkbox.IsChecked == true, "Length snapping and level guides default on");
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(120, 70), new Point(220, 170));
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, new Point(120, 120), new Point(90, 160));
            var left = pad.Strokes.Last().StylusPoints;
            double reference = (left[1].ToPoint() - left[0].ToPoint()).Length;
            checkbox.IsChecked = false;
            EditorDrag(editor, pad, new Point(35, 310), new Point(90, 310));
            checkbox.IsChecked = true;
            var right = new Point(220, 120);
            var near = new Point(253, 164);
            var overlay = pad.Guides.Children.OfType<EdgeGuides>().Single();
            Func<int> guideCount = delegate {
                var drawing = VisualTreeHelper.GetDrawing(overlay);
                return drawing == null ? 0 : drawing.Children.Count;
            };
            EditorMouse(editor, pad, 0x0200, 0, right); EditorMouse(editor, pad, 0x0201, 1, right);
            EditorMouse(editor, pad, 0x0200, 1, near);
            Check(guideCount() == 3, "Equal legs on an ellipse show two ticks and a level-tip guide");
            EditorMouse(editor, pad, 0x0200, 1, new Point(285, 160));
            Check(guideCount() == 1, "Level tips show a guide even at different lengths");
            EditorMouse(editor, pad, 0x0200, 1, new Point(280, 200));
            Check(guideCount() == 0, "Dragging past the match releases the length snap and guides");
            EditorMouse(editor, pad, 0x0200, 1, near); EditorMouse(editor, pad, 0x0202, 0, near);
            var leg = pad.Strokes.Last().StylusPoints;
            Vector delta = leg[1].ToPoint() - leg[0].ToPoint();
            Check(Math.Abs(delta.Length - reference) < .01 && Math.Abs(delta.X / delta.Y - .75) < .03 && guideCount() == 0,
                "The committed leg matches the shared ellipse's leg and keeps the drag direction");
            Click(FindButton(editor, "Undo stroke"));
            Click(FindButton(editor, "Arrow"));
            WithShift(() => EditorDrag(editor, pad, right, new Point(246, 168)));
            var arrow = pad.Strokes.Last().StylusPoints;
            delta = arrow[1].ToPoint() - arrow[0].ToPoint();
            Check(Math.Abs(delta.Length - reference) < .01 && Math.Abs(Math.Atan2(delta.Y, delta.X) * 180 / Math.PI - 60) < .01,
                "Shift and length snapping constrain both the arrow angle and shaft length");
            Click(FindButton(editor, "Undo stroke"));
            checkbox.IsChecked = false;
            EditorMouse(editor, pad, 0x0200, 0, right + new Vector(2, 1));
            EditorMouse(editor, pad, 0x0201, 1, right + new Vector(2, 1));
            EditorMouse(editor, pad, 0x0200, 1, near);
            Check(guideCount() == 0, "The unchecked option hides the matching ticks and level guide");
            EditorMouse(editor, pad, 0x0202, 0, near);
            var free = pad.Strokes.Last().StylusPoints;
            Check((free[0].ToPoint() - pad.Strokes[0].StylusPoints[0].ToPoint()).Length < .01 &&
                (free[1].ToPoint() - near).Length < 1.5, "Turning off length guides keeps point snapping and permits a free length");
            Click(FindButton(editor, "Clear"));
            checkbox.IsChecked = true;
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(60, 40), new Point(140, 90));
            var rect = pad.Strokes[0].StylusPoints;
            Click(FindButton(editor, "Arrow"));
            EditorDrag(editor, pad, new Point(200, 210), new Point(254, 210));
            var shaft = pad.Strokes[1].StylusPoints;
            Check(Math.Abs((shaft[1].ToPoint() - shaft[0].ToPoint()).Length - (rect[2].ToPoint() - rect[1].ToPoint()).Length) < .01,
                "An arrow shaft can match the length of a rectangle edge");
            pad.Strokes.RemoveAt(0);
            var savedArrow = CustomShape.Create(Guid.NewGuid().ToString("N"), "Arrow", pad.Strokes).OpenDrawing();
            pad.Strokes.Clear(); pad.Strokes.Add(savedArrow);
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, new Point(120, 200), new Point(120, 247));
            var lastLine = pad.Strokes.Last().StylusPoints;
            shaft = savedArrow[0].StylusPoints;
            Check(Math.Abs((lastLine[1].ToPoint() - lastLine[0].ToPoint()).Length - (shaft[1].ToPoint() - shaft[0].ToPoint()).Length) < .01,
                "A reopened arrow supplies its shaft length as a reference");
            checkbox.IsChecked = false;
            Click(FindButton(editor, "Clear"));
        }
        private static Rect PointBounds(StylusPointCollection points)
        {
            var bounds = Rect.Empty;
            foreach (var p in points) bounds.Union(p.ToPoint());
            return bounds;
        }
        private static void VerifyShapeSnapping(ShapeEditor editor, ShapeDrawingPad pad)
        {
            var checkbox = (CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeLengthSnapping");
            checkbox.IsChecked = true;
            var guides = pad.Guides.Children.OfType<ShapeSizeGuides>().Single();
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(28, 38), new Point(116, 104));
            Rect reference = PointBounds(pad.Strokes[0].StylusPoints);
            EditorDrag(editor, pad, new Point(188, 180), new Point(271, 242));
            Rect box = PointBounds(pad.Strokes.Last().StylusPoints);
            Check(Math.Abs(box.Width - reference.Width) < .01 && Math.Abs(box.Height - reference.Height) < .01,
                "A separate rectangle snaps to both original dimensions");
            Click(FindButton(editor, "Undo stroke"));
            EditorDrag(editor, pad, new Point(188, 180), new Point(271, 214));
            box = PointBounds(pad.Strokes.Last().StylusPoints);
            Check(Math.Abs(box.Width - reference.Width) < .01 && Math.Abs(box.Height - 34) < 1.2,
                "Matching a rectangle's width leaves an unrelated height free");
            Click(FindButton(editor, "Undo stroke"));
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, reference.BottomRight, reference.BottomRight + new Vector(72, 53));
            var attached = pad.Strokes.Last().StylusPoints;
            Rect attachedBounds = PointBounds(attached);
            Check(attached.Any(p => (p.ToPoint() - reference.BottomRight).Length < .01) &&
                Math.Abs(attachedBounds.Width - reference.Width) < .01 && Math.Abs(attachedBounds.Height - reference.Height) < .01,
                "An anchored ellipse preserves its attachment and matches the actual outline dimensions");
            Click(FindButton(editor, "Undo stroke"));
            var start = new Point(280, reference.Bottom + 3);
            var end = new Point(197, reference.Top + 4);
            EditorMouse(editor, pad, 0x0200, 0, start); EditorMouse(editor, pad, 0x0201, 1, start);
            EditorMouse(editor, pad, 0x0200, 1, end);
            var cues = VisualTreeHelper.GetDrawing(guides).Children.OfType<GeometryDrawing>().ToArray();
            Check(cues.Any(d => d.Pen.DashStyle.Dashes.Count > 0) && cues.Any(d => d.Pen.DashStyle.Dashes.Count == 0),
                "An ellipse shows distinct size and alignment cues during a reverse drag");
            Save(Render((FrameworkElement)pad.Parent), "shape-snapping-check.png");
            EditorMouse(editor, pad, 0x0202, 0, end);
            var ellipse = pad.Strokes.Last();
            Rect oval = PointBounds(ellipse.StylusPoints);
            Check(Math.Abs(oval.Width - reference.Width) < .01 && Math.Abs(oval.Top - reference.Top) < .01 &&
                Math.Abs(oval.Bottom - reference.Bottom) < .01, "An ellipse matches a rectangle's dimensions and level edges");
            pad.Strokes.RemoveAt(0);
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(25, 18), new Point(80, oval.Bottom + 4));
            box = PointBounds(pad.Strokes.Last().StylusPoints);
            Check(Math.Abs(box.Bottom - oval.Bottom) < .01 && Math.Abs(box.Height - oval.Height) > 10,
                "A rectangle's bottom snaps to an ellipse's bottom independently of its height");
            Click(FindButton(editor, "Undo stroke"));
            EditorDrag(editor, pad, new Point(90, 250), new Point(oval.Left + 3, 250 + oval.Height - 4));
            box = PointBounds(pad.Strokes.Last().StylusPoints);
            Check(Math.Abs(box.Right - oval.Left) < .01 && Math.Abs(box.Height - oval.Height) < .01,
                "A rectangle aligns vertically with an ellipse and independently matches its height");
            Click(FindButton(editor, "Undo stroke"));
            foreach (string tool in new[] { "Rectangle", "Ellipse" }) {
                Click(FindButton(editor, tool));
                WithShift(() => EditorDrag(editor, pad, new Point(25, 210), new Point(88, 251)));
                box = PointBounds(pad.Strokes.Last().StylusPoints);
                Check(Math.Abs(box.Width - oval.Height) < .01 && Math.Abs(box.Height - oval.Height) < .01,
                    "Shift keeps " + tool + " square while matching one dimension");
                Click(FindButton(editor, "Undo stroke"));
            }
            checkbox.IsChecked = false;
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(30, 180), new Point(120, 240));
            var rect = PointBounds(pad.Strokes.Last().StylusPoints);
            Check(Math.Abs(rect.Width - oval.Width) > 1 && Math.Abs(rect.Height - oval.Height) > 3,
                "Unchecked size snapping leaves nearby dimensions free");
            // Leave enough space between anchors to exercise outline snapping on its own.
            Click(FindButton(editor, "Clear"));
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(170, 35), new Point(310, 175));
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(30, 180), new Point(120, 260));
            var saved = CustomShape.Create(Guid.NewGuid().ToString("N"), "Outline test", pad.Strokes).OpenDrawing();
            pad.Strokes.Clear(); pad.Strokes.Add(saved);
            rect = PointBounds(saved[1].StylusPoints);
            var curve = saved[0].StylusPoints;
            Point a = curve[5].ToPoint(), b = curve[6].ToPoint();
            Point between = a + (b - a) / 2;
            var nearCurve = between + new Vector(3, 1);
            var nearEdge = new Point(rect.Left + 3, rect.Top + rect.Height / 4);
            checkbox.IsChecked = true;
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, nearEdge, nearCurve);
            var line = pad.Strokes.Last().StylusPoints;
            Check(Math.Abs(line[0].X - rect.Left) < .01 && Math.Abs(line[0].Y - nearEdge.Y) < 1.2 &&
                (line[1].ToPoint() - between).Length < 1.5 &&
                Math.Abs(Vector.CrossProduct(line[1].ToPoint() - a, b - a)) / (b - a).Length < .05,
                "Line endpoints connect between named anchors on both reopened outlines");
            Click(FindButton(editor, "Undo stroke"));
            Click(FindButton(editor, "Arrow"));
            EditorDrag(editor, pad, rect.TopLeft + new Vector(5, 1), curve[0].ToPoint() + new Vector(-1, 5));
            var arrow = pad.Strokes.Last().StylusPoints;
            Check((arrow[0].ToPoint() - rect.TopLeft).Length < .01 && (arrow[1].ToPoint() - curve[0].ToPoint()).Length < .01,
                "Corners and ellipse anchors take precedence over a closer outline projection");
            Click(FindButton(editor, "Undo stroke"));
            WithShift(() => EditorDrag(editor, pad, new Point(26, 145), new Point(64, 184)));
            arrow = pad.Strokes.Last().StylusPoints;
            Vector shaft = arrow[1].ToPoint() - arrow[0].ToPoint();
            Check(Math.Abs(arrow[1].Y - rect.Top) < .01 && Math.Abs(shaft.X - shaft.Y) < .01,
                "A Shift-locked arrow connects at the intersection of its angle and a rectangle edge");
            Click(FindButton(editor, "Undo stroke"));
            checkbox.IsChecked = false;
            EditorDrag(editor, pad, nearEdge, nearCurve);
            arrow = pad.Strokes.Last().StylusPoints;
            Check((arrow[0].ToPoint() - nearEdge).Length < 1.2 && (arrow[1].ToPoint() - nearCurve).Length < 1.2,
                "Turning guides off also disables between-anchor outline connections");
            Click(FindButton(editor, "Clear"));
        }
        private static void VerifyEditorTools(ShapeEditor editor, InkCanvas pad)
        {
            var toolRow = (Panel)FindButton(editor, "Ellipse").Parent;
            var rows = toolRow.Children.Cast<Button>().GroupBy(button => button.TranslatePoint(new Point(), toolRow).Y)
                .Select(row => string.Join(" ", row.Select(button => ((TextBlock)button.Content).Text)));
            Check(rows.SequenceEqual(new[] { "Line Arrow Pen", "Rectangle Ellipse Triangle" }),
                "Custom shape editor displays the drawing tools in two rows");
            foreach (var tool in ToolPresets.Shapes) {
                var button = FindButton(editor, tool);
                Check(((TextBlock)button.Content).TextAlignment == TextAlignment.Center, tool + " label is centered");
                Click(button);
                WithShift(() => EditorDrag(editor, pad, new Point(100, 100), new Point(60, 120)));
                var stroke = pad.Strokes.Single().StylusPoints;
                if (tool == "Line" || tool == "Arrow") {
                    var delta = stroke[1].ToPoint() - stroke[0].ToPoint();
                    Check(Math.Abs(Math.Atan2(delta.Y, delta.X) * 180 / Math.PI - 150) < .01, "Shift angles the editor " + tool + " at 150 degrees");
                } else if (tool == "Triangle") {
                    var a = stroke[0].ToPoint(); var b = stroke[1].ToPoint(); var c = stroke[2].ToPoint();
                    Check(stroke.Count == 4 && a == stroke[3].ToPoint() && a.Y < b.Y && b.Y == c.Y &&
                        Math.Abs((b - c).Length - (a - b).Length) < .01 && Math.Abs((a - c).Length - (a - b).Length) < .01,
                        "Shift draws one closed equilateral triangle in the editor");
                } else {
                    var xs = stroke.Select(p => p.X); var ys = stroke.Select(p => p.Y);
                    Check(Math.Abs(xs.Max() - xs.Min() - (ys.Max() - ys.Min())) < .01, "Shift gives the editor " + tool + " equal dimensions");
                }
                Click(FindButton(editor, "Undo stroke"));
            }
            Click(FindButton(editor, "Triangle"));
            var preview = ((ShapeDrawingPad)pad).Guides.Children.OfType<System.Windows.Shapes.Polyline>().Single();
            var tip = new Point(30, 160);
            var upperLeft = new Point(10, 125);
            var lowerRight = new Point(110, 205);
            EditorMouse(editor, pad, 0x0201, 1, tip);
            EditorMouse(editor, pad, 0x0200, 1, upperLeft);
            var firstFrame = preview.Points.ToArray();
            EditorMouse(editor, pad, 0x0200, 1, lowerRight);
            var lastFrame = preview.Points.ToArray();
            Check((firstFrame[0] - tip).Length < 1.5 && (firstFrame[1] - upperLeft).Length < 1.5 &&
                lastFrame[0] == firstFrame[0] && Math.Abs(lastFrame[2].X) < .01,
                "The editor triangle keeps its tip pinned while crossing the start point and reaching the frame edge");
            EditorMouse(editor, pad, 0x0202, 0, lowerRight);
            Check(pad.Strokes.Single().StylusPoints.Select(p => p.ToPoint()).SequenceEqual(lastFrame),
                "Releasing an editor triangle commits the preview in place");
            Click(FindButton(editor, "Undo stroke"));
            Click(FindButton(editor, "Rectangle"));
            EditorDrag(editor, pad, new Point(40, 50), new Point(200, 170));
            var rect = pad.Strokes.Single().StylusPoints;
            Check(rect.Count == 5 && rect[0] == rect[4], "Rectangle commits one closed stroke");
            Point corner = rect[0].ToPoint(), opposite = rect[2].ToPoint();
            Point topMid = corner + (rect[1].ToPoint() - corner) / 2;
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, topMid + new Vector(3, 2), new Point(260, 89));
            var line = pad.Strokes.Last().StylusPoints;
            Check(line.Count == 2 && (line[0].ToPoint() - topMid).Length < .01, "Line starts exactly on a rectangle edge midpoint");
            Point lineEnd = line[1].ToPoint();
            Click(FindButton(editor, "Arrow"));
            EditorDrag(editor, pad, opposite + new Vector(3, 2), lineEnd + new Vector(-2, 3));
            var arrow = pad.Strokes.Last().StylusPoints;
            Check(arrow.Count == 5 && (arrow[0].ToPoint() - opposite).Length < .01 && (arrow[1].ToPoint() - lineEnd).Length < .01,
                "Arrow tail and tip connect to a rectangle corner and a line endpoint");
            Click(FindButton(editor, "Ellipse"));
            EditorDrag(editor, pad, new Point(60, 220), new Point(160, 300));
            var ellipse = pad.Strokes.Last().StylusPoints;
            Point right = ellipse[0].ToPoint();
            Check(ellipse.Count > 8 && (right - new Point(160, 260)).Length < 1.5,
                "Ellipse exposes its rightmost point on the drawn curve");
            EditorDrag(editor, pad, corner + new Vector(2, 1), right + new Vector(-3, 1));
            var joined = pad.Strokes.Last().StylusPoints;
            Check(joined.Any(p => (p.ToPoint() - corner).Length < .01) && joined.Any(p => (p.ToPoint() - right).Length < .01),
                "The perimeter of a snapped ellipse passes through both existing anchors");
            Click(FindButton(editor, "Undo stroke"));
            Click(FindButton(editor, "Pen"));
            Point freehand = corner + new Vector(3, 4);
            EditorDrag(editor, pad, right + new Vector(3, 2), freehand, topMid + new Vector(-2, 2));
            var pen = pad.Strokes.Last().StylusPoints;
            Check((pen.First().ToPoint() - right).Length < .01 && (pen.Last().ToPoint() - topMid).Length < .01 &&
                pen.Any(p => (p.ToPoint() - freehand).Length < 1.5), "Pen snaps both endpoints and preserves its freehand middle");
            var saved = CustomShape.Create(Guid.NewGuid().ToString("N"), "Snap check", pad.Strokes).OpenDrawing();
            pad.Strokes.Clear(); pad.Strokes.Add(saved);
            Point topLeft = saved[0].StylusPoints[0].ToPoint();
            Point leftMid = topLeft + (saved[0].StylusPoints[3].ToPoint() - topLeft) / 2;
            Click(FindButton(editor, "Line"));
            EditorDrag(editor, pad, leftMid + new Vector(2, 3), new Point(20, 202));
            Check((pad.Strokes.Last().StylusPoints[0].ToPoint() - leftMid).Length < .01,
                "Rectangle midpoint anchors survive saving and reopening the ISF drawing");
            var savedEllipse = saved.Single(s => s.StylusPoints.Count == ShapeSettings.EllipseSegments + 1).StylusPoints;
            for (int i = 0; i < 4; i++) {
                Point from = savedEllipse[i * ShapeSettings.EllipseSegments / 8].ToPoint();
                Point to = savedEllipse[(i + 4) * ShapeSettings.EllipseSegments / 8].ToPoint();
                EditorDrag(editor, pad, from + new Vector(3, 2), to + new Vector(-2, 3));
                var diameter = pad.Strokes.Last().StylusPoints;
                Check((diameter[0].ToPoint() - from).Length < .01 && (diameter[1].ToPoint() - to).Length < .01,
                    "Both endpoints snap to the reopened ellipse along its " + (i * 45) + " degree diameter");
            }
            Click(FindButton(editor, "Clear"));
            EditorDrag(editor, pad, new Point(43, 52), new Point(80, 80));
            Check((pad.Strokes[0].StylusPoints[0].ToPoint() - corner).Length > 2, "Clear removes previous snap targets");
            Click(FindButton(editor, "Undo stroke"));
            Click(FindButton(editor, "Pen"));
        }
        private static void CheckFocusFrame(Button button)
        {
            button.Focus(); button.UpdateLayout();
            var border = (Border)button.Template.FindName(ControlLayout.ButtonFrame,button);
            Check(border.BorderThickness == new Thickness(0), "No focus border on " + AutomationProperties.GetName(button));
        }
        private static void VerifyClickShapes(Studio studio, IntPtr hwnd)
        {
            var center = new Point(30, 30);
            int originalSize = studio.Prefs.ClickShapeSize;
            studio.Prefs.ClickShapeSize = 45;
            studio.Run(CommandIds.Rectangle);
            Click(FindButton(studio.Rail, CommandIds.Rectangle));
            var triangle = PopupButton(CommandIds.Triangle);
            var shapes = (Panel)triangle.Parent;
            var shapeNames = shapes.Children.OfType<Button>().Take(5).Select(button => AutomationProperties.GetName(button));
            Check(shapeNames.SequenceEqual(new[] { "Line", "Arrow", "Rectangle", "Ellipse", "Triangle" }),
                "The Shapes flyout displays its built-in tools in order");
            foreach (var command in ToolPresets.Shapes) {
                var content = (Grid)PopupButton(Studio.TitleOf(command)).Content;
                var icon = content.Children.OfType<Viewbox>().Single(glyph => glyph.Width == ToolbarLayout.IconSize);
                var path = (System.Windows.Shapes.Path)((Canvas)icon.Child).Children[0];
                Check(path.Data.ToString() == Geometry.Parse(IconPaths.ByName[command]).ToString(), command + " shows its toolbar glyph in Shapes");
            }
            Check(FindText(triangle, "Ctrl+Shift+T"), "Triangle displays its shortcut in Shapes");
            Click(triangle);
            Check(studio.Tool == Tool.Triangle && FindButton(studio.Rail, CommandIds.Triangle) != null, "Selecting Triangle updates the Shapes button");
            foreach (Tool tool in new[] { Tool.Line, Tool.Arrow, Tool.Rectangle, Tool.Ellipse, Tool.Triangle }) {
                studio.Run(tool.ToString());
                int before = studio.Document.Marks.Count;
                int originalWidth = studio.Prefs.Width;
                Wheel(hwnd, 120);
                Mouse(hwnd, 0x0200, 0, 30, 30);
                Mouse(hwnd, 0x0201, 1, 30, 30); Mouse(hwnd, 0x0202, 0, 30, 30);
                var mark = studio.Document.Marks.Last();
                var half = new Vector(22.5, tool == Tool.Line || tool == Tool.Arrow ? 0 : 22.5);
                if (tool == Tool.Triangle) half.Y *= Math.Sqrt(3) / 2;
                var start = tool == Tool.Triangle ? center - new Vector(0, half.Y) : center - half;
                Check(studio.Document.Marks.Count == before + 1 && mark.Tool == tool &&
                    mark.Points.SequenceEqual(new[] { start, center + half }),
                    "A click places a centered " + tool + " at the configured pixel size");
                Check(mark.Width == originalWidth + 1, tool + " uses the wheel-adjusted stroke width");
                Wheel(hwnd, -120);
                studio.Run("Undo"); studio.Run("Redo");
                Check(studio.Document.Marks.Count == before + 1 && studio.Document.Marks.Last() == mark,
                    "A clicked " + tool + " is one undoable mark");
                Mouse(hwnd, 0x0201, 1, 30, 30); Mouse(hwnd, 0x0200, 1, 32, 34); Mouse(hwnd, 0x0202, 0, 32, 34);
                Check(studio.Document.Marks.Last().Points.SequenceEqual(new[] { center, new Point(32, 34) }),
                    "A short " + tool + " drag preserves its endpoints");
                Mouse(hwnd, 0x0201, 1, 30, 30); Mouse(hwnd, 0x0200, 1, 50, 40);
                WithShift(delegate {
                    Mouse(hwnd, 0x0200, 5, 70, 50); Mouse(hwnd, 0x0202, 4, 70, 50);
                });
                var delta = studio.Document.Marks.Last().Points.Last() - center;
                bool constrained = delta == new Vector(40, 40);
                if (tool == Tool.Line || tool == Tool.Arrow) constrained = Math.Abs(Math.Atan2(delta.Y, delta.X) * 180 / Math.PI - 30) < .001;
                if (tool == Tool.Triangle) constrained = Math.Abs(delta.Y - delta.X * Math.Sqrt(3)) < .001 && delta.X > 0;
                Check(constrained, "Shift pressed during a desktop drag constrains " + tool);
            }
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            Mouse(hwnd, 0x0201, 1, 130, 130);
            Mouse(hwnd, 0x0200, 1, 170, 160);
            var firstFrame = ((GeometryDrawing)VisualTreeHelper.GetDrawing(surface).Children.Last()).Geometry;
            Mouse(hwnd, 0x0200, 1, 110, 80);
            var lastFrame = ((GeometryDrawing)VisualTreeHelper.GetDrawing(surface).Children.Last()).Geometry;
            var tip = new Point(130, 130);
            Check(firstFrame.GetFlattenedPathGeometry().Figures.Single().StartPoint == tip &&
                lastFrame.GetFlattenedPathGeometry().Figures.Single().StartPoint == tip &&
                firstFrame.Bounds == new Rect(90, 130, 80, 30) && lastFrame.Bounds == new Rect(110, 80, 40, 50),
                "Desktop triangle preview grows around its pinned tip when the drag crosses the start point");
            Mouse(hwnd, 0x0202, 0, 110, 80);
            var placed = ((GeometryDrawing)VisualTreeHelper.GetDrawing(surface).Children.Last()).Geometry;
            Check(placed.Bounds == lastFrame.Bounds && placed.GetFlattenedPathGeometry().Figures.Single().StartPoint == tip,
                "Releasing a desktop triangle commits the preview in place");
            foreach (Tool tool in new[] { Tool.Pen, Tool.Marker }) {
                studio.Run(tool.ToString());
                Mouse(hwnd, 0x0201, 1, 30, 30); Mouse(hwnd, 0x0202, 0, 30, 30);
                Check(studio.Document.Marks.Last().Points.SequenceEqual(new[] { center }), tool + " clicks still draw dots");
            }
            studio.Prefs.ClickShapeSize = originalSize;
            studio.Document.Clear();
            studio.Run("Line");
        }
        private static void VerifyColorPreviewPacing()
        {
            var preview = new InkColorPreview(null);
            preview.Request(Colors.Blue);
            preview.Request(Colors.Green);
            Check(preview.Advance(TimeSpan.Zero, 0) && preview.DisplayedColor == Colors.Green,
                "Color preview coalesces input to the latest color");
            preview.Request(Colors.Red);
            Check(!preview.Advance(TimeSpan.Zero, .01) &&
                !preview.Advance(TimeSpan.FromMilliseconds(16), .016) &&
                !preview.Advance(TimeSpan.FromMilliseconds(32), .032) && preview.DisplayedColor == Colors.Green &&
                preview.Advance(TimeSpan.FromMilliseconds(48), .048) && preview.DisplayedColor == Colors.Red,
                "Color preview publishes at most once per frame and no more than 30 times per second");
            preview.Request(Colors.Pink);
            Check(preview.Advance(TimeSpan.FromMilliseconds(96), .096) && preview.DisplayedColor == Colors.Pink,
                "One slow frame allows color preview to continue");
            preview.Request(Colors.Orange);
            Check(preview.Advance(TimeSpan.FromMilliseconds(144), .144) && !preview.DisplayedColor.HasValue,
                "Two slow frames clear the canvas preview");
            preview.Request(Colors.Purple);
            Check(!preview.NeedsFrames && !preview.Advance(TimeSpan.FromMilliseconds(160), .16),
                "The slow-frame fallback lasts for the rest of that picker session");
        }

        private static void VerifyShapeFill(Studio studio, IntPtr hwnd)
        {
            const string fillAction = "Fill\u2026";
            var prefs = studio.Prefs;
            string ink = prefs.Color;
            studio.SetColor("#FF0000");
            studio.Run(CommandIds.Line);
            Click(FindButton(studio.Rail, CommandIds.Line));
            var toggle = (CheckBox)LogicalTreeHelper.FindLogicalNode(PopupButton(CommandIds.Triangle).Parent, "FillShapes");
            Check(toggle.IsEnabled && toggle.IsChecked == false, "Fill starts off and can be toggled with Line selected");
            toggle.IsChecked = true;
            DragOnOverlay(hwnd, 150, 90, 220, 150);
            Check(!studio.Document.Marks.Single().FillColor.HasValue, "Line remains unfilled with Fill turned on");
            studio.Run(CommandIds.Clear);
            studio.Run(CommandIds.Rectangle);
            Click(FindButton(studio.Rail, CommandIds.Rectangle));
            toggle = (CheckBox)LogicalTreeHelper.FindLogicalNode(PopupButton(CommandIds.Triangle).Parent, "FillShapes");
            Check(toggle.IsEnabled && toggle.IsChecked == true, "Fill stays on when switching from Line to Rectangle");
            // The virtual desktop's top-left corner can be outside every monitor.
            var area = Forms.Screen.PrimaryScreen.WorkingArea;
            var desktop = Forms.SystemInformation.VirtualScreen;
            int x = area.Left - desktop.Left + 150, y = area.Top - desktop.Top + 90;
            var center = new Point(x + 35, y + 30);
            var probe = new EllipseGeometry(center, 1, 1);
            Mouse(hwnd, 0x0201, 1, x, y); Mouse(hwnd, 0x0200, 1, x + 70, y + 60);
            var surface = (FrameworkElement)((Canvas)studio.Overlay.Content).Children[0];
            var preview = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>()
                .Single(drawing => drawing.Brush is SolidColorBrush && ((SolidColorBrush)drawing.Brush).Color == Colors.Red);
            Check(preview.Brush.Opacity == 1 && preview.Geometry.FillContains(center),
                "Fill previews the current ink color at full opacity by default");
            Mouse(hwnd, 0x0202, 0, x + 70, y + 60);
            var filled = studio.Document.Marks.Single();
            Check(filled.FillColor == Colors.Red && filled.Intersects(probe), "Filled ink includes the shape interior");
            studio.Document.Erase(center, center, 4, true); studio.Document.EndErase();
            Check(!studio.Document.Marks.Single().Intersects(probe), "Partial erase clears a filled interior");
            studio.Run(CommandIds.Undo);
            Check(studio.Document.Marks.Single() == filled, "Undo restores the erased fill");

            studio.Run(CommandIds.Clear);
            Click(FindButton(studio.Rail, CommandIds.Rectangle));
            toggle = (CheckBox)LogicalTreeHelper.FindLogicalNode(PopupButton(CommandIds.Triangle).Parent, "FillShapes");
            Check(toggle.IsChecked == true, "The Fill option stays on when reopened in the same session");
            prefs.Save();
            Check(!File.ReadAllText(prefs.StoragePath).Contains("<FillShapes>"), "Preferences omit the session-only Fill option");
            toggle.IsChecked = false;
            DragOnOverlay(hwnd, x, y, x + 70, y + 60);
            var outline = studio.Document.Marks.Single();
            Check(!outline.FillColor.HasValue && !outline.Intersects(probe), "Turning off Fill places an outline");
            studio.Run(CommandIds.Select);
            var menu = RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y);
            var selectionTop = surface.PointToScreen(new Point(0, outline.VisibleBounds.Top - InkSettings.SelectionPadding)).Y;
            Exception failure = null;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                try {
                    var green = FindButton(picker, "#29BF69");
                    Check(picker.Title == "Fill color" && green != null &&
                        ((Grid)green.Content).Children.Count == 1 && FindButton(picker, UiText.ApplyQuickColors) == null,
                        "The fill picker reuses the ink swatches without pin checkmarks or Quick colors controls");
                    Check(Math.Abs(picker.PointToScreen(new Point()).Y - selectionTop) <= 1,
                        "The fill picker aligns with the top of the selection frame");
                    var root = (Border)picker.Content;
                    var hex = (TextBox)root.FindName("Hex");
                    Check(picker.ClearRequested && FindButton(picker, "No fill").Background == ThemeColors.Active &&
                        picker.SelectedColor.A == 0, "An outline opens with No fill selected instead of its stroke color");
                    Click(green);
                    Check(hex.Text == "#29BF69FF", "A fill swatch updates the picker color and shows opaque alpha");
                    CheckPickerControls(root);
                    var clear = FindButton(picker, "No fill");
                    var palette = (UniformGrid)green.Parent;
                    Check(palette.Children.Count == 16 && palette.Children[0] == clear && palette.Children[1] == green &&
                        FindButton(picker, "#39F334") == null, "The clear swatch replaces the second green and keeps the first green beside it");
                    hex.Text = "#29BF6980";
                    Click(clear);
                    Check(picker.ClearRequested && picker.IsVisible && picker.SelectedColor.A == 0,
                        "The clear swatch previews removal while the fill picker stays open");
                    Click(FindButton(picker, "#0CBBE4"));
                    Click(green);
                    Check(hex.Text == "#29BF6980" && ((TextBlock)root.FindName("AlphaValue")).Text == "50%",
                        "Fill swatches display and preserve alpha at the end of the hex value");
                    Save(Render(root), "fill-color-picker-check.png");
                    Click(FindButton(picker, "Apply"));
                } catch (Exception e) { failure = e; picker.Close(); }
            }), DispatcherPriority.ApplicationIdle);
            Choose(menu, fillAction);
            if (failure != null) throw new InvalidOperationException("Fill color picker check failed", failure);
            var recolored = studio.Document.Marks.Single();
            Check(recolored.Color == Colors.Red && recolored.FillColor == Theme.ColorOf("#8029BF69") &&
                prefs.Color == "#FF0000", "Right-click Fill changes the interior and preserves the border and current ink color");
            var capture = studio.Compose(null, new Drawing.Rectangle(desktop.Left + x, desktop.Top + y, 70, 60), false);
            Check(Pixel(capture, 35, 30)[3] == 128, "The fill alpha reaches the canvas and screenshot");
            menu = RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y);
            bool selectedFill = false;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                selectedFill = !picker.ClearRequested && picker.SelectedColor == recolored.FillColor &&
                    FindButton(picker, "#29BF69").Background == ThemeColors.Active;
                var clear = FindButton(picker, "No fill");
                if (clear == null) picker.Close();
                else { Click(clear); Click(FindButton(picker, "Apply")); }
            }), DispatcherPriority.ApplicationIdle);
            Choose(menu, fillAction);
            Check(selectedFill, "Reopening Fill selects the applied swatch and restores its opacity");
            var removed = studio.Document.Marks.Single();
            Check(!removed.FillColor.HasValue && !removed.WithColor(Colors.Blue).FillColor.HasValue &&
                !removed.Intersects(new EllipseGeometry(center, 1, 1)), "No fill removes interior ink even after recoloring");
            studio.Run(CommandIds.Undo);
            Check(studio.Document.Marks.Single() == recolored, "Undo restores the removed fill");
            RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y).IsOpen = false;
            studio.SetColor("#FF0000");
            Check(studio.Document.Marks.Single().FillColor == Colors.Red, "Choosing the existing border color still recolors a different fill");
            studio.Run(CommandIds.Undo);
            RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y).IsOpen = false;
            Click(FindButton(studio.Rail, UiText.InkColors));
            Click(PopupButton("#E28223"));
            var unified = studio.Document.Marks.Single();
            Check(unified.Color == studio.InkColor && unified.FillColor == studio.InkColor,
                "The regular ink palette recolors the border and existing fill together");
            studio.Run(CommandIds.Undo);
            Check(studio.Document.Marks.Single() == recolored, "Undo restores the separate fill color");
            studio.Run(CommandIds.Undo);
            Check(studio.Document.Marks.Single() == outline, "Undo restores the shape without a fill");
            studio.Run(CommandIds.Clear);
            studio.SetColor(ink);

            VerifyCustomShapeFill(studio, hwnd);
        }
        private static void VerifyFillColorPreview(Studio studio, IntPtr hwnd)
        {
            var originalInk = studio.InkColor;
            studio.Run(CommandIds.Clear);
            studio.Run(CommandIds.Select);
            var center = new Point(75, 75);
            var outline = Draw(Tool.Rectangle, new Point(50, 50), new Point(100, 100), 3);
            studio.Document.Add(outline);
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            var menu = RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y);
            var previewFill = Theme.ColorOf("#8029BF69");
            Exception failure = null;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                try {
                    var root = (Border)picker.Content;
                    ((TextBox)root.FindName("Hex")).Text = "#29BF6980";
                    WaitForUi(TimeSpan.FromMilliseconds(100));
                    var drawings = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>();
                    Check(drawings.Any(drawing => BrushColor(drawing.Brush) == previewFill &&
                        drawing.Geometry.FillContains(center)) &&
                        drawings.Any(drawing => drawing.Pen != null && BrushColor(drawing.Pen.Brush) == Colors.Red) &&
                        studio.Document.Marks.Single() == outline && studio.InkColor == originalInk,
                        "Fill previews the translucent interior and preserves the outline and document until Apply");
                    var desktop = Forms.SystemInformation.VirtualScreen;
                    var capture = studio.Compose(null, new Drawing.Rectangle(desktop.Left, desktop.Top, 120, 120), false);
                    Check(Pixel(capture, (int)center.X, (int)center.Y)[3] == 0,
                        "Screenshot rendering excludes the pending fill");
                    Click(FindButton(picker, "Cancel"));
                } catch (Exception e) { failure = e; picker.Close(); }
            }), DispatcherPriority.ApplicationIdle);
            Choose(menu, "Fill\u2026");
            if (failure != null) throw new InvalidOperationException("Fill color preview check failed", failure);
            Check(studio.Document.Marks.Single() == outline && !VisualTreeHelper.GetDrawing(surface).Children
                .OfType<GeometryDrawing>().Any(drawing => BrushColor(drawing.Brush) == previewFill),
                "Cancel removes the temporary fill from the canvas");
        }
        private static void VerifyCustomShapeFill(Studio studio, IntPtr hwnd)
        {
            CustomShape entry = null;
            WithShapeEditor(() => studio.Run(CommandIds.CreateShape), (editor, pad, name) => {
                var fill = (CheckBox)LogicalTreeHelper.FindLogicalNode(editor, "ShapeEditorFill");
                Check(fill.Visibility == Visibility.Collapsed, "The custom shape editor hides the Fill checkbox");
                Click(FindButton(editor, CommandIds.Rectangle));
                fill.IsChecked = true;
                EditorDrag(editor, pad, new Point(20, 20), new Point(100, 100));
                var guides = ((ShapeDrawingPad)pad).Guides;
                Check(Pixel(Render(guides), 60, 60)[3] == 64, "The editor shows the translucent fill inside a completed shape");
                Click(FindButton(editor, CommandIds.Line));
                Check(!fill.IsEnabled, "Open tools disable the custom editor's Fill checkbox");
                EditorDrag(editor, pad, new Point(120, 120), new Point(160, 140));
                Click(FindButton(editor, CommandIds.Pen));
                EditorDrag(editor, pad, new Point(160, 20), new Point(220, 20), new Point(220, 100),
                    new Point(160, 100), new Point(160, 20));
                fill.IsChecked = false;
                Click(FindButton(editor, CommandIds.Rectangle));
                EditorDrag(editor, pad, new Point(260, 20), new Point(340, 100));
                entry = CustomShape.Create(Guid.NewGuid().ToString("N"), "Fill check", pad.Strokes);
            });
            var region = entry.FillRegion(false);
            Check(entry.Valid() && region.FillContains(new Point(60, 60)) && region.FillContains(new Point(190, 60)) &&
                !region.FillContains(new Point(300, 60)) && entry.FillRegion(true).FillContains(new Point(300, 60)),
                "Custom shape serialization preserves filled and outline parts, including a closed pen loop");
            studio.Prefs.CustomShapes.Add(entry);
            studio.Run(entry.Command);
            DragOnOverlay(hwnd, 20, 30, 340, 150);
            var mark = studio.Document.Marks.Single();
            var first = new EllipseGeometry(new Point(60, 70), 1, 1);
            var last = new EllipseGeometry(new Point(300, 70), 1, 1);
            Check(mark.FillColor == studio.InkColor && mark.Intersects(first) && !mark.Intersects(last),
                "Stamping a custom shape uses the saved fill regions at the same scale as its outline");
            var layers = new InkDocument();
            var line = Draw(Tool.Line, first.Center, last.Center, 2);
            layers.Add(line); layers.Add(mark);
            var selection = new InkSelection(layers);
            Check(selection.HitAt(first.Center) == mark && selection.HitAt(last.Center) == line,
                "Only the filled parts of a custom shape block selection of the line behind it");
            studio.FillShapes = true;
            DragOnOverlay(hwnd, 20, 180, 340, 300);
            Check(studio.Document.Marks.Last().Intersects(new EllipseGeometry(new Point(300, 220), 1, 1)),
                "The Shapes checkbox fills all closed parts of a custom stamp");
            studio.FillShapes = false;
            studio.Run(CommandIds.Line);
            studio.Prefs.CustomShapes.Remove(entry);
            studio.Run(CommandIds.Clear);
        }
        private static void VerifyPenSmoothness(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            int width = studio.Prefs.Width;
            studio.Run(CommandIds.Marker);
            studio.Run(CommandIds.Cursor);
            studio.Rail.Activate();
            Pump();
            HoverEvent(FindButton(studio.Rail, UiText.Highlighter), WpfMouse.MouseEnterEvent);
            WaitForUi(Timing.HoverDelay);
            var option = PopupButton(CommandIds.Pen);
            var options = (Panel)option.Parent;
            Check(options.Children.OfType<Button>().Select(AutomationProperties.GetName).SequenceEqual(
                new[] { CommandIds.Pen, UiText.Highlighter, CommandIds.Text, UiText.NumberSteps }),
                "Drawing tools lists Pen once, followed by Highlighter, Text, and Number steps");
            Check(FindText(option, "Ctrl+Shift+3"), "Pen shows its shortcut in Drawing tools");
            Check(!options.Children.OfType<StackPanel>().Any(), "Drawing tools hides Smoothness before Pen is selected");
            var drawFlyout = PresentationSource.FromVisual(option);
            bool overlayActivated = false;
            EventHandler recordActivation = delegate { overlayActivated = true; };
            studio.Overlay.Activated += recordActivation;
            Click(option);
            studio.Overlay.Activated -= recordActivation;
            Check(!overlayActivated, "Selecting Pen with the flyout open leaves input off the canvas");
            Check(studio.Tool == Tool.Pen && FindButton(studio.Rail, CommandIds.Pen).Background == ThemeColors.Active,
                "Selecting Pen updates the active drawing tool");
            var selectedOption = PopupButton(CommandIds.Pen);
            Check(selectedOption != null && PresentationSource.FromVisual(selectedOption) == drawFlyout,
                "Selecting Pen keeps the same Drawing tools flyout open");
            var selectedOptions = (Panel)selectedOption.Parent;
            var controls = selectedOptions.Children.OfType<StackPanel>().Single();
            var slider = controls.Children.OfType<Slider>().Single();
            Check(slider.Minimum == 0 && slider.Maximum == 100 && slider.Value == 50 && FindText(controls, "50%"),
                "Pen shows a 0–100% slider with a 50% default");
            VerifySmoothnessSliderDrag(slider);
            slider.Value = 100;
            Check(FindText(controls, "100%"), "The Smoothness label follows the slider");
            studio.Rail.HideFlyout();
            studio.Overlay.Activate();

            Wheel(hwnd, 120);
            Check(studio.Prefs.Width == width + 1, "Pen uses the shared pen width");

            var input = new[] { new Point(130, 120), new Point(142, 122), new Point(156, 120), new Point(156, 145) };
            Action draw = delegate {
                Mouse(hwnd, 0x0200, 0, 130, 120); Mouse(hwnd, 0x0201, 1, 130, 120);
                Mouse(hwnd, 0x0200, 1, 142, 122); Mouse(hwnd, 0x0200, 1, 156, 120);
                Mouse(hwnd, 0x0202, 0, 156, 145);
            };
            draw();
            var stroke = doc.Marks.Single();
            Check(stroke.Tool == Tool.Pen && stroke.Points.Count == input.Length && stroke.Points[0] == input[0] &&
                stroke.Points[1].Y == input[0].Y &&
                stroke.Points[2] == input[2] && stroke.Points[3] == input[3],
                "Pen reduces wobble while keeping sharp corners and endpoints");
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x5A, 0x002C0001));
            Check(doc.Marks.Count == 0 && studio.Tool == Tool.Pen, "Ctrl+Z removes the whole smoothed stroke");
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x59, 0x00150001));
            Check(doc.Marks.Single() == stroke, "Ctrl+Y restores the smoothed stroke");

            DragOnOverlay(hwnd, 180, 125, 180, 125);
            Check(doc.Marks.Last().Points.SequenceEqual(new[] { new Point(180, 125) }), "Pen preserves pen dots");
            using (var stream = new MemoryStream()) {
                DrawingPng.Export(doc, studio.Now, 240, 200).Save(stream);
                stream.Position = 0;
                var restored = DrawingPng.Read(stream, 240, 200).Marks[0];
                Check(restored.Tool == Tool.Pen && restored.Points.SequenceEqual(stroke.Points),
                    "Editable PNGs restore smoothed strokes as ordinary pen ink");
            }

            Click(FindButton(studio.Rail, CommandIds.Pen));
            selectedOptions = (Panel)PopupButton(CommandIds.Pen).Parent;
            slider = selectedOptions.Children.OfType<StackPanel>().Single().Children.OfType<Slider>().Single();
            Check(slider.Value == 100, "The Smoothness slider keeps its value on reopen");
            slider.Value = 0;
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(saved.PenSmoothness == 0, "Smoothness is saved in preferences");
            }
            studio.Rail.HideFlyout();
            draw();
            Check(doc.Marks.Last().Points.SequenceEqual(input), "Pen at 0% keeps the original points");
            studio.Prefs.PenSmoothness = Defaults.PenSmoothness;
            studio.SavePreferences();

            studio.Run(CommandIds.Clear);
            studio.Run(CommandIds.Size + width);
        }
        private static void VerifySmoothnessSliderDrag(Slider slider)
        {
            var track = (Track)slider.Template.FindName("PART_Track", slider);
            var rail = (Border)slider.Template.FindName("Rail", slider);
            var source = (HwndSource)PresentationSource.FromVisual(slider);
            var root = (Visual)source.RootVisual;
            Point clientOrigin = root.PointToScreen(new Point());
            Func<double, Vector> position = fraction => {
                double x = track.Thumb.ActualWidth / 2 + fraction * (track.ActualWidth - track.Thumb.ActualWidth);
                return track.PointToScreen(new Point(x, track.ActualHeight / 2)) - clientOrigin;
            };
            Vector start = position(.21), end = position(.79);
            Check(slider.TickFrequency == 5 && slider.SmallChange == 5 && slider.IsSnapToTickEnabled,
                "The Smoothness slider moves in five-point steps");
            // Let the layered popup paint its new controls, then route synthetic input to its
            // window on the private desktop. The slider must still capture the mouse on click.
            WaitForUi(TimeSpan.Zero);
            SetCapture(source.Handle);
            Mouse(source.Handle, 0x0200, 0, (int)start.X, (int)start.Y);
            Check(slider.IsMouseOver && !slider.IsMouseCaptured, "The pointer reaches Smoothness before the drag starts");
            Mouse(source.Handle, 0x0201, 1, (int)start.X, (int)start.Y);
            Check(slider.Value == 20 && slider.IsMouseCaptured, "Clicking the Smoothness track jumps to the nearest step and starts a drag");
            Check(rail.Background == ThemeColors.Edge, "Clicking or focusing the slider keeps its neutral track");
            Mouse(source.Handle, 0x0200, 1, (int)end.X, (int)end.Y);
            Check(slider.Value == 80, "Dragging directly from the Smoothness track follows the pointer");
            Mouse(source.Handle, 0x0202, 0, (int)end.X, (int)end.Y);
            Mouse(source.Handle, 0x0200, 0, (int)start.X, (int)start.Y);
            Check(slider.Value == 80 && !slider.IsMouseCaptured, "Releasing the Smoothness track ends the drag");
        }
        private static void VerifyNumberSteps(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            int width = studio.Prefs.Width;
            studio.Run(CommandIds.Pen);
            Click(FindButton(studio.Rail, CommandIds.Pen));
            var option = PopupButton(UiText.NumberSteps);
            var options = (Panel)option.Parent;
            Check(options.Children.IndexOf(option) == options.Children.IndexOf(PopupButton(CommandIds.Text)) + 1,
                "Number steps appears directly below Text in Drawing tools");
            Check(FindText(PopupButton(CommandIds.Text), "Ctrl+Shift+X"), "Text shows Ctrl+Shift+X in Drawing tools");
            Check(FindText(option, "Ctrl+Shift+N"), "Number steps shows Ctrl+Shift+N in Drawing tools");
            var drawFlyout = PresentationSource.FromVisual(option);
            Click(option);
            Check(studio.Tool == Tool.NumberSteps && FindButton(studio.Rail, UiText.NumberSteps) != null,
                "Selecting Number steps updates the active drawing tool");
            var restart = PopupButton(string.Format(UiText.RestartSteps, studio.NumberStepsRestartNumber));
            Check(restart != null && PresentationSource.FromVisual(restart) == drawFlyout,
                "Selecting Number steps keeps the same Drawing tools flyout open and shows its controls");
            Click(PopupButton(UiText.Highlighter));
            Check(studio.Tool == Tool.Marker && PopupButton(CommandIds.Pen) == null, "Selecting Highlighter closes the Drawing tools flyout");
            studio.Run(CommandIds.NumberSteps);

            // Route synthetic hover messages to the surface on the private, non-input desktop.
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            surface.CaptureMouse();
            Mouse(hwnd, 0x0200, 0, 65, 60);
            var preview = new DrawingGroup();
            using (var dc = preview.Open()) studio.Overlay.Paint(dc, true, false);
            var capture = new DrawingGroup();
            using (var dc = capture.Open()) studio.Overlay.Paint(dc, false, false);
            Check(!preview.Bounds.IsEmpty && preview.Bounds.Contains(new Point(65, 60)) && capture.Bounds.IsEmpty &&
                doc.Marks.Count == 0 && doc.NextStepNumber == 1, "The first step preview follows the pointer and stays out of captures (preview " +
                preview.Bounds + ", capture " + capture.Bounds + ", marks " + doc.Marks.Count + ", next " + doc.NextStepNumber + ")");
            Wheel(hwnd, 120);
            var larger = new DrawingGroup();
            using (var dc = larger.Open()) studio.Overlay.Paint(dc, true, false);
            Check(studio.Prefs.Width == width + 1 && larger.Bounds.Width > preview.Bounds.Width,
                "The wheel resizes the number preview");
            surface.ReleaseMouseCapture();

            DragOnOverlay(hwnd, 65, 60, 65, 60);
            var first = doc.Marks.Single();
            var justPlaced = new DrawingGroup();
            using (var dc = justPlaced.Open()) studio.Overlay.Paint(dc, true, false);
            Check(first.StepNumber == 1 && first.Points[0] == new Point(65, 60) && first.Width == width + 1 &&
                first.Color == studio.InkColor && justPlaced.Children.Count == 3, "A click centers one badge without a preview on top");
            studio.Run(CommandIds.Pen); studio.Run(CommandIds.NumberSteps);
            DragOnOverlay(hwnd, 125, 60, 125, 60);
            Check(doc.Marks.Select(m => m.StepNumber).SequenceEqual(new[] { 1, 2 }) && doc.NextStepNumber == 3,
                "The next click uses the next number after switching tools");
            studio.Run(CommandIds.Undo);
            Check(doc.Marks.SequenceEqual(new[] { first }) && doc.NextStepNumber == 2, "Undo makes the last placed number available again");
            studio.Run(CommandIds.Redo);
            Check(doc.Marks[1].StepNumber == 2 && doc.NextStepNumber == 3, "Redo restores the badge and advances the counter");

            Click(FindButton(studio.Rail, UiText.NumberSteps));
            var flyout = (Panel)PopupButton(UiText.NumberSteps).Parent;
            var input = (TextBox)LogicalTreeHelper.FindLogicalNode(flyout, "NextStepNumber");
            Check(input != null && input.Text == "3" && input.Focus(), "The drawing tools show a focusable Next number field");
            input.Text = "0";
            Check(doc.NextStepNumber == 0, "The number field accepts zero");
            var inputWindow = ((HwndSource)PresentationSource.FromVisual(input)).Handle;
            input.SelectAll();
            foreach (char character in "a ") SendMessage(inputWindow, 0x0102, new IntPtr(character), new IntPtr(1));
            Pump();
            Check(input.Text == "0", "Next number blocks letters and spaces while typing");
            foreach (char character in "12345") SendMessage(inputWindow, 0x0102, new IntPtr(character), new IntPtr(1));
            Pump();
            Check(input.Text == "1234", "Typing into Next number is limited to four digits");
            input.SelectAll();
            foreach (string text in new[] { "12a4", "12345", "1000" }) {
                var paste = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, text), false, DataFormats.UnicodeText);
                input.RaiseEvent(paste);
                Check(paste.CommandCancelled == (text != "1000"), "Next number validates pasted text: " + text);
            }
            input.Text = "123";
            PressKey(inputWindow, 0x0D, 0x001C0001);
            Check(doc.NextStepNumber == 123 && PopupButton(UiText.NumberSteps) == null,
                "Enter keeps the edited next number and closes the drawing tools flyout");
            DragOnOverlay(hwnd, 185, 60, 185, 60);
            Check(doc.Marks[2].StepNumber == 123 && doc.Marks[2].VisibleBounds.Width > first.VisibleBounds.Width &&
                doc.NextStepNumber == 124, "An edited next number places a badge wide enough for three digits");
            Click(FindButton(studio.Rail, UiText.NumberSteps));
            Click(PopupButton("Restart at 1"));
            Check(doc.NextStepNumber == 1 && doc.Marks.Count == 3 && PopupButton(UiText.NumberSteps) == null,
                "Restart at 1 starts a new sequence and closes the drawing tools flyout");
            studio.Run(CommandIds.Undo); studio.Run(CommandIds.Redo);
            Check(doc.NextStepNumber == 1 && doc.Marks[2].StepNumber == 123, "History from an older sequence leaves the restarted counter at 1");
            DragOnOverlay(hwnd, 250, 60, 250, 60);
            studio.Run(CommandIds.Pen);
            RightClickOverlay(studio, hwnd, 310, 60);
            Check(doc.NextStepNumber == 2, "Right-clicking with Pen preserves the number sequence");
            studio.Run(CommandIds.NumberSteps);
            var beforeRestart = doc.Marks.ToArray();
            RightClickOverlay(studio, hwnd, 310, 60);
            Check(doc.NextStepNumber == 1 && doc.Marks.SequenceEqual(beforeRestart),
                "Right-clicking with Number steps starts a new sequence alongside existing badges");
            DragOnOverlay(hwnd, 310, 60, 310, 60);
            Check(doc.Marks.Count == 5 && doc.Marks[4].StepNumber == 1 && doc.NextStepNumber == 2,
                "The first badge placed after right-click is numbered 1");
            studio.Run(CommandIds.Select);
            DragOnOverlay(hwnd, 250, 60, 260, 90);
            Check(doc.Marks[3].Points[0] == new Point(260, 90) && doc.Marks[3].StepNumber == 1 && doc.NextStepNumber == 2,
                "A restarted badge can be selected and moved like other ink");

            HoverEvent(FindButton(studio.Rail, UiText.NumberSteps), WpfMouse.MouseEnterEvent);
            WaitForUi(Timing.HoverDelay);
            option = PopupButton(UiText.NumberSteps);
            Check(studio.Tool == Tool.Select && option != null &&
                LogicalTreeHelper.FindLogicalNode(option.Parent, "NextStepNumber") == null && PopupButton("Restart at 1") == null,
                "Hovering over the last-used Number steps tool hides its sequence controls while another tool is active");

            studio.Run(CommandIds.NumberSteps);
            Click(FindButton(studio.Rail, UiText.NumberSteps));
            flyout = (Panel)PopupButton(UiText.NumberSteps).Parent;
            input = (TextBox)LogicalTreeHelper.FindLogicalNode(flyout, "NextStepNumber");
            input.Text = "1001";
            Check(doc.NextStepNumber == 1000, "Next number caps entries above 1000");
            input.Text = "999";
            DragOnOverlay(hwnd, 370, 60, 370, 60);
            DragOnOverlay(hwnd, 440, 60, 440, 60);
            surface.CaptureMouse();
            Mouse(hwnd, 0x0200, 0, 520, 60);
            var cappedPreview = new DrawingGroup();
            using (var dc = cappedPreview.Open()) studio.Overlay.Paint(dc, true, false);
            surface.ReleaseMouseCapture();
            Check(doc.NextStepNumber == 1000 && cappedPreview.Bounds.Contains(new Point(520, 60)),
                "The tool keeps previewing a badge after placing 1000");
            DragOnOverlay(hwnd, 520, 60, 520, 60);
            Check(doc.Marks.Skip(5).Select(mark => mark.StepNumber).SequenceEqual(new[] { 999, 1000, 1000 }) &&
                doc.NextStepNumber == 1000, "Each click at the cap places another badge numbered 1000");
            studio.Run(CommandIds.Undo);
            Check(doc.Marks.Count == 7 && doc.NextStepNumber == 1000, "Undo removes one badge at the cap");
            studio.Run(CommandIds.Redo);
            Check(doc.Marks.Count == 8 && doc.NextStepNumber == 1000, "Redo restores one badge at the cap");
            Click(FindButton(studio.Rail, UiText.NumberSteps));
            flyout = (Panel)PopupButton(UiText.NumberSteps).Parent;
            input = (TextBox)LogicalTreeHelper.FindLogicalNode(flyout, "NextStepNumber");
            Check(input.Text == "1000", "The next number field stays at 1000 at the cap");
            Click(PopupButton("Restart at 1"));
            Check(doc.NextStepNumber == 1 && doc.Marks.Count == 8, "Restart starts a new sequence after reaching 1000");

            Click(FindButton(studio.Rail, UiText.NumberSteps));
            flyout = (Panel)PopupButton(UiText.NumberSteps).Parent;
            input = (TextBox)LogicalTreeHelper.FindLogicalNode(flyout, "NextStepNumber");
            input.Focus();
            input.Text = "0";
            PressKey(((HwndSource)PresentationSource.FromVisual(input)).Handle, 0x0D, 0x001C0001);
            DragOnOverlay(hwnd, 65, 150, 65, 150);
            Check(doc.Marks[8].StepNumber == 0 && doc.NextStepNumber == 1 && PopupButton(UiText.NumberSteps) == null,
                "Confirming zero places a zero badge and advances the next number to 1");
            studio.Run(CommandIds.Undo);
            Check(doc.Marks.Count == 8 && doc.NextStepNumber == 0, "Undo makes zero available again");
            studio.Run(CommandIds.Redo);
            DragOnOverlay(hwnd, 125, 150, 125, 150);

            studio.Run(CommandIds.Settings);
            var settings = Application.Current.Windows.OfType<Details>().Single();
            var settingsLayout = (DockPanel)((Border)settings.Content).Child;
            var viewer = settingsLayout.Children.OfType<ScrollViewer>().Single();
            viewer.ScrollToBottom(); Pump();
            double offset = viewer.VerticalOffset;
            var restartToggle = FindButton(settings, UiText.RestartNumberStepsAtZero + UiText.OffSuffix);
            Click(restartToggle);
            Check(offset > 0 && viewer.VerticalOffset == offset, "Clicking a Settings toggle preserves the scroll position");
            Check(FindButton(settings, UiText.RestartNumberStepsAtZero + UiText.OnSuffix) == restartToggle,
                "The Settings toggle updates in place");
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(saved.RestartNumberStepsAtZero && doc.NextStepNumber == 2,
                    "The restart preference is saved and preserves the current sequence");
                var restarted = new Studio(saved);
                Check(restarted.Document.NextStepNumber == 0, "Wordsmith opens with Next number at 0 when the saved setting is on");
                restarted.Rail.Close();
                restarted.Overlay.Close();
            }
            settings.Close();
            Click(FindButton(studio.Rail, UiText.NumberSteps));
            Click(PopupButton("Restart at 0"));
            Check(doc.NextStepNumber == 0 && doc.Marks.Count == 10 && PopupButton(UiText.NumberSteps) == null,
                "The restart button uses the saved zero setting and closes the flyout");
            DragOnOverlay(hwnd, 185, 150, 185, 150);
            RightClickOverlay(studio, hwnd, 250, 150);
            Check(doc.Marks[10].StepNumber == 0 && doc.NextStepNumber == 0,
                "Right-click also restarts at zero when the setting is on");
            studio.Run(CommandIds.Settings);
            settings = Application.Current.Windows.OfType<Details>().Single();
            Click(FindButton(settings, UiText.RestartNumberStepsAtZero + UiText.OnSuffix));
            settings.Close();
            RightClickOverlay(studio, hwnd, 250, 150);
            Check(doc.NextStepNumber == 1, "Turning the setting off restores restart at 1");

            studio.Run(CommandIds.Clear);
            studio.Run(CommandIds.Size + width);
            studio.Run(CommandIds.Pen);
            doc.SetNextStepNumber(1);
            Check(studio.ChangeShortcut(CommandIds.NumberSteps, Key.F21, ModifierKeys.None) == null,
                "The Number steps shortcut can be reassigned");
            studio.Prefs.Shortcuts = true; studio.RegisterKeys();
            int id = Array.FindIndex(studio.Bindings, b => b.Command == CommandIds.NumberSteps) + 1;
            SendMessage(new WindowInteropHelper(studio.Rail).Handle, WindowsApi.HotkeyMessage, new IntPtr(id),
                new IntPtr(KeyInterop.VirtualKeyFromKey(Key.F21) << 16));
            Check(studio.Tool == Tool.NumberSteps, "The registered shortcut selects Number steps");
            studio.Prefs.Shortcuts = false; studio.ResetShortcuts();
        }
        private static void DragOnOverlay(IntPtr hwnd, int x, int y, int endX, int endY)
        {
            Mouse(hwnd, 0x0200, 0, x, y); Mouse(hwnd, 0x0201, 1, x, y);
            Mouse(hwnd, 0x0200, 1, endX, endY); Mouse(hwnd, 0x0202, 0, endX, endY);
        }
        private static void VerifyDrawingHistoryShortcuts(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            var rail = new WindowInteropHelper(studio.Rail).Handle;
            studio.Run(CommandIds.Pen);
            // Return keyboard focus to the drawing surface after temporary selection.
            studio.Overlay.Activate(); studio.Overlay.Focus(); Pump();
            DragOnOverlay(hwnd, 130, 120, 160, 130);
            var stroke = doc.Marks.Single();
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x5A, 0x002C0001));
            Check(doc.Marks.Count == 0 && studio.Tool == Tool.Pen, "Ctrl+Z undoes a stroke with Pen active");
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x59, 0x00150001));
            Check(doc.Marks.Single() == stroke, "Ctrl+Y redoes a stroke with Pen active");

            studio.Run(CommandIds.Line);
            var shape = Draw(Tool.Line, new Point(200, 120), new Point(250, 160), 2);
            doc.Add(shape);
            studio.Rail.Activate(); FindButton(studio.Rail, "Undo").Focus();
            WithModifier(0x11, 0xA2, () => PressKey(rail, 0x5A, 0x002C0001));
            Check(doc.Marks.SequenceEqual(new[] { stroke }) && studio.Tool == Tool.Line,
                "Ctrl+Z undoes a shape with the toolbar focused");
            WithShift(() => WithModifier(0x11, 0xA2, () => PressKey(rail, 0x5A, 0x002C0001)));
            Check(doc.Marks.SequenceEqual(new[] { stroke, shape }), "Ctrl+Shift+Z redoes a shape with the toolbar focused");

            studio.Run(CommandIds.Cursor);
            WithModifier(0x11, 0xA2, () => PressKey(rail, 0x5A, 0x002C0001));
            Check(doc.Marks.SequenceEqual(new[] { stroke, shape }), "Ctrl+Z leaves the ink alone in Cursor mode");
            doc.Clear();
        }
        private static void VerifyShapeAttachments(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            Point railOrigin = studio.Rail.PointToScreen(new Point());
            var area = Desktop.WorkArea(railOrigin);
            Desktop.Place(studio.Rail, area.Right - 100, area.Top + 20); Pump();
            bool fading = studio.Prefs.FadeEnabled;
            studio.Prefs.FadeEnabled = false;
            doc.Clear();
            var left = Draw(Tool.Rectangle, new Point(120, 120), new Point(180, 180), 2);
            var right = Draw(Tool.Rectangle, new Point(300, 120), new Point(360, 180), 2);
            doc.Add(left); doc.Add(right);
            studio.Run("Arrow"); Pump();
            var surface = (FrameworkElement)((Canvas)studio.Overlay.Content).Children[0];
            surface.CaptureMouse();
            DragOnOverlay(hwnd, 183, 151, 297, 151);
            var arrow = doc.Marks.Last();
            Check(arrow.IsConnector && !arrow.HasAttachments && (arrow.Endpoint(0) - new Point(183, 151)).LengthSquared < .000001,
                "Drawing near a shape leaves endpoints free when snapping is off");
            studio.Run("Undo");
            studio.Prefs.SnapShapeAttachments = true;
            studio.Run("Arrow"); Pump();
            surface.CaptureMouse();
            Mouse(hwnd, 0x0200, 0, 183, 151);
            var drawing = VisualTreeHelper.GetDrawing(surface);
            var ringCenters = drawing.Children.OfType<GeometryDrawing>().Select(item => item.Geometry)
                .OfType<EllipseGeometry>().Select(geometry => geometry.Center);
            Check(new System.Collections.Generic.HashSet<Point>(ringCenters).SetEquals(left.AttachmentAnchors),
                "Hovering near a rectangle anchor with the arrow tool shows all of that rectangle's anchors");
            DragOnOverlay(hwnd, 183, 151, 297, 151);
            arrow = doc.Marks.Last();
            Check(arrow.Endpoint(0) == new Point(180, 150) && arrow.Endpoint(1) == new Point(300, 150) &&
                arrow.StartAttachment.Target == left.AttachmentId && arrow.EndAttachment.Target == right.AttachmentId, "An arrow can attach to two shapes while drawing");

            studio.Run(CommandIds.Select);
            Mouse(hwnd, 0x0201, 1, 145, 140);
            Mouse(hwnd, 0x0200, 1, 165, 170);
            drawing = VisualTreeHelper.GetDrawing(surface);
            Check(doc.Marks.Last() == arrow && drawing.Children.OfType<GeometryDrawing>().Any(item =>
                item.Geometry is StreamGeometry && item.Geometry.Bounds.Left == 200), "Dragging a shape stretches its arrow in the live preview");
            Mouse(hwnd, 0x0202, 0, 165, 170);
            var stretched = doc.Marks.Last();
            Check(stretched.Endpoint(0) == new Point(200, 180) && stretched.Endpoint(1) == new Point(300, 150) && doc.Marks[1] == right,
                "Moving one shape keeps the opposite shape and arrow endpoint in place");
            studio.Run("Undo");
            Check(doc.Marks[0] == left && doc.Marks.Last() == arrow, "One undo restores the shape and its attached arrow");
            studio.Run("Redo");
            Check(doc.Marks.Last() == stretched, "Redo restores the stretched arrow and its attachments");

            DragOnOverlay(hwnd, 250, 165, 250, 165);
            DragOnOverlay(hwnd, 300, 150, 280, 210);
            var detached = doc.Marks.Last();
            Check(detached.StartAttachment.Target == left.AttachmentId && detached.EndAttachment.IsFree && detached.Endpoint(1) == new Point(280, 210),
                "Dragging a selected endpoint away releases just that attachment");
            DragOnOverlay(hwnd, 330, 140, 312, 200);
            var reattached = doc.Marks.Last();
            Check(reattached.EndAttachment.Target == right.AttachmentId && reattached.Endpoint(1) == new Point(282, 210),
                "Moving a shape near a free endpoint attaches it on release");

            var copies = doc.AddCopies(doc.Marks, new Vector(50, 0), studio.Now);
            var copy = copies.Single(mark => mark.IsConnector);
            Check(copy.StartAttachment.Target != reattached.StartAttachment.Target && copy.EndAttachment.Target != reattached.EndAttachment.Target &&
                copies.Any(mark => mark.IsAttachmentTarget && mark.AttachmentId == copy.EndAttachment.Target),
                "Duplicated attachments point to the copied shapes");
            var movedRight = doc.Marks[1];
            doc.DeleteSelected(new System.Collections.Generic.HashSet<Mark> { movedRight });
            var orphan = doc.Marks.Single(mark => mark.IsConnector && !copies.Contains(mark));
            Check(orphan.EndAttachment.IsFree && orphan.Endpoint(1) == reattached.Endpoint(1), "Deleting a target releases the endpoint at its last position");
            studio.Run("Undo");
            Check(doc.Marks.Contains(movedRight) && doc.Marks.Contains(reattached), "Undoing a target deletion restores its attachment");

            VerifyConnectorJoints(studio, hwnd, surface);
            studio.Prefs.SnapShapeAttachments = false;
            studio.Prefs.FadeEnabled = fading;
            doc.Clear();
            studio.Run("Pen");
            Desktop.Place(studio.Rail, railOrigin.X, railOrigin.Y); Pump();
        }
        private static void VerifyConnectorJoints(Studio studio, IntPtr hwnd, FrameworkElement surface)
        {
            var doc = studio.Document;
            doc.Clear();
            var original = Draw(Tool.Line, new Point(120, 170), new Point(220, 170), 2);
            doc.Add(original);
            studio.Run("Arrow"); Pump();
            surface.CaptureMouse();
            Mouse(hwnd, 0x0200, 0, 170, 171);
            var drawing = VisualTreeHelper.GetDrawing(surface);
            Check(!drawing.Children.OfType<GeometryDrawing>().Any(item => item.Geometry is EllipseGeometry),
                "Hovering near the middle of an existing line offers no connector snap");
            Mouse(hwnd, 0x0200, 0, 222, 171);
            drawing = VisualTreeHelper.GetDrawing(surface);
            var ringCenters = drawing.Children.OfType<GeometryDrawing>().Select(item => item.Geometry)
                .OfType<EllipseGeometry>().Select(geometry => geometry.Center);
            Check(new System.Collections.Generic.HashSet<Point>(ringCenters).SetEquals(new[] { original.Endpoint(0), original.Endpoint(1) }),
                "Hovering near one end of a line shows snap rings at both endpoints");
            DragOnOverlay(hwnd, 222, 171, 270, 235);
            var joint = doc.Marks[0].EndAttachment.Joint;
            Check(joint != null && doc.Marks[1].StartAttachment.Joint == joint && doc.Marks[1].Endpoint(0) == new Point(220, 170),
                "Drawing an arrow from a line endpoint joins them");
            studio.Run("Undo");
            Check(doc.Marks.Single() == original && !original.HasAttachments, "Undo removes both the new arrow and the joint");
            studio.Run("Redo");
            Check(doc.Marks[0].EndAttachment.Joint == joint && doc.Marks[1].StartAttachment.Joint == joint, "Redo restores the joint");

            studio.Run(CommandIds.Select);
            Mouse(hwnd, 0x0200, 0, 160, 170);
            Mouse(hwnd, 0x0201, 1, 160, 170);
            Mouse(hwnd, 0x0200, 1, 165, 205);
            drawing = VisualTreeHelper.GetDrawing(surface);
            Check(doc.Marks[1].Endpoint(0) == new Point(220, 170) && drawing.Children.OfType<GeometryDrawing>().Any(item =>
                item.Geometry is StreamGeometry && item.Geometry.Bounds.Left == 225), "Dragging the line pulls the arrow in the live preview");
            Mouse(hwnd, 0x0202, 0, 165, 205);
            Check(doc.Marks[0].Endpoint(1) == new Point(225, 205) && doc.Marks[1].Endpoint(0) == new Point(225, 205) &&
                doc.Marks[1].Endpoint(1) == new Point(270, 235), "Both ends follow the line while the far arrow tip stays put");
            DragOnOverlay(hwnd, 249, 221, 259, 201);
            Check(doc.Marks[0].Endpoint(1) == new Point(235, 185) && doc.Marks[1].Endpoint(0) == new Point(235, 185) &&
                doc.Marks[0].Endpoint(0) == new Point(125, 205), "Dragging the arrow pulls the joined end of the line");

            DragOnOverlay(hwnd, 235, 185, 250, 150);
            Check(doc.Marks.All(mark => !mark.HasAttachments), "Dragging an endpoint away releases the joint");
            DragOnOverlay(hwnd, 250, 150, 237, 184);
            joint = doc.Marks[0].EndAttachment.Joint;
            Check(joint != null && doc.Marks[1].StartAttachment.Joint == joint && doc.Marks[1].Endpoint(0) == new Point(235, 185),
                "Dragging a selected endpoint near another endpoint rejoins them");
            var copies = doc.AddCopies(doc.Marks, new Vector(20, 60), studio.Now);
            var copyJoint = copies.Single(mark => mark.Tool == Tool.Line).EndAttachment.Joint;
            Check(copyJoint != null && copyJoint != joint && copies.Single(mark => mark.Tool == Tool.Arrow).StartAttachment.Joint == copyJoint,
                "Duplicating joined connectors creates a separate joint for the copies");

            doc.Clear();
            doc.Add(original);
            doc.Add(Draw(Tool.Arrow, new Point(220, 190), new Point(300, 190), 2));
            DragOnOverlay(hwnd, 260, 190, 260, 172);
            joint = doc.Marks[0].EndAttachment.Joint;
            Check(joint != null && doc.Marks[1].StartAttachment.Joint == joint && doc.Marks[1].Endpoint(0) == new Point(220, 170),
                "Moving the whole arrow near a line endpoint also joins them");
            var pin = Draw(Tool.Rectangle, new Point(240, 80), new Point(290, 120), 2);
            doc.Add(pin);
            DragOnOverlay(hwnd, 265, 100, 245, 147);
            Check(doc.Marks[0].EndAttachment.Target == pin.AttachmentId && doc.Marks[1].StartAttachment.Target == pin.AttachmentId &&
                doc.Marks[0].Endpoint(1) == new Point(220, 167) && doc.Marks[1].Endpoint(0) == new Point(220, 167),
                "Moving a shape to a free joint attaches all joined ends");

            doc.Clear();
            var box = Draw(Tool.Rectangle, new Point(110, 110), new Point(170, 150), 2);
            doc.Add(box);
            studio.Run("Arrow"); Pump();
            DragOnOverlay(hwnd, 172, 131, 240, 160);
            studio.Run("Line"); Pump();
            DragOnOverlay(hwnd, 172, 131, 225, 110);
            joint = doc.Marks[1].StartAttachment.Joint;
            Check(joint != null && doc.Marks[2].StartAttachment.Joint == joint &&
                doc.Marks.Skip(1).All(mark => mark.StartAttachment.Target == box.AttachmentId),
                "Joining an endpoint already attached to a shape shares its anchor");
            studio.Run(CommandIds.Select);
            DragOnOverlay(hwnd, 140, 125, 160, 145);
            Check(doc.Marks.Skip(1).All(mark => mark.Endpoint(0) == new Point(190, 150)), "Moving the shape pulls both connected endpoints");
            doc.DeleteSelected(new System.Collections.Generic.HashSet<Mark> { doc.Marks[0] });
            Check(doc.Marks.All(mark => mark.StartAttachment.Joint == joint && mark.StartAttachment.Target == null),
                "Removing the shape leaves the two connectors joined");
        }
        private static void VerifyShapeSelection(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            studio.Run(CommandIds.Cursor);
            Click(FindButton(studio.Rail, CommandIds.Cursor));
            Check(FindText(PopupButton("Select shapes"), "Ctrl+Shift+2"), "Select shapes shares the pointer shortcut");
            Click(PopupButton("Select shapes"));
            Check(studio.Tool == Tool.Select && !studio.Overlay.Passive, "Selecting the pointer option enables overlay interaction");
            // Keep the floating toolbar clear of the native test gestures.
            Point railOrigin = studio.Rail.PointToScreen(new Point());
            var area = Desktop.WorkArea(railOrigin);
            Desktop.Place(studio.Rail, area.Right - 100, area.Top + 20); Pump();
            VerifySelectAllShortcut(studio, hwnd);
            VerifySelectionMenuDpi(studio, hwnd);
            VerifySelectionTolerance(studio, hwnd);
            VerifyTransparentSelection();
            var rect = Draw(Tool.Rectangle, new Point(20,20), new Point(50,60), 2);
            var ellipse = Draw(Tool.Ellipse, new Point(30,30), new Point(70,65), 2);
            var crossing = Draw(Tool.Line, new Point(75,45), new Point(110,45), 2);
            doc.Add(rect); doc.Add(ellipse); doc.Add(crossing);
            DragOnOverlay(hwnd, 40,45, 50,55);
            Check(doc.Marks[0] == rect && doc.Marks[1].Points[0] == new Point(40,40) && doc.Marks[2] == crossing,
                "Overlapping empty interiors still select the frontmost shape when there is no ink behind them");
            studio.Run("Undo");
            DragOnOverlay(hwnd, 85,80, 10,10);
            DragOnOverlay(hwnd, 67,23, 79,43);
            Check(doc.Marks[0].Points[0] == new Point(32,40) && doc.Marks[1].Points[0] == new Point(42,50) && doc.Marks[2] == crossing,
                "Dragging empty space inside the marquee-selected group moves the enclosed shapes together");
            studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(new[] { rect, ellipse, crossing }), "One undo restores the group's position and stacking order");
            studio.Run("Redo");
            Check(doc.Marks[0].Points[0] == new Point(32,40) && doc.Marks[1].Points[0] == new Point(42,50),
                "Redo reapplies the group move");
            Mouse(hwnd, 0x0201, 1, 48,57); Mouse(hwnd, 0x0200, 1, 90,90);
            studio.Run(CommandIds.PointerMode);
            Mouse(hwnd, 0x0202, 0, 90,90);
            Check(studio.Tool == Tool.Cursor && studio.Overlay.Passive && doc.Marks[1].Points[0] == new Point(42,50),
                "Switching back to Cursor cancels the pending move and restores desktop input");
            studio.Run(CommandIds.PointerMode); studio.Run(CommandIds.PointerMode);
            Check(studio.Tool == Tool.Select, "The existing pointer command cycles through all three modes");
            Check(studio.ChangeShortcut(CommandIds.PointerMode, Key.F20, ModifierKeys.None) == null &&
                studio.ShortcutHint(CommandIds.Select) == "F20", "Changing the pointer shortcut also updates Select shapes");
            studio.Prefs.Shortcuts = true; studio.RegisterKeys();
            int id = Array.FindIndex(studio.Bindings, b => b.Command == CommandIds.PointerMode) + 1;
            for (int i = 0; i < 3; i++) {
                SendMessage(new WindowInteropHelper(studio.Rail).Handle, WindowsApi.HotkeyMessage, new IntPtr(id),
                    new IntPtr(KeyInterop.VirtualKeyFromKey(Key.F20) << 16));
                Check(studio.Tool.ToString() == ToolPresets.PointerModes[i], "The registered shared shortcut selects " + studio.Tool);
            }
            studio.Prefs.Shortcuts = false; studio.ResetShortcuts();
            WaitForUi(TimeSpan.Zero);
            doc.Clear();
            var pen = Draw(Tool.Pen, new Point(20,30), new Point(80,30), 8);
            doc.Add(pen);
            doc.Erase(new Point(50,20), new Point(50,40), 6, true); doc.EndErase();
            DragOnOverlay(hwnd, 25,30, 35,60);
            var moved = doc.Marks.Single();
            Check(moved.Intersects(new EllipseGeometry(new Point(38,60),1,1)) &&
                !moved.Intersects(new EllipseGeometry(new Point(60,60),1,1)) &&
                !moved.Intersects(new EllipseGeometry(new Point(28,30),1,1)), "A moved stroke retains its partially erased gap");
            doc.Clear();
            var custom = Draw(Tool.Custom, new Point(20,20), new Point(60,60), 3);
            custom.CustomOutline = Geometry.Parse("M0,0 L10,0 L10,10");
            doc.Add(custom);
            DragOnOverlay(hwnd, 30,20, 40,32);
            Check(doc.Marks.Single().CustomOutline == custom.CustomOutline &&
                doc.Marks[0].Intersects(new EllipseGeometry(new Point(40,32),1,1)),
                "A placed custom shape can be picked and moved by its visible outline");
            DragOnOverlay(hwnd, 28,68, 38,78);
            Check(doc.Marks.Single().Points[0] == new Point(40,42),
                "Dragging from the highlighted padding outside a single shape's ink moves it");
            var overlap = Draw(Tool.Line, new Point(50,65), new Point(95,65), 2);
            doc.Add(overlap);
            DragOnOverlay(hwnd, 60,65, 65,70);
            Check(doc.Marks[0].Points[0] == new Point(45,47) && doc.Marks[1] == overlap,
                "Starting on other ink inside the highlight still drags the current selection");
            DragOnOverlay(hwnd, 60,65, 60,65);
            DragOnOverlay(hwnd, 60,65, 65,70);
            Check(doc.Marks[0].Points[0] == new Point(45,47) && doc.Marks[1].Points[0] == new Point(55,70),
                "A click without dragging can still select the overlapping drawing");
            VerifyTemporarySelectionMenuHover(studio, hwnd);
            VerifyTextEditing(studio, hwnd);
            VerifySelectionLayerAndDelete(studio, hwnd);
            VerifySelectionMenu(studio, hwnd);
            VerifySelectionGrouping(studio, hwnd);
            VerifySelectionHandles(studio, hwnd);
            VerifyAltShapeAlignment(studio, hwnd);
            VerifyAltShapeCenterAlignment(studio, hwnd);
            VerifySelectionColors(studio, hwnd);
            VerifyIdleFade(studio, hwnd);
            VerifyTemporaryShapeSelection(studio, hwnd);
            doc.Clear(); studio.Run(CommandIds.Cursor);
            Desktop.Place(studio.Rail, railOrigin.X, railOrigin.Y); Pump();
        }
        private static void VerifyAltShapeAlignment(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            doc.Clear();
            var moving = Draw(Tool.Rectangle, new Point(150, 150), new Point(190, 180), 2);
            var target = Draw(Tool.Rectangle, new Point(240, 210), new Point(310, 286), 2);
            doc.Add(moving); doc.Add(target);
            var overlay = studio.Overlay;
            var surface = ((Canvas)overlay.Content).Children[0];
            Func<int> guideCount = () => VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>().Count(
                drawing => drawing.Geometry is LineGeometry && drawing.Pen != null &&
                    drawing.Pen.Brush == ThemeColors.Mint && drawing.Pen.DashStyle == DashStyles.Dash);
            Action begin = delegate {
                Mouse(hwnd, 0x0201, 1, 165, 165);
                Mouse(hwnd, 0x0200, 1, 209, 221);
            };
            Action drop = () => Mouse(hwnd, 0x0202, 0, 209, 221);
            Action<int, int> altKey = (message, flags) => {
                SendMessage(hwnd, message, new IntPtr(0x12), new IntPtr(flags)); Pump();
            };

            begin();
            Check(guideCount() == 0, "Dragging without Alt shows no alignment guides");
            WithModifier(0x12, 0xA4, delegate {
                altKey(0x0104, 0x20380001);
                Check(guideCount() == 2, "Pressing Alt mid-drag shows both guides with the pointer stationary");
            });
            altKey(0x0105, unchecked((int)0xC0380001));
            Check(guideCount() == 0, "Releasing Alt mid-drag clears the guides with the pointer stationary");
            drop();
            Check(doc.Marks[0].VisibleBounds == new Rect(193, 205, 42, 32), "Releasing Alt before dropping restores the free move");
            studio.Run("Undo");

            WithModifier(0x12, 0xA5, delegate { begin(); drop(); });
            Rect snapped = doc.Marks[0].VisibleBounds;
            Check(snapped.Right == target.VisibleBounds.Left && snapped.Top == target.VisibleBounds.Top &&
                snapped.Size == moving.VisibleBounds.Size && guideCount() == 0,
                "Dropping with right Alt commits both edge alignments, preserves size, and clears the guides");
            studio.Run("Undo");
            Check(doc.Marks[0] == moving, "One undo restores an Alt-aligned move");

            bool snapAttachments = studio.Prefs.SnapShapeAttachments;
            studio.Prefs.SnapShapeAttachments = true;
            studio.Run(CommandIds.Select);
            var line = Draw(Tool.Line, new Point(234, 206), new Point(234, 280), 2);
            doc.Add(line);
            WithModifier(0x12, 0xA4, delegate {
                begin();
                Check(guideCount() == 0, "A connector snap takes priority over Alt alignment");
                drop();
            });
            Check(doc.Marks[0].VisibleBounds == new Rect(193, 205, 42, 32) &&
                doc.Marks[2].StartAttachment.Target == moving.AttachmentId,
                "An Alt-drag preserves the existing connector snap and attachment");

            doc.Clear();
            doc.Add(moving); doc.Add(target);
            var follower = Draw(Tool.Line, new Point(150, 150), new Point(110, 100), 2);
            doc.Add(follower, new ShapeAttachments.Anchor(moving, follower.Endpoint(0)));
            studio.Run(CommandIds.Pen);
            WithModifier(0x11, 0xA2, () => WithModifier(0x12, 0xA4, delegate { begin(); drop(); }));
            Check(doc.Marks[0].VisibleBounds == snapped && doc.Marks[2].Endpoint(0) == new Point(198, 210) &&
                doc.Marks[2].Endpoint(1) == follower.Endpoint(1) && doc.Marks[2].StartAttachment.Target == moving.AttachmentId,
                "Alt aligns during temporary Ctrl selection and existing connections follow the aligned shape");

            studio.Prefs.SnapShapeAttachments = snapAttachments;
            studio.Run(CommandIds.Select);
            doc.Clear();
            int next = doc.NextStepNumber;
            doc.SetNextStepNumber(1);
            var first = new Mark { Tool = Tool.NumberSteps, Width = 4, Color = Colors.Green };
            var second = new Mark { Tool = Tool.NumberSteps, Width = 4, Color = Colors.Green };
            first.Move(new Point(150, 150)); doc.Add(first);
            second.Move(new Point(320, 220)); doc.Add(second);
            WithModifier(0x12, 0xA4, delegate {
                Mouse(hwnd, 0x0201, 1, 150, 150);
                Mouse(hwnd, 0x0200, 1, 200, 217);
                Check(guideCount() == 1, "Alt-dragging a Number steps badge shows a guide to another badge");
                Mouse(hwnd, 0x0202, 0, 200, 217);
            });
            Check(doc.Marks[0].VisibleBounds.Top == second.VisibleBounds.Top &&
                doc.Marks[0].StepNumber == 1 && doc.NextStepNumber == 3,
                "Alt aligns badges in a row without changing their numbering");
            studio.Run("Undo");
            Check(doc.Marks[0] == first && doc.NextStepNumber == 3, "Undo restores the badge without restarting the sequence");
            doc.Clear();
            doc.SetNextStepNumber(next);

            var note = new Mark { Tool = Tool.Text, Caption = "Hi", Width = 4, WrapWidth = 100, Color = Colors.Gold };
            note.Move(new Point(100, 150));
            doc.Add(note); doc.Add(target);
            WithModifier(0x12, 0xA4, delegate {
                Mouse(hwnd, 0x0201, 1, 175, 162);
                Mouse(hwnd, 0x0200, 1, 211, 218);
                Check(guideCount() == 2, "Alt-dragging the empty part of a text box shows both rectangle guides");
                Mouse(hwnd, 0x0202, 0, 211, 218);
            });
            var alignedNote = doc.Marks[0];
            Check(alignedNote.VisibleBounds.Right == target.VisibleBounds.Left &&
                alignedNote.VisibleBounds.Top == target.VisibleBounds.Top && alignedNote.Placement == new Matrix(1, 0, 0, 1, 39, 59) &&
                guideCount() == 0, "The full unfilled text box snaps to rectangle edges and keeps its size");
            doc.Clear();
            doc.Add(moving); doc.Add(alignedNote);
            WithModifier(0x12, 0xA5, () => DragOnOverlay(hwnd, 165, 165, 181, 165));
            Rect box = doc.Marks[0].VisibleBounds;
            Check(box.Left + box.Width / 2 == alignedNote.VisibleBounds.Left + note.WrapWidth / 2 &&
                box.Top == moving.VisibleBounds.Top, "A rectangle snaps to the center of the moved text box");
            doc.Clear();
        }
        private static void VerifyAltShapeCenterAlignment(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            var moving = Draw(Tool.Rectangle, new Point(150, 150), new Point(190, 180), 2);
            var centerTarget = Draw(Tool.Rectangle, new Point(260, 220), new Point(322, 274), 2);
            var edgeTarget = Draw(Tool.Rectangle, new Point(265, 310), new Point(325, 340), 2);
            doc.Add(moving); doc.Add(centerTarget); doc.Add(edgeTarget);
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            Func<Point, bool> hasGuidesAt = point => {
                var guides = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>()
                    .Where(drawing => drawing.Pen != null && drawing.Pen.DashStyle == DashStyles.Dash)
                    .Select(drawing => drawing.Geometry).OfType<LineGeometry>().ToArray();
                return guides.Any(line => line.StartPoint.X == point.X && line.EndPoint.X == point.X) &&
                    guides.Any(line => line.StartPoint.Y == point.Y && line.EndPoint.Y == point.Y);
            };
            WithModifier(0x12, 0xA4, delegate {
                Mouse(hwnd, 0x0201, 1, 165, 165);
                Mouse(hwnd, 0x0200, 1, 284, 244);
                Check(hasGuidesAt(new Point(291, 247)), "Alt-drag draws dashed guides through both aligned centers");
                Mouse(hwnd, 0x0202, 0, 284, 244);
            });
            Check(doc.Marks[0].VisibleBounds == new Rect(270, 231, 42, 32),
                "The nearer center wins over an edge and both axes snap on drop");
            studio.Run("Undo");

            // The later edge target and the earlier center target are both 3 px away on X.
            WithModifier(0x12, 0xA4, () => DragOnOverlay(hwnd, 165, 165, 283, 244));
            Rect snapped = doc.Marks[0].VisibleBounds;
            Check(snapped.Left == edgeTarget.VisibleBounds.Left && snapped.Top == 231,
                "An equally close edge wins over the center on one axis while the other axis still centers");
            doc.Clear();

            var mixedTarget = Draw(Tool.Rectangle, new Point(240, 222), new Point(310, 290), 2);
            doc.Add(moving); doc.Add(mixedTarget);
            WithModifier(0x12, 0xA4, delegate {
                Mouse(hwnd, 0x0201, 1, 165, 165);
                Mouse(hwnd, 0x0200, 1, 245, 225);
                Check(hasGuidesAt(new Point(275, 221)), "Alt-drag shows guides for edge-to-center and center-to-edge matches");
                Mouse(hwnd, 0x0202, 0, 245, 225);
            });
            Check(doc.Marks[0].VisibleBounds == new Rect(233, 205, 42, 32),
                "A right edge snaps to a horizontal center coordinate while the vertical center snaps to a top edge");
            doc.Clear();
        }
        private static void VerifyTemporarySelectionMenuHover(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            doc.Clear();
            var back = Draw(Tool.Line, new Point(20, 25), new Point(60, 25), 2);
            var selected = Draw(Tool.Rectangle, new Point(20, 40), new Point(60, 80), 2);
            var front = Draw(Tool.Line, new Point(20, 90), new Point(60, 90), 2);
            foreach (var mark in new[] { back, selected, front }) doc.Add(mark);

            studio.Run(CommandIds.Pen);
            WithModifier(0x11, 0xA2, delegate {
                DragOnOverlay(hwnd, 40, 60, 40, 60);
                var menu = RightClickOverlay(studio, hwnd, 40, 60);
                Check(menu != null && menu.IsOpen, "Ctrl with Pen opens the selection menu");
                VerifyMenuHoverWithCtrl(SelectionAction(menu, "Bring forward"), SelectionAction(menu, "Bring backward"), Key.LeftCtrl);
                Choose(menu, "Bring backward");
                Check(doc.Marks.SequenceEqual(new[] { selected, back, front }), "The temporarily selected shape moves back one layer");
            });
            studio.Run(CommandIds.Select);
        }
        private static void VerifyTemporaryShapeSelection(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            var overlay = studio.Overlay;
            var surface = (FrameworkElement)((Canvas)overlay.Content).Children[0];
            doc.Clear();
            doc.Add(Draw(Tool.Rectangle, new Point(20, 20), new Point(60, 60), 2));
            studio.Run(CommandIds.Pen);
            var pen = FindButton(studio.Rail, "Pen");
            var pointer = FindButton(studio.Rail, "Select shapes");
            Mouse(hwnd, 0x0200, 0, 40, 40);
            WithModifier(0x11, 0xA2, delegate {
                WaitForUi(Timing.AnimationInterval);
                Check(overlay.Cursor == Cursors.Arrow && studio.Tool == Tool.Pen &&
                    pen.Background == ThemeColors.Active && pointer.Background == Brushes.Transparent,
                    "Holding Ctrl shows the selection cursor without changing the active toolbar button");
                int width = studio.Prefs.Width;
                Wheel(hwnd, 120);
                Check(studio.Prefs.Width == width, "The wheel leaves pen size unchanged during temporary selection");
                DragOnOverlay(hwnd, 40, 40, 50, 65);
                Check(doc.Marks.Single().Points[0] == new Point(30, 45), "Ctrl-drag with Pen moves existing ink");
                var menu = RightClickOverlay(studio, hwnd, 50, 65);
                Check(menu.IsOpen && SelectionAction(menu, "Copy") != null, "Temporary selection opens the shape context menu");
                menu.IsOpen = false;
            });
            WaitForUi(Timing.AnimationInterval);
            Check(overlay.Cursor == Cursors.Cross && surface.ContextMenu == null,
                "Releasing Ctrl restores the drawing cursor and dismisses the selection tools");
            DragOnOverlay(hwnd, 100, 80, 140, 80);
            Check(doc.Marks.Count == 2 && doc.Marks[1].Tool == Tool.Pen, "The next drag draws with Pen after releasing Ctrl");

            studio.Run(CommandIds.Line);
            WithModifier(0x11, 0xA3, delegate {
                Mouse(hwnd, 0x0200, 0, 50, 65);
                Mouse(hwnd, 0x0201, 1, 50, 65);
                Mouse(hwnd, 0x0200, 1, 70, 65);
            });
            Mouse(hwnd, 0x0202, 0, 70, 65);
            Check(doc.Marks.Count == 2 && doc.Marks[0].Points[0] == new Point(50, 45) && overlay.Cursor == Cursors.Cross,
                "Releasing right Ctrl during a move finishes the drag and restores the shape tool");
            Mouse(hwnd, 0x0200, 0, 110, 120);
            Mouse(hwnd, 0x0201, 1, 110, 120);
            WithModifier(0x11, 0xA2, delegate {
                Mouse(hwnd, 0x0200, 1, 140, 150);
                Mouse(hwnd, 0x0202, 0, 140, 150);
                Check(doc.Marks.Count == 3 && doc.Marks[2].Tool == Tool.Line && overlay.Cursor == Cursors.Arrow,
                    "Holding Ctrl during a shape drag switches to selection after the shape is finished");
            });
        }
        private static void VerifySelectionColors(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            string originalColor = studio.Prefs.Color;
            doc.Clear();
            var rectangle = Draw(Tool.Rectangle, new Point(20,20), new Point(50,50), 2);
            var ellipse = Draw(Tool.Ellipse, new Point(60,20), new Point(90,50), 2);
            var line = Draw(Tool.Line, new Point(120,20), new Point(150,50), 2);
            doc.Add(rectangle); doc.Add(ellipse); doc.Add(line);

            DragOnOverlay(hwnd, 35,35, 35,35);
            Click(FindButton(studio.Rail, "Quick color 1"));
            Check(doc.Marks[0].Color == Theme.ColorOf(ToolPresets.Quick[0]) && doc.Marks[1] == ellipse && doc.Marks[2] == line,
                "A quick color recolors the single selected shape");

            DragOnOverlay(hwnd, 100,85, 10,10);
            Click(FindButton(studio.Rail, "Ink colors"));
            Click(PopupButton("#E28223"));
            var orange = Theme.ColorOf("#E28223");
            Check(doc.Marks[0].Color == orange && doc.Marks[1].Color == orange && doc.Marks[2] == line,
                "A palette swatch recolors every shape in the marquee selection");

            Click(FindButton(studio.Rail, "Quick color 2"));
            var yellow = Theme.ColorOf(ToolPresets.Quick[1]);
            Check(doc.Marks[0].Color == yellow && doc.Marks[1].Color == yellow && doc.Marks[2] == line,
                "Recoloring keeps the group selected for another color choice");
            Click(FindButton(studio.Rail, "Quick color 2"));
            studio.Run(CommandIds.Undo);
            Check(doc.Marks[0].Color == orange && doc.Marks[1].Color == orange && doc.Marks[2] == line,
                "One undo restores both colors even after reselecting the same color");
            studio.Run(CommandIds.Redo);
            Check(doc.Marks[0].Color == yellow && doc.Marks[1].Color == yellow && doc.Marks[2] == line,
                "Redo reapplies the group color without changing its stacking order");

            doc.Clear();
            studio.SetColor(originalColor);
        }
        private static void VerifyCustomColorPreview(Studio studio, IntPtr hwnd)
        {
            string originalColor = studio.Prefs.Color;
            var originalInk = studio.InkColor;
            studio.Run(CommandIds.Clear);
            studio.Run(CommandIds.Select);
            var doc = studio.Document;
            var rectangle = Draw(Tool.Rectangle, new Point(20,20), new Point(50,50), 2).WithColor(Colors.Gold);
            var ellipse = Draw(Tool.Ellipse, new Point(60,20), new Point(90,50), 2).WithColor(Colors.Gold);
            ellipse.UseShapeFill(true);
            var line = Draw(Tool.Line, new Point(120,20), new Point(150,50), 2);
            doc.Add(rectangle); doc.Add(ellipse); doc.Add(line);

            DragOnOverlay(hwnd, 100,85, 10,10);
            var beforeCustom = doc.Marks.ToArray();
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            var previewColor = Theme.ColorOf("#805876C9");
            foreach (bool cancel in new[] { true, false }) {
                Click(FindButton(studio.Rail, UiText.InkColors));
                Exception failure = null;
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                    try {
                        var root = (Border)picker.Content;
                        var hex = (TextBox)root.FindName("Hex");
                        hex.Text = "#5876C980";
                        WaitForUi(TimeSpan.FromMilliseconds(100));
                        var drawings = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>().ToArray();
                        Check(drawings.Count(drawing => drawing.Pen != null && BrushColor(drawing.Pen.Brush) == previewColor) == 2 &&
                            drawings.Any(drawing => BrushColor(drawing.Brush) == previewColor) &&
                            drawings.Any(drawing => drawing.Pen != null && BrushColor(drawing.Pen.Brush) == Colors.Red) &&
                            doc.Marks.SequenceEqual(beforeCustom) && studio.InkColor == originalInk,
                            "Custom color previews all selected outlines and existing fills, leaving the document and ink color intact");
                        if (!cancel) hex.Text = "#445566A0";
                        Click(FindButton(picker, cancel ? "Cancel" : "Apply"));
                    } catch (Exception e) { failure = e; picker.Close(); }
                }), DispatcherPriority.ApplicationIdle);
                Click(PopupButton(UiText.CustomColor));
                if (failure != null) throw new InvalidOperationException("Selected custom color picker check failed", failure);
                if (cancel) {
                    Check(doc.Marks.SequenceEqual(beforeCustom) && studio.InkColor == originalInk &&
                        VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>()
                            .Count(drawing => drawing.Pen != null && BrushColor(drawing.Pen.Brush) == Colors.Gold) == 2,
                        "Cancel restores the canvas and leaves the selected marks and current ink color intact");
                }
            }
            var appliedColor = Theme.ColorOf("#A0445566");
            Check(doc.Marks[0].Color == appliedColor && !doc.Marks[0].FillColor.HasValue &&
                doc.Marks[1].Color == appliedColor && doc.Marks[1].FillColor == appliedColor && doc.Marks[2] == line,
                "Apply commits the latest picker color without waiting for another preview frame");
            studio.Run(CommandIds.Undo);
            Check(doc.Marks.SequenceEqual(beforeCustom), "One Undo restores the full selection before the color preview");

            doc.Clear();
            studio.SetColor(originalColor);
        }
        private static void VerifySelectionMenuDpi(Studio studio, IntPtr hwnd)
        {
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            var windowOrigin = studio.Overlay.PointToScreen(new Point());
            foreach (var screen in Forms.Screen.AllScreens) {
                var area = screen.WorkingArea;
                var click = new Point(area.Left + area.Width / 3, area.Top + area.Height / 3);
                Point center = surface.PointFromScreen(click);
                studio.Document.Add(Draw(Tool.Rectangle, center - new Vector(30, 25), center + new Vector(30, 25), 3));
                Vector client = click - windowOrigin;
                int x = (int)Math.Round(client.X), y = (int)Math.Round(client.Y);
                DragOnOverlay(hwnd, x, y, x, y);
                var menu = RightClickOverlay(studio, hwnd, x, y);
                double scale = Desktop.MonitorScale(click);
                Check(menu.IsOpen && (menu.PlacementTarget.PointToScreen(new Point()) - click).Length <= 2,
                    "The selection menu anchors at the click on " + screen.DeviceName);
                Point menuPosition = menu.PointToScreen(new Point());
                double menuScale = (menu.PointToScreen(new Point(0, 100)) - menuPosition).Length / 100;
                Check(screen.Bounds.Contains((int)menuPosition.X, (int)menuPosition.Y) && Math.Abs(menuScale - scale) < .01,
                    "The selection menu uses " + scale * 100 + "% scaling on " + screen.DeviceName);
                menu.IsOpen = false;
                studio.Run("Clear");
            }
        }
        private static void VerifyTransparentSelection()
        {
            var doc = new InkDocument();
            var selection = new InkSelection(doc);
            var center = new Point(100, 100);
            var circle = Draw(Tool.Ellipse, new Point(75, 75), new Point(125, 125), 4).WithFillColor(Colors.Blue);
            var box = Draw(Tool.Rectangle, new Point(20, 20), new Point(180, 180), 4);
            doc.Add(circle); doc.Add(box);
            Check(selection.HitAt(center) == circle && selection.HitAt(new Point(40, 40)) == box,
                "An unfilled rectangle lets clicks reach the circle but stays selectable in empty space");

            var outer = Draw(Tool.Rectangle, new Point(10, 10), new Point(190, 190), 4).WithFillColor(Colors.Transparent);
            doc.Add(outer);
            Check(selection.HitAt(center) == circle && selection.HitAt(new Point(40, 40)) == outer,
                "Clicks pass through multiple empty and zero-alpha fills to the first ink");
            Check(selection.HitAt(new Point(10, 100)) == outer && selection.HitAt(new Point(20, 100)) == box,
                "Each outline remains selectable through transparent interiors");
            selection.SelectMark(outer);
            selection.Fill(selection.FillTargets(), Color.FromArgb(1, 0, 0, 255));
            Check(selection.HitAt(center) == doc.Marks.Last(), "Even the smallest nonzero fill alpha blocks clicks");
            selection.Fill(selection.FillTargets(), Colors.Transparent);
            selection.Begin(center);
            selection.Complete(new Point(110, 100), false, false, 0);
            Check(doc.Marks.Last().Points[0] == new Point(20, 10) && doc.Marks[0] == circle,
                "Dragging over the circle moves the selected transparent rectangle");
            selection.Begin(center);
            selection.Complete(center, false, false, 0);
            Check(selection.LayerLabel == "Layer 1 of 3" && doc.Marks[0] == circle,
                "A click switches to the circle without reordering the layers");
        }
        private static void VerifySelectionTolerance(Studio studio, IntPtr hwnd)
        {
            foreach (var kind in new[] { Tool.Line, Tool.Arrow, Tool.Custom }) {
                studio.Run("Clear");
                var mark = Draw(kind, new Point(30, 40), new Point(110, 80), 3);
                if (kind == Tool.Custom) mark.CustomOutline = Geometry.Parse("M 0,0 L 80,40");
                // At the middle of the 2:1 shaft, these clicks are about 5.7 and 6.5 px from its visible edge.
                studio.Document.Add(mark);
                DragOnOverlay(hwnd, 70, 69, 70, 69);
                Check(!RightClickOverlay(studio, hwnd, 70, 60).IsOpen, kind + " stays unselected beyond six pixels from the stroke");
                DragOnOverlay(hwnd, 70, 68, 70, 68);
                var menu = RightClickOverlay(studio, hwnd, 70, 60);
                Check(menu.IsOpen, kind + " can be selected within six pixels of the stroke");
                menu.IsOpen = false;
            }
            studio.Run("Clear");
        }
        private static void VerifySelectionHandles(Studio studio, IntPtr hwnd)
        {
            studio.Run("Clear");
            var doc = studio.Document;
            var rectangle = Draw(Tool.Rectangle, new Point(200, 200), new Point(260, 240), 4);
            doc.Add(rectangle);
            doc.Add(Draw(Tool.Line, new Point(280, 220), new Point(320, 220), 4));
            doc.Erase(new Point(300, 215), new Point(300, 225), 4, true); doc.EndErase();
            var line = doc.Marks[1];
            Action selectGroup = delegate { DragOnOverlay(hwnd, 170, 180, 340, 270); };
            selectGroup();
            // The ink spans (198,198)..(322,242), with its pivot at (260,220).
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            var drawing = (DrawingGroup)VisualTreeHelper.GetDrawing(surface).Children.Last();
            Check(drawing.Children.OfType<GeometryDrawing>().Count(d => d.Geometry is EllipseGeometry) == 9,
                "A group selection draws eight resize handles and a rotation control");
            var samples = new[] { new Point(191,191), new Point(260,191), new Point(329,191), new Point(329,220),
                new Point(329,249), new Point(260,249), new Point(191,249), new Point(191,220), new Point(260,164) };
            var cursors = new[] { Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE,
                Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE, Cursors.Hand };
            for (int i = 0; i < samples.Length; i++) {
                Mouse(hwnd, 0x0200, 0, (int)samples[i].X, (int)samples[i].Y);
                Check(studio.Overlay.Cursor == cursors[i], "Selection control uses the matching cursor at " + samples[i]);
            }
            DragOnOverlay(hwnd, 329, 220, 391, 243);
            var resized = doc.Marks.ToArray();
            var bounds = Rect.Union(resized[0].VisibleBounds, resized[1].VisibleBounds);
            Check(bounds == new Rect(198, 198, 186, 44), "An edge handle stretches the whole group from the opposite edge on one axis");
            studio.Run("Undo"); Check(doc.Marks.SequenceEqual(new[] { rectangle, line }), "One undo restores both resized drawings");
            studio.Run("Redo"); Check(doc.Marks.SequenceEqual(resized), "Redo restores the resized group");
            studio.Run("Undo"); selectGroup();
            Mouse(hwnd, 0x0201, 1, 329, 249); Mouse(hwnd, 0x0200, 1, 391, 249);
            Func<Rect> previewBox = delegate {
                var group = (DrawingGroup)VisualTreeHelper.GetDrawing(surface).Children.Last();
                return ((GeometryDrawing)group.Children[0]).Geometry.Bounds;
            };
            var source = PresentationSource.FromVisual(studio.Overlay);
            Rect free = previewBox();
            WithShift(delegate {
                studio.Overlay.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.LeftShift)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent }); Pump();
                Rect proportional = previewBox();
                Check(proportional.Height > free.Height && proportional.Width < free.Width,
                    "Pressing Shift updates the resize preview while the pointer is stationary");
            });
            studio.Overlay.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.LeftShift)
                { RoutedEvent = Keyboard.PreviewKeyUpEvent }); Pump();
            Check(previewBox() == free, "Releasing Shift restores free resizing in the same drag");
            WithShift(delegate { Mouse(hwnd, 0x0202, 4, 391, 249); });
            bounds = Rect.Union(doc.Marks[0].VisibleBounds, doc.Marks[1].VisibleBounds);
            Check(bounds.Width > 124 && (bounds.TopLeft - new Point(198, 198)).Length < .01 &&
                Math.Abs(bounds.Width / bounds.Height - 124.0 / 44) < .001, "Shift during a corner drag preserves proportions and fixes the opposite corner");
            studio.Run("Undo"); selectGroup();
            DragOnOverlay(hwnd, 260, 164, 316, 220);
            var rotated = doc.Marks.ToArray();
            var gap = new EllipseGeometry(new Point(260, 260), 1, 1);
            var ink = new EllipseGeometry(new Point(260, 245), 1, 1);
            Check((rotated[0].Points[0] - new Point(280, 160)).Length < .01 && (rotated[1].Points[0] - new Point(260, 240)).Length < .01 &&
                rotated[1].Intersects(ink) && !rotated[1].Intersects(gap), "Rotating a group about its center carries the partial erasure with the ink");
            var interior = new Point(258, 175);
            Check(rotated[0].HitTest(interior, new EllipseGeometry(interior, 2, 2)) != SelectionHit.None,
                "The interior of a rotated rectangle stays selectable");
            DragOnOverlay(hwnd, 260, 289, 260, 320);
            bounds = Rect.Union(doc.Marks[0].VisibleBounds, doc.Marks[1].VisibleBounds);
            Check(Math.Abs(bounds.Width - 44) < .01 && Math.Abs(bounds.Height - 155) < .01,
                "After rotation the same edge handle resizes along the group's rotated axis");
            studio.Run("Undo");
            doc.Erase(ink.Center, ink.Center, 2, true); doc.EndErase();
            Check(!doc.Marks[1].Intersects(ink) && !doc.Marks[1].Intersects(gap), "The partial eraser cuts transformed ink at its screen location");
            studio.Run("Undo"); studio.Run("Undo"); selectGroup();
            WithShift(delegate { DragOnOverlay(hwnd, 260, 164, 293, 180); });
            Check(Math.Abs(doc.Marks[0].Angle - 45) < .01 && Math.Abs(doc.Marks[1].Angle - 45) < .01,
                "Shift snaps rotation to the nearest 15 degrees");
            Choose(RightClickOverlay(studio, hwnd, 260, 220), "Duplicate");
            Check(doc.Marks.Count == 4 && Math.Abs(doc.Marks[2].Angle - 45) < .01 &&
                (doc.Marks[3].Points[0] - doc.Marks[1].Points[0] - InkSettings.DuplicateOffset).Length < .01,
                "Duplicating a rotated group preserves its orientation and spacing");
        }
        private static ContextMenu RightClickOverlay(Studio studio, IntPtr hwnd, int x, int y)
        {
            Mouse(hwnd, 0x0200, 0, x, y); Mouse(hwnd, 0x0204, 2, x, y); Mouse(hwnd, 0x0205, 0, x, y);
            return ((FrameworkElement)((Canvas)studio.Overlay.Content).Children[0]).ContextMenu;
        }
        private static void Choose(ContextMenu menu, string label)
        {
            Check(menu != null && menu.IsOpen, "The selection menu is open for " + label);
            var item = SelectionAction(menu, label);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.IsOpen = false; Pump();
        }
        private static MenuItem SelectionAction(ContextMenu menu, string label)
        {
            return menu.Items.OfType<MenuItem>().Single(i => (string)i.Header == label);
        }
        private static string[] SelectionActions(ContextMenu menu)
        {
            return menu.Items.Cast<object>().Skip(1).Select(item => item is Separator ? "|" : (string)((MenuItem)item).Header).ToArray();
        }
        private static void VerifyMenuHoverWithCtrl(MenuItem from, MenuItem to, Key key)
        {
            HoverEvent(from, WpfMouse.MouseEnterEvent);
            Check(from.IsHighlighted, from.Header + " highlights on initial hover");
            // Keep the Ctrl keydown and pointer transition in the same dispatcher turn.
            var ctrl = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(from), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            from.RaiseEvent(ctrl);
            if (!ctrl.Handled) {
                ctrl.RoutedEvent = Keyboard.KeyDownEvent;
                from.RaiseEvent(ctrl);
            }
            HoverEvent(from, WpfMouse.MouseLeaveEvent);
            HoverEvent(to, WpfMouse.MouseEnterEvent);
            Check(to.IsHighlighted && (from == to || !from.IsHighlighted), to.Header + " highlights on hover after Ctrl keydown");
        }
        private static void VerifyTextEditing(Studio studio, IntPtr hwnd)
        {
            studio.Run("Clear");
            var doc = studio.Document;
            var back = Draw(Tool.Line, new Point(25, 220), new Point(95, 220), 3);
            var front = Draw(Tool.Rectangle, new Point(25, 255), new Point(95, 290), 3);
            var note = new Mark { Tool = Tool.Text, Caption = "Live note", Color = Colors.Gold, Width = 7 };
            note.Move(new Point(90, 45));
            var transform = Matrix.Identity;
            transform.Scale(1.4, .8); transform.Rotate(22); transform.Translate(150, 40);
            note = note.Transformed(transform);
            doc.Add(back); doc.Add(note); doc.Add(front);
            Rect bounds = note.VisibleBounds;
            DragOnOverlay(hwnd, (int)bounds.Left - 16, (int)bounds.Top - 16, (int)bounds.Right + 16, (int)bounds.Bottom + 16);
            var center = bounds.TopLeft + new Vector(bounds.Width / 2, bounds.Height / 2);
            var textMenu = RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y);
            Check(textMenu.Items[textMenu.Items.Count - 3] == SelectionAction(textMenu, "Edit text") &&
                textMenu.Items[textMenu.Items.Count - 2] is Separator &&
                textMenu.Items[textMenu.Items.Count - 1] == SelectionAction(textMenu, "Delete"),
                "Edit text and the final Delete command have separate sections");
            Choose(textMenu, "Edit text");
            var editor = Keyboard.FocusedElement as AnnotationBox;
            var layer = (Canvas)studio.Overlay.Content;
            var inset = new Point(EditorLayout.TextInset, EditorLayout.TextInset);
            var position = editor == null ? null : editor.TransformToAncestor(layer);
            Check(editor != null && editor.Text == note.Caption && editor.FontSize == Mark.FontSize(note.Width) &&
                editor.Typing.Foreground == note.Color &&
                (position.Transform(inset) - note.Points[0]).Length < .01 &&
                (position.Transform(inset + new Vector(10, 0)) - position.Transform(inset) - transform.Transform(new Vector(10, 0))).Length < .01 &&
                (position.Transform(inset + new Vector(0, 10)) - position.Transform(inset) - transform.Transform(new Vector(0, 10))).Length < .01,
                "Edit text matches the original anchor, color, font size, rotation, and scale");

            editor.Text = "Draft";
            editor.CaretIndex = 0;
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x41, 0x001E0001));
            Check(editor.SelectedText == "Draft", "Ctrl+A selects the text while editing a text annotation");
            editor.Select(0, 0);
            PressDelete(hwnd);
            Check(editor.Text == "raft" && doc.Marks[1] == note, "Delete in the text editor edits characters");
            var other = new Window { Width = 150, Height = 80, ShowInTaskbar = false };
            other.Show();
            try {
                other.Activate(); Pump();
                Check(layer.Children.Contains(editor) && doc.Marks[1] == note,
                    "Switching windows leaves the text draft open");
            } finally { other.Close(); }
            studio.Overlay.Activate(); editor.Focus();
            editor.Text = "A longer note";
            editor.CaretIndex = editor.Text.Length;
            WithShift(() => PressKey(hwnd, 0x0D, 0x001C0001));
            Check(layer.Children.Contains(editor) && editor.Text.Contains("\n"), "Shift+Enter inserts a line break without saving");
            editor.AppendText("Second line");
            editor.Select(2, 6);
            Click(FindButton(studio.Overlay, "Bold (Ctrl+B)"));
            var formatted = editor.Value;
            PressKey(hwnd, 0x0D, 0x001C0001);
            var edited = doc.Marks[1];
            Check(!layer.Children.Contains(editor) && edited != note && edited.Color == note.Color && edited.Width == note.Width &&
                edited.Placement == note.Placement && edited.Points[0] == note.Points[0] &&
                edited.Caption.Replace("\r", "") == "A longer note\nSecond line" && doc.Marks.SequenceEqual(new[] { back, edited, front }),
                "Enter saves edited text in its original layer with the same styling and transform");
            studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(new[] { back, note, front }), "One Undo restores the original text and layer");
            studio.Run("Redo");
            Check(doc.Marks.SequenceEqual(new[] { back, edited, front }), "Redo restores the edited annotation");

            Point ink = PointOnText(edited);
            DragOnOverlay(hwnd, (int)ink.X, (int)ink.Y, (int)ink.X, (int)ink.Y);
            Mouse(hwnd, 0x0203, 1, (int)ink.X, (int)ink.Y);
            Mouse(hwnd, 0x0202, 0, (int)ink.X, (int)ink.Y);
            editor = Keyboard.FocusedElement as AnnotationBox;
            Check(editor != null && editor.Text == edited.Caption, "Double-clicking a text annotation opens it for editing");
            Check(editor.Value.Same(formatted) && editor.Value.At(3).Style.Bold && !editor.Value.At(9).Style.Bold &&
                edited.Placement == note.Placement, "Reopening scaled and rotated text retains formatting across document undo and redo");
            editor.Text = "Discard";
            PressKey(hwnd, 0x1B, 0x00010001);
            Check(!layer.Children.Contains(editor) && doc.Marks[1] == edited, "Escape cancels the text edit");

            center = edited.VisibleBounds.TopLeft + new Vector(edited.VisibleBounds.Width / 2, edited.VisibleBounds.Height / 2);
            Choose(RightClickOverlay(studio, hwnd, (int)center.X, (int)center.Y), "Edit text");
            ((AnnotationBox)Keyboard.FocusedElement).Text = "Click to save";
            DragOnOverlay(hwnd, 55, 275, 55, 275);
            var menu = RightClickOverlay(studio, hwnd, 55, 275);
            Check(doc.Marks[1].Caption == "Click to save" && menu.IsOpen &&
                menu.Items.OfType<MenuItem>().All(i => (string)i.Header != "Edit text"),
                "Clicking another shape saves the draft and selects that shape");
            menu.IsOpen = false;
        }
        private static Point PointOnText(Mark mark)
        {
            Rect box = mark.VisibleBounds;
            for (int y = (int)Math.Ceiling(box.Top); y < box.Bottom; y++)
                for (int x = (int)Math.Ceiling(box.Left); x < box.Right; x++) {
                    var hit = new Point(x, y);
                    if (mark.Intersects(new EllipseGeometry(hit, .5, .5))) return hit;
                }
            throw new InvalidOperationException("Expected visible text ink");
        }
        private static void VerifySelectAllShortcut(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            doc.Clear();
            var line = Draw(Tool.Line, new Point(20, 50), new Point(60, 50), 3);
            var stroke = Draw(Tool.Pen, new Point(120, 90), new Point(165, 100), 3);
            doc.Add(line); doc.Add(stroke);
            Action<IntPtr> selectAll = window => WithModifier(0x11, 0xA2, () => PressKey(window, 0x41, 0x001E0001));

            DragOnOverlay(hwnd, 40, 50, 40, 50);
            selectAll(hwnd);
            PressDelete(hwnd);
            Check(doc.Marks.Count == 0, "Ctrl+A selects all drawings from the canvas with Select shapes active");
            studio.Run(CommandIds.Undo);
            Check(doc.Marks.SequenceEqual(new[] { line, stroke }), "Undo restores the drawings after deleting the selection");

            studio.Run(CommandIds.Pen);
            WithModifier(0x11, 0xA2, delegate {
                WaitForUi(Timing.AnimationInterval);
                DragOnOverlay(hwnd, 40, 50, 40, 50);
                PressKey(hwnd, 0x41, 0x001E0001);
                var temporaryMenu = RightClickOverlay(studio, hwnd, 40, 50);
                Check(temporaryMenu.IsOpen && temporaryMenu.Items[0] == SelectionAction(temporaryMenu, "Layer 1 of 2"),
                    "Ctrl+A does not select all drawings in temporary selection mode");
                temporaryMenu.IsOpen = false;
            });
            studio.Run(CommandIds.Select);
            studio.Rail.Activate();
            FindButton(studio.Rail, CommandIds.Undo).Focus();
            selectAll(new WindowInteropHelper(studio.Rail).Handle);
            var menu = RightClickOverlay(studio, hwnd, 40, 50);
            Check(menu.Items[0] == SelectionAction(menu, "2 layers selected"), "Ctrl+A also selects all drawings from the toolbar");
            Choose(menu, CommandIds.Delete);
            selectAll(hwnd);
            Check(doc.Marks.Count == 0, "Ctrl+A handles an empty canvas");
        }
        private static void VerifySelectionLayerAndDelete(Studio studio, IntPtr hwnd)
        {
            studio.Run("Clear");
            var doc = studio.Document;
            var back = Draw(Tool.Line, new Point(10, 35), new Point(95, 35), 3);
            var first = Draw(Tool.Rectangle, new Point(40, 25), new Point(80, 45), 3);
            var middle = Draw(Tool.Line, new Point(10, 55), new Point(95, 55), 3);
            var second = Draw(Tool.Rectangle, new Point(40, 65), new Point(80, 85), 3);
            var front = Draw(Tool.Line, new Point(10, 75), new Point(95, 75), 3);
            var original = new[] { back, first, middle, second, front };
            foreach (var mark in original) doc.Add(mark);

            DragOnOverlay(hwnd, 60, 28, 60, 28);
            var menu = RightClickOverlay(studio, hwnd, 60, 28);
            var layer = SelectionAction(menu, "Layer 2 of 5");
            Check(menu.Items[0] == layer && ((Separator)menu.Items[1]).ActualHeight > 0 && !layer.IsEnabled &&
                layer.FontSize < menu.FontSize && layer.Foreground == ThemeColors.Muted,
                "A small muted layer label and a divider appear above the selection commands");
            Choose(menu, "Bring backward");
            Check(doc.Marks.SequenceEqual(new[] { first, back, middle, second, front }),
                "Bring backward moves the selected shape one layer");
            menu = RightClickOverlay(studio, hwnd, 60, 28);
            Check(menu.Items[0] == SelectionAction(menu, "Layer 1 of 5"), "The layer label updates after reordering");
            Check(!SelectionAction(menu, "Bring backward").IsEnabled && SelectionAction(menu, "Bring forward").IsEnabled,
                "The backmost selection can only move forward");
            menu.IsOpen = false;
            studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(original), "Undo restores the drawing order");
            studio.Run("Redo");
            Check(doc.Marks[0] == first, "Redo restores the reordered layers");
            Choose(RightClickOverlay(studio, hwnd, 60, 28), "Bring forward");
            Check(doc.Marks.SequenceEqual(original), "Bring forward moves the same selection one layer");

            DragOnOverlay(hwnd, 25, 10, 90, 95);
            menu = RightClickOverlay(studio, hwnd, 60, 55);
            Check(menu.Items[0] == SelectionAction(menu, "2 layers selected"), "A group shows its selected layer count");
            Choose(menu, "Bring forward");
            var reordered = new[] { back, middle, first, front, second };
            Check(doc.Marks.SequenceEqual(reordered), "Reordering a group preserves the order of selected drawings");
            Choose(RightClickOverlay(studio, hwnd, 60, 55), "Delete");
            Check(doc.Marks.SequenceEqual(new[] { back, middle, front }) && !RightClickOverlay(studio, hwnd, 60, 55).IsOpen,
                "Delete removes the selected group and clears its selection");
            studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(reordered), "Undo restores all deleted drawings on their original layers");
            studio.Run("Redo");
            Check(doc.Marks.SequenceEqual(new[] { back, middle, front }), "Redo deletes the group again");

            studio.Run("Undo");
            DragOnOverlay(hwnd, 25, 10, 90, 95);
            var field = new TextBox { Text = "ab" };
            var other = new Window { Content = field, Width = 150, Height = 80, ShowInTaskbar = false };
            other.Show();
            try {
                other.Activate(); field.Focus(); field.CaretIndex = 0; Pump();
                PressDelete(new WindowInteropHelper(other).Handle);
                Check(field.Text == "b" && doc.Marks.SequenceEqual(reordered),
                    "Delete edits the focused text field while the overlay has a selection");
            } finally { other.Close(); }
            DragOnOverlay(hwnd, 25, 10, 90, 95);
            Check(studio.Overlay.IsKeyboardFocusWithin, "Selecting on the overlay gives it keyboard focus");
            PressDelete(hwnd);
            Check(doc.Marks.SequenceEqual(new[] { back, middle, front }), "The Delete key removes the selected drawings");
            PressDelete(hwnd);
            studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(reordered), "Delete with no selection leaves the keyboard deletion as one undo step");
        }
        private static void PressDelete(IntPtr hwnd)
        {
            PressKey(hwnd, 0x2E, 0x01530001);
        }
        private static void PressKey(IntPtr hwnd, int key, int scanCode)
        {
            SendMessage(hwnd, 0x0100, new IntPtr(key), new IntPtr(scanCode));
            SendMessage(hwnd, 0x0101, new IntPtr(key), new IntPtr(scanCode | unchecked((int)0xC0000000)));
            Pump();
        }
        private static void VerifySelectionMenu(Studio studio, IntPtr hwnd)
        {
            var doc = studio.Document;
            studio.Run("Clear");
            var line = Draw(Tool.Line, new Point(20, 30), new Point(80, 30), 8);
            doc.Add(line);
            doc.Erase(new Point(50, 20), new Point(50, 40), 5, true); doc.EndErase();
            var original = doc.Marks.Single();
            var ellipse = Draw(Tool.Ellipse, new Point(25, 60), new Point(65, 80), 3);
            ellipse.CompletedAt = studio.Now; ellipse.Lifetime = 20; doc.Add(ellipse);
            Rect bounds = Rect.Union(original.VisibleBounds, ellipse.VisibleBounds);
            Check(!RightClickOverlay(studio, hwnd, 50, 45).IsOpen, "Empty selection and clipboard leave the canvas menu closed");
            DragOnOverlay(hwnd, 5, 5, 95, 90);
            var menu = RightClickOverlay(studio, hwnd, 50, 45);
            Check(menu.IsOpen && SelectionAction(menu, "Copy").IsEnabled && SelectionAction(menu, "Duplicate").IsEnabled &&
                !SelectionAction(menu, "Bring forward").IsEnabled && !SelectionAction(menu, "Bring backward").IsEnabled &&
                SelectionAction(menu, "Delete").IsEnabled, "A full-board selection offers Copy, Duplicate, and Delete with reordering disabled");
            Choose(menu, "Copy");
            Check(doc.Marks.SequenceEqual(new[] { original, ellipse }), "Copy leaves the drawings in place");
            Choose(RightClickOverlay(studio, hwnd, 50, 45), "Duplicate");
            Check(doc.Marks.Count == 4 && doc.Marks[2].Points[0] == new Point(28, 38) &&
                doc.Marks[3].Points[0] == new Point(33, 68), "Duplicate offsets the whole selection in stacking order");
            Choose(RightClickOverlay(studio, hwnd, 58, 53), "Duplicate");
            Check(doc.Marks.Count == 6 && doc.Marks[4].Points[0] == new Point(36, 46), "Duplicate selects the new group");
            studio.Run("Undo"); studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(new[] { original, ellipse }), "Each duplicate is a single undo step");
            studio.Run("Clear"); studio.Run("Pen");
            Check(RightClickOverlay(studio, hwnd, 100, 100) == null, "Drawing tools have no selection menu");
            studio.Run("Select");
            menu = RightClickOverlay(studio, hwnd, 100, 100);
            Check(menu.Items.Count == 1, "An empty destination offers Paste alone");
            Choose(menu, "Paste");
            Vector delta = new Point(100, 100) - bounds.TopLeft;
            var pasted = doc.Marks.ToArray();
            Check(pasted.Length == 2 && pasted[0].Points[0] == original.Points[0] + delta &&
                pasted[1].Points[0] == ellipse.Points[0] + delta && pasted[1].Lifetime == ellipse.Lifetime &&
                pasted[1].CompletedAt > ellipse.CompletedAt, "Paste anchors the copied group at the click and restarts its fade timer");
            Check(pasted[0].Intersects(new EllipseGeometry(new Point(28, 30) + delta, 1, 1)) &&
                !pasted[0].Intersects(new EllipseGeometry(new Point(50, 30) + delta, 1, 1)), "Paste preserves partially erased ink");
            studio.Run("Undo"); Check(doc.Marks.Count == 0, "Undo removes the entire paste");
            studio.Run("Redo"); Check(doc.Marks.SequenceEqual(pasted), "Redo restores the entire paste");
            Choose(RightClickOverlay(studio, hwnd, 200, 200), "Paste");
            Check(doc.Marks.Count == 4 && doc.Marks[2].Points[0] == pasted[0].Points[0] + new Vector(100, 100),
                "The copied group can be pasted again at a new location");
            studio.Run("Clear");
            var text = new Mark { Tool = Tool.Text, Caption = "Paste", Width = 4, Color = Colors.Red };
            text.Move(new Point(40, 40)); doc.Add(text);
            DragOnOverlay(hwnd, 20, 20, 145, 95);
            menu = RightClickOverlay(studio, hwnd, 65, 55);
            Check(menu.IsOpen && SelectionActions(menu).SequenceEqual(new[] { "|", "Copy", "Duplicate", "Paste", "|", "Bring forward",
                "Bring backward", "|", "Edit text", "|", "Delete" }), "Paste appears with the other clipboard commands");
            menu.IsOpen = false;
        }
        private static void VerifySelectionGrouping(Studio studio, IntPtr hwnd)
        {
            studio.Run("Clear");
            var doc = studio.Document;
            var first = Draw(Tool.Rectangle, new Point(30, 40), new Point(70, 70), 2);
            var outside = Draw(Tool.Rectangle, new Point(235, 40), new Point(275, 70), 2);
            var second = Draw(Tool.Ellipse, new Point(130, 40), new Point(170, 70), 2);
            foreach (var mark in new[] { first, outside, second }) doc.Add(mark);

            DragOnOverlay(hwnd, 50, 55, 50, 55);
            var menu = RightClickOverlay(studio, hwnd, 50, 55);
            Check(menu.IsOpen && !menu.Items.OfType<MenuItem>().Any(item => (string)item.Header == "Group" ||
                (string)item.Header == "Ungroup"), "One ungrouped drawing has no grouping command");
            menu.IsOpen = false;
            DragOnOverlay(hwnd, 10, 20, 200, 95);
            menu = RightClickOverlay(studio, hwnd, 95, 55);
            Check(SelectionActions(menu).SequenceEqual(new[] { "|", "Copy", "Duplicate", "Paste", "|", "Bring forward", "Bring backward",
                "|", "Group", "|", "Fill\u2026", "|", "Delete" }), "The selection menu separates clipboard, layering, grouping, fill, and delete");
            Choose(menu, "Group");
            var grouped = doc.Marks.ToArray();
            var group = grouped[0].GroupId;
            Check(group != null && grouped[2].GroupId == group && grouped[1] == outside &&
                grouped[0].Points.SequenceEqual(first.Points) && grouped[2].Points.SequenceEqual(second.Points),
                "Grouping retains drawing positions and stacking order");
            studio.Run("Undo");
            Check(doc.Marks.SequenceEqual(new[] { first, outside, second }), "One undo removes the group");
            studio.Run("Redo");
            Check(doc.Marks.SequenceEqual(grouped), "Redo restores the group");

            DragOnOverlay(hwnd, 10, 20, 95, 95);
            menu = RightClickOverlay(studio, hwnd, 100, 55);
            Check(SelectionActions(menu).Reverse().Take(5).SequenceEqual(new[] { "Delete", "|", "Fill\u2026", "|", "Ungroup" }),
                "A marquee around one group member shows Ungroup above Fill and Delete");
            menu.IsOpen = false;
            DragOnOverlay(hwnd, 190, 120, 190, 120);
            DragOnOverlay(hwnd, 50, 55, 50, 85);
            Check(doc.Marks[0].Points[0] == new Point(30, 70) && doc.Marks[2].Points[0] == new Point(130, 70) &&
                doc.Marks[1] == outside, "Dragging one member moves the whole group after deselection");

            Choose(RightClickOverlay(studio, hwnd, 100, 85), "Copy");
            Choose(RightClickOverlay(studio, hwnd, 35, 160), "Paste");
            Choose(RightClickOverlay(studio, hwnd, 100, 175), "Duplicate");
            var pastedGroup = doc.Marks[3].GroupId;
            var duplicateGroup = doc.Marks[5].GroupId;
            Check(pastedGroup != null && pastedGroup != group && doc.Marks[4].GroupId == pastedGroup &&
                duplicateGroup != null && duplicateGroup != group && duplicateGroup != pastedGroup &&
                doc.Marks[6].GroupId == duplicateGroup, "Paste and Duplicate each create an independent group");

            DragOnOverlay(hwnd, 15, 20, 300, 115);
            Choose(RightClickOverlay(studio, hwnd, 190, 70), "Group");
            Choose(RightClickOverlay(studio, hwnd, 190, 70), "Ungroup");
            Check(doc.Marks[0].GroupId == group && doc.Marks[2].GroupId == group && doc.Marks[1].GroupId == null,
                "Ungroup restores the inner group and the independent drawing");
            DragOnOverlay(hwnd, 50, 85, 50, 85);
            Choose(RightClickOverlay(studio, hwnd, 100, 85), "Ungroup");
            DragOnOverlay(hwnd, 50, 85, 50, 110);
            Check(doc.Marks[0].Points[0] == new Point(30, 95) && doc.Marks[2].Points[0] == new Point(130, 70),
                "Immediately after ungrouping, dragging a member leaves the other member in place");
            studio.Run("Undo"); studio.Run("Undo");
            Check(doc.Marks[0].GroupId == group && doc.Marks[2].GroupId == group, "Undo restores the ungrouped membership");
        }
        private static void VerifyIdleFade(Studio studio, IntPtr hwnd)
        {
            studio.Run("Clear"); studio.Run("Fade0"); studio.Run("Line");
            DragOnOverlay(hwnd, 20, 20, 80, 20);
            var mark = studio.Document.Marks.Single();
            var other = Draw(Tool.Line, new Point(25, 70), new Point(60, 70), 3);
            other.CompletedAt = studio.Now; other.Lifetime = mark.Lifetime;
            studio.Document.Add(other);
            studio.Run("FadeOff"); studio.Run("Select");
            DragOnOverlay(hwnd, 40, 20, 40, 20);
            var menu = RightClickOverlay(studio, hwnd, 40, 20);
            Check(menu.IsOpen && mark.Lifetime == 2, "A timed drawing can be selected during its delay");
            other.CompletedAt -= other.Lifetime + InkSettings.FadeSeconds;
            WaitForUi(Timing.AnimationInterval);
            Check(menu.IsOpen && menu.Items[0] == SelectionAction(menu, "Layer 1 of 1"),
                "The open menu updates the layer total when an unselected drawing fades out");
            mark.CompletedAt = studio.Now - mark.Lifetime;
            WaitForUi(Timing.AnimationInterval);
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            var line = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>().Single(d => d.Geometry is StreamGeometry);
            Check(line.Pen.Brush.Opacity > 0 && line.Pen.Brush.Opacity < 1, "The idle overlay repaints an intermediate fade frame");
            mark.CompletedAt -= InkSettings.FadeSeconds;
            WaitForUi(Timing.AnimationInterval);
            Check(studio.Document.Marks.Count == 0 && !menu.IsOpen, "Finishing the fade removes the drawing and dismisses its selection menu");
        }
        private static void WithShift(Action action)
        {
            WithModifier(0x10, 0xA0, action);
        }
        private static void WithModifier(int modifier, int side, Action action)
        {
            // Change only this private desktop test thread's input queue.
            var previous = new byte[256];
            if (!GetKeyboardState(previous)) throw new Win32Exception();
            var held = (byte[])previous.Clone();
            held[modifier] = held[side] = 0x80;
            if (!SetKeyboardState(held)) throw new Win32Exception();
            try { action(); } finally { SetKeyboardState(previous); }
        }
        private static void VerifyFlyoutLayoutCache(Toolbar rail)
        {
            var menu = FindButton(rail, AppInfo.Name);
            Click(menu);
            Check(PopupButton(CommandIds.CreateShape) != null, "The toolbar menu opens on first use");
            Click(menu);
            rail.Refresh();
            Click(menu);
            var panels = (System.Collections.IDictionary)typeof(Toolbar).GetField("flyoutPanels",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(rail);
            Check(PopupButton(CommandIds.CreateShape) != null && panels.Count == 1 && panels.Contains(CommandIds.Menu),
                "Reopening the toolbar menu after a refresh builds only the requested flyout");
            rail.HideFlyout();
        }
        private static void VerifyToolbarRotation(Studio studio)
        {
            var rail = studio.Rail;
            var panel = (Border)((Viewbox)rail.Content).Child;
            var grip = (Border)((Panel)panel.Child).Children[0];
            var eye = FindButton(rail, UiText.InkVisibility);
            var quick = FindButton(rail, "Quick color 1");
            var palette = FindButton(rail, UiText.InkColors);
            var origin = rail.PointToScreen(new Point());
            var work = Desktop.WorkArea(origin);
            Action openMenu = delegate {
                grip.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                    { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
                Pump();
                // The window can include transparent space outside the visible toolbar.
                var bounds = new Rect(panel.PointToScreen(new Point()), panel.PointToScreen(new Point(panel.ActualWidth, panel.ActualHeight)));
                var menu = grip.ContextMenu;
                var popup = new Rect(menu.PointToScreen(new Point()), menu.PointToScreen(new Point(menu.ActualWidth, menu.ActualHeight)));
                var screen = Forms.Screen.FromHandle(new WindowInteropHelper(rail).Handle).Bounds;
                double gap = rail.Horizontal ? Math.Max(popup.Top - bounds.Bottom, bounds.Top - popup.Bottom)
                    : bounds.Left + bounds.Right > screen.Left + screen.Right ? bounds.Left - popup.Right : popup.Left - bounds.Right;
                Check(Math.Abs(gap) < 1, "The icon menu sits flush against the " + (rail.Horizontal ? "horizontal" : "vertical") +
                    " toolbar at " + VisualTreeHelper.GetDpi(rail).DpiScaleX * 100 + "%");
            };
            Check(rail.ActualHeight > rail.ActualWidth, "The toolbar starts vertical by default");
            var settings = new Details(studio, CommandIds.Settings) { Owner = rail };
            settings.Show(); Pump();
            foreach (var screen in Forms.Screen.AllScreens) {
                Desktop.Place(rail, screen.WorkingArea.Left + 24, screen.WorkingArea.Top + 12); Pump(); rail.KeepOnScreen(); Pump();
                VerifyTipsOpening(studio, screen);
                openMenu();
                grip.ContextMenu.IsOpen = false; Pump();
                // Straddle the midpoint when possible, leaving room for Settings on narrow displays.
                double middle = screen.Bounds.Left + screen.Bounds.Width / 2.0;
                double widthPixels = rail.PointToScreen(new Point(rail.ActualWidth, 0)).X - rail.PointToScreen(new Point()).X;
                double space = (DetailsLayout.Width + ToolbarLayout.DialogGap) * VisualTreeHelper.GetDpi(rail).DpiScaleX;
                foreach (bool openLeft in new[] { false, true }) {
                    double x = openLeft ? Math.Max(middle - widthPixels * .25, screen.WorkingArea.Left + space)
                        : Math.Min(middle - widthPixels * .75, screen.WorkingArea.Right - space - widthPixels);
                    Desktop.Place(rail, x, screen.WorkingArea.Top + 12); Pump();
                    openMenu();
                    grip.ContextMenu.IsOpen = false; Pump();
                    double left = rail.PointToScreen(new Point()).X;
                    double right = rail.PointToScreen(new Point(rail.ActualWidth, 0)).X;
                    Func<FrameworkElement, bool> onSide = element => openLeft
                        ? element.PointToScreen(new Point(element.ActualWidth, 0)).X <= left + 1
                        : element.PointToScreen(new Point()).X >= right - 1;
                    string side = (openLeft ? "left" : "right") + " of the toolbar on " + screen.DeviceName;
                    Click(FindButton(rail, UiText.PenSize));
                    Check(onSide(PopupButton("Medium")), "The size flyout opens to the " + side);
                    rail.HideFlyout();
                    double settingsGap = openLeft
                        ? panel.PointToScreen(new Point()).X - settings.PointToScreen(new Point(settings.ActualWidth, 0)).X
                        : settings.PointToScreen(new Point()).X - panel.PointToScreen(new Point(panel.ActualWidth, 0)).X;
                    Check(Math.Abs(settingsGap - ToolbarLayout.DialogGap * VisualTreeHelper.GetDpi(rail).DpiScaleX) <= 1,
                        "Open Settings follows the visible edge on the " + side);
                    var colorPicker = new InkColorPicker(rail, Colors.White);
                    colorPicker.Show(); Pump();
                    Check(FindButton(colorPicker, "No fill") == null && FindButton(colorPicker, "No background") == null,
                        "The main ink picker has no background removal action");
                    Check(onSide(colorPicker), "The color picker opens to the " + side);
                    colorPicker.Close();
                }
            }
            settings.Close();
            Desktop.Place(rail, work.Right - 100, work.Top + 12); Pump();
            openMenu();
            Choose(grip.ContextMenu, "Horizontal toolbar");
            Check(rail.ActualWidth > rail.ActualHeight &&
                grip.TranslatePoint(new Point(), rail).X < eye.TranslatePoint(new Point(), rail).X &&
                eye.TranslatePoint(new Point(), rail).X < quick.TranslatePoint(new Point(), rail).X &&
                quick.TranslatePoint(new Point(), rail).X < palette.TranslatePoint(new Point(), rail).X,
                "The horizontal toolbar has its icon on the left and colors on the right");
            Check(rail.PointToScreen(new Point(rail.ActualWidth, 0)).X <= work.Right + 1,
                "Rotating at the right edge keeps the entire toolbar on screen");
            Save(Render(rail), "horizontal-toolbar-check.png");
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                var restored = new Studio(saved);
                new WindowInteropHelper(restored.Rail).EnsureHandle();
                restored.Rail.InitialPosition(); restored.Rail.Show(); Pump();
                Check(restored.Rail.ActualWidth > restored.Rail.ActualHeight &&
                    restored.Rail.PointToScreen(new Point()) == rail.PointToScreen(new Point()),
                    "The saved horizontal layout and position survive restart");
                restored.Rail.Close(); restored.Overlay.Close();
            }
            foreach (var screen in Forms.Screen.AllScreens) {
                var area = screen.WorkingArea;
                Desktop.Place(rail, area.Left + 24, area.Top + 12); Pump(); rail.KeepOnScreen(); Pump();
                VerifyTipsOpening(studio, screen);
                openMenu();
                grip.ContextMenu.IsOpen = false; Pump();
                var corner = rail.PointToScreen(new Point(rail.ActualWidth, rail.ActualHeight));
                double scale = Desktop.MonitorScale(corner);
                Click(palette);
                var custom = PopupButton(UiText.CustomColor);
                var point = custom.PointToScreen(new Point());
                Check(point.Y >= corner.Y - 1 && area.Contains((int)point.X, (int)point.Y) &&
                    VisualTreeHelper.GetDpi(custom).DpiScaleX == scale,
                    "The palette opens below the horizontal toolbar at " + scale * 100 + "%");
                rail.HideFlyout();
                var picker = new InkColorPicker(rail, Colors.White);
                picker.Show(); Pump();
                var pickerCorner = picker.PointToScreen(new Point(picker.ActualWidth, 0));
                Check(Math.Abs(pickerCorner.X - corner.X) <= 1 && Math.Abs(pickerCorner.Y - corner.Y - ToolbarLayout.DialogGap * scale) <= 1,
                    "The custom color picker aligns with the horizontal palette at " + scale * 100 + "%");
                picker.Close();
            }
            Desktop.Place(rail, origin.X, work.Bottom - 100); Pump(); rail.KeepOnScreen(); Pump();
            Click(FindButton(rail, UiText.PenSize));
            var medium = PopupButton("Medium");
            Check(medium.PointToScreen(new Point(0, medium.ActualHeight)).Y <= rail.PointToScreen(new Point()).Y,
                "The size flyout opens above the horizontal toolbar near the bottom");
            rail.HideFlyout();
            double width = rail.ActualWidth;
            Click(eye); WaitForUi(Timing.CollapseDuration);
            Check(!palette.IsVisible && eye.IsVisible && rail.ActualWidth < width, "The horizontal toolbar folds toward the icon");
            Click(eye); WaitForUi(Timing.CollapseDuration);
            Check(palette.IsVisible && Math.Abs(rail.ActualWidth - width) < 2, "The horizontal toolbar expands to its original width");
            Click(eye); openMenu(); Choose(grip.ContextMenu, "Vertical toolbar"); WaitForUi(Timing.CollapseDuration);
            Check(!palette.IsVisible && eye.IsVisible && rail.ActualHeight > rail.ActualWidth, "Rotating during collapse preserves hidden ink");
            Click(eye); WaitForUi(Timing.CollapseDuration);
            Check(palette.IsVisible && rail.PointToScreen(new Point(0, rail.ActualHeight)).Y <= work.Bottom + 1,
                "The vertical toolbar expands on screen after rotation");
            Desktop.Place(rail, origin.X, origin.Y); Pump(); rail.KeepOnScreen();
        }
        private static void VerifyToolbarChanges(Studio studio)
        {
            studio.Run("Pen"); Pump();
            var penButton = FindButton(studio.Rail, "Pen");
            penButton.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
            Check(PopupButton("Highlighter") == null, "Right-clicking a grouped tool does not open its options");
            Click(FindButton(studio.Rail, "Pen"));
            Check(PopupButton("Highlighter") != null, "Clicking a grouped tool opens its side window");
            Click(FindButton(studio.Rail, "Pen"));
            Check(PopupButton("Pen") == null && studio.Tool == Tool.Pen, "Clicking the open tool icon closes its flyout and selects the tool");
            Click(FindButton(studio.Rail, "Pen"));
            Click(PopupButton("Highlighter"));
            Check(studio.Tool == Tool.Marker && PopupButton("Pen") == null, "Selecting a tool applies it and closes its flyout");
            Click(FindButton(studio.Rail, "Ink colors"));
            Click(FindButton(studio.Rail, "Ink colors"));
            Check(PopupButton(UiText.CustomColor) == null, "Clicking the palette icon a second time closes the palette");
            Click(FindButton(studio.Rail, "Ink colors"));
            Click(PopupButton("#E28223"));
            Check(PopupButton(UiText.CustomColor) == null && studio.Prefs.Color == "#E28223", "Choosing a swatch closes the palette");
            CheckFocusFrame(FindButton(studio.Rail, "Highlighter"));
            CheckFocusFrame(FindButton(studio.Rail, "Redo"));
            var palette = FindButton(studio.Rail, "Ink colors");
            var eye = FindButton(studio.Rail, "Ink visibility");
            var colors = (Panel)palette.Parent;
            var folding = (Border)((Panel)colors.Parent).Parent;
            double fullHeight = studio.Rail.ActualHeight;
            // Click() pumps to ApplicationIdle, which can outlast the entire animation.
            // Check that the click attached the animation before yielding to WPF.
            Action<string> checkSlide = direction => {
                eye.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(folding.HasAnimatedProperties, direction + " animates the controls below the eye");
            };
            checkSlide("Collapsing");
            WaitForUi(Timing.CollapseDuration);
            Check(!palette.IsVisible && !FindButton(studio.Rail, "Quick color 1").IsVisible &&
                eye.IsVisible && studio.Rail.ActualHeight < fullHeight, "Collapsed toolbar hides the palette and quick colors");
            checkSlide("Expanding");
            Click(eye); Click(eye); WaitForUi(Timing.CollapseDuration);
            Check(palette.IsVisible && Math.Abs(studio.Rail.ActualHeight-fullHeight) < 2, "Rapid toggles finish fully expanded");
            VerifyCustomColor(studio, false);
            VerifyCustomColor(studio, true);
            VerifyQuickColors(studio);
            studio.Document.Clear();
            studio.Document.Add(Draw(Tool.Pen, new Point(10,10), new Point(30,30), 4));
            Click(FindButton(studio.Rail, "Undo")); Click(FindButton(studio.Rail, "Redo"));
            Check(studio.Document.Marks.Count == 1, "Redo button restores an undone stroke");
            studio.Run("Clear"); studio.Run("Undo"); studio.Run("Redo");
            Check(studio.Document.Marks.Count == 0, "Redo reapplies Clear screen");
            studio.Run("Undo"); studio.Document.Add(Draw(Tool.Line, new Point(), new Point(8,8), 2)); studio.Run("Redo");
            Check(studio.Document.Marks.Count == 2, "New drawing discards the redo history");
        }
        private static void WaitForUi(TimeSpan delay)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = delay + TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame); Pump();
        }
        private static void VerifyCustomColor(Studio studio, bool cancel)
        {
            if (cancel) studio.SetColor("#7382AD");
            var originalInk = studio.InkColor;
            Click(FindButton(studio.Rail, "Ink colors"));
            var customColor = PopupButton("Custom color\u2026");
            Check(customColor != null && ((TextBlock)customColor.Content).Text == "Custom color\u2026",
                "Custom color button ends with an ellipsis");
            bool exercised = false;
            Exception failure = null;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                try {
                    var root = (Border)picker.Content;
                    var hex = (TextBox)root.FindName("Hex");
                    var apply = FindButton(picker,"Apply");
                    if (cancel) {
                        hex.Text = "#112233";
                    } else {
                        CheckPickerControls(root);
                        CheckPickerDrag(picker, root);
                        hex.Focus(); hex.Text = "#12ABEF";
                        ((TextBox)root.FindName("Red")).Focus(); Pump();
                        Check(hex.Text == "#12ABEFFF", "Six-digit input shows the full alpha suffix after editing");
                        hex.Text = "#ZZ";
                        Check(!apply.IsEnabled, "Picker rejects incomplete or invalid hex");
                        hex.Text = "#12ABEF80";
                        Check(((TextBox)root.FindName("Green")).Text == "171" && ((TextBlock)root.FindName("AlphaValue")).Text == "50%",
                            "RGBA hex updates RGB and the opacity shown in the picker");
                        ((TextBox)root.FindName("Red")).Text = "17";
                        ((TextBox)root.FindName("Green")).Text = "34";
                        ((TextBox)root.FindName("Blue")).Text = "51";
                        Check(hex.Text == "#11223380" && apply.IsEnabled, "RGB edits update the preview and preserve the final alpha digits");
                    }
                    WaitForUi(TimeSpan.FromMilliseconds(100));
                    var paletteButton = FindButton(studio.Rail, UiText.InkColors);
                    var swatch = ((Grid)paletteButton.Content).Children.OfType<Border>().Single();
                    Check(BrushColor(swatch.Background) == originalInk && studio.InkColor == originalInk &&
                        BrushColor(((Border)root.FindName("Preview")).Background) == picker.SelectedColor,
                        "With no selection, only the picker swatch previews the custom color");
                    if (!cancel) Save(Render(root), "color-picker-check.png");
                    exercised = true;
                    Click(cancel ? FindButton(picker,"Cancel") : apply);
                } catch (Exception e) { failure = e; picker.Close(); }
            }), DispatcherPriority.ApplicationIdle);
            Click(customColor);
            if (failure != null) throw new InvalidOperationException("Color picker check failed",failure);
            Check(exercised && studio.Prefs.Color == (cancel ? "#7382AD" : "#80112233"),
                cancel ? "Canceling the custom picker preserves the ink color" : "Custom ink color and alpha reach the ink and toolbar");
            Check(PopupButton(UiText.CustomColor) == null, cancel
                ? "Canceling the custom picker leaves the palette closed" : "Applying the custom color leaves the palette closed");
            Click(FindButton(studio.Rail, UiText.InkColors));
            var custom = PopupButton(UiText.CustomColorSwatch);
            Check(custom != null && custom.IsVisible && custom.Parent == PopupButton(UiText.CustomColor).Parent,
                "The custom swatch is available after reopening the palette");
            studio.Rail.HideFlyout();
        }
        private static void CheckPickerControls(Border root)
        {
            var strip = (Grid)root.FindName("Alpha");
            var value = (TextBlock)root.FindName("AlphaValue");
            var hex = (TextBox)root.FindName("Hex");
            Check(((FrameworkElement)root.FindName("Field")).ToolTip == null && ((FrameworkElement)root.FindName("Hue")).ToolTip == null,
                "The saturation and hue controls have no hover tooltips");
            Check(value.Text == "100%" && hex.Text.Length == 9 && hex.Text.EndsWith("FF", StringComparison.Ordinal),
                "New colors start at 100% alpha with an FF suffix");
            strip.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(strip), 0, Key.Left)
                { RoutedEvent = Keyboard.KeyDownEvent });
            Check(value.Text == "99%", "Arrow keys adjust alpha");
            strip.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(strip), 0, Key.Right)
                { RoutedEvent = Keyboard.KeyDownEvent });
            Check(value.Text == "100%" && hex.Text.EndsWith("FF", StringComparison.Ordinal),
                "Returning to full opacity restores the FF suffix");
        }
        private static void CheckPickerDrag(InkColorPicker picker, Border root)
        {
            var padding = root.InputHitTest(new Point(10, root.ActualHeight / 2)) as Visual;
            Check(picker.CanDragFrom(padding), "Empty picker padding is a window drag target");
            Check(!picker.CanDragFrom((Visual)root.FindName("AlphaGradient")) && !picker.CanDragFrom((Visual)root.FindName("Hex")) &&
                !picker.CanDragFrom(FindButton(picker, "Apply")), "Color controls and buttons keep their own mouse gestures");
        }
        private static void VerifyQuickColors(Studio studio)
        {
            var inkColors = FindButton(studio.Rail, UiText.InkColors);
            string oldInk = studio.Prefs.Color;
            Click(inkColors);
            var cyan = PopupButton(InkColors.Cyan);
            var orange = PopupButton("#E28223");
            var apply = PopupButton(UiText.ApplyQuickColors);
            var footer = (FrameworkElement)apply.Parent;
            var count = ((InkPalette)footer.Parent).PinCount;
            Check(count.IsVisible && count.Text == "4 of 4 pinned", "A full palette shows the pin count");
            var tip = (ToolTip)count.ToolTip;
            bool originalTooltips = studio.Prefs.Tooltips;
            foreach (bool enabled in new[] { false, true }) {
                studio.Prefs.Tooltips = enabled;
                HoverEvent(count, WpfMouse.MouseEnterEvent);
                WaitForUi(TimeSpan.FromMilliseconds(Timing.TooltipDelayMilliseconds));
                Check(tip.IsOpen && FindText(tip, "Right click to pin / unpin colors") && PopupButton(UiText.ApplyQuickColors) == apply,
                    "Hovering the count shows pinning instructions with toolbar tooltips " + (enabled ? "on" : "off"));
                HoverEvent(count, WpfMouse.MouseLeaveEvent);
                Check(!tip.IsOpen, "Leaving the count closes the pinning instructions");
            }
            studio.Prefs.Tooltips = originalTooltips;
            double footerWidth = footer.ActualWidth;
            Point applyPosition = apply.PointToScreen(new Point());
            Check(AutomationProperties.GetItemStatus(cyan) == "Quick color 1" && !apply.IsEnabled,
                "Opening the palette marks the saved pin and leaves Apply disabled");
            RightClickSwatch(orange);
            Check(AutomationProperties.GetItemStatus(orange) == "Unpinned" && !apply.IsEnabled,
                "A fifth right-click leaves all four saved pins in place");
            RightClickSwatch(cyan);
            Check(count.IsVisible && count.Text == "3 of 4 pinned" && !apply.IsEnabled, "Three pins are shown and cannot be applied");
            Check(footer.ActualWidth == footerWidth && apply.PointToScreen(new Point()) == applyPosition,
                "Changing the pin count keeps the palette width and Apply position");
            RightClickSwatch(orange);
            Check(apply.IsEnabled && studio.Prefs.QuickColors.SequenceEqual(ToolPresets.Quick) && studio.Prefs.Color == oldInk,
                "A four-pin draft preserves the saved slots and the active ink until applied");
            Click(inkColors);
            Click(inkColors);
            Check(AutomationProperties.GetItemStatus(PopupButton(InkColors.Cyan)) == "Quick color 1",
                "Dismissing the palette discards the pin draft");

            RightClickSwatch(PopupButton(InkColors.Cyan));
            var custom = PopupButton(UiText.CustomColorSwatch);
            RightClickSwatch(custom);
            Click(PopupButton(UiText.ApplyQuickColors));
            Check(studio.Prefs.QuickColors.SequenceEqual(new[] { "#80112233", InkColors.Yellow, InkColors.Magenta, InkColors.Gray }),
                "Applying a custom pin saves its alpha and preserves the other shortcut slots");
            var quick = FindButton(studio.Rail, "Quick color 1");
            Check(((SolidColorBrush)((System.Windows.Shapes.Ellipse)quick.Content).Fill).Color == Theme.ColorOf("#80112233"),
                "Applying a pin updates the matching toolbar dot immediately");
            studio.Run("Quick0");
            Check(studio.Prefs.Color == "#80112233", "The quick-color shortcut selects the custom pin with its alpha");

            Click(inkColors);
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                try {
                    var hex = (TextBox)((Border)picker.Content).FindName("Hex");
                    Check(hex.Text == "#11223380", "A saved custom color reopens with alpha last in the picker");
                    hex.Text = "#707526";
                    Click(FindButton(picker, "Apply"));
                } finally { if (picker.IsVisible) picker.Close(); }
            }), DispatcherPriority.ApplicationIdle);
            Click(PopupButton(UiText.CustomColor));
            Check(PopupButton(UiText.CustomColor) == null, "Editing a pinned custom color leaves the palette closed");
            Click(inkColors);
            custom = PopupButton(UiText.CustomColorSwatch);
            apply = PopupButton(UiText.ApplyQuickColors);
            Check(studio.Prefs.QuickColors[0] == "#80112233" && apply.IsEnabled &&
                AutomationProperties.GetItemStatus(custom) == "Quick color 1",
                "Editing a pinned custom color stages its replacement in the same slot");
            var palette = (FrameworkElement)((DockPanel)custom.Parent).Parent;
            Save(RenderPopup((Border)((FrameworkElement)palette.Parent).Parent), "ink-palette-check.png");
            Click(apply);
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(saved.QuickColors.SequenceEqual(new[] { "#707526", InkColors.Yellow, InkColors.Magenta, InkColors.Gray }),
                    "Preferences persist all four quick colors and their slot order");
            }

            Click(inkColors);
            custom = PopupButton(UiText.CustomColorSwatch);
            Check(AutomationProperties.GetItemStatus(custom) == "Quick color 1", "Reopening the palette marks the saved custom color");
            RightClickSwatch(custom);
            RightClickSwatch(PopupButton(InkColors.Cyan));
            Click(PopupButton(UiText.ApplyQuickColors));
            studio.SetColor(oldInk);
        }
        private static void RightClickSwatch(Button button)
        {
            button.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
            Pump();
        }
        private static void VerifyShortcutSearch(Details dialog, Track scrollbarTrack)
        {
            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch");
            Check(search.MaxLength == 32, "Shortcut search limits user input to 32 characters");
            var clearSearch = FindButton(dialog, UiText.ClearShortcutSearch);
            Check(clearSearch != null && !clearSearch.IsVisible, "Empty shortcut search hides its clear button");
            var reset = FindButton(dialog, UiText.ResetShortcuts);
            double searchWidth = search.ActualWidth;
            double resetLeft = reset.PointToScreen(new Point()).X;
            search.Text = " screen ";
            dialog.UpdateLayout();
            Check(!scrollbarTrack.IsVisible && search.ActualWidth == searchWidth && reset.PointToScreen(new Point()).X == resetLeft,
                "Short filter results hide the scrollbar without widening the Shortcuts content");
            var clear = FindButton(dialog, UiText.EditShortcutFor + UiText.ClearScreen);
            var screenshot = FindButton(dialog, UiText.EditShortcutFor + UiText.TakeScreenshot);
            Check(clear != null && screenshot != null && FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen) == null,
                "Shortcut search trims surrounding spaces and matches action names across tool groups");
            var clearName = ((Grid)clear.Parent).Children.OfType<TextBlock>().Single();
            var clearRuns = clearName.Inlines.OfType<Run>().ToArray();
            Check(clearRuns.Length == 2 && clearRuns[0].Text == "Clear " && clearRuns[0].Background == null &&
                clearRuns[1].Text == "screen" && clearRuns[1].Background == ThemeColors.Active,
                "Shortcut search highlights only the matching part of a name");
            var results = (Panel)((Grid)clear.Parent).Parent;
            Check(results.Children.OfType<Border>().Count() == 1 && results.Children[0] is Grid &&
                results.Children[results.Children.Count - 1] is TextBlock, "Only the two matching groups have a separator between them");
            search.Text = "hiGHlighT";
            dialog.UpdateLayout();
            Check(FindButton(dialog, UiText.EditShortcutFor + UiText.Highlighter) != null &&
                results.Children.OfType<Border>().Count() == 0, "Name search ignores case and leaves no separator for one group");
            search.Text = "H";
            dialog.UpdateLayout();
            var highlighter = FindButton(dialog, UiText.EditShortcutFor + UiText.Highlighter);
            var highlighterName = ((Grid)highlighter.Parent).Children.OfType<TextBlock>().Single();
            Check(highlighterName.Inlines.OfType<Run>().Where(run => run.Background == ThemeColors.Active)
                .Select(run => run.Text).SequenceEqual(new[] { "H", "h", "h" }),
                "Shortcut search highlights repeated matches and preserves the original casing");
            search.Text = "shift+1";
            dialog.UpdateLayout();
            Check(FindText(dialog, UiText.NoMatchingShortcuts) && results.Children.Count == 1,
                "Searching for a key combination alone shows an empty state");
            Check(clearSearch.IsVisible, "Typing in shortcut search shows its clear button");
            Click(clearSearch);
            dialog.UpdateLayout();
            Check(search.Text.Length == 0 && search.IsKeyboardFocused && !clearSearch.IsVisible,
                "The clear button empties shortcut search and returns focus to the field");
            Check(scrollbarTrack.IsVisible && search.ActualWidth == searchWidth && reset.PointToScreen(new Point()).X == resetLeft,
                "Clearing the filter restores the scrollbar without shifting Shortcuts content");
            Check(results.Children.OfType<Grid>().Count() == Shortcuts.All.Length && results.Children.OfType<Border>().Count() > 1,
                "Clearing search restores all shortcuts and group separators");
        }
        private static void VerifyShortcutEditor(Studio studio, Details dialog)
        {
            var numberSteps = FindButton(dialog, UiText.EditShortcutFor + UiText.NumberSteps);
            Check(numberSteps != null && FindText(numberSteps, "Ctrl+Shift+N"), "Shortcuts lists the editable Number steps shortcut");
            Check(studio.ShortcutHint("Clear") == "Ctrl+Shift+C" && studio.ShortcutHint("Undo") == "Ctrl+Shift+7" &&
                studio.ShortcutHint("Redo") == "Ctrl+Shift+8", "Clear, Undo and Redo show their default shortcuts");
            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch");
            search.Text = "pen";
            dialog.UpdateLayout();
            var button = FindButton(dialog, "Edit shortcut for Pen");
            Click(button);
            Check(((TextBlock)button.Content).Text == "Press keys\u2026", "Shortcut recording prompt ends with an ellipsis");
            var input = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog), 0, Key.F9)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            button.RaiseEvent(input);
            Check(studio.ShortcutHint("Pen") == "F9" && ((TextBlock)button.Content).Text == "F9", "Shortcut editor updates the binding and label");
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Preferences));
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)serializer.Deserialize(file);
                Check(saved.ShortcutOverrides.Any(o => o.Command == "Pen" && o.Key == Key.F9), "Shortcut edit persists to disk");
            }
            Check(studio.ChangeShortcut("Redo",Key.F9,ModifierKeys.None) != null &&
                studio.ShortcutHint("Redo") == "Ctrl+Shift+8", "Conflicting shortcut leaves the previous binding intact");
            Click(button);
            button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog), 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Check(dialog.IsVisible && studio.ShortcutHint("Pen") == "F9", "Escape cancels shortcut recording without closing Shortcuts");
        }
        private static void VerifyHiddenShortcuts(Studio studio, Details dialog)
        {
            var other = new WindowInteropHelper(dialog).Handle;
            var rail = new WindowInteropHelper(studio.Rail).Handle;
            Check(studio.ChangeShortcut(CommandIds.Visible, Key.F21, ModifierKeys.None) == null &&
                studio.ChangeShortcut(CommandIds.Clear, Key.F23, ModifierKeys.None) == null &&
                studio.ChangeShortcut(CommandIds.Redo, Key.F24, ModifierKeys.None) == null, "Set up distinct global shortcuts");
            uint oldVisibility = (uint)KeyInterop.VirtualKeyFromKey(Key.F21), newVisibility = (uint)KeyInterop.VirtualKeyFromKey(Key.F22);
            uint clear = (uint)KeyInterop.VirtualKeyFromKey(Key.F23), redo = (uint)KeyInterop.VirtualKeyFromKey(Key.F24);
            Check(Desktop.RegisterHotKey(other, 1, 0, redo), "Another window claims Redo");
            studio.Prefs.Shortcuts = true;
            studio.Run("Cursor"); studio.RegisterKeys();
            dialog.Select(CommandIds.Shortcuts); dialog.UpdateLayout();
            var redoButton = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Redo);
            var clearButton = FindButton(dialog, UiText.EditShortcutFor + UiText.ClearScreen);
            Check(((TextBlock)redoButton.Content).Foreground == ThemeColors.ShortcutError &&
                Equals(((ToolTip)redoButton.ToolTip).Content, UiText.ReservedShortcut) &&
                clearButton.ToolTip == null, "Only the externally claimed shortcut is red with a conflict tooltip");
            Check(ToolTipService.GetInitialShowDelay(redoButton) == Timing.TooltipDelayMilliseconds,
                "Shortcut warning tooltips use the block icon hover delay");
            var visibilityButton = FindButton(dialog, UiText.EditShortcutFor + UiText.ShowHideInk);
            var block = FindButton(dialog, UiText.DisableShortcutFor + UiText.ShowHideInk);
            var blockTip = (ToolTip)block.ToolTip;
            var conflictTip = (ToolTip)redoButton.ToolTip;
            Check(blockTip.Background == conflictTip.Background && blockTip.BorderBrush == conflictTip.BorderBrush &&
                blockTip.Foreground == conflictTip.Foreground && blockTip.FontFamily == conflictTip.FontFamily &&
                blockTip.FontSize == conflictTip.FontSize, "Block and shortcut warning tooltips share their colors and typography");
            for (int visit = 1; visit <= 2; visit++) {
                HoverEvent(block, WpfMouse.MouseEnterEvent);
                WaitForUi(TimeSpan.FromMilliseconds(Timing.TooltipDelayMilliseconds));
                Check(blockTip.IsOpen && PresentationSource.FromVisual(blockTip) != null,
                    "The block icon tooltip opens on hover visit " + visit);
                HoverEvent(block, WpfMouse.MouseLeaveEvent);
                HoverEvent(visibilityButton, WpfMouse.MouseEnterEvent);
                Check(!blockTip.IsOpen, "Moving from the block icon to a green shortcut dismisses the tooltip on visit " + visit);
                HoverEvent(visibilityButton, WpfMouse.MouseLeaveEvent);
            }
            var undoLabel = (TextBlock)FindButton(dialog, UiText.EditShortcutFor + CommandIds.Undo).Content;
            Check(Math.Abs(undoLabel.PointToScreen(new Point()).X -
                ((TextBlock)redoButton.Content).PointToScreen(new Point()).X) < .01, "Shortcut labels share their left edge");

            studio.Run(CommandIds.Visible);
            Check(!studio.Visible && Desktop.RegisterHotKey(other, 2, 0, clear) &&
                !Desktop.RegisterHotKey(other, 3, 0, oldVisibility), "Hidden ink releases Clear and retains Visibility");
            Click(visibilityButton);
            visibilityButton.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog), 0, Key.F22)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Check(studio.ShortcutHint(CommandIds.Visible) == "F22" && Desktop.RegisterHotKey(other, 3, 0, oldVisibility) &&
                !Desktop.RegisterHotKey(other, 4, 0, newVisibility), "Editing hidden Visibility immediately swaps the registered keys");
            int id = Array.FindIndex(studio.Bindings, b => b.Command == CommandIds.Visible) + 1;
            SendMessage(rail, WindowsApi.HotkeyMessage, new IntPtr(id), new IntPtr(oldVisibility << 16));
            Check(!studio.Visible, "An old hotkey notification cannot toggle visibility after an edit");
            SendMessage(rail, WindowsApi.HotkeyMessage, new IntPtr(id), new IntPtr(newVisibility << 16));
            Check(studio.Visible, "The edited visibility shortcut shows ink without restarting");
            Desktop.UnregisterHotKey(other, 1); Desktop.UnregisterHotKey(other, 2); Desktop.UnregisterHotKey(other, 3);
            dialog.Select(CommandIds.Shortcuts); dialog.UpdateLayout();
            redoButton = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Redo);
            Check(redoButton.ToolTip == null && ((TextBlock)redoButton.Content).Foreground == ThemeColors.Mint &&
                !Desktop.RegisterHotKey(other, 1, 0, redo), "Available again, Redo is registered and its warning clears");
            Click(FindButton(dialog, UiText.DisableShortcutFor + CommandIds.Redo));
            Check(!redoButton.IsEnabled && Desktop.RegisterHotKey(other, 1, 0, redo) && studio.ShortcutHint(CommandIds.Redo) == "",
                "Disabling a shortcut immediately releases the custom chord and hides its toolbar hint");
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(saved.DisabledShortcuts.Contains(CommandIds.Redo) &&
                    saved.ShortcutOverrides.Any(o => o.Command == CommandIds.Redo && o.Key == Key.F24),
                    "Saved preferences retain the disabled shortcut and its custom keys");
            }
            Desktop.UnregisterHotKey(other, 1);
            Click(FindButton(dialog, UiText.EnableShortcutFor + CommandIds.Redo));
            Check(redoButton.IsEnabled && !Desktop.RegisterHotKey(other, 1, 0, redo) && studio.ShortcutHint(CommandIds.Redo) == "F24",
                "Enabling a shortcut restores its custom keys immediately");
            studio.Prefs.Shortcuts = false; studio.RegisterKeys();
            Check(Desktop.RegisterHotKey(other, 1, 0, newVisibility), "Disabling global shortcuts releases Visibility too");
            Desktop.UnregisterHotKey(other, 1);
            Click(FindButton(dialog, UiText.DisableShortcutFor + CommandIds.Redo));
            Click(FindButton(dialog, UiText.ResetShortcuts));
            dialog.UpdateLayout();
            Check(studio.Bindings.SequenceEqual(Shortcuts.All) && studio.Prefs.DisabledShortcuts.Count == 0 &&
                studio.Prefs.ShortcutOverrides.Count == 0 && !studio.Prefs.Shortcuts &&
                FindButton(dialog, UiText.EditShortcutFor + CommandIds.Redo).IsEnabled &&
                FindText(FindButton(dialog, UiText.EditShortcutFor + CommandIds.Redo), "Ctrl+Shift+8"),
                "Reset restores default keys and enables each row while preserving the global switch");
        }
        private static void VerifyInternalShortcutWarnings(Studio studio, Details dialog)
        {
            var pen = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen);
            Click(pen);
            WithModifier(0x11, 0xA2, () => pen.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(dialog), 0, Key.Z) { RoutedEvent = Keyboard.PreviewKeyDownEvent }));
            Check(studio.ShortcutHint(CommandIds.Pen) == "Ctrl+Z" &&
                ((TextBlock)pen.Content).Foreground == ThemeColors.ShortcutWarning,
                "Recording Ctrl+Z keeps the assignment and immediately shows a yellow warning");

            const ModifierKeys control = ModifierKeys.Control;
            Check(studio.ChangeShortcut(CommandIds.Redo, Key.Y, control) == null &&
                studio.ChangeShortcut(CommandIds.Fade, Key.Z, control | ModifierKeys.Shift) == null &&
                studio.ChangeShortcut(CommandIds.Undo, Key.Delete, control) == null,
                "Global assignments can use the built-in redo and temporary selection delete keys");

            // A saved override can contain bare Delete even though the shortcut editor requires a modifier.
            int clear = Array.FindIndex(studio.Bindings, b => b.Command == CommandIds.Clear);
            studio.Bindings[clear] = new Binding(CommandIds.Clear, UiText.ClearScreen, Key.Delete, ModifierKeys.None);
            dialog.Select(CommandIds.Shortcuts); dialog.UpdateLayout();
            var expectedWarnings = new[] {
                new { Name = CommandIds.Pen, Action = "undoing drawing edits" },
                new { Name = CommandIds.Redo, Action = "redoing drawing edits" },
                new { Name = UiText.FadingInk, Action = "redoing drawing edits" },
                new { Name = CommandIds.Undo, Action = "deleting selected drawings" },
                new { Name = UiText.ClearScreen, Action = "deleting selected drawings" }
            };
            foreach (var warning in expectedWarnings) {
                var button = FindButton(dialog, UiText.EditShortcutFor + warning.Name);
                Check(((TextBlock)button.Content).Foreground == ThemeColors.ShortcutWarning &&
                    Equals(((ToolTip)button.ToolTip).Content, string.Format(UiText.InternalShortcutConflict, warning.Action)),
                    "Yellow shortcut tooltip names the internal action for " + warning.Name);
            }

            var hwnd = new WindowInteropHelper(dialog).Handle;
            Check(Desktop.RegisterHotKey(hwnd, 1, (uint)control, (uint)KeyInterop.VirtualKeyFromKey(Key.Z)),
                "Another window claims the overlapping Ctrl+Z chord");
            try {
                dialog.Select(CommandIds.Shortcuts); dialog.UpdateLayout();
                pen = FindButton(dialog, UiText.EditShortcutFor + CommandIds.Pen);
                Check(((TextBlock)pen.Content).Foreground == ThemeColors.ShortcutError &&
                    Equals(((ToolTip)pen.ToolTip).Content, UiText.ReservedShortcut),
                    "Unavailable Ctrl+Z shows the red registration error instead of the yellow warning");
            } finally { Desktop.UnregisterHotKey(hwnd, 1); }
            Click(FindButton(dialog, UiText.ResetShortcuts));
        }
        private static void VerifyShortcutColumnStability(Studio studio, Details dialog)
        {
            Check(studio.ChangeShortcut(CommandIds.Clear, Key.Z, ModifierKeys.Control) == null,
                "Assign a short Clear screen shortcut for the layout checks");
            dialog.Select(CommandIds.Shortcuts);
            var search = (TextBox)LogicalTreeHelper.FindLogicalNode(dialog, "ShortcutSearch");
            Func<string, Point> positions = name => {
                var shortcut = FindButton(dialog, UiText.EditShortcutFor + name);
                var block = ((Grid)shortcut.Parent).Children.OfType<Button>().Single(button => Grid.GetColumn(button) == 1);
                return new Point(shortcut.PointToScreen(new Point()).X, block.PointToScreen(new Point()).X);
            };

            search.Text = "cle"; dialog.UpdateLayout();
            Point clearPosition = positions(UiText.ClearScreen);
            search.Text = "clea"; dialog.UpdateLayout();
            Check(positions(UiText.ClearScreen) == clearPosition,
                "Filtering from two results to one keeps the shortcut and block icon in place");

            search.Text = "screenshot"; dialog.UpdateLayout();
            var screenshot = FindButton(dialog, UiText.EditShortcutFor + UiText.TakeScreenshot);
            Point screenshotPosition = positions(UiText.TakeScreenshot);
            Click(screenshot);
            Check(FindText(screenshot, UiText.PressShortcut) && positions(UiText.TakeScreenshot) == screenshotPosition,
                "Recording a long shortcut keeps the shortcut and block icon in place");
            var source = PresentationSource.FromVisual(dialog);
            screenshot.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            dialog.UpdateLayout();
            Check(FindText(screenshot, "Ctrl+Shift+PrtSc") && positions(UiText.TakeScreenshot) == screenshotPosition,
                "Canceling shortcut recording keeps the column in place");

            Click(screenshot);
            WithShift(() => WithModifier(0x11, 0xA2, () => WithModifier(0x12, 0xA4, () =>
                screenshot.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.F17)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent }))));
            dialog.UpdateLayout();
            Point widerPosition = positions(UiText.TakeScreenshot);
            Check(FindText(screenshot, "Ctrl+Alt+Shift+F17") && widerPosition.X < screenshotPosition.X,
                "The column can grow to fit a newly assigned shortcut");

            search.Text = "cle"; dialog.UpdateLayout();
            Check(positions(UiText.ClearScreen) == widerPosition, "Filtering reserves the wider shortcut's space");
            Click(FindButton(dialog, UiText.ResetShortcuts));
            Check(studio.ShortcutHint(CommandIds.Clear) == "Ctrl+Shift+C" && positions(UiText.ClearScreen) == widerPosition,
                "Reset restores the default shortcut while keeping the layout in place");
        }
        private static byte[] InkPixels(InkDocument doc, double time)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) doc.Draw(dc, time);
            var bmp = new RenderTargetBitmap(120, 100, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            var result = new byte[120 * 100 * 4];
            bmp.CopyPixels(result, 120 * 4, 0);
            return result;
        }
        private static void VerifyPartialErase()
        {
            foreach (Tool tool in new[] { Tool.Pen, Tool.Marker, Tool.Line, Tool.Arrow, Tool.Rectangle, Tool.Ellipse, Tool.Text }) {
                var doc = new InkDocument();
                var mark = Draw(tool, new Point(10, 15), new Point(95, 65), 10);
                mark.Caption = "MMMM"; mark.CompletedAt = 5; mark.Lifetime = 2;
                doc.Add(mark);
                var before = InkPixels(doc, 6.7);
                doc.Erase(new Point(40, 0), new Point(40, 35), 5, true);
                doc.Erase(new Point(40, 35), new Point(40, 99), 5, true);
                doc.EndErase();
                var after = InkPixels(doc, 6.7);
                int removed = 0;
                for (int i = 3; i < after.Length; i += 4) {
                    int x = (i / 4) % 120;
                    if (x >= 36 && x <= 43) {
                        if (after[i] != 0) throw new InvalidOperationException(tool + " leaves ink inside the eraser sweep");
                        if (before[i] != 0) removed++;
                    } else if ((x < 34 || x > 45) && after[i] != before[i])
                        throw new InvalidOperationException(tool + " changes ink outside the sweep");
                }
                Check(removed > 0 && doc.Marks.Count == 1 && doc.Marks[0].Alpha(6.7) == mark.Alpha(6.7),
                    tool + " preserves surrounding ink and fade timing after partial erasure");
                doc.Erase(new Point(40, 30), new Point(40, 60), 2); doc.EndErase();
                doc.Undo(6.7); Check(before.SequenceEqual(InkPixels(doc, 6.7)), tool + " restores the whole drag in one Undo");
                doc.Redo(6.7); Check(after.SequenceEqual(InkPixels(doc, 6.7)), tool + " restores the partial cut on Redo");
            }
            var dot = new InkDocument();
            dot.Add(Draw(Tool.Pen, new Point(40, 40), new Point(40, 40), 20));
            dot.Erase(new Point(40, 30), new Point(40, 30), 4, true); dot.EndErase();
            Check(!dot.Marks.Single().Intersects(new EllipseGeometry(new Point(40, 32), 1, 1)) &&
                dot.Marks[0].Intersects(new EllipseGeometry(new Point(40, 40), 1, 1)), "Grazing a dot shaves its edge");
            dot.Erase(new Point(40, 40), new Point(40, 40), 20, true); dot.EndErase();
            Check(dot.Marks.Count == 0, "Completely erased ink is removed");
            var layers = new InkDocument();
            var permanent = Draw(Tool.Pen, new Point(20, 40), new Point(80, 40), 8);
            var fading = Draw(Tool.Marker, new Point(20, 40), new Point(80, 40), 18);
            fading.Lifetime = 2;
            layers.Add(permanent); layers.Add(fading);
            layers.Erase(new Point(40, 35), new Point(40, 45), 4, true); layers.EndErase();
            var overlap = new EllipseGeometry(new Point(40, 40), 1, 1);
            Check(layers.Marks.Count == 2 && layers.Marks.All(m => !m.Intersects(overlap)),
                "One partial sweep cuts every overlapping layer");
            layers.Undo(3);
            Check(layers.Marks.Single() == permanent, "Undo restores surviving ink without reviving expired highlighter");
            layers.Redo(3);
            Check(!layers.Marks.Single().Intersects(overlap), "Redo reapplies the cut to surviving ink");
        }
        private static Mark Draw(Tool tool, Point from, Point to, int width)
        {
            var mark = new Mark { Tool = tool, Color = Colors.Red, Width = width }; mark.Move(from); mark.Move(to); return mark;
        }
        private static Color? BrushColor(Brush brush)
        {
            var solid = brush as SolidColorBrush;
            return solid == null ? (Color?)null : solid.Color;
        }
        private static void Pump()
        {
            Dispatcher.CurrentDispatcher.Invoke(new Action(delegate {}), DispatcherPriority.ApplicationIdle);
        }
        private static void Click(Button b)
        {
            if (b == null) throw new InvalidOperationException("Expected a visible button");
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump();
        }
        private static Button PopupButton(string name)
        {
            foreach (HwndSource source in PresentationSource.CurrentSources) {
                if (source.RootVisual == null || source.RootVisual is Window) continue;
                var b = FindButton(source.RootVisual, name); if (b != null) return b;
            }
            return null;
        }
        private static ScrollViewer MenuScroll(Button row)
        {
            DependencyObject node = row;
            while (node != null && !(node is ScrollViewer)) node = VisualTreeHelper.GetParent(node);
            return (ScrollViewer)node;
        }
        private static double HintEdge(string option, string hint, bool right)
        {
            var row = (Panel)PopupButton(option).Content;
            var text = row.Children.OfType<TextBlock>().Single(label => label.Text == hint);
            var edge = right ? text.ContentEnd.GetCharacterRect(LogicalDirection.Backward)
                : text.ContentStart.GetCharacterRect(LogicalDirection.Forward);
            return text.PointToScreen(right ? edge.TopRight : edge.TopLeft).X;
        }
        private static void VerifyHoverSwitch(Toolbar rail, double scale)
        {
            var visibility = FindButton(rail, UiText.InkVisibility);
            var pointer = FindButton(rail, CommandIds.Cursor);
            var hint = (ToolTip)visibility.ToolTip;
            // The private desktop has no hardware pointer. Start with the real tooltip window open.
            hint.PlacementTarget = visibility;
            hint.IsOpen = true;
            Pump();
            Check(hint.IsOpen && PresentationSource.FromVisual(hint) != null, "Ink visibility hint is on screen before switching tools");
            HoverEvent(visibility, WpfMouse.MouseLeaveEvent);
            HoverEvent(pointer, WpfMouse.MouseEnterEvent);
            Check(!hint.IsOpen, "Leaving Visibility dismisses its hint before the Pointer flyout delay");
            WaitForUi(Timing.HoverDelay);
            Check(!hint.IsOpen && PopupButton(UiText.HighlightedCursor) != null, "Pointer options open without the previous Visibility hint");
            hint.ClearValue(ToolTip.PlacementTargetProperty);
            HoverEvent(pointer, WpfMouse.MouseLeaveEvent);
            rail.HideFlyout();
            var board = FindButton(rail, UiText.Whiteboard);
            var clear = FindButton(rail, UiText.ClearScreen);
            var clearHint = (ToolTip)clear.ToolTip;
            for (int visit = 1; visit <= 2; visit++) {
                HoverEvent(board, WpfMouse.MouseEnterEvent);
                WaitForUi(TimeSpan.FromMilliseconds(Timing.TooltipDelayMilliseconds));
                Check(PopupButton(UiText.Blackboard) != null, "Drawing surface opens on hover " + visit);
                HoverEvent(board, WpfMouse.MouseLeaveEvent);
                HoverEvent(clear, WpfMouse.MouseEnterEvent);
                WaitForUi(TimeSpan.FromMilliseconds(Timing.TooltipDelayMilliseconds));
                Check(clearHint.IsOpen && PresentationSource.FromVisual(clearHint) != null &&
                    FindText(clearHint, UiText.ClearScreen) && PopupButton(UiText.Blackboard) == null,
                    "Clear screen hint is visible on hover " + visit + " at " + scale * 100 + "%");
                WaitForUi(Timing.DismissDelay);
                Check(clearHint.IsOpen, "Clear screen hint stays visible while the pointer is still");
                HoverEvent(clear, WpfMouse.MouseLeaveEvent);
                Check(!clearHint.IsOpen, "Clear screen hint closes when the pointer leaves");
            }
            foreach (string name in new[] { UiText.ClearScreen, AppInfo.Name, UiText.InkColors })
                Check(FindButton(rail, name).ToolTip is ToolTip, name + " retains its hover hint");
            Button previous = null;
            HwndSource original = null;
            Rect bounds = Rect.Empty;
            foreach (var row in new[] { "Pen", "Line", "Pen", "Line" }) {
                var tool = FindButton(rail, row);
                if (previous != null) {
                    HoverEvent(previous, WpfMouse.MouseLeaveEvent);
                    HoverEvent(clear, WpfMouse.MouseEnterEvent);
                    HoverEvent(clear, WpfMouse.MouseLeaveEvent);
                }
                HoverEvent(tool, WpfMouse.MouseEnterEvent);
                Check(tool.ToolTip == null, row + " has no hint while its hover flyout is pending");
                previous = tool;
                WaitForUi(Timing.HoverDelay);
                var option = PopupButton(row == "Pen" ? "Highlighter" : "Ellipse");
                Check(option != null, row + " hover shows its own options at " + scale * 100 + "%");
                var source = (HwndSource)PresentationSource.FromVisual(option);
                var root = (FrameworkElement)source.RootVisual;
                var rect = new Rect(root.PointToScreen(new Point()), root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight)));
                if (original == null) { original = source; bounds = rect; }
                Check(source == original && rect == bounds, "Hover switch keeps the same native popup position and size");
            }
            HoverEvent(previous, WpfMouse.MouseLeaveEvent);
            var pen = FindButton(rail, "Pen");
            HoverEvent(pen, WpfMouse.MouseEnterEvent);
            HoverEvent(pen, WpfMouse.MouseLeaveEvent);
            WaitForUi(Timing.DismissDelay);
            Check(PopupButton("Highlighter") == null && PopupButton("Ellipse") == null, "Leaving cancels a pending hover and dismisses the old flyout");
        }
        private static void HoverEvent(UIElement element, RoutedEvent hoverEvent)
        {
            element.RaiseEvent(new MouseEventArgs(WpfMouse.PrimaryDevice, 0) { RoutedEvent = hoverEvent });
        }
        private static void VerifyPenSizeBadge(Studio studio, double scale)
        {
            int original = studio.Prefs.Width;
            studio.Run("Pen"); studio.Run("Size1");
            var button = FindButton(studio.Rail, "Pen size");
            var badge = (FrameworkElement)button.Content;
            var toolbar = (FrameworkElement)studio.Rail.Content;
            var hwnd = new WindowInteropHelper(studio.Rail).Handle;
            int maximum = InkSettings.MaximumWidth;
            double previousDiameter = 0;
            for (int step = 0; step <= 2 * (maximum - 1); step++) {
                bool increasing = step < maximum;
                int width = maximum - Math.Abs(maximum - 1 - step);
                if (step > 0) Wheel(hwnd, (short)(increasing ? WindowsApi.WheelDelta : -WindowsApi.WheelDelta));
                toolbar.UpdateLayout();
                if (AutomationProperties.GetItemStatus(button) != width + UiText.PixelSuffix)
                    throw new InvalidOperationException("Wrong pen width after wheel input at " + width);

                var layers = VisualTreeHelper.GetDrawing(badge).Children;
                if (layers.Count != 1 || !(((GeometryDrawing)layers[0]).Geometry is EllipseGeometry))
                    throw new InvalidOperationException("Expected only a circle for pen size " + width);
                Rect circle = layers[0].Bounds;
                var center = new Point(button.ActualWidth / 2, button.ActualHeight / 2);
                var midpoint = badge.TranslatePoint(new Point(circle.X + circle.Width / 2, circle.Y + circle.Height / 2), button);
                if ((midpoint - center).Length > .001)
                    throw new InvalidOperationException("Off-center pen circle at " + width);
                if (increasing ? circle.Width <= previousDiameter : circle.Width >= previousDiameter)
                    throw new InvalidOperationException("Pen circle failed to resize at " + width);
                previousDiameter = circle.Width;
            }
            Check(true, "Pen sizes 1 through 64 show only a centered, resizing circle at " + scale * 100 + "%");
            studio.Run("Size" + original); studio.Run("Cursor");
        }
        private static void VerifyBoards(Studio studio)
        {
            var screens = Forms.Screen.AllScreens;
            var desktop = Forms.SystemInformation.VirtualScreen;
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            Point origin = studio.Rail.PointToScreen(new Point());
            foreach (var board in new[] { Board.Black, Board.White }) {
                studio.Run(board.ToString());
                var brush = board == Board.White ? ThemeColors.Whiteboard : ThemeColors.Blackboard;
                foreach (var screen in screens) {
                    var monitor = screen.Bounds;
                    Desktop.Place(studio.Rail, monitor.Left + 40, monitor.Top + 40); Pump();
                    var drawing = VisualTreeHelper.GetDrawing(surface).Children.OfType<GeometryDrawing>()
                        .Single(d => d.Brush == brush);
                    var expected = new Rect(monitor.Left - desktop.Left, monitor.Top - desktop.Top, monitor.Width, monitor.Height);
                    Check(drawing.Bounds == expected, Studio.TitleOf(board.ToString()) + " covers only the toolbar monitor " + screen.DeviceName);

                    foreach (var other in screens.Where(s => s.DeviceName != screen.DeviceName)) {
                        var paper = NewFrame();
                        var area = new Drawing.Rectangle(other.Bounds.Location, new Drawing.Size(paper.PixelWidth, paper.PixelHeight));
                        Check(Pixel(studio.Compose(paper, area), 2, 2)[2] == 23,
                            "The board leaves the other monitor's desktop background visible in a capture");
                    }
                }
                studio.Run(CommandIds.Desktop);
                VerifyBoardPreference(studio, board);
            }
            Desktop.Place(studio.Rail, origin.X, origin.Y); Pump();
        }
        private static void VerifyBoardPreference(Studio studio, Board expected)
        {
            Preferences saved;
            using (var file = File.OpenRead(studio.Prefs.StoragePath))
                saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
            saved.StoragePath = studio.Prefs.StoragePath;
            var restarted = new Studio(saved);
            try {
                restarted.Rail.Show(); Pump();
                Check(restarted.Board == Board.Desktop, "Wordsmith starts on the desktop");
                Click(FindButton(restarted.Rail, Studio.TitleOf(expected.ToString())));
                Check(restarted.Board == expected, "The Drawing surface button opens the remembered " + Studio.TitleOf(expected.ToString()));
            } finally {
                restarted.Rail.Close(); restarted.Overlay.Close();
            }
        }
        private static void VerifyMonitors(Studio studio, IntPtr overlayHandle)
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
            var surface = ((Canvas)studio.Overlay.Content).Children[0];
            var rail = studio.Rail;
            Point previous = rail.PointToScreen(new Point());
            // The native mouse messages use physical client pixels, even on the secondary display.
            var samples = screens.Select(s => new Point(s.Bounds.Left + s.Bounds.Width / 2 - bounds.Left,
                s.Bounds.Top + s.Bounds.Height / 2 - bounds.Top)).ToArray();
            foreach (var p in samples)
                Check((surface.PointToScreen(p) - new Point(bounds.Left + p.X, bounds.Top + p.Y)).Length < 1,
                    "Ink surface maps one-to-one to monitor pixels");
            string originalColor = studio.Prefs.Color;
            studio.Run("White"); studio.Run("Pen"); studio.SetColor("#FF0000");
            Point start = samples.First(), end = samples.Last();
            Pump();
            Mouse(overlayHandle,0x0200,0,(int)start.X,(int)start.Y);
            Mouse(overlayHandle,0x0201,1,(int)start.X,(int)start.Y);
            foreach (var p in samples) Mouse(overlayHandle,0x0200,1,(int)p.X,(int)p.Y);
            Mouse(overlayHandle,0x0202,0,(int)end.X,(int)end.Y);
            var stroke = studio.Document.Marks.Single();
            Check((stroke.Points.First()-start).Length < 1 && (stroke.Points.Last()-end).Length < 1,
                "Captured pen drag follows native pixel positions across displays");
            VerifyScreenshotOptions(studio, bounds, samples);
            studio.Run("Undo"); studio.Run("White"); studio.Run("Cursor"); studio.SetColor(originalColor);
            var dialog = new Details(studio, "Settings") { Owner = rail }; dialog.Show(); Pump();
            foreach (var screen in screens) {
                var area = screen.WorkingArea;
                Desktop.Place(rail, area.Right - 100, area.Top + 20);
                Pump(); rail.KeepOnScreen(); Pump();
                Point origin = rail.PointToScreen(new Point());
                double scale = Desktop.MonitorScale(new Point(area.Left, area.Top));
                Check(Desktop.WorkArea(origin).Left == area.Left && VisualTreeHelper.GetDpi(rail).DpiScaleX == scale,
                    "Toolbar renders at " + scale * 100 + "% on " + screen.DeviceName);
                VerifyPenSizeBadge(studio, scale);
                Click(FindButton(rail, "Pen size"));
                var option = PopupButton("Medium");
                var menuPoint = option.PointToScreen(new Point());
                Check(area.Contains((int)menuPoint.X, (int)menuPoint.Y) && menuPoint.X < origin.X &&
                    VisualTreeHelper.GetDpi(option).DpiScaleX == scale, "Menu opens beside toolbar at monitor DPI");
                rail.HideFlyout();
                var alignmentShape = CustomShape.Create(Guid.NewGuid().ToString("N"), "Custom shape for alignment", new StrokeCollection {
                    new Stroke(new StylusPointCollection(new[] { new Point(20, 20), new Point(100, 60) }))
                });
                studio.Prefs.CustomShapes.Add(alignmentShape);
                Click(FindButton(rail, "Line"));
                var shapeRow = PopupButton(alignmentShape.Name);
                var shapePanel = (Border)((Panel)shapeRow.Parent).Parent;
                Point shapeCorner = shapePanel.PointToScreen(new Point(shapePanel.ActualWidth, 0));
                Check(shapeCorner.X <= origin.X, "The Shapes panel does not overlap the toolbar at " + scale * 100 + "% (right edge " + shapeCorner.X + ", rail " + origin.X + ")");
                shapeRow.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                    { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
                Pump();
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var prompt = Application.Current.Windows.OfType<ConfirmationDialog>().Single();
                    try {
                        Point promptCorner = prompt.PointToScreen(new Point(prompt.ActualWidth, 0));
                        Check((promptCorner - shapeCorner).Length <= 1.5 && VisualTreeHelper.GetDpi(prompt).DpiScaleX == scale,
                            "The delete confirmation aligns with the Shapes panel at " + scale * 100 + "%");
                    } finally { Click(FindButton(prompt, "Cancel")); }
                }), DispatcherPriority.ApplicationIdle);
                Choose(shapeRow.ContextMenu, "Delete");
                studio.Prefs.CustomShapes.Remove(alignmentShape);
                rail.HideFlyout();
                VerifyHoverSwitch(rail, scale);
                var dialogOrigin = dialog.PointToScreen(new Point());
                Check(area.Contains((int)dialogOrigin.X, (int)dialogOrigin.Y) && VisualTreeHelper.GetDpi(dialog).DpiScaleX == scale,
                    "Settings opens on toolbar monitor at monitor DPI");
                var replace = new ConfirmationDialog(rail, "Replace current drawing", "Replace the drawing?", "Replace");
                replace.Show(); Pump();
                var settingsEdge = dialog.PointToScreen(new Point(dialog.ActualWidth, 0));
                var replaceEdge = replace.PointToScreen(new Point(replace.ActualWidth, 0));
                Check((replaceEdge - settingsEdge).Length <= 1.5 && replaceEdge.X < origin.X &&
                    VisualTreeHelper.GetDpi(replace).DpiScaleX == scale,
                    "Replace aligns with the top and right edges of Settings at " + scale * 100 + "%");
                replace.Close();
                var picker = new InkColorPicker(rail, Colors.White);
                picker.Show(); Pump();
                var pickerCorner = picker.PointToScreen(new Point(picker.ActualWidth, picker.ActualHeight));
                var railCorner = rail.PointToScreen(new Point(0, rail.ActualHeight));
                Check(Math.Abs(pickerCorner.Y - railCorner.Y) <= 1 &&
                    Math.Abs(pickerCorner.X - (railCorner.X - ToolbarLayout.DialogGap * scale)) <= 1 &&
                    VisualTreeHelper.GetDpi(picker).DpiScaleX == scale,
                    "The picker opens beside and bottom-aligned with the toolbar at " + scale * 100 + "%");
                var pickerRoot = (Border)picker.Content;
                foreach (string channel in new[] { "Red", "Green", "Blue" }) {
                    var box = (TextBox)pickerRoot.FindName(channel);
                    box.Focus(); box.CaretIndex = box.Text.Length; Pump();
                    Rect first = box.GetRectFromCharacterIndex(0);
                    Rect last = box.GetRectFromCharacterIndex(2, true);
                    Check(box.ActualWidth <= 50 && box.Text == "255" && box.HorizontalOffset == 0 && first.Left >= 0 &&
                        !last.IsEmpty && last.Right < box.ActualWidth - 2, channel + " displays all three digits at " + scale * 100 + "%");
                }
                var hex = (TextBox)pickerRoot.FindName("Hex");
                foreach (string value in new[] { "#8D8092C6", "#DDDDDDDD", "#FFFFFFFF" }) {
                    hex.Text = value;
                    hex.Focus(); hex.CaretIndex = hex.Text.Length; Pump();
                    var hexEnd = hex.GetRectFromCharacterIndex(hex.Text.Length - 1, true);
                    Check(hex.ActualWidth <= 90 && hex.HorizontalOffset == 0 && !hexEnd.IsEmpty &&
                        hexEnd.Right + hex.Padding.Right + 1 <= hex.ActualWidth,
                        "Hex fully displays " + value + " at " + scale * 100 + "%");
                }
                double gap = ToolbarLayout.DialogGap * scale;
                var selection = new Rect(area.Left + area.Width / 2.0, area.Top + 40, 30, 30);
                Desktop.PlaceBesideSelection(picker, selection); Pump();
                Check(Math.Abs(picker.PointToScreen(new Point(picker.ActualWidth, 0)).X - (selection.Left - gap)) <= 1,
                    "The fill picker prefers the left side when both sides have room at " + scale * 100 + "%");
                selection.X = area.Left + 8;
                Desktop.PlaceBesideSelection(picker, selection); Pump();
                Check(Math.Abs(picker.PointToScreen(new Point()).X - (selection.Right + gap)) <= 1,
                    "The fill picker opens on the right when the selection is near the left edge at " + scale * 100 + "%");
                picker.Close();
                Desktop.Place(rail, origin.X - 40, origin.Y + 36); Pump();
                var moved = dialog.PointToScreen(new Point());
                Check(Math.Abs(moved.X - dialogOrigin.X + 40) <= 1 && Math.Abs(moved.Y - dialogOrigin.Y - 36) <= 1,
                    "Open Settings follows the toolbar in physical pixels");
                dialog.Select(CommandIds.Shortcuts); Pump();
                VerifyBlockIconRendering(dialog);
                dialog.Select(CommandIds.Settings); Pump();
            }
            dialog.Close();
            Desktop.Place(rail, previous.X, previous.Y); Pump(); rail.KeepOnScreen();
        }
        private static void VerifyBlockIconRendering(Details dialog)
        {
            var content = (FrameworkElement)dialog.Content;
            DpiScale dpi = VisualTreeHelper.GetDpi(content);
            var image = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * dpi.DpiScaleX),
                (int)Math.Ceiling(content.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            image.Render(content);
            int width = (int)Math.Round(DetailsLayout.ShortcutIconSize * dpi.DpiScaleX);
            int height = (int)Math.Round(DetailsLayout.ShortcutIconSize * dpi.DpiScaleY);
            var samples = new[] { UiText.ShowHideInk, UiText.CursorModes, UiText.FadingInk }.Select(name => {
                var icon = (FrameworkElement)FindButton(dialog, UiText.DisableShortcutFor + name).Content;
                Point origin = icon.TranslatePoint(new Point(), content);
                var pixels = new byte[width * height * 4];
                image.CopyPixels(new Int32Rect((int)Math.Round(origin.X * dpi.DpiScaleX),
                    (int)Math.Round(origin.Y * dpi.DpiScaleY), width, height), pixels, width * 4, 0);
                return pixels;
            }).ToArray();
            // WPF antialiasing can vary slightly between rows at fractional DPI.
            Check(samples[0].Where((value, index) => index % 4 == 1).Distinct().Count() > 1 &&
                samples.Skip(1).All(pixels => pixels.Zip(samples[0], (actual, expected) => Math.Abs(actual - expected)).All(delta => delta <= 5)),
                "Block icons render consistently across rows at " + dpi.DpiScaleX * 100 + "%");
        }
        private static void VerifySpelling(Studio studio, IntPtr hwnd, AnnotationBox edit)
        {
            var overlay = studio.Overlay;
            var button = FindButton(overlay, UiText.SpellCheck);
            Check(!studio.Prefs.SpellCheck && edit.ContextMenu == null && button != null,
                "Spell check is opt-in and leaves the standard editor menu alone when off");
            Check(WindowsSpelling.Language('م', "en-US") == "ar-SA" && WindowsSpelling.Language('ש', "en-US") == "he-IL" &&
                WindowsSpelling.Language('m', "he-IL") == "en-US" && WindowsSpelling.Language('m', "en-GB") == "en-GB",
                "Spelling follows the keyboard and switches scripts for mixed English, Arabic and Hebrew");
            Click(FindButton(overlay, "Text styles"));
            Click(PopupButton("Plain"));
            edit.Text = "mispelled test mispelled";
            Click(button);
            var layer = AdornerLayer.GetAdornerLayer(edit);
            Check(layer != null && layer.GetAdorners(edit) != null, "Spell check attaches editor-only feedback");
            var marks = layer.GetAdorners(edit).OfType<SpellingMarks>().Single();
            WaitForSpelling(marks);
            Check(marks.Issues.Count == 2 && marks.Issues[0].Start == 0 && marks.Issues[1].Start == 15 &&
                marks.Issues[0].Word == "mispelled", "Windows finds both misspellings");
            Check(VisualTreeHelper.GetDrawing(marks) != null && !studio.Prefs.SpellCheck, "The temporary check draws marks without changing Settings");

            edit.Text = "mispelled $mispelled$ mispelled";
            Check(marks.Issues.Count == 2 && marks.Issues[1].Start == 22,
                "Inline math skips spelling while preserving offsets in surrounding prose");
            edit.Select(10, 1); edit.SelectedText = "";
            edit.CaretIndex = edit.Text.Length;
            Check(marks.Issues.Count == 3 && marks.Issues[1].Start == 10,
                "Deleting an opening delimiter restores spelling when the caret leaves the exposed word");
            edit.Text = "mispelled test mispelled";

            var prefix = new string(' ', 5000);
            string sample = prefix + "left,can’t.tail";
            int start = prefix.Length + 8, end = start + 1;
            WindowsSpelling.ExpandRange(sample, ref start, ref end);
            Check(start == prefix.Length + 5 && end == sample.IndexOf('.') &&
                WindowsSpelling.Words(sample, start, end).Single().Value == "can’t",
                "A local spelling scan includes apostrophes without reading adjacent words");

            sample = "left,word_2.tail";
            start = end = 7;
            WindowsSpelling.ExpandRange(sample, ref start, ref end);
            Check(start == 5 && end == 11 && !WindowsSpelling.Words(sample, start, end).Any(),
                "Editing an identifier keeps digits and underscores in the local scan");

            var before = marks.Issues[0];
            var after = marks.Issues[1];
            edit.Select(12, 0);
            edit.SelectedText = "x";
            Check(marks.Issues.Count == 2 && marks.Issues[0] == before && before.Start == 0 &&
                marks.Issues[1] == after && after.Start == 16,
                "Typing inside a middle word preserves earlier marks and shifts later ones in place");
            edit.Select(12, 1);
            edit.SelectedText = "";
            Check(marks.Issues.Count == 2 && marks.Issues[0] == before && marks.Issues[1] == after && after.Start == 15,
                "Deleting a character shifts later spelling marks back without rebuilding them");

            edit.Text = "mispelledmispelled";
            edit.Select(9, 0);
            edit.SelectedText = " ";
            Check(marks.Issues.Count == 2 && marks.Issues[0].Start == 0 && marks.Issues[1].Start == 10,
                "Splitting a word restores both cached errors");
            edit.Select(9, 1);
            edit.SelectedText = "";
            Check(marks.Issues.Count == 1 && marks.Issues[0].Word == edit.Text,
                "Joining two errors replaces both marks with the merged word");
            edit.Select(edit.Text.Length, 0);
            edit.SelectedText = " ";
            Check(marks.Issues.Count == 1 && marks.Issues[0].Word == "mispelledmispelled",
                "A space preserves a visible wave while the correction is pending");
            edit.Text = "test speling  speling";
            edit.Select(0, 0);
            edit.SelectedText = "a ";
            edit.Select(7, 8);
            edit.SelectedText = "";
            WaitForSpelling(marks);
            Check(marks.Issues.Count == 1 && marks.Issues[0].Word == "speling" && marks.Issues[0].Start == 8,
                "A pending spelling result follows the surviving occurrence through insertion and deletion");
            edit.Text = "mispelled test mispelled";
            Pump();
            var underlineButton = FindButton(overlay, "Underline (Ctrl+U)");
            Click(underlineButton);
            Check(edit.Typing.Style.Decorations.Contains(TextDecorations.Underline[0]) &&
                !VisualTreeHelper.GetDrawing(marks).Bounds.IsEmpty && edit.IsKeyboardFocused,
                "Underline preserves spelling waves without a focus change");
            var waveBounds = VisualTreeHelper.GetDrawing(marks).Bounds;
            overlay.Focus(); Pump(); edit.Focus(); Pump();
            Check(VisualTreeHelper.GetDrawing(marks).Bounds == waveBounds,
                "The spelling wave has the same bounds before and after refocusing an underlined draft");
            Click(underlineButton);
            Action<int> openAt = position => {
                var rect = edit.GetRectFromCharacterIndex(position);
                var p = edit.TranslatePoint(new Point(rect.Left, rect.Top + rect.Height / 2), (Canvas)overlay.Content);
                RightClickOverlay(studio, hwnd, (int)p.X, (int)p.Y);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!edit.ContextMenu.IsOpen && clock.Elapsed.TotalSeconds < 2) WaitForUi(TimeSpan.FromMilliseconds(20));
                Check(edit.ContextMenu.IsOpen && !edit.ContextMenu.Items.OfType<MenuItem>().Any(i => (string)i.Header == "Checking spelling…"),
                    "The spelling menu opens without a loading row");
            };
            Action open = delegate {
                openAt(3);
                Check(edit.ContextMenu.Items.OfType<MenuItem>().Any(i => (string)i.Header == "misspelled"),
                    "Right-click on the marked word offers a correction");
            };
            edit.Text = "";
            Action<string> type = text => {
                foreach (char c in text) SendMessage(hwnd, 0x0102, new IntPtr(c), new IntPtr(1));
                Pump();
            };
            type("hellllo");
            WaitForUi(TimeSpan.FromMilliseconds(400));
            Check(edit.Text == "hellllo" && marks.Issues.Count == 0, "An unfinished word is not checked during a typing pause");
            type(" ");
            WaitForSpelling(marks);
            Check(marks.Issues.Count == 1 && marks.Issues[0].Word == "hellllo", "Space checks the completed word");
            type("hellllo");
            WaitForUi(TimeSpan.FromMilliseconds(400));
            Check(marks.Issues.Count == 1, "Typing a second copy leaves the first error visible and defers the new word");
            var firstWord = edit.GetRectFromCharacterIndex(2);
            var click = edit.TranslatePoint(new Point(firstWord.Left, firstWord.Top + firstWord.Height / 2), (Canvas)overlay.Content);
            DragOnOverlay(hwnd, (int)click.X, (int)click.Y, (int)click.X, (int)click.Y);
            Check(marks.Issues.Count == 2, "Clicking elsewhere checks the second occurrence");
            openAt(2);
            var firstPopup = edit.ContextMenu.PointToScreen(new Point());
            edit.ContextMenu.IsOpen = false; Pump();
            var lookup = studio.Suggestions.For(marks.Issues[0]);
            Check(lookup == studio.Suggestions.For(marks.Issues[1]), "Both occurrences share the same suggestion request");
            openAt(10);
            Check(edit.ContextMenu.PointToScreen(new Point()).X > firstPopup.X,
                "A cached menu opens by the second occurrence rather than the first");
            edit.ContextMenu.IsOpen = false; Pump();
            edit.Select(4, 2);
            edit.SelectedText = "";
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (marks.Issues.Count != 1 && timer.Elapsed.TotalSeconds < 3) WaitForUi(TimeSpan.FromMilliseconds(20));
            Check(edit.Text == "hello hellllo" && marks.Issues.Count == 1 && marks.Issues[0].Start == 6,
                "Correcting a marked word clears only its wave before leaving it");
            edit.Text = "mispelled test mispelled";
            WaitForSpelling(marks);
            edit.Select(4, 5);
            Click(FindButton(overlay, "Bold (Ctrl+B)"));
            edit.CaretIndex = edit.Text.Length;
            Check(marks.Issues.Count == 2 && edit.Value.At(5).Style.Bold, "Spelling spans formatted text without splitting a word");
            Save(RenderOverlayRegion(edit), "mixed-spelling.png");
            open();
            Save(RenderPopup(edit.ContextMenu), "spelling-menu.png");
            Choose(edit.ContextMenu, "misspelled");
            Check(edit.Text == "misspelled test mispelled", "Choosing a suggestion changes only that occurrence");
            Check(!edit.Value.At(0).Style.Bold && edit.Value.At(5).Style.Bold && !edit.Value.At(16).Style.Bold,
                "A spelling correction preserves emphasis on unchanged letters and other occurrences");
            edit.Undo(); Pump();
            Check(edit.Text == "mispelled test mispelled", "A spelling correction is one editor undo");
            WaitForSpelling(marks);
            open(); Choose(edit.ContextMenu, "Ignore");
            Check(marks.Issues.Count == 1 && marks.Issues[0].Start == 15, "Ignore leaves the second occurrence marked");
            edit.Text = "test";
            edit.Text = "mispelled test mispelled";
            WaitForSpelling(marks);
            open(); Choose(edit.ContextMenu, "Ignore all");
            Check(marks.Issues.Count == 0 && studio.Prefs.SpellingWords.Count == 0, "Ignore all is temporary");
            edit.Text = "mispelled";
            Click(button);
            Check(edit.ContextMenu == null && (layer.GetAdorners(edit) ?? new Adorner[0]).Length == 0,
                "Turning spell check off removes the marks and cancels pending work");
            studio.Prefs.SpellCheck = true;
            overlay.FinishText(false);
            studio.Run("Text"); Pump();
            DragOnOverlay(hwnd, 25, 25, 25, 25);
            edit = (AnnotationBox)Keyboard.FocusedElement;
            layer = AdornerLayer.GetAdornerLayer(edit);
            Check(edit.ContextMenu != null && layer.GetAdorners(edit) != null, "Enabling the preference checks new drafts");
            marks = layer.GetAdorners(edit).OfType<SpellingMarks>().Single();
            edit.Text = "mispelled مرحبا שלום";
            WaitForSpelling(marks);
            open(); Choose(edit.ContextMenu, "Add to dictionary");
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var settings = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(settings.SpellingWords.Contains("mispelled") && !marks.Issues.Any(i => i.Word == "mispelled"),
                    "Adding a word removes its marks and saves it to the app dictionary");
            }
            edit.Text = "שלום שלווווווווום مرحبااااااااااا mispelled speling";
            WaitForSpelling(marks);
            Check(!marks.Issues.Any(i => i.Word == "mispelled") && marks.Issues.Any(i => i.Word == "speling"),
                "A saved word stays accepted during mixed-language edits");
            var bar = ((Canvas)overlay.Content).Children.OfType<Border>().Single(b => FindButton(b, UiText.SpellCheck) != null);
            Save(RenderOverlayRegion(bar), "spelling-toolbar.png");
            studio.Prefs.SpellingWords.Clear();
            studio.Prefs.SpellCheck = false;
            studio.SavePreferences();
            overlay.SetSpellCheck(false);
            edit.Text = "";
        }

        private static void WaitForSpelling(SpellingMarks marks)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (marks.Issues.Count == 0 && clock.Elapsed.TotalSeconds < 8) WaitForUi(TimeSpan.FromMilliseconds(40));
        }

        private static void VerifyHighlightMode(Studio studio)
        {
            var toggle = FindButton(studio.Overlay, "Highlight mode");
            var background = FindButton(studio.Overlay, "Background color and opacity");
            var band = ((Grid)toggle.Content).Children.OfType<Border>().Single();
            Func<string> mode = () => AutomationProperties.GetItemStatus(toggle);
            var bar = ((Canvas)studio.Overlay.Content).Children.OfType<Border>().Single(b => FindButton(b, "Text styles") != null);
            Func<Color> current = () => ((SolidColorBrush)background.BorderBrush).Color;
            Action<string, string> pick = (hex, action) => {
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                    if (hex == null) Click(FindButton(picker, "No background"));
                    else ((TextBox)((Border)picker.Content).FindName("Hex")).Text = hex;
                    Click(FindButton(picker, action));
                }), DispatcherPriority.ApplicationIdle);
                Click(background);
            };

            Check((string)((ToolTip)toggle.ToolTip).Content == "Highlight mode" &&
                mode() == "Off" && toggle.Background == Brushes.Transparent, "H starts off with the Highlight mode tooltip");
            Save(RenderOverlayRegion(bar), "highlight-off.png");
            Click(toggle);
            Check(mode() == "Line highlight" && current() == Theme.ColorOf(InkColors.Yellow) &&
                band.Height < band.Width && band.Background == ThemeColors.Mint, "H starts a yellow line highlight and shows a stripe");
            Save(RenderOverlayRegion(bar), "highlight-line.png");
            pick("#E28223CC", "Apply");
            var orange = Color.FromArgb(204, 226, 130, 35);
            Check(mode() == "Line highlight" && current() == orange, "Applying a color keeps line mode active");
            pick(null, "Cancel");
            Check(mode() == "Line highlight" && current() == orange, "Canceling No background preserves line mode");
            Click(toggle);
            Check(mode() == "Full background" && current() == orange && band.Height == band.Width,
                "One click fills the full background with the same color and opacity and shows a square");
            Save(RenderOverlayRegion(bar), "highlight-full.png");
            Click(toggle);
            Check(mode() == "Off" && current().A == 0 && toggle.Background == Brushes.Transparent,
                "The third click turns highlighting off and clears the swatch");
            Click(toggle);
            Check(mode() == "Line highlight" && current() == orange, "The next cycle reuses the last color and opacity");
            pick(null, "Apply");
            Check(mode() == "Off" && current().A == 0, "No background goes directly from line mode to off");

            pick("#12345680", "Apply");
            var blue = Color.FromArgb(128, 18, 52, 86);
            Check(mode() == "Full background" && current() == blue, "Picking a background while off selects full mode");
            pick("#445566FF", "Cancel");
            Check(mode() == "Full background" && current() == blue, "Cancel preserves full mode and its color");
            Click(toggle);
            Click(toggle);
            Check(mode() == "Line highlight" && current() == blue, "A full background cycles through off to the same line color");
            Click(toggle);
            pick(null, "Apply");
            Check(mode() == "Off" && current().A == 0, "No background turns full mode off");
        }

        // CaretIndex can be correct even while WPF still paints the caret at the old offset.
        private static Visual FindCaretVisual(DependencyObject node)
        {
            if (node.GetType().Name == "CaretSubElement") return (Visual)node;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) {
                var caret = FindCaretVisual(VisualTreeHelper.GetChild(node, i));
                if (caret != null) return caret;
            }
            return null;
        }
        private static void VerifyFontSearchCaret(TextBox search)
        {
            var popup = (HwndSource)PresentationSource.FromVisual(search);
            Func<double> caretX = () => FindCaretVisual(popup.RootVisual).TransformToVisual(search).Transform(new Point()).X;
            double start = caretX();
            Action<string> type = query => {
                foreach (char c in query) SendMessage(popup.Handle, 0x0102, new IntPtr(c), new IntPtr(1));
                Pump();
            };
            Action<string> checkCleared = gesture => Check(search.IsKeyboardFocused && search.Text.Length == 0 &&
                search.CaretIndex == 0 && Math.Abs(caretX() - start) < 1,
                gesture + " returns the visible font search caret to the start");
            // A correct final position can hide a frame where the text outruns the caret.
            double firstFrame = double.NaN;
            EventHandler onFrame = delegate {
                if (double.IsNaN(firstFrame) && search.Text == "a") firstFrame = caretX();
            };
            CompositionTarget.Rendering += onFrame;
            try { type("a"); }
            finally { CompositionTarget.Rendering -= onFrame; }
            Check(Math.Abs(firstFrame - search.GetRectFromCharacterIndex(1).X) < 1,
                "The font search caret moves on the first frame with the typed letter");
            type("rial");
            Check(caretX() > start, "Typing a font name moves the visible caret");
            WithModifier(0x11, 0xA2, () => PressKey(popup.Handle, 8, 0x000E0001));
            checkCleared("Ctrl+Backspace");
            type("q");
            PressKey(popup.Handle, 8, 0x000E0001);
            checkCleared("Backspace");
            type("consolas");
            search.SelectAll();
            PressKey(popup.Handle, 0x2E, 0x01530001);
            checkCleared("Delete on selected text");
            type(new string('w', 48));
            WithModifier(0x11, 0xA2, () => PressKey(popup.Handle, 8, 0x000E0001));
            checkCleared("Ctrl+Backspace after horizontal scrolling");
            type("arial");
            WithModifier(0x11, 0xA2, () => PressKey(popup.Handle, 0x41, 0x001E0001));
            Check(search.SelectedText == "arial", "Ctrl+A selects the font search query");
            type("a");
            Check(search.Text == "a" && search.SelectionLength == 0 && search.CaretIndex == 1 &&
                Math.Abs(caretX() - search.GetRectFromCharacterIndex(1).X) < 1,
                "Replacing a selected font query puts the visible caret after the new letter");
            type("b");
            Check(search.Text == "ab", "Typing continues after the replacement letter");
            search.Clear();
            Pump();
        }
        // Include list markers, box fill and spelling adorners in the capture.
        private static BitmapSource RenderOverlayRegion(FrameworkElement control)
        {
            Pump();
            var window = Window.GetWindow(control);
            var area = new Rect(control.TranslatePoint(new Point(), window), control.RenderSize);
            area.Inflate(6, 6);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) {
                dc.DrawRectangle(ThemeColors.Surface, null, new Rect(area.Size));
                dc.DrawRectangle(new VisualBrush(window) { Viewbox = area, ViewboxUnits = BrushMappingMode.Absolute },
                    null, new Rect(area.Size));
            }
            var image = new RenderTargetBitmap((int)Math.Ceiling(area.Width), (int)Math.Ceiling(area.Height),
                96, 96, PixelFormats.Pbgra32);
            image.Render(visual);
            return image;
        }

        private static void VerifyAutomaticTextWidth(Studio studio, IntPtr hwnd)
        {
            studio.Run("Size3");
            studio.Run("Text");
            Pump();
            DragOnOverlay(hwnd, 100, 150, 100, 150);
            var edit = (AnnotationBox)Keyboard.FocusedElement;
            double width = edit.ActualWidth, height = edit.ActualHeight;
            var origin = edit.GetRectFromCharacterIndex(0).TopLeft;
            // Inspect each intermediate layout. The last letter alone can hide
            // a word that wrapped for one keystroke before the box grew.
            foreach (char c in "hello world") {
                SendMessage(hwnd, 0x0102, new IntPtr(c), new IntPtr(1));
                Pump();
                var last = edit.GetRectFromCharacterIndex(edit.Text.Length - 1, true);
                Check(edit.ActualHeight == height && last.Top == origin.Y &&
                    edit.GetRectFromCharacterIndex(0).TopLeft == origin,
                    "Automatic width keeps the line and its origin stable after typing " + edit.Text);
            }
            Check(edit.ActualWidth > width && edit.Text == "hello world", "The editor grows past its initial width");
            PressKey(hwnd, 0x1B, 0x00010001);
        }

        private static void VerifyListDeletion(Studio studio, IntPtr hwnd, AnnotationBox edit)
        {
            Action backspace = () => PressKey(hwnd, 0x08, 0x000E0001);
            foreach (var list in new[] { ParagraphList.Bullets, ParagraphList.Numbers }) {
                var button = FindButton(studio.Overlay, list == ParagraphList.Bullets ? "Bulleted list" : "Numbered list");
                edit.Text = "One\r\nTwo";
                edit.SelectAll();
                Click(button);
                edit.Select(5, 2);
                Click(FindButton(studio.Overlay, "Bold (Ctrl+B)"));
                edit.CaretIndex = 5;
                Pump();
                var original = edit.Value;
                backspace();
                Check(edit.Text == original.Text && edit.CaretIndex == 5 && edit.Value.At(0).Style.List == list &&
                    edit.Value.At(5).Style.Bold && edit.Value.At(7).Style.List == ParagraphList.None &&
                    edit.Document.Blocks.LastBlock.Margin == new Thickness(0) && AutomationProperties.GetItemStatus(button) == "Off",
                    list + " Backspace removes only the current marker and indent, preserving styled text");
                edit.Undo(); Pump();
                Check(edit.Value.Same(original) && edit.CaretIndex == 5 && AutomationProperties.GetItemStatus(button) == "On",
                    list + " undo restores the marker in one step");
                var other = list == ParagraphList.Bullets ? ParagraphList.Numbers : ParagraphList.Bullets;
                Click(FindButton(studio.Overlay, other == ParagraphList.Bullets ? "Bulleted list" : "Numbered list"));
                edit.Select(0, 5);
                PressDelete(hwnd);
                Check(edit.Text == "Two" && edit.Typing.Style.List == other && edit.Value.At(0).Style.Bold,
                    list + " deleting a complete item keeps the next paragraph's own list and formatting");
                edit.Undo();
                edit.Undo();
                edit.CaretIndex = edit.Text.Length;
                WithShift(() => PressKey(hwnd, 0x0D, 0x001C0001));
                backspace();
                Check(edit.Text == original.Text + "\r\n" && edit.Typing.Style.List == ParagraphList.None &&
                    edit.Value.At(5).Style.List == list, list + " Backspace exits an empty item without joining lines");
                edit.Undo(); Pump();
                PressDelete(hwnd);
                Check(edit.Text == original.Text + "\r\n" && edit.Typing.Style.List == ParagraphList.None,
                    list + " Delete clears an empty marker");
                backspace();
                Check(edit.Text == original.Text && edit.Typing.Style.List == list,
                    list + " a subsequent Backspace removes the line break normally");
                edit.CaretIndex = 0;
                PressDelete(hwnd);
                Check(edit.Text.StartsWith("ne") && edit.Typing.Style.List == list,
                    list + " forward Delete still removes the next letter");
                WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x41, 0x001E0001));
                PressDelete(hwnd);
                Check(edit.Text.Length == 0 && edit.Typing.Style.List == ParagraphList.None,
                    list + " deleting the entire list leaves no marker");
                Click(button);
                backspace();
                Check(edit.Typing.Style.List == ParagraphList.None && edit.Text == "",
                    list + " Backspace clears a marker in a new empty text box");
            }
        }

        private static void VerifyMixedEditing(Studio studio, IntPtr hwnd, AnnotationBox edit)
        {
            var previousHighlight = studio.LastHighlightColor;
            var overlay = studio.Overlay;
            Action<string> click = name => Click(FindButton(overlay, name));
            Action<string> type = text => {
                foreach (char c in text) SendMessage(hwnd, 0x0102, new IntPtr(c), new IntPtr(1));
                Pump();
            };
            edit.Text = "Quick brown fox";
            edit.Select(0, 5);
            click("Bold (Ctrl+B)");
            click("Underline (Ctrl+U)");
            Check(edit.SelectedText == "Quick" && edit.Value.At(2).Style.Bold && edit.Value.At(2).Style.Underline &&
                !edit.Value.At(5).Style.Bold, "Emphasis preserves the selection and stops at its boundary");
            edit.Select(6, 5);
            click("Italic (Ctrl+I)");
            click("Font family");
            var search = (TextBox)Keyboard.FocusedElement;
            search.Text = "Consolas"; Pump();
            Click(PopupButton("Consolas"));
            Check(edit.SelectedText == "brown" && edit.Value.At(8).Style.Font == "Consolas" && edit.Value.At(8).Style.Italic &&
                !edit.Value.At(4).Style.Italic, "Font selection and italic apply only to the selected word");
            edit.Select(0, 11);
            var bold = FindButton(overlay, "Bold (Ctrl+B)");
            Check(AutomationProperties.GetItemStatus(bold) == "Mixed" && FindText(FindButton(overlay, "Font family"), "Mixed ▾"),
                "The toolbar indicates mixed font families and emphasis");
            var bar = ((Canvas)overlay.Content).Children.OfType<Border>().Single(b => FindButton(b, "Text styles") != null);
            Save(RenderOverlayRegion(bar), "mixed-toolbar.png");
            Click(bold);
            Check(edit.Value.At(9).Style.Bold && edit.Value.At(9).Style.Italic && !edit.Value.At(12).Style.Bold,
                "A mixed toggle enables that property while preserving other formatting");
            edit.Undo(); Pump();
            Check(!edit.Value.At(9).Style.Bold && edit.SelectedText == "Quick brown", "Undo restores formatting and selection");
            edit.Redo(); Pump();
            Check(edit.Value.At(9).Style.Bold, "Redo reapplies a formatting change");
            edit.Undo();
            edit.Select(12, 3);
            click("Highlight mode");
            Check(edit.Value.At(13).Style.Highlight && !edit.Value.At(8).Style.Highlight, "Highlight is restricted to selected text");
            click("Text styles");
            Click(PopupButton("Highlight"));
            Check(edit.Value.At(13).Foreground == Colors.Black && edit.Value.At(9).Style.Italic,
                "A style preset changes selected characters without replacing the adjacent style");
            edit.CaretIndex = 5;
            click("Strikethrough");
            type("ly");
            Check(edit.Text == "Quickly brown fox" && edit.Value.At(5).Style.Strike &&
                !edit.Value.At(4).Style.Strike && edit.Value.At(9).Style.Italic, "A caret toggle affects new characters and shifts subsequent runs");
            edit.CaretIndex = edit.Text.Length;
            Save(RenderOverlayRegion(edit), "mixed-character.png");
            Action<string, string> pick = (name, hex) => {
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                    ((TextBox)((Border)picker.Content).FindName("Hex")).Text = hex;
                    Click(FindButton(picker, "Apply"));
                }), DispatcherPriority.ApplicationIdle);
                click(name);
            };
            edit.Select(8, 5);
            var beforeColor = edit.Value;
            pick("Text color and opacity", "#FFAE55CC");
            Check(edit.Value.At(8).Foreground == Color.FromArgb(204, 255, 174, 85) && edit.Value.At(12).Style.Italic &&
                edit.Value.At(13).Foreground == beforeColor.At(13).Foreground && edit.SelectedText == "brown",
                "Text color and opacity affect just the selected range");
            edit.CaretIndex = 1;
            pick("Background color and opacity", "#223344AA");
            Check(edit.Value.Paper == Color.FromArgb(170,34,51,68) && edit.Value.At(15).Style.Highlight,
                "A box background preserves independently highlighted ranges");
            Save(RenderOverlayRegion(edit), "mixed-colors.png");
            edit.Undo();
            edit.Undo();
            Check(edit.Value.Same(beforeColor) && edit.SelectedText == "brown", "Each applied color has one undo step");
            edit.SelectAll();
            var data = edit.CopyData();
            var saved = edit.Value;
            edit.Text = "";
            edit.PasteData(data); Pump();
            Check(edit.Value.Same(saved) && data.GetDataPresent(DataFormats.Rtf) &&
                data.GetData(DataFormats.UnicodeText) as string == saved.Text, "Copy and paste preserve mixed runs with RTF and plain text fallbacks");
            edit.Undo();
            Check(edit.Text == "", "One undo removes a formatted paste");
            edit.Redo();
            edit.Select(8, 5);
            edit.PasteData(new DataObject(DataFormats.UnicodeText, "red"));
            Check(edit.Text == "Quickly red fox" && edit.Value.At(8).Style.Italic && edit.Value.At(13).Style.Highlight,
                "Plain paste adopts the insertion format and preserves adjacent runs");

            var external = new DataObject();
            external.SetText("one two");
            external.SetData(DataFormats.Rtf, @"{\rtf1\ansi one \b two\b0}");
            edit.SelectAll();
            edit.PasteData(external);
            Check(edit.Text == "one two" && !edit.Value.At(0).Style.Bold && edit.Value.At(5).Style.Bold,
                "Pasting RTF imports supported emphasis from another application");
            external.SetData(DataFormats.Rtf, @"{\rtf1\ansi{\pict 00}}");
            external.SetText("plain text");
            edit.SelectAll();
            edit.PasteData(external);
            Check(edit.Text == "plain text" && edit.Value.Count == 1, "Unsupported clipboard objects fall back to plain text");
            click("Text styles");
            Click(PopupButton("Plain"));
            edit.Text = "aaaaaa";
            edit.Select(2, 2);
            click("Bold (Ctrl+B)");
            edit.CaretIndex = 0;
            click("Bold (Ctrl+B)");
            type("a");
            Check(edit.Value.At(0).Style.Bold && !edit.Value.At(1).Style.Bold && edit.Value.At(3).Style.Bold &&
                !edit.Value.At(5).Style.Bold, "Typing among repeated characters shifts formatting at the actual insertion point");
            edit.CaretIndex = 3;
            PressKey(hwnd, 0x08, 0x000E0001);
            Check(edit.Text == "aaaaaa" && edit.CaretIndex == 2 && !edit.Value.At(1).Style.Bold &&
                edit.Value.At(2).Style.Bold && edit.Value.At(3).Style.Bold && !edit.Value.At(4).Style.Bold,
                "Backspace at a style boundary removes only the preceding character");
            PressDelete(hwnd);
            Check(edit.Text == "aaaaa" && edit.Value.At(2).Style.Bold && !edit.Value.At(3).Style.Bold,
                "Delete at a style boundary removes only the following character");
            edit.Select(1, 3);
            type("b");
            Check(edit.Text == "aba" && edit.Value.At(0).Style.Bold && !edit.Value.At(1).Style.Bold && edit.Value.Count == 2,
                "Typing across mixed formatting coalesces matching neighbors");
            click("Text styles");
            Click(PopupButton("Plain"));
            edit.Text = "First item\r\nSecond item\r\nمرحبا بالعالم";
            edit.Select(0, edit.Text.IndexOf("مرحبا", StringComparison.Ordinal));
            click("Numbered list");
            Check(edit.Value.At(0).Style.List == ParagraphList.Numbers && edit.Value.At(16).Style.List == ParagraphList.Numbers &&
                edit.Value.At(edit.Text.Length).Style.List == ParagraphList.None, "Paragraph selection excludes a trailing untouched paragraph");
            edit.CaretIndex = edit.Text.Length;
            click("Align right");
            click("Bulleted list");
            Check(edit.Document.Blocks.LastBlock.FlowDirection == FlowDirection.RightToLeft &&
                edit.Document.Blocks.FirstBlock.FlowDirection == FlowDirection.LeftToRight &&
                edit.Value.At(0).Style.Alignment == TextAlignment.Left, "Bidirectional paragraphs keep separate list, direction and alignment settings");
            WithShift(() => PressKey(hwnd, 0x0D, 0x001C0001));
            type("test");
            Check(edit.Text.EndsWith("\r\ntest") && edit.Value.At(edit.Text.Length).Style.List == ParagraphList.Bullets,
                "Shift+Enter inherits the current paragraph list");
            edit.Select(0, 5);
            click("Bold (Ctrl+B)");
            edit.CaretIndex = edit.Text.Length;
            Save(RenderOverlayRegion(edit), "mixed-paragraphs.png");
            edit.SelectAll();
            var paragraphs = edit.CopyData();
            saved = edit.Value;
            edit.Text = "";
            edit.PasteData(paragraphs);
            Check(edit.Value.Same(saved), "Multi-paragraph paste preserves list and RTL formatting");
            WithShift(() => PressKey(hwnd, 0x0D, 0x001C0001));
            click("Numbered list");
            edit.SelectAll();
            var trailing = edit.CopyData();
            saved = edit.Value;
            edit.Text = "";
            edit.PasteData(trailing);
            Check(edit.Value.Same(saved) && edit.Typing.Style.List == ParagraphList.Numbers,
                "A pasted empty final paragraph keeps its own list style");
            click("Text styles");
            Click(PopupButton("Plain"));
            edit.Text = @"Area $A=\pi r^2$ and x";
            edit.Select(0, 4);
            click("Bold (Ctrl+B)");
            edit.Select(9, 2);
            click("Highlight mode");
            Check(edit.SelectedText == "pi" && edit.Value.At(15).Style.Highlight,
                "Formatting part of an inline equation targets the formula as a unit and keeps the selection");
            click("Text styles");
            Click(PopupButton("Highlight"));
            edit.CaretIndex = edit.Text.Length;
            Save(RenderOverlayRegion(bar), "mixed-equations.png");
            Check(edit.Text.Contains(@"\pi") && edit.Value.At(5).Style.Highlight && !edit.Value.At(18).Style.Highlight,
                "Formatting an inline formula preserves its original source and surrounding styles");
            click("Text styles");
            Click(PopupButton("Plain"));
            edit.Text = "";
            studio.LastHighlightColor = previousHighlight;
        }

        private static void VerifyFormattingBar(Studio studio, IntPtr hwnd, AnnotationBox edit)
        {
            var overlay = studio.Overlay;
            foreach (var name in new[] { "Font family", "Text styles", "Text direction" }) {
                var button = FindButton(overlay, name);
                string choice = name == "Text styles" ? "Plain" :
                    name == "Font family" ? AnnotationStyle.FontsAvailable.First() : "Right to Left";
                Click(button);
                var tip = button.ToolTip as ToolTip;
                Check(tip != null && ToolTipService.GetBetweenShowDelay(button) == 0 &&
                    ToolTipService.GetInitialShowDelay(button) == Timing.TooltipDelayMilliseconds &&
                    PopupButton(choice) != null, name + " has an independent hover delay and opens on click");
                if (name == "Font family") Check((string)tip.Content == "Font", "Font uses the short tooltip");
                if (name == "Text direction") Check((string)tip.Content == "Text direction" && FindText(button, " ▾"),
                    "The direction control includes a dropdown arrow and a short tooltip");
                if (name == "Text styles") Check(PopupButton(choice).ToolTip == null, "Built-in styles have no tooltip");
                button.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Left)
                    { RoutedEvent = WpfMouse.PreviewMouseDownEvent });
                Click(button);
                Check(PopupButton(choice) == null && edit.IsKeyboardFocused, name + " closes on a second click");
            }
            Click(FindButton(overlay, "Text direction"));
            var rtl = PopupButton("Right to Left");
            Save(RenderPopup((StackPanel)rtl.Parent), "text-directions.png");
            Click(rtl);
            Check(edit.Document.Blocks.FirstBlock.FlowDirection == FlowDirection.RightToLeft, "The direction menu applies RTL");
            Click(FindButton(overlay, "Text direction"));
            Click(PopupButton("Auto"));
            edit.Text = "First line of text\r\nSecond";
            VerifyHighlightMode(studio);
            Click(FindButton(overlay, "Text styles"));
            Click(PopupButton("Highlight"));
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x53, 0x001F0001));
            Check(edit.Typing.Style.Decorations.Contains(TextDecorations.Strikethrough[0]), "Ctrl+S strikes through the current annotation");
            WithModifier(0x11, 0xA2, () => PressKey(hwnd, 0x53, 0x001F0001));
            Check(!edit.Typing.Style.Decorations.Contains(TextDecorations.Strikethrough[0]), "Ctrl+S toggles strikethrough off");
            Click(FindButton(overlay, "Bold (Ctrl+B)"));
            Click(FindButton(overlay, "Numbered list"));
            Check(edit.Typing.Style.Weight == FontWeights.Bold && edit.Document.Blocks.FirstBlock.Margin.Left > 10 && edit.Text.StartsWith("First"),
                "List formatting preserves the editable text and reserves space for markers");
            var layer = (Canvas)overlay.Content;
            var bar = layer.Children.OfType<Border>().Single(b => FindButton(b, "Text styles") != null);
            Save(RenderOverlayRegion(bar), "text-toolbar-check.png");
            int right = (int)Math.Round(Canvas.GetLeft(edit) + edit.ActualWidth);
            int middle = (int)Math.Round(Canvas.GetTop(edit) + edit.ActualHeight / 2);
            DragOnOverlay(hwnd, right, middle, 205, middle);
            Check(edit.GetRectFromCharacterIndex(edit.Text.Length).Top > edit.GetRectFromCharacterIndex(0).Bottom && edit.FontSize == Mark.FontSize(9),
                "Dragging the editing grip wraps lines without changing pen size");
            edit.Text = "UninterruptedLongWord";
            Pump();
            var wrapped = new TextLayout(edit.Text, new AnnotationStyle { List = ParagraphList.Numbers, Bold = true },
                edit.FontSize, edit.ActualWidth - 2 * EditorLayout.TextInset, new Point());
            Check(edit.GetRectFromCharacterIndex(edit.Text.Length).Top > edit.GetRectFromCharacterIndex(0).Top && Math.Abs(edit.ActualHeight - 2 * EditorLayout.TextInset - wrapped.Frame.Height) < 2,
                "Long words wrap to the same height in the editor and on the canvas without ellipsis");
            edit.Text = "مرحبا بالعالم\r\nالخط الثاني";
            foreach (string side in new[] { "Left", "Right" }) {
                string title = "Align " + side.ToLowerInvariant();
                var tip = (ToolTip)FindButton(overlay, title).ToolTip;
                Check((string)tip.Content == title + " (" + side + " Ctrl+Shift)", title + " shows its keyboard hint");
            }
            Click(FindButton(overlay, "Align right"));
            Check(edit.Document.Blocks.FirstBlock.FlowDirection == FlowDirection.RightToLeft, "The inline editor detects Arabic while typing");
            Click(FindButton(overlay, "Font family"));
            var search = Keyboard.FocusedElement as TextBox;
            Check(search != null && search.Name == "FontSearch", "The font menu focuses its search field");
            VerifyFontSearchCaret(search);
            var firstFont = AnnotationStyle.FontsAvailable.First();
            var lastFont = AnnotationStyle.FontsAvailable.Last();
            var results = MenuScroll(PopupButton(firstFont));
            double rowX = PopupButton(firstFont).PointToScreen(new Point()).X;
            double searchX = search.PointToScreen(new Point()).X;
            Check(results.ScrollableHeight > 0 && PopupButton(lastFont) == null,
                "Opening the font menu leaves offscreen fonts unbuilt");
            results.ScrollToEnd();
            Pump();
            Check(PopupButton(lastFont) != null && search.IsKeyboardFocused,
                "Scrolling reaches the last font without moving focus out of search");
            search.Text = "oNSOla";
            Pump();
            Check(PopupButton("Consolas").IsVisible && PopupButton("Segoe UI") == null,
                "Font search filters on a case-insensitive substring");
            Check(results.ScrollableHeight == 0 && PopupButton("Consolas").PointToScreen(new Point()).X == rowX &&
                search.PointToScreen(new Point()).X == searchX, "Filtering to one font keeps the search field and font row aligned");
            search.Text = "no such font xyz";
            Pump();
            Check(FindText(results, "No matching fonts") && PopupButton("Consolas") == null,
                "A search with no results clears the previous font rows");
            search.Clear();
            Pump();
            Check(results.ScrollableHeight > 0 && results.VerticalOffset == 0 &&
                PopupButton(firstFont).PointToScreen(new Point()).X == rowX,
                "Restoring the full font list keeps the row in place");
            search.Text = "oNSOla";
            Pump();
            Click(PopupButton("Consolas"));
            Check(edit.Typing.Style.Family.Source == "Consolas", "The font chooser applies the selected family");
            Click(FindButton(overlay, "Font family"));
            search = (TextBox)Keyboard.FocusedElement;
            search.Text = "Consolas";
            Pump();
            search.Text = "Segoe UI";
            PressKey(((HwndSource)PresentationSource.FromVisual(search)).Handle, 0x0D, 0x001C0001);
            Check(edit.Typing.Style.Family.Source == "Segoe UI", "Enter applies the latest font query before results redraw");
            Click(FindButton(overlay, "Text styles"));
            Click(PopupButton("Save current formatting"));
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Preferences));
            using (var stream = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = ((Preferences)serializer.Deserialize(stream)).TextPresets.Single();
                Check(saved.Style.Bold && saved.Style.List == ParagraphList.Numbers &&
                    saved.Style.Highlight && saved.Style.Background == Theme.ColorOf(InkColors.Yellow),
                    "Saved custom text styles preserve formatting and colors in preferences");
            }
            Click(FindButton(overlay, "Italic (Ctrl+I)"));
            Click(FindButton(overlay, "Text styles"));
            Click(PopupButton("Replace with current formatting"));
            var foreground = FindButton(overlay, "Text color and opacity");
            var background = FindButton(overlay, "Background color and opacity");
            edit.SelectAll();
            foreach (var swatch in new[] { foreground, background }) {
                bool fill = swatch == background;
                Func<Color?> preview = () => {
                    var run = (Run)((Paragraph)edit.Document.Blocks.FirstBlock).Inlines.FirstInline;
                    return BrushColor(fill ? run.Background : run.Foreground);
                };
                var original = preview();
                foreach (string action in new[] { "Cancel", "Apply" }) {
                    bool live = false;
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                        var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                        Click(FindButton(picker, "#E28223"));
                        live = preview() == picker.SelectedColor && preview() != original &&
                            BrushColor(swatch.BorderBrush) == original;
                        Click(FindButton(picker, action));
                    }), DispatcherPriority.ApplicationIdle);
                    Click(swatch);
                    Check(live && BrushColor(swatch.BorderBrush) == preview() && (preview() == original) == (action == "Cancel"),
                        (fill ? "Background" : "Text") + " previews only on the canvas until " + action);
                }
            }
            Click(FindButton(overlay, "Text styles"));
            Click(PopupButton("Plain"));
            Click(FindButton(overlay, "Text styles"));
            Click(PopupButton("Custom 1"));
            Check(edit.Typing.Style.Slant == FontStyles.Italic && edit.Typing.Style.Weight == FontWeights.Bold, "Custom styles are editable and reusable");
            Click(FindButton(overlay, "Text styles"));
            Check(PopupButton("Custom 1").ToolTip == null, "Saved style names have no tooltip");
            Click(PopupButton("Remove custom style"));
            Check(studio.Prefs.TextPresets.Length == 0 && PopupButton("Custom 1") == null &&
                PopupButton("Save current formatting") != null, "Deleting a custom style refreshes the open styles menu");
            Click(FindButton(overlay, "Text styles"));
            bool cleared = false, selectedBackground = false;
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                selectedBackground = FindButton(picker, InkColors.Yellow).Background == ThemeColors.Active;
                var clear = FindButton(picker, "No background");
                if (clear == null) picker.Close();
                else {
                    Click(clear);
                    cleared = picker.ClearRequested && picker.IsVisible;
                    Save(Render((Border)picker.Content), "text-background-check.png");
                    Click(FindButton(picker, "Apply"));
                }
            }), DispatcherPriority.ApplicationIdle);
            Click(background);
            Check(selectedBackground, "The background picker opens with the applied highlight selected");
            Check(cleared && ((SolidColorBrush)background.BorderBrush).Color.A == 0,
                "No background clears text highlighting and its background color");
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                selectedBackground = picker.ClearRequested && FindButton(picker, "No background").Background == ThemeColors.Active &&
                    ((SolidColorBrush)background.BorderBrush).Color.A == 0;
                Click(FindButton(picker, "Cancel"));
            }), DispatcherPriority.ApplicationIdle);
            Click(background);
            Check(selectedBackground, "Cleared text reopens with No background selected and no opaque preview");
            var grip = layer.Children.OfType<Border>().Single(b => b.Cursor == Cursors.SizeWE);
            int x = (int)Math.Round(Canvas.GetLeft(grip) + grip.Width / 2);
            int y = (int)Math.Round(Canvas.GetTop(grip) + grip.Height / 2);
            DragOnOverlay(hwnd, x, y, x, y);
            Mouse(hwnd, 0x0203, 1, x, y);
            Mouse(hwnd, 0x0202, 0, x, y);
            edit.Text = new string('W', 30); Pump();
            Check(edit.Width > 400 && edit.GetRectFromCharacterIndex(0).Top == edit.GetRectFromCharacterIndex(29).Top, "Double-clicking the grip restores automatic width");
        }

        private static void VerifyEquations(Studio studio, IntPtr hwnd)
        {
            var style = new AnnotationStyle { Equation = true };
            const string quadratic = @"x=\frac{-b\pm\sqrt{b^2-4ac}}{2a}";
            Func<string, string> geometry = source => {
                var layout = new TextLayout(source, style, 32, 0, new Point());
                if (layout.EquationError != null) throw new InvalidOperationException(layout.EquationError);
                return PathGeometry.CreateFromGeometry(layout.Letters).ToString(System.Globalization.CultureInfo.InvariantCulture);
            };
            Check(geometry(@"\alpha >= \beta") == geometry(@"\alpha \geq \beta") &&
                geometry("a<=b!=c->d+-e") == geometry("a≤b≠c→d±e"),
                "Equation shorthand renders exactly like named commands and Unicode operators without Space");
            Check(geometry(@"a<->b<=>c<-d=>e-+f") == geometry("a↔b⇔c←d⇒e∓f") &&
                geometry(@"\lim_{x->0}\frac{a+-b}{x}") == geometry(@"\lim_{x\to 0}\frac{a\pm b}{x}"),
                "Longer operators win and shorthand works inside limits and fractions");
            Check(geometry(@"\text{>=}") != geometry(@"\text{≥}") && geometry("a > = b") != geometry("a>=b"),
                "Text labels and separated operators remain literal");
            var page = new StackPanel { Background = ThemeColors.Panel, Width = 520 };
            foreach (var source in new[] { "x^2 + y^2 = r^2", @"\frac{a}{b}", @"\sqrt{x^2+1}",
                @"\sum_{i=1}^{n} i", @"\int_0^1 x^2\, dx", quadratic, @"\theta \leq \pi \quad \sqrt[3]{\frac{1}{x_i}}",
                @"\lim_{x\to 0}\frac{\sin x}{x}=1" }) {
                var rendered = new TextLayout(source, style, 32, 0, new Point());
                Check(rendered.EquationError == null && rendered.Letters.IsFrozen && !rendered.Letters.Bounds.IsEmpty &&
                    rendered.Frame.Contains(rendered.Letters.Bounds), "Equation geometry fits the frame for " + source);
                page.Children.Add(new System.Windows.Shapes.Path { Data = rendered.Letters, Fill = ThemeColors.Mint,
                    Margin = new Thickness(18, 7, 18, 7), Height = rendered.Frame.Height });
            }
            page.Measure(new Size(520, double.PositiveInfinity));
            page.Arrange(new Rect(page.DesiredSize));
            Save(Render(page), "equation-examples.png");
            foreach (var bad in new[] { @"\frac{a}", @"\unknown", "x^", new string('{', 50) + "x", new string('x', 4097) }) {
                var fallback = new TextLayout(bad, style, 22, 0, new Point());
                Check(fallback.EquationError != null && !fallback.Letters.Bounds.IsEmpty, "Malformed equation remains editable as source");
            }

            studio.Run("Text"); Pump();
            DragOnOverlay(hwnd, 100, 150, 100, 150);
            var edit = (AnnotationBox)Keyboard.FocusedElement;
            var overlay = studio.Overlay;
            Action<string> type = text => {
                foreach (char c in text) SendMessage(hwnd, 0x0102, new IntPtr(c), new IntPtr(1));
                Pump();
            };
            Action space = delegate {
                // Use the actual key route. WM_CHAR alone skips WPF's Space command.
                PostMessage(hwnd, 0x0100, new IntPtr(0x20), new IntPtr(0x00390001));
                PostMessage(hwnd, 0x0101, new IntPtr(0x20), new IntPtr(unchecked((int)0xC0390001)));
                Pump();
            };
            type(@"\alpha"); space();
            Check(edit.Text == "α", "Keyboard Space expands a named math shortcut exactly once");
            type(">="); space();
            Check(edit.Text == "α≥", "Keyboard Space expands an operator beside another symbol");
            type(@"\beta"); space(); space();
            Check(edit.Text == "α≥β ", "A second Space inserts ordinary whitespace");
            type(@"\unknown"); space();
            Check(edit.Text == @"α≥β \unknown ", "Unknown shortcuts keep their text and space");
            edit.Text = @"\theta tail";
            edit.CaretIndex = 6;
            space();
            Check(edit.Text == "θ tail" && edit.CaretIndex == 1, "Keyboard replacement preserves the suffix and caret");
            edit.Undo(); Pump();
            Check(edit.Text == @"\theta tail", "One undo restores the keyboard shortcut");
            edit.Text = "";
            type(@"\alpha \theta \infty \sqrt -> >= != +- \sum \int ");
            Check(edit.Text == "αθ∞√→≥≠±∑∫", "Space replaces named symbols and operator shortcuts at the caret");
            edit.Undo(); Pump();
            Check(edit.Text == @"αθ∞√→≥≠±∑\int", "Undo restores the original shortcut");
            edit.Text = "H2O";
            edit.Select(1, 1);
            Click(FindButton(overlay, "Subscript"));
            Check(edit.Text == "H2O" && edit.Value.At(1).Style.Script == ScriptMode.Subscript, "Subscript formats the selected source character");
            edit.CaretIndex = edit.Text.Length;
            Click(FindButton(overlay, "Superscript"));
            type("23"); space(); type("4");
            Check(edit.Text == "H2O23 4" && edit.Value.At(3).Style.Script == ScriptMode.Superscript && edit.Value.At(6).Style.Script == ScriptMode.Normal, "Superscript typing stops at a space");
            edit.SelectAll();
            Click(FindButton(overlay, "Symbols"));
            var symbols = MenuScroll(PopupButton("±"));
            Save(RenderPopup((FrameworkElement)PresentationSource.FromVisual(symbols).RootVisual), "symbol-picker.png");
            Check(symbols.ScrollableHeight > 0 && PopupButton("ℂ") == null,
                "Opening the symbol menu leaves offscreen symbols unbuilt");
            symbols.ScrollToEnd();
            Pump();
            Check(PopupButton("ℂ") != null && FindText(symbols, "Sets and logic"),
                "Scrolling the symbol menu reaches the last group and symbol");
            symbols.ScrollToTop();
            Pump();
            Click(PopupButton("π"));
            Check(edit.Text == "π" && edit.IsKeyboardFocused, "A symbol replaces the selection and returns typing focus");
            Click(FindButton(overlay, UiText.SpellCheck));
            var math = FindButton(overlay, "Equation mode");
            Click(math);
            Check(math.Background == ThemeColors.Active && edit.ContextMenu == null, "Equation source suspends spelling");
            Click(math);
            Check(edit.ContextMenu != null && edit.Text == "π", "Returning to ordinary text restores spelling without losing source");
            Click(math);
            edit.SelectAll();
            type(@"\alpha"); space();
            Check(edit.Text == @"\alpha ", "Equation mode preserves typed LaTeX commands and spaces");
            edit.Text = "π"; edit.SelectAll();
            Click(FindButton(overlay, "Fraction"));
            Check(edit.Text == @"\frac{π}{b}" && edit.SelectedText == "b", "Fraction wraps the selection and selects the denominator");
            edit.Text = @"\frac{a}"; Pump();
            var bar = ((Canvas)overlay.Content).Children.OfType<Border>().Single(b => FindButton(b, "Equation mode") != null);
            Check(FindText(bar, "Expected a value or group   ·   Shows as source until corrected"), "Incomplete syntax reports a live error");
            var panel = ((StackPanel)bar.Child).Children.OfType<Border>().Single();
            Action<string> setInk = hex => {
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var picker = Application.Current.Windows.OfType<InkColorPicker>().Single();
                    ((TextBox)((Border)picker.Content).FindName("Hex")).Text = hex;
                    Click(FindButton(picker, "Apply"));
                }), DispatcherPriority.ApplicationIdle);
                Click(FindButton(overlay, "Text color and opacity"));
            };
            edit.SelectAll();
            type(@"\alpha >= \beta");
            Check(edit.Text == @"\alpha >= \beta", "Live math preview preserves typed shorthand in the source");
            setInk(InkColors.Magenta);
            Check(panel.Background == ThemeColors.Surface, "Magenta equations use the dark preview");
            Save(RenderOverlayRegion(bar), "equation-magenta.png");
            setInk(InkColors.Black);
            Check(panel.Background == ThemeColors.Whiteboard, "Black equations keep a legible light preview");
            setInk(InkColors.Cyan);
            Check(panel.Background == ThemeColors.Surface, "Cyan equations return to the dark preview");
            string shorthand = quadratic.Replace(@"\pm", "+-");
            edit.Text = shorthand; Pump();
            Save(RenderOverlayRegion(bar), "equation-toolbar.png");
            PressKey(hwnd, 0x0D, 0x001C0001);
            var mark = studio.Document.Marks.Last();
            Check(mark.Style.Equation && mark.Caption == shorthand && mark.TextFrame.Height > Mark.FontSize(mark.Width),
                "Enter commits the original equation source with the rendered frame");
            var move = Matrix.Identity;
            move.Scale(1.2, .85); move.Rotate(12);
            var transformed = mark.Transformed(move);
            var doc = new InkDocument();
            doc.Add(transformed);
            var plain = new Mark { Tool = Tool.Text, Caption = "x^2", Color = Colors.White, Width = 3 };
            plain.Move(new Point(45, 30)); doc.Add(plain);
            using (var stream = new MemoryStream()) {
                DrawingPng.Export(doc, studio.Now, 850, 600).Save(stream);
                stream.Position = 0;
                var saved = DrawingPng.Read(stream, 850, 600).Marks;
                Check(saved[0].Style.Equation && saved[0].Caption == shorthand && saved[0].Placement == transformed.Placement &&
                    !saved[1].Style.Equation && saved[1].Caption == "x^2", "Editable PNG preserves transformed equations alongside literal text");
            }
            studio.Run(CommandIds.Select); Pump();
            Point ink = PointOnText(mark);
            DragOnOverlay(hwnd, (int)ink.X, (int)ink.Y, (int)ink.X, (int)ink.Y);
            Mouse(hwnd, 0x0203, 1, (int)ink.X, (int)ink.Y);
            Mouse(hwnd, 0x0202, 0, (int)ink.X, (int)ink.Y);
            edit = Keyboard.FocusedElement as AnnotationBox;
            Check(edit != null && edit.Text == shorthand && FindButton(overlay, "Equation mode").Background == ThemeColors.Active,
                "Double-click reopens an equation in source mode");
            edit.Text = @"\sqrt{2}";
            PressKey(hwnd, 0x0D, 0x001C0001);
            studio.Run("Undo");
            Check(studio.Document.Marks.Last() == mark, "Equation edits undo as a single annotation");
            studio.Run("Undo");

            studio.Run("Text"); Pump();
            DragOnOverlay(hwnd, 110, 240, 110, 240);
            edit = (AnnotationBox)Keyboard.FocusedElement;
            bar = ((Canvas)overlay.Content).Children.OfType<Border>().Single(b => FindButton(b, "Equation mode") != null);
            panel = ((StackPanel)bar.Child).Children.OfType<Border>().Single();
            var preview = (Canvas)((Viewbox)((Grid)panel.Child).Children[0]).Child;
            var notice = ((Grid)panel.Child).Children.OfType<TextBlock>().Single();
            edit.Text = "$x^2$"; Pump();
            var previewOrigin = preview.PointToScreen(new Point());
            var barSize = bar.RenderSize;
            edit.Text = "$x^2"; Pump();
            Check(notice.IsVisible && bar.RenderSize == barSize && preview.PointToScreen(new Point()) == previewOrigin,
                "Showing the closing dollar hint keeps the toolbar size and preview position fixed");
            edit.Text = "$x^2$"; Pump();
            Check(!notice.IsVisible && bar.RenderSize == barSize && preview.PointToScreen(new Point()) == previewOrigin,
                "Closing inline math clears the hint without moving the preview");
            edit.Text = "";
            type("$2x >="); space();
            Check(edit.Text == "$2x >= ", "An equation beginning with a coefficient keeps its shorthand");
            edit.Text = "$x$"; edit.CaretIndex = 2;
            Click(FindButton(overlay, "Superscript"));
            Check(edit.Text == "$x^{2}$" && edit.SelectedText == "2", "Script buttons insert source groups inside dollar signs");
            edit.Text = "";
            type(@"If $\alpha"); space(); type(">="); space();
            Check(edit.Text == @"If $\alpha >= " && panel.IsVisible, "Inline source previews without expanding commands on Space");
            type(@"\beta$, then $x=\frac{1}{2}$.");
            const string mixed = @"If $\alpha >= \beta$, then $x=\frac{1}{2}$.";
            var expected = new TextLayout(mixed, new AnnotationStyle(), edit.FontSize, 0, new Point());
            Check(edit.Text == mixed && preview.IsVisible && preview.Width == expected.Frame.Width &&
                preview.Height == expected.Frame.Height && FindButton(overlay, "Equation mode").Background != ThemeColors.Active,
                "The live preview combines text and equations without entering standalone Math mode");
            Save(RenderOverlayRegion(bar), "inline-equations-toolbar.png");
            type(@"\theta"); space();
            Check(edit.Text == mixed + "θ", "Space resumes symbol replacement after the closing dollar sign");
            edit.Text = mixed; Pump();
            PressKey(hwnd, 0x0D, 0x001C0001);
            mark = studio.Document.Marks.Last();
            Check(!mark.Style.Equation && mark.Caption == mixed && mark.TextFrame.Width == expected.Frame.Width &&
                Math.Abs(mark.TextFrame.Height - expected.Frame.Height) < .001,
                "Enter commits mixed text at the preview size with its source intact");
            studio.Run(CommandIds.Select); Pump();
            ink = PointOnText(mark);
            DragOnOverlay(hwnd, (int)ink.X, (int)ink.Y, (int)ink.X, (int)ink.Y);
            Mouse(hwnd, 0x0203, 1, (int)ink.X, (int)ink.Y);
            Mouse(hwnd, 0x0202, 0, (int)ink.X, (int)ink.Y);
            edit = Keyboard.FocusedElement as AnnotationBox;
            Check(edit != null && edit.Text == mixed, "Double-click reopens inline equations with their exact delimiters and commands");
            edit.Text = "Plain text"; Pump();
            bar = ((Canvas)overlay.Content).Children.OfType<Border>().Single(b => FindButton(b, "Equation mode") != null);
            Check(!((StackPanel)bar.Child).Children.OfType<Border>().Single().IsVisible, "Removing the equations hides the preview");
            PressKey(hwnd, 0x0D, 0x001C0001);
            studio.Run("Undo");
            Check(studio.Document.Marks.Last() == mark, "Undo restores the original mixed annotation");
            studio.Run("Undo");
        }

        private static void VerifyInlineLayout()
        {
            var style = new AnnotationStyle();
            Func<string, TextLayout> layout = source => new TextLayout(source, style, 24, 0, new Point());
            Func<string, string> geometry = source => PathGeometry.CreateFromGeometry(layout(source).Letters)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
            Check(geometry(@"If $\alpha>=\beta$, then $a+-b$.") == geometry("If $α≥β$, then $a±b$."),
                "Inline equations share named commands and shorthand with standalone equations");
            Check(geometry(@"Save \$5 or \$10") == geometry("Save $5 or $10") &&
                geometry(@"Cost \$5 and $x^2$.") == geometry(@"Cost $5 and $x^2$."),
                "Currency and escaped dollars remain literal alongside inline math");
            Check(geometry(@"Price \$5") == geometry("Price $5") && geometry(@"A \$x^2") == geometry("A $x^2") &&
                geometry(@"$\unknown$ and $x^2$") == geometry(@"\$\unknown\$ and $x^2$"),
                "Unclosed and malformed fragments stay literal without hiding valid equations");
            Check(!InlineMath.Scan("$$a$$").Any() && !InlineMath.Scan("$a\r\nb$").Any(s => s.Closed) &&
                InlineMath.Scan("$a$$b$").Count(s => s.Closed) == 2, "Inline spans stay on one line and support adjacent equations");
            const string mixed = @"The solution is $x=\frac{-b\pm\sqrt{b^2-4ac}}{2a}$.";
            var rendered = layout(mixed);
            var raw = new TextLayout(mixed, style, 24, 0, new Point(), true);
            Check(rendered.Letters.IsFrozen && rendered.Frame.Contains(rendered.Letters.Bounds) &&
                rendered.Frame.Width < raw.Frame.Width && rendered.Frame.Height > raw.Frame.Height,
                "A tall inline fraction uses its rendered height and width while editing keeps the raw source");
            style.List = ParagraphList.Numbers;
            style.Background = Colors.DarkSlateGray;
            style.Highlight = true;
            var wrapped = new TextLayout(mixed + "\nNext $x^2$", style, 24, 210, new Point(15, 15));
            Check(wrapped.Markers.Children.Count == 2 && wrapped.Frame.Height > rendered.Frame.Height * 2 &&
                wrapped.Background.Bounds.Height > rendered.Frame.Height && wrapped.Frame.Contains(wrapped.Letters.Bounds),
                "Wrapped numbered text keeps equations intact and highlights the resulting lines");
            style.List = ParagraphList.None;
            style.Alignment = TextAlignment.Right;
            var rtl = new TextLayout(@"النتيجة $x=\frac{2}{3}$", style, 24, 450, new Point());
            Check(rtl.Letters.Bounds.Left > 200 && rtl.Letters.Bounds.Right <= 451 &&
                rtl.Background.Bounds.Left <= rtl.Letters.Bounds.Left + 1, "RTL prose and its equation share right-aligned highlight bounds");
            var mark = new Mark { Tool = Tool.Text, Caption = mixed, Width = 4, WrapWidth = 300, Color = Colors.Gold };
            mark.Move(new Point(20, 20));
            var transform = Matrix.Identity; transform.Rotate(8);
            mark = mark.Transformed(transform);
            var doc = new InkDocument(); doc.Add(mark);
            using (var data = new MemoryStream()) {
                DrawingPng.Export(doc, 0, 800, 500).Save(data);
                data.Position = 0;
                var saved = DrawingPng.Read(data, 800, 500).Marks.Single();
                Check(saved.Caption == mixed && !saved.Style.Equation && saved.Placement == transform &&
                    saved.TextFrame == mark.TextFrame, "Editable PNG preserves inline source, rotation and wrapping");
            }
            using (var data = new MemoryStream()) {
                mark.WriteDrawing(new BinaryWriter(data), null, id => 1, 0, 4);
                data.Position = 0;
                var legacy = Mark.ReadDrawing(new BinaryReader(data), null, id => null, 4);
                Check(legacy.Caption == mixed && legacy.LiteralDollars && legacy.TextFrame != mark.TextFrame,
                    "Older PNGs retain their literal dollar signs and original layout");
            }
        }

        private static void VerifyRichLayout()
        {
            var normal = new TextPreset { Foreground = Colors.White };
            string text = "The quick brown fox jumps\r\nWater H2O and energy $E=mc^2$\r\nمرحبا بالعالم";
            var plain = RichCaption.Plain(text, normal);
            var rich = plain.WithPaper(Theme.ColorOf("#202830"))
                .Change(4, 9, p => { p.Style.Bold = true; p.Foreground = Colors.Cyan; return p; })
                .Change(10, 15, p => { p.Style.Italic = true; p.Style.Underline = true; p.Foreground = Colors.Orange; return p; })
                .Change(16, 19, p => { p.Style.Highlight = true; p.Style.Background = Colors.Gold; p.Foreground = Colors.Black; return p; })
                .Change(20, 25, p => { p.Style.Strike = true; return p; })
                .Change(34, 35, p => { p.Style.Script = ScriptMode.Subscript; return p; })
                .Change(text.IndexOf('$'), text.LastIndexOf('$') + 1, p => { p.Foreground = Colors.SpringGreen; return p; })
                .Change(text.LastIndexOf('\n') + 1, text.Length + 1, p => {
                    p.Style.Alignment = TextAlignment.Right; p.Style.List = ParagraphList.Numbers; return p;
                });
            Check(plain.Count == 1 && rich.At(5).Style.Bold && !rich.At(9).Style.Bold &&
                rich.Change(0, text.Length + 1, p => normal).Count == 1, "Style intervals coalesce without mutating previous snapshots");
            var shifted = rich.Replace(6, 0, RichCaption.Plain("X", rich.At(5)), rich.At(5));
            Check(shifted.Count == rich.Count && shifted.At(9).Style.Bold && shifted.At(11).Style.Italic &&
                shifted.Replace(6, 1, RichCaption.Plain("", normal), normal).Same(rich), "A local insertion shifts later formatting and deletion restores it");
            var doc = new InkDocument();
            var mark = new Mark { Tool = Tool.Text, Color = Colors.White, Caption = text, Rich = rich, Width = 8, WrapWidth = 530 };
            mark.Move(new Point(12, 12));
            doc.Add(mark);
            var layout = new TextLayout(rich, Mark.FontSize(8), 530, new Point());
            Check(layout.Painted.IsFrozen && layout.Letters.IsFrozen && !layout.Letters.Bounds.IsEmpty &&
                layout.Markers.Children.Count == 1 && layout.InlineNotice == null, "Mixed text has frozen colored ink, selectable outlines, inline math and list markers");
            using (var file = new MemoryStream()) {
                var exported = DrawingPng.Export(doc, 0, 560, (int)layout.Frame.Height + 24);
                exported.Save(file);
                Save(exported.Frames[0], "mixed-layout.png");
                file.Position = 0;
                var restored = DrawingPng.Read(file, 560, (int)layout.Frame.Height + 24).Marks.Single();
                Check(restored.Rich.Same(rich) && restored.TextFrame == mark.TextFrame, "Editable PNG preserves all ranges, colors and text bounds");
            }
            var recolored = mark.WithColor(Colors.HotPink);
            Check(recolored.Rich.At(5).Foreground == Colors.HotPink && recolored.Rich.At(5).Style.Bold &&
                mark.Rich.At(5).Foreground == Colors.Cyan, "Whole-object ink changes preserve character emphasis and old snapshots");
        }

        private static void VerifyTextLayout()
        {
            VerifyInlineLayout();
            // Version 1 had neither a text attachment ID nor a style record.
            using (var data = new MemoryStream()) {
                var writer = new BinaryWriter(data);
                writer.Write((byte)Tool.Text); writer.Write(4.0); writer.Write(0x000000ff); writer.Write(false);
                writer.Write(1); writer.Write(10.0); writer.Write(20.0);
                foreach (var value in new double[] { 1, 0, 0, 1, 0, 0 }) writer.Write(value);
                writer.Write(""); writer.Write(0); writer.Write("Old note");
                data.Position = 0;
                var old = Mark.ReadDrawing(new BinaryReader(data), null, id => null, 1);
                Check(old.Caption == "Old note" && old.Style.Direction == ParagraphDirection.Ltr &&
                    old.AttachmentAnchors.Length == 8 && old.WrapWidth == 0, "Legacy PNG text loads with its original defaults");
            }
            var highlighted = new Mark { Tool = Tool.Text, Caption = "Note", Width = 3, Color = Colors.Black };
            highlighted.Move(new Point(5, 5));
            highlighted.Style.CycleHighlight(Colors.Orange);
            var drawing = new InkDocument();
            drawing.Add(highlighted);
            using (var data = new MemoryStream()) {
                DrawingPng.Export(drawing, 0, 150, 100).Save(data);
                data.Position = 0;
                var reopened = DrawingPng.Read(data, 150, 100).Marks.Single().Style;
                Check(reopened.Highlight && reopened.Background == Colors.Orange,
                    "Editable PNG reopens with the selected line highlight");
                reopened.CycleHighlight(Colors.Yellow);
                Check(reopened.HighlightMode == HighlightMode.Background && reopened.Background == Colors.Orange,
                    "A reopened highlight cycles to the same full background color");
            }
            using (var data = new MemoryStream()) {
                var writer = new BinaryWriter(data);
                highlighted.WriteDrawing(writer, null, id => 1, 0, 2);
                writer.Write(new byte[] { 128, 18, 52, 86 }); // Version 3 also stored the previous fill.
                data.Position = 0;
                var restored = Mark.ReadDrawing(new BinaryReader(data), null, id => new object(), 3);
                Check(data.Position == data.Length && restored.Style.Equals(highlighted.Style),
                    "Version 3 imports keep the visible highlight and skip the obsolete background");
            }
            var style = new AnnotationStyle { Background = Colors.Yellow, Highlight = true };
            var layout = new TextLayout("Long line\nHi", style, 24, 200, new Point());
            Check(layout.Background.FillContains(new Point(3, 40)) && !layout.Background.FillContains(new Point(90, 40)),
                "Highlight follows each line instead of filling the frame");
            style.Highlight = false;
            var box = new TextLayout("Long line\nHi", style, 24, 200, new Point());
            Check(box.Background.FillContains(new Point(190, 40)), "Box background covers the full wrap width");
            Check(style.Flow("123 العربية") == FlowDirection.RightToLeft && style.Flow("Word") == FlowDirection.LeftToRight,
                "Automatic direction follows the first letter");
            style.Alignment = TextAlignment.Right;
            style.List = ParagraphList.Numbers;
            var rtl = new TextLayout("أهلا\nنص", style, 24, 200, new Point());
            Check(rtl.Markers.Children.Count == 2 && rtl.Markers.Bounds.Left > 166 && rtl.Letters.Bounds.Left > 60,
                "Right-aligned Arabic numbers sit in a separate right gutter");
            var doc = new InkDocument();
            var note = new Mark { Tool = Tool.Text, Width = 4, Caption = "Hello", Color = Colors.Gold };
            note.Move(new Point(80, 80));
            var rotation = Matrix.Identity; rotation.RotateAt(30, 80, 80);
            note = note.Transformed(rotation);
            doc.Add(note);
            var side = note.Placement.Transform(note.AttachmentAnchors[2]);
            var target = ShapeAttachments.FindAnchor(doc.Marks, side, 0);
            Check(note.AttachmentAnchors.Length == 8 && target.HasValue && target.Value.Mark == note,
                "Unfilled text boxes expose the eight rectangle anchors");
            var line = Draw(Tool.Arrow, side, new Point(350, 50), 3);
            doc.Add(line, target);
            var edited = doc.EditText(note, note.Caption, style, Colors.Red, 170);
            Check(edited != note && edited.TextFrame.Width == 170 &&
                doc.Marks[1].Endpoint(0) == edited.Placement.Transform(edited.AttachmentAnchors[2]) &&
                doc.Marks[1].Endpoint(1) == line.Endpoint(1), "Style-only edits move the attached end with the rotated side");
            doc.Undo(0);
            Check(doc.Marks[0] == note && doc.Marks[1] == line, "Undo restores text and attached endpoints together");
        }

        private static void VerifyDrawingPng(Studio studio)
        {
            var doc = new InkDocument();
            Check(DrawingPng.Export(doc, 0, 400, 250) == null, "Empty drawings do not produce blank exports");
            var box = Draw(Tool.Rectangle, new Point(15, 15), new Point(85, 85), 4).WithFillColor(Colors.Blue);
            doc.Add(box);
            var arrow = Draw(Tool.Arrow, new Point(85, 50), new Point(160, 50), 3);
            doc.Add(arrow, new ShapeAttachments.Anchor(box, arrow.Endpoint(0)));
            doc.GroupSelected(new System.Collections.Generic.HashSet<Mark> { box, arrow });
            var text = new Mark { Tool = Tool.Text, Caption = "First\n\u0646\u0635", Width = 5, Color = Colors.Gold };
            text.Style = new AnnotationStyle { Font = "Consolas", Bold = true, Italic = true, Strike = true,
                Underline = true, Background = Color.FromArgb(124, 30, 60, 90), Highlight = true,
                Alignment = TextAlignment.Center, List = ParagraphList.Bullets, Direction = ParagraphDirection.Ltr };
            text.WrapWidth = 160;
            text.Move(new Point(190, 25));
            var placement = Matrix.Identity;
            placement.RotateAt(15, 190, 25);
            doc.Add(text.Transformed(placement));
            var pen = Draw(Tool.Pen, new Point(15, 120), new Point(100, 120), 6);
            pen.Move(new Point(140, 135));
            doc.Add(pen.Without(new EllipseGeometry(new Point(55, 120), 10, 10)));
            var shape = CustomShape.Create(Guid.NewGuid().ToString("N"), "Stamp", new StrokeCollection {
                new Stroke(new StylusPointCollection(new[] { new Point(10, 10), new Point(60, 10),
                    new Point(60, 60), new Point(10, 60), new Point(10, 10) }))
            });
            var stamp = Draw(Tool.Custom, new Point(180, 150), new Point(230, 200), 3);
            stamp.ShapeTemplate = shape; stamp.CustomOutline = shape.Outline; stamp.UseShapeFill(true);
            doc.Add(stamp);
            doc.SetNextStepNumber(7);
            var number = new Mark { Tool = Tool.NumberSteps, Width = 4, Color = Colors.Green };
            number.Move(new Point(310, 50)); doc.Add(number);
            var expired = Draw(Tool.Marker, new Point(20, 190), new Point(60, 190), 12);
            expired.Lifetime = 1; doc.Add(expired);
            InkDocument restored;
            using (var file = new MemoryStream()) {
                DrawingPng.Export(doc, 5, 400, 250).Save(file);
                file.Position = 0;
                var preview = new PngBitmapDecoder(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                Check(Pixel(preview, 40, 40)[0] == 255 && Pixel(preview, 1, 1)[3] == 0 && Pixel(preview, 55, 120)[3] == 0,
                    "An ordinary PNG viewer sees the drawing, erasures and transparent background");
                file.Position = 0;
                restored = DrawingPng.Read(file, 400, 250);
                file.Position = 0;
                var smaller = DrawingPng.Read(file, 200, 200);
                Check(smaller.Marks[0].Points[1] == new Point(42.5, 42.5), "Larger canvases scale down proportionally on import");
            }
            var marks = restored.Marks;
            Check(marks.Count == 6 && marks[0].Color == Colors.Red && marks[0].FillColor == Colors.Blue &&
                marks[0].GroupId != null && marks[0].GroupId == marks[1].GroupId &&
                marks[1].StartAttachment.Target == marks[0].AttachmentId && marks[0].AttachmentId != box.AttachmentId,
                "Import preserves layers, fills, groups and live connectors without expired ink");
            Check(marks[2].Style.Equals(text.Style) && marks[2].WrapWidth == text.WrapWidth,
                "Editable PNG preserves formatting, list style, highlight opacity and wrap width");
            Check(marks[2].Caption == text.Caption && marks[2].Placement == placement &&
                marks[3].Points.SequenceEqual(pen.Points) && !marks[3].Intersects(new EllipseGeometry(new Point(55, 120), 1, 1)) &&
                marks[3].Intersects(new EllipseGeometry(new Point(30, 120), 1, 1)),
                "Rotated multilingual text and partially erased strokes retain their original geometry");
            Check(marks[4].ShapeTemplate != shape && marks[4].Intersects(new EllipseGeometry(new Point(205, 175), 1, 1)) &&
                marks[4].AttachmentAnchors.SequenceEqual(stamp.AttachmentAnchors) && marks[5].StepNumber == 7 && restored.NextStepNumber == 8,
                "Custom stamps, anchors and numbered steps are independent of the local library");
            using (var plain = new MemoryStream()) {
                var image = studio.Compose(null, new Drawing.Rectangle(0, 0, 40, 40), false);
                DrawingPng.Encode(image).Save(plain);
                plain.Position = 0;
                Check(DrawingPng.Read(plain, 400, 250) == null, "Camera PNGs have no editable drawing data");
                var bad = new BitmapMetadata("png");
                bad.SetQuery("/tEXt/{str=Wordsmith}", "broken");
                using (var file = new MemoryStream()) {
                    DrawingPng.Encode(image, bad).Save(file);
                    file.Position = 0;
                    bool rejected = false;
                    try { DrawingPng.Read(file, 400, 250); }
                    catch (InvalidDataException) { rejected = true; }
                    Check(rejected, "Damaged drawing data is rejected before replacement");
                }
            }
            var canvas = studio.Document;
            canvas.Add(pen);
            foreach (bool replace in new[] { false, true }) {
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(delegate {
                    var prompt = Application.Current.Windows.OfType<ConfirmationDialog>().Single();
                    Check(FindText(prompt, "Replace current drawing?"), "Import asks before replacing existing ink");
                    var rail = studio.Rail;
                    var corner = rail.PointToScreen(new Point(rail.ActualWidth, 0));
                    var gap = ToolbarLayout.DialogGap * VisualTreeHelper.GetDpi(rail).DpiScaleX;
                    Check((prompt.PointToScreen(new Point()) - (corner + new Vector(gap, 0))).Length <= 1.5,
                        "Replace opens just to the right of the toolbar near the monitor's left edge");
                    if (!replace) Save(Render((FrameworkElement)prompt.Content), "replace-check.png");
                    Click(FindButton(prompt, replace ? "Replace" : "Cancel"));
                }), DispatcherPriority.ApplicationIdle);
                studio.ImportDrawing(restored);
                Check(replace ? canvas.Marks.SequenceEqual(marks) && canvas.NextStepNumber == 8 :
                    canvas.Marks.Single() == pen && canvas.NextStepNumber == 1,
                    replace ? "Replace imports the whole drawing" : "Cancel leaves the canvas and numbering intact");
            }
            canvas.Undo(studio.Now);
            Check(canvas.Marks.Single() == pen && canvas.NextStepNumber == 1, "One Undo restores the previous drawing and numbering");
            canvas.Redo(studio.Now);
            Check(canvas.NextStepNumber == 8 && canvas.EditText(canvas.Marks[2], "Edited").Caption == "Edited",
                "Imported text is editable after Redo");
            canvas.Undo(studio.Now); canvas.Undo(studio.Now);
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "drawing-" + Guid.NewGuid().ToString("N") + ".png");
            try {
                DrawingFileDialog(studio, CommandIds.Export, CaptureSettings.ExportTitle, path);
                Check(File.Exists(path), "Export saves a PNG through the toolbar icon and Save dialog");
                canvas.Clear();
                studio.Run(CommandIds.Visible);
                DrawingFileDialog(studio, CommandIds.Import, CaptureSettings.ImportTitle, path);
                Check(studio.Visible && canvas.Marks.Single() != pen && canvas.Marks.Single().Points.SequenceEqual(pen.Points),
                    "Import opens the saved PNG and reveals the restored drawing on an empty hidden canvas");
                using (var file = File.Create(path)) DrawingPng.Encode(NewFrame()).Save(file);
                var original = canvas.Marks.Single();
                DrawingFileDialog(studio, CommandIds.Import, CaptureSettings.ImportTitle, path,
                    "Only editable PNGs saved with Wordsmith's Export command can be restored.");
                Check(canvas.Marks.Single() == original, "Opening a plain PNG preserves the current drawing");
                File.WriteAllText(path, "invalid drawing");
                DrawingFileDialog(studio, CommandIds.Import, CaptureSettings.ImportTitle, path, CaptureSettings.InvalidDrawing);
                Check(canvas.Marks.Single() == original, "Opening a damaged PNG preserves the current drawing");
                canvas.Clear();
                DrawingFileDialog(studio, CommandIds.Export, CaptureSettings.ExportTitle, null, CaptureSettings.EmptyDrawing);
            } finally { File.Delete(path); }
        }
        private static void DrawingFileDialog(Studio studio, string command, string title, string path, string expectedMessage = null)
        {
            var panel = (Border)((Viewbox)studio.Rail.Content).Child;
            var grip = (Border)((Panel)panel.Child).Children[0];
            grip.RaiseEvent(new MouseButtonEventArgs(WpfMouse.PrimaryDevice, 0, MouseButton.Right)
                { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent });
            Pump();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool submitted = path == null, sawMessage = false;
            timer.Tick += delegate {
                var dialog = FindWindow("#32770", title);
                var prompt = Application.Current.Windows.OfType<ConfirmationDialog>().FirstOrDefault();
                if (clock.Elapsed.TotalSeconds > 12) {
                    if (dialog != IntPtr.Zero) PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    if (prompt != null) prompt.Close();
                    return;
                }
                if (!submitted && dialog != IntPtr.Zero) submitted = SubmitFileName(dialog, path);
                if (prompt == null || !prompt.IsLoaded) return;
                timer.Stop();
                var ok = FindButton(prompt, "OK");
                sawMessage = expectedMessage != null && FindText(prompt, title) && FindText(prompt, expectedMessage) &&
                    ((Border)prompt.Content).Background == ThemeColors.Surface && ok != null && ok.IsDefault && ok.IsCancel;
                if (expectedMessage == CaptureSettings.NotEditable) Save(Render((FrameworkElement)prompt.Content), "import-message-check.png");
                if (ok != null) Click(ok); else prompt.Close();
            };
            timer.Start();
            try { Choose(grip.ContextMenu, command); }
            finally { timer.Stop(); }
            Check(submitted && clock.Elapsed.TotalSeconds <= 12 && (expectedMessage == null || sawMessage),
                expectedMessage == null ? title + " accepts a file path" : "Themed " + title + " message shows " + expectedMessage);
        }
        private static bool SubmitFileName(IntPtr dialog, string path)
        {
            // Windows can create the native dialog before its shell controls are ready.
            if (!IsWindowVisible(dialog) || !IsWindowEnabled(dialog)) return false;
            bool submitted = false;
            EnumChildWindows(dialog, delegate(IntPtr child, IntPtr unused) {
                if (!IsWindowVisible(child) || !IsWindowEnabled(child)) return true;
                var name = new System.Text.StringBuilder(32); GetClassName(child,name,32);
                if (name.ToString() != "Edit") return true;
                submitted = SetText(child, 0x000C, IntPtr.Zero, path) != IntPtr.Zero &&
                    PostMessage(dialog, 0x0111, new IntPtr(1), IntPtr.Zero);
                return false;
            },IntPtr.Zero);
            return submitted;
        }
        private static void VerifyScreenshotOutputSettings(Studio studio)
        {
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Preferences));
            using (var xml = new StringReader("<Preferences><CopyCapture>false</CopyCapture></Preferences>"))
                Check(((Preferences)serializer.Deserialize(xml)).CaptureOutput == ScreenshotOutput.Save,
                    "Existing screenshot preferences without clipboard copying keep the save dialog");
            using (var xml = new StringReader("<Preferences><CopyCapture>true</CopyCapture></Preferences>"))
                Check(((Preferences)serializer.Deserialize(xml)).CaptureOutput == ScreenshotOutput.Both,
                    "Existing screenshot preferences with clipboard copying keep both outputs");
            using (var xml = new StringReader("<Preferences><SaveCapture>false</SaveCapture></Preferences>"))
                Check(((Preferences)serializer.Deserialize(xml)).CaptureOutput == ScreenshotOutput.Save,
                    "Invalid screenshot preferences with both outputs off fall back to saving");

            var dialog = new Details(studio, CommandIds.Settings) { Owner = studio.Rail };
            dialog.Show(); Pump();
            try {
                var group = (Grid)LogicalTreeHelper.FindLogicalNode(dialog, "ScreenshotOutputOptions");
                var choices = group.Children.OfType<RadioButton>().ToArray();
                Check(choices.Select(AutomationProperties.GetName).SequenceEqual(new[] {
                    UiText.SaveScreenshot, UiText.SaveAndCopyScreenshot, UiText.CopyToClipboard }),
                    "Screenshots settings show Save screenshot, Both, and Copy to clipboard in order");
                Check(choices[0].IsChecked == true && FindText(dialog, HelpText.SaveCapture),
                    "Screenshots default to the PNG save dialog");
                var source = (HwndSource)PresentationSource.FromVisual(dialog);
                Check(choices[0].Focus(), "The selected screenshot output accepts keyboard focus");
                PressKey(source.Handle, 0x27, 0x014D0001);
                Check(choices[1].IsKeyboardFocused && choices[1].IsChecked == true && FindText(dialog, HelpText.SaveAndCopyCapture),
                    "Right arrow selects Both and updates the screenshot description");
                var selectedFrame = (Border)choices[1].Template.FindName(ControlLayout.ButtonFrame, choices[1]);
                Check(selectedFrame.Background == ThemeColors.Active && selectedFrame.BorderBrush == Brushes.Transparent &&
                    choices[1].FocusVisualStyle == null, "The focused screenshot output uses the green highlight without a focus border");
                PressKey(source.Handle, 0x25, 0x014B0001);
                Check(choices[0].IsChecked == true && studio.Prefs.CaptureOutput == ScreenshotOutput.Save,
                    "Left arrow returns to Save screenshot");

                var copy = choices[2];
                Point center = copy.TranslatePoint(new Point(copy.ActualWidth / 2, copy.ActualHeight / 2), dialog);
                var hit = dialog.InputHitTest(center) as DependencyObject;
                Check(hit == copy || (hit != null && copy.IsAncestorOf(hit)), "Copy to clipboard can be clicked in the Settings window");
                var click = typeof(RadioButton).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                click.Invoke(copy, null);
                Check(copy.IsChecked == true && FindText(dialog, HelpText.CopyCapture), "Selecting Copy to clipboard updates the screenshot description");
                click.Invoke(copy, null);
                Check(copy.IsChecked == true && copy.IsTabStop && choices.Count(option => option.IsChecked == true) == 1,
                    "Activating the selected screenshot output keeps exactly one option selected");
                using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                    var saved = (Preferences)serializer.Deserialize(file);
                    Check(saved.CaptureOutput == ScreenshotOutput.Copy && saved.CopyCapture && !saved.SaveCapture,
                        "Clipboard-only screenshot output is saved in preferences");
                }
                Save(Render((FrameworkElement)dialog.Content), "screenshot-settings-check.png");
            } finally {
                dialog.Close();
                studio.Prefs.CaptureOutput = ScreenshotOutput.Save;
                studio.SavePreferences();
            }
        }
        private static void VerifyCopyNotice(Studio studio)
        {
            var work = Forms.Screen.FromHandle(new WindowInteropHelper(studio.Rail).Handle).WorkingArea;
            studio.ShowCopyNotice();
            var notice = studio.Notice;
            Check(notice.Dispatcher != studio.Rail.Dispatcher, "Copy confirmations run independently of the Save dialog");
            var window = notice.Dispatcher.Invoke(() => notice.Window, DispatcherPriority.ApplicationIdle);
            notice.Hide();
            Check(!notice.Dispatcher.Invoke(() => window.IsVisible), "The previous confirmation is hidden before another capture");
            int intermediate = 0;
            Border pill = null;
            EventHandler sample = delegate {
                if (pill.Opacity > 0 && pill.Opacity < 1) intermediate++;
            };
            notice.Dispatcher.Invoke(delegate {
                pill = (Border)((Viewbox)window.Content).Child;
                CompositionTarget.Rendering += sample;
            });
            studio.ShowCopyNotice();
            // Simulate the main dispatcher being busy opening the native Save dialog.
            System.Threading.Thread.Sleep(Timing.CopyNoticeFade + TimeSpan.FromMilliseconds(250));
            notice.Dispatcher.Invoke(delegate {
                CompositionTarget.Rendering -= sample;
                Check(intermediate > 0 && pill.Opacity == 1, "The confirmation fades in while the main dispatcher is blocked");
                var center = pill.PointToScreen(new Point(pill.ActualWidth / 2, pill.ActualHeight / 2));
                int styles = GetWindowLong(new WindowInteropHelper(window).Handle, WindowsApi.ExtendedStyleIndex);
                Check(window == notice.Window && window.IsVisible && (styles & WindowsApi.PassThroughStyles) == WindowsApi.PassThroughStyles &&
                    Math.Abs(center.X - work.Left - work.Width / 2.0) <= 1 && center.Y > work.Top && center.Y < work.Bottom,
                    "Repeated copies reuse a click-through confirmation centered on the toolbar monitor");
                var row = (StackPanel)pill.Child;
                var check = (Border)row.Children[0];
                var label = (TextBlock)row.Children[1];
                Check(pill.Background == ThemeColors.Active && pill.BorderBrush == ThemeColors.Surface && pill.BorderThickness == ControlLayout.Border &&
                    check.Background == ThemeColors.Surface && check.Child is Viewbox && label.Text == "Drawing copied" &&
                    label.Foreground == ThemeColors.Mint && label.FontWeight == AppFonts.Emphasis && label.FontSize == AppFonts.CopyNotice,
                    "The copy confirmation uses the selected Settings tab colors and keeps its dark border, check badge and emphasized text");
                Save(Render(pill), "copy-notice-check.png");
            });
            WaitForUi(Timing.CopyNoticeHold + Timing.CopyNoticeFade);
            Check(!notice.Dispatcher.Invoke(() => window.IsVisible), "The screenshot copy confirmation disappears automatically");
            foreach (var screen in Forms.Screen.AllScreens) {
                var area = screen.WorkingArea;
                notice.Show(area, false);
                notice.Dispatcher.Invoke(delegate {
                    WindowRect rect;
                    Check(GetWindowRect(new WindowInteropHelper(window).Handle, out rect) && rect.Top == area.Top + 24 &&
                        Math.Abs(rect.Left + rect.Right - area.Left - area.Right) <= 1,
                        "Copy confirmation keeps its top margin and horizontal center on " + screen.DeviceName +
                        " " + area + " at " + rect.Left + "," + rect.Top + " to " + rect.Right + "," + rect.Bottom);
                }, DispatcherPriority.ApplicationIdle);
                notice.Hide();
            }
        }
        private static void VerifyScreenshotOptions(Studio studio, Drawing.Rectangle desktop, Point[] desktopSamples)
        {
            var rail = studio.Rail;
            var monitor = (Forms.Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Forms.Screen.PrimaryScreen).Bounds;
            Desktop.Place(rail, monitor.Left + 40, monitor.Top + 40); Pump();
            var camera = FindButton(rail, UiText.TakeScreenshot);
            var monitorCenter = new Point(monitor.Width / 2, monitor.Height / 2);
            Check(studio.ChangeShortcut(CommandIds.Camera, Key.F17, ModifierKeys.None) == null,
                "The shared screenshot shortcut can be reassigned");
            studio.Prefs.Shortcuts = true;
            studio.RegisterKeys();
            var railHandle = new WindowInteropHelper(rail).Handle;
            int shortcutId = Array.FindIndex(studio.Bindings, b => b.Command == CommandIds.Camera) + 1;

            VerifyScreenshotMenu(camera, UiText.CurrentMonitor);
            var monitorOption = PopupButton(UiText.CurrentMonitor);
            var menu = (Panel)monitorOption.Parent;
            var background = menu.Children.OfType<CheckBox>().Single();
            Check(Equals(background.Content, UiText.IncludeBackground) && background.IsChecked == true &&
                menu.Children.IndexOf(background) < menu.Children.IndexOf(monitorOption),
                "The screenshot background checkbox is checked by default and sits above the capture modes");
            background.Focus();
            var frame = (Border)background.Template.FindName(ControlLayout.ButtonFrame, background);
            Check(background.IsKeyboardFocused && frame.Background == ThemeColors.Hover && frame.BorderBrush == Brushes.Transparent,
                "The screenshot background row uses a dark focus highlight without an outline");
            VerifyScreenshotCheckboxTheme(background, true);
            VerifyCapture(() => Click(camera), monitor.Size, new[] { monitorCenter });
            Check(!studio.Notice.Dispatcher.Invoke(() => studio.Notice.Window.IsVisible), "Save-only screenshots skip the copy confirmation");

            VerifyScreenshotMenu(camera, UiText.CurrentMonitor);
            background = ScreenshotBackgroundOption();
            background.IsChecked = false;
            VerifyScreenshotCheckboxTheme(background, false);
            Check(!studio.Prefs.IncludeCaptureBackground && PopupButton(UiText.AllMonitors) != null,
                "Clearing Include background keeps the screenshot menu open");
            VerifyCapture(() => Click(PopupButton(UiText.AllMonitors)), desktop.Size, desktopSamples, includeBackground: false);
            VerifyScreenshotMenu(camera, UiText.AllMonitors);
            VerifyCapture(() => SendMessage(railHandle, WindowsApi.HotkeyMessage, new IntPtr(shortcutId),
                new IntPtr(KeyInterop.VirtualKeyFromKey(Key.F17) << 16)), desktop.Size, desktopSamples, includeBackground: false);

            const int margin = 24;
            int left = (int)desktopSamples.Min(p => p.X) - margin;
            int top = (int)desktopSamples.Min(p => p.Y) - margin;
            int right = (int)desktopSamples.Max(p => p.X) + margin;
            int bottom = (int)desktopSamples.Max(p => p.Y) + margin;
            var area = new Drawing.Rectangle(desktop.Left + left, desktop.Top + top, right - left, bottom - top);
            VerifyScreenshotMenu(camera, UiText.AllMonitors);
            VerifyCapture(delegate {
                rail.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                    var selection = Application.Current.Windows.OfType<ScreenshotSelection>().Single();
                    var handle = new WindowInteropHelper(selection).Handle;
                    DragOnOverlay(handle, right, bottom, left, top);
                    if (selection.IsVisible) selection.Close();
                    Check(selection.Area == area, "A reverse drag selects physical pixels across the desktop");
                }));
                Click(PopupButton(UiText.SelectArea));
            }, area.Size, desktopSamples.Select(p => new Point(p.X - left, p.Y - top)).ToArray(), includeBackground: false);
            using (var file = File.OpenRead(studio.Prefs.StoragePath)) {
                var saved = (Preferences)new System.Xml.Serialization.XmlSerializer(typeof(Preferences)).Deserialize(file);
                Check(saved.LastScreenshotMode == ScreenshotMode.SelectArea && !saved.IncludeCaptureBackground,
                    "The last-used screenshot mode and background choice are saved in preferences");
            }

            VerifyScreenshotMenu(camera, UiText.SelectArea);
            rail.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                var selection = Application.Current.Windows.OfType<ScreenshotSelection>().Single();
                var handle = new WindowInteropHelper(selection).Handle;
                DragOnOverlay(handle, left, top, left, top);
                Check(selection.IsVisible, "A click without a drag keeps area selection open");
                selection.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(selection), 0, Key.Escape)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                bool cancelled = !selection.IsVisible && selection.Area.IsEmpty;
                if (selection.IsVisible) selection.Close();
                Check(cancelled, "Escape cancels the area selection");
            }));
            Click(camera);
            Check(FindWindow("#32770", CaptureSettings.SaveTitle) == IntPtr.Zero && studio.Tool == Tool.Pen,
                "Cancelling an area selection repeated by the camera returns to the existing tool");

            studio.Run(CommandIds.Desktop);
            VerifyScreenshotMenu(camera, UiText.SelectArea);
            Check(ScreenshotBackgroundOption().IsChecked == false, "The background checkbox stays unchecked when the screenshot menu reopens");
            VerifyCapture(() => Click(PopupButton(UiText.CurrentMonitor)), monitor.Size, new[] { monitorCenter }, includeBackground: false);
            studio.Run(CommandIds.White);
            VerifyScreenshotMenu(camera, UiText.CurrentMonitor);
            ScreenshotBackgroundOption().IsChecked = true;
            Check(studio.Prefs.IncludeCaptureBackground, "Checking Include background restores normal screenshots");
            rail.HideFlyout();
            studio.Prefs.Shortcuts = false;
            studio.ResetShortcuts();
        }

        private static void VerifyScreenshotMenu(Button camera, string selected)
        {
            HoverEvent(camera, WpfMouse.MouseEnterEvent);
            WaitForUi(Timing.HoverDelay);
            foreach (string mode in new[] { UiText.CurrentMonitor, UiText.AllMonitors, UiText.SelectArea }) {
                var option = PopupButton(mode);
                Check(option != null && option.Background == (mode == selected ? ThemeColors.Active : Brushes.Transparent) &&
                    FindText(option, "F17"), mode + " shows the shared screenshot shortcut and the expected highlight");
            }
        }
        private static void VerifyScreenshotCheckboxTheme(CheckBox checkbox, bool isChecked)
        {
            var indicator = (Border)checkbox.Template.FindName(ControlLayout.CheckBoxIndicator, checkbox);
            var mark = (System.Windows.Shapes.Path)checkbox.Template.FindName(ControlLayout.CheckBoxMark, checkbox);
            Check(indicator.Background == (isChecked ? ThemeColors.Active : ThemeColors.Surface) &&
                indicator.BorderBrush == (isChecked ? ThemeColors.Mint : ThemeColors.Muted) &&
                mark.Stroke == ThemeColors.Mint && mark.Visibility == (isChecked ? Visibility.Visible : Visibility.Hidden),
                "The screenshot checkbox uses Wordsmith colors when " + (isChecked ? "checked" : "unchecked"));
            var menu = (FrameworkElement)((Panel)checkbox.Parent).Parent;
            var image = RenderPopup(menu);
            Check(Pixel(image, image.PixelWidth / 2, 5)[3] == 255, "The screenshot menu renders in the preview");
            Save(image, isChecked ? "screenshot-menu-checked.png" : "screenshot-menu-unchecked.png");
        }
        private static CheckBox ScreenshotBackgroundOption()
        {
            var menu = (Panel)PopupButton(UiText.CurrentMonitor).Parent;
            return menu.Children.OfType<CheckBox>().Single();
        }
        private static void VerifyCapture(Action capture, Drawing.Size size, Point[] redSamples = null, bool includeBackground = true)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "capture-"+Guid.NewGuid().ToString("N")+".png");
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            var clock = System.Diagnostics.Stopwatch.StartNew(); bool submitted = false;
            timer.Tick += delegate {
                IntPtr dialog = FindWindow("#32770", "Save annotated screenshot");
                if (!submitted && dialog != IntPtr.Zero) submitted = SubmitFileName(dialog, path);
                var error = Application.Current.Windows.OfType<ConfirmationDialog>().FirstOrDefault();
                if (error != null && error.IsLoaded) {
                    var body = (StackPanel)((Border)error.Content).Child;
                    foreach (var label in body.Children.OfType<TextBlock>()) Console.Error.WriteLine(label.Text);
                    error.Close(); frame.Continue = false;
                }
                if (File.Exists(path)) frame.Continue = false;
                if (clock.Elapsed.TotalSeconds > 12) {
                    if (dialog != IntPtr.Zero) PostMessage(dialog,0x0010,IntPtr.Zero,IntPtr.Zero);
                    frame.Continue = false;
                }
            };
            timer.Start(); Dispatcher.CurrentDispatcher.BeginInvoke(capture);
            Dispatcher.PushFrame(frame); timer.Stop();
            Check(File.Exists(path), "Camera saves a board PNG through the Windows file dialog");
            using (var stream = File.OpenRead(path)) {
                var saved = new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                var image = new FormatConvertedBitmap(saved,PixelFormats.Bgra32,null,0);
                foreach (Point p in redSamples ?? new Point[0]) {
                    byte[] ink = Pixel(image, (int)p.X, (int)p.Y);
                    Check(ink[2] == 255 && ink[1] < 32 && ink[3] == 255,
                        "Saved PNG contains opaque ink at the monitor's native pixel position");
                }
                byte[] empty = Pixel(image, 2, 2);
                Check(includeBackground ? empty[0] == 255 && empty[3] == 255 : empty[3] == 0,
                    includeBackground ? "Saved screenshot includes the whiteboard background" : "Saved screenshot leaves untouched pixels transparent");
                Check(image.PixelWidth == size.Width && image.PixelHeight == size.Height,
                    "Saved screenshot has the requested area at native resolution");
            }
            File.Delete(path);
        }
        private static void Wheel(IntPtr hwnd, short delta)
        {
            SendMessage(hwnd, 0x020A, new IntPtr(delta << 16), new IntPtr(30 | (30 << 16))); Pump();
        }
        private static void Mouse(IntPtr hwnd, int message, int flags, int x, int y)
        {
            SendMessage(hwnd, message, new IntPtr(flags), new IntPtr(x | (y << 16))); Pump();
        }
        private static BitmapSource NewFrame()
        {
            byte[] data = Enumerable.Repeat((byte)23, 80*80*3).ToArray();
            return BitmapSource.Create(80,80,96,96,PixelFormats.Bgr24,null,data,80*3);
        }
        private static byte[] Pixel(BitmapSource bmp, int x, int y)
        {
            byte[] value = new byte[4]; bmp.CopyPixels(new Int32Rect(x,y,1,1), value, 4, 0); return value;
        }
        private static BitmapSource Render(FrameworkElement element)
        {
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),(int)Math.Ceiling(element.ActualHeight),96,96,PixelFormats.Pbgra32);
            bmp.Render(element); return bmp;
        }
        private static BitmapSource RenderPopup(FrameworkElement panel)
        {
            var snapshot = new System.Windows.Shapes.Rectangle { Fill = new VisualBrush(panel) };
            var size = new Size(panel.ActualWidth, panel.ActualHeight);
            snapshot.Measure(size);
            snapshot.Arrange(new Rect(size));
            return Render(snapshot);
        }
        private static void Save(BitmapSource image, string name)
        {
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name))) png.Save(file);
        }
        private static Button FindButton(DependencyObject node, string name)
        {
            var b = node as Button;
            if (b != null && AutomationProperties.GetName(b) == name) return b;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) {
                var child = FindButton(VisualTreeHelper.GetChild(node,i), name); if (child != null) return child;
            }
            return null;
        }
        private static bool FindText(DependencyObject node, string text)
        {
            var label = node as TextBlock;
            if (label != null && label.Text == text) return true;
            for (int i=0; i<VisualTreeHelper.GetChildrenCount(node); i++) if (FindText(VisualTreeHelper.GetChild(node,i),text)) return true;
            return false;
        }
    }
}
