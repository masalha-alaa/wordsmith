using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls.Primitives;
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
        internal readonly Preferences Prefs;
        internal readonly SpellingSuggestions Suggestions = new SpellingSuggestions();
        internal readonly InkDocument Document = new InkDocument();
        internal readonly Toolbar Rail;
        internal readonly Overlay Overlay;
        internal CopyNotice Notice { get; private set; }
        internal Forms.NotifyIcon TrayIcon { get; private set; }
        internal Tool Tool = Defaults.PointerTool;
        internal Board Board = Defaults.Surface;
        internal bool Visible = Defaults.Visible;
        internal bool FillShapes;
        internal Color LastHighlightColor = Theme.ColorOf(InkColors.Yellow);
        internal Color InkColor { get { return Theme.ColorOf(Prefs.Color); } }
        private readonly Stopwatch clock = Stopwatch.StartNew();
        internal double Now { get { return clock.Elapsed.TotalSeconds; } }
        private readonly WheelSizer wheel = new WheelSizer();
        internal Binding[] Bindings { get; private set; }
        internal CustomShape SelectedShape { get; private set; }
        private bool modalDialogOpen;
        private HwndSource source;
        private readonly Dictionary<int, Binding> registered = new Dictionary<int, Binding>();
        private readonly Dictionary<string, string> registrationErrors = new Dictionary<string, string>();
        private bool editingShortcut;
        private Details details;
        private bool capturing, closing;

        internal Studio(Preferences preferences)
        {
            Prefs = preferences;
            Document.SetNextStepNumber(NumberStepsRestartNumber);
            RebuildBindings();
            Overlay = new Overlay(this);
            Rail = new Toolbar(this);
            Rail.LocationChanged += delegate { if (Board != Board.Desktop) Overlay.Redraw(); };
            Overlay.PreviewKeyDown += CanvasShortcutKeyDown;
            Rail.PreviewKeyDown += CanvasShortcutKeyDown;
        }
        private void RebuildBindings()
        {
            foreach (int id in registered.Keys) Desktop.UnregisterHotKey(source.Handle, id);
            registered.Clear();
            var shapes = Prefs.CustomShapes.Select(s => new Binding(s.Command, s.Name, Key.None, ModifierKeys.None));
            Bindings = Shortcuts.All.Concat(shapes).Select(b => {
                var custom = Prefs.ShortcutOverrides.Find(o => o != null && o.Command == b.Command);
                return custom == null ? b : new Binding(b.Command, b.Name, custom.Key, custom.Modifiers);
            }).ToArray();
            RegisterKeys();
        }
        internal void Start()
        {
            Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Application.Current.MainWindow = Rail;
            Overlay.Show();
            Overlay.FitDesktop();
            Rail.Owner = Overlay;
            new WindowInteropHelper(Rail).EnsureHandle();
            Rail.InitialPosition();
            Rail.Show();
            source = HwndSource.FromHwnd(new WindowInteropHelper(Rail).Handle);
            source.AddHook(Messages);
            RegisterKeys();
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            Rail.Closed += delegate { Close(); };
            Application.Current.Exit += delegate { Stop(); };
            var menu = new Forms.ContextMenu();
            menu.MenuItems.Add("Exit " + AppInfo.Name, delegate { Close(); });
            using (var stream = typeof(Studio).Assembly.GetManifestResourceStream(AppInfo.IconResource)) {
                TrayIcon = new Forms.NotifyIcon {
                    Text = AppInfo.Name, ContextMenu = menu,
                    Icon = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize), Visible = true
                };
                TrayIcon.MouseClick += delegate(object sender, Forms.MouseEventArgs e) {
                    if (e.Button == Forms.MouseButtons.Left && !closing && !Rail.IsVisible) {
                        Overlay.Show(); Overlay.FitDesktop();
                        Rail.InitialPosition(); Rail.Show();
                        RegisterKeys();
                    }
                };
            }
        }
        internal void HideToTray()
        {
            if (closing || capturing || modalDialogOpen || !Rail.IsVisible) return;
            Overlay.FinishText(true); Overlay.FinishGesture();
            if (details != null) details.Close();
            if (Notice != null) Notice.Hide();
            Rail.HideFlyout(); Rail.Hide(); Overlay.Hide();
            RegisterKeys();
        }
        private void DisplayChanged(object sender, EventArgs args)
        {
            Rail.Dispatcher.BeginInvoke(new Action(delegate { if (!closing && Rail.IsVisible) { Overlay.FitDesktop(); Rail.KeepOnScreen(); } }));
        }
        internal string ShortcutHint(string command)
        {
            if (ToolPresets.PointerModes.Contains(command)) command = CommandIds.PointerMode;
            var binding = Array.Find(Bindings, b => b.Command == command);
            return binding == null || Prefs.DisabledShortcuts.Contains(command) ? "" : binding.Gesture;
        }
        internal void ToggleShortcut(string command)
        {
            if (!Prefs.DisabledShortcuts.Remove(command)) Prefs.DisabledShortcuts.Add(command);
            RegisterKeys();
            Rail.Refresh(shortcutsChanged: true);
            SavePreferences();
        }
        internal void ResetShortcuts()
        {
            // Release old chords first, including any assigned to another command in the default layout.
            SetShortcutEditing(true);
            Prefs.ShortcutOverrides.Clear();
            Prefs.DisabledShortcuts.Clear();
            RebuildBindings();
            SetShortcutEditing(false);
            Rail.Refresh(shortcutsChanged: true);
            SavePreferences();
        }
        internal string ChangeShortcut(string command, Key key, ModifierKeys modifiers)
        {
            int index = Array.FindIndex(Bindings, b => b.Command == command);
            var old = Bindings[index];
            bool unassign = key == Key.None && index >= Shortcuts.All.Length;
            if (!unassign && modifiers == ModifierKeys.None && (key < Key.F1 || key > Key.F24))
                return UiText.InvalidShortcut;
            var duplicate = Array.Find(Bindings, b => b.Command != command && b.Matches(key, modifiers));
            if (!unassign && duplicate != null) return string.Format(UiText.AssignedShortcut, duplicate.Name);
            var next = new Binding(command, old.Name, key, modifiers);
            if (!unassign && (key != old.Key || modifiers != old.Modifiers)) {
                string error = ProbeShortcut(next);
                if (error != null) return error;
            }
            Bindings[index] = next;
            RegisterKeys();
            string registrationError;
            if (registrationErrors.TryGetValue(command, out registrationError)) {
                Bindings[index] = old;
                RegisterKeys();
                return registrationError;
            }
            Prefs.ShortcutOverrides.RemoveAll(o => o.Command == command);
            if (!unassign && (index >= Shortcuts.All.Length || Shortcuts.All[index].Key != key || Shortcuts.All[index].Modifiers != modifiers))
                Prefs.ShortcutOverrides.Add(new ShortcutOverride { Command = command, Key = key, Modifiers = modifiers });
            Rail.Refresh(shortcutsChanged: true);
            SavePreferences();
            return null;
        }
        internal void SetShortcutEditing(bool editing)
        {
            editingShortcut = editing;
            RegisterKeys();
        }
        private string TryRegister(int id, Binding binding)
        {
            uint modifiers = WindowsApi.HotkeyNoRepeat | (uint)binding.Modifiers;
            if (Desktop.RegisterHotKey(source.Handle, id, modifiers, (uint)KeyInterop.VirtualKeyFromKey(binding.Key))) return null;
            return Marshal.GetLastWin32Error() == WindowsApi.HotkeyAlreadyRegistered ? UiText.ReservedShortcut : UiText.UnavailableShortcut;
        }
        private string ProbeShortcut(Binding binding)
        {
            // Separate ID so a queued probe notification can never run a command.
            int probeId = Bindings.Length + 1;
            string error = TryRegister(probeId, binding);
            if (error == null) Desktop.UnregisterHotKey(source.Handle, probeId);
            return error;
        }
        internal string ShortcutError(Binding binding)
        {
            if (binding.Key == Key.None) return null;
            string error;
            if (registrationErrors.TryGetValue(binding.Command, out error)) return error;
            return registered.ContainsValue(binding) ? null : ProbeShortcut(binding);
        }
        internal void RegisterKeys()
        {
            if (source == null || source.IsDisposed) return;
            registrationErrors.Clear();
            // Existing user assignments take priority when a new default uses the same chord.
            var overrides = new HashSet<string>(Prefs.ShortcutOverrides.Where(o => o != null).Select(o => o.Command));
            foreach (int i in Enumerable.Range(0, Bindings.Length).OrderByDescending(index => overrides.Contains(Bindings[index].Command))) {
                var b = Bindings[i];
                int id = i + 1;
                bool wanted = Rail.IsVisible && b.Key != Key.None && Prefs.Shortcuts && !editingShortcut && !modalDialogOpen && !Prefs.DisabledShortcuts.Contains(b.Command)
                    && (Visible || b.Command == CommandIds.Visible);
                Binding previous;
                if (registered.TryGetValue(id, out previous)) {
                    if (wanted && previous == b) continue;
                    Desktop.UnregisterHotKey(source.Handle, id);
                    registered.Remove(id);
                }
                if (!wanted) continue;
                string error = TryRegister(id, b);
                if (error == null) registered.Add(id, b);
                else registrationErrors.Add(b.Command, error);
            }
        }
        private IntPtr Messages(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WindowsApi.HotkeyMessage) {
                Binding binding;
                long chord = lParam.ToInt64();
                if (registered.TryGetValue(wParam.ToInt32(), out binding) &&
                    (chord & 0xffff & ~WindowsApi.HotkeyNoRepeat) == (int)binding.Modifiers &&
                    ((chord >> WindowsApi.HighWordShift) & 0xffff) == KeyInterop.VirtualKeyFromKey(binding.Key)) {
                    handled = true;
                    if (!capturing && (binding.Command == CommandIds.Visible || details == null || !details.IsActive)) Run(binding.Command);
                }
            }
            return IntPtr.Zero;
        }
        internal static string TitleOf(string command)
        {
            string title;
            return command != null && UiText.ToolTitles.TryGetValue(command, out title) ? title : command;
        }
        internal static bool IsShapeTool(Tool tool)
        {
            return tool == Tool.Custom || ToolPresets.Shapes.Contains(tool.ToString());
        }
        private static bool IsDrawingOrErasingTool(Tool tool)
        {
            return ToolPresets.DrawingTools.Contains(tool.ToString()) || IsShapeTool(tool) || tool == Tool.Eraser;
        }
        private void CanvasShortcutKeyDown(object sender, KeyEventArgs e)
        {
            if (closing || capturing || modalDialogOpen || !Visible || Overlay.HasTextEditor || e.OriginalSource is TextBoxBase) return;
            var binding = InternalShortcuts.Find(e.Key, Keyboard.Modifiers);
            if (binding == null) return;

            if (binding == InternalShortcuts.SelectAll && Tool == Tool.Select) {
                e.Handled = true;
                Overlay.SelectAllInk();
            } else if ((binding.Command == CommandIds.Undo || binding.Command == CommandIds.Redo) && IsDrawingOrErasingTool(Tool)) {
                e.Handled = true;
                Run(binding.Command);
            }
        }
        internal bool Wheel(int delta)
        {
            if (!Visible || capturing || Overlay.Selecting) return false;
            bool canResize = Tool == Tool.Pen || Tool == Tool.Marker ||
                Tool == Tool.NumberSteps || IsShapeTool(Tool) ||
                (Tool == Tool.Text && !Overlay.HasTextEditor) ||
                (Tool == Tool.Eraser && Prefs.PartialErase);
            if (!canResize) return false;
            int width = wheel.Apply(Prefs.Width, delta);
            if (width != Prefs.Width) { Prefs.Width = width; Overlay.Redraw(); Rail.RefreshPenWidth(); }
            return true;
        }
        internal IntPtr WheelMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Wheel messages can target the focused HWND even when WPF has no directly-over element.
            if (message == WindowsApi.MouseWheelMessage) handled = Wheel(unchecked((short)(wParam.ToInt64() >> WindowsApi.HighWordShift)));
            return IntPtr.Zero;
        }
        internal void SetColor(string hex)
        {
            Prefs.Color = hex;
            if (Overlay.Selecting) Overlay.RecolorSelection(InkColor);
            Rail.Refresh(); Overlay.Redraw();
        }
        internal int NumberStepsRestartNumber { get { return Prefs.RestartNumberStepsAtZero ? 0 : 1; } }
        internal void RestartNumberSteps()
        {
            Document.SetNextStepNumber(NumberStepsRestartNumber);
            Rail.HideFlyout();
            Overlay.Redraw();
        }
        internal void Run(string command, bool keepFlyoutOpen = false)
        {
            if (closing || capturing || modalDialogOpen) return;
            Overlay.FinishText(true); Overlay.FinishGesture();
            bool wasVisible = Visible;
            Tool tool;
            var customShape = Prefs.CustomShapes.Find(s => s.Command == command);
            if (customShape != null) {
                SelectedShape = customShape;
                command = Tool.Custom.ToString();
            }
            if (command == CommandIds.EraseWhole || command == CommandIds.ErasePartial) {
                Prefs.PartialErase = command == CommandIds.ErasePartial;
                command = CommandIds.Eraser;
            }
            if (command == CommandIds.PointerMode) {
                int current = Array.IndexOf(ToolPresets.PointerModes, Tool.ToString());
                command = ToolPresets.PointerModes[(current + 1) % ToolPresets.PointerModes.Length];
            }
            if (Enum.TryParse<Tool>(command, out tool)) { Tool = tool; Visible = true; wheel.Reset(); }
            else if (command.StartsWith(CommandIds.Quick, StringComparison.Ordinal)) { SetColor(Prefs.QuickColors[int.Parse(command.Substring(CommandIds.Quick.Length))]); }
            else if (command.StartsWith(CommandIds.Size, StringComparison.Ordinal) && command.Length > CommandIds.Size.Length) {
                Prefs.Width = int.Parse(command.Substring(CommandIds.Size.Length)); wheel.Reset();
            } else if (command == CommandIds.FadeOff) Prefs.FadeEnabled = false;
            else if (command.StartsWith(CommandIds.Fade, StringComparison.Ordinal) && command.Length > CommandIds.Fade.Length) {
                Prefs.FadeIndex = int.Parse(command.Substring(CommandIds.Fade.Length)); Prefs.FadeEnabled = true;
            } else switch (command) {
                case CommandIds.Visible: Visible = !Visible; break;
                case CommandIds.Fade: Prefs.FadeEnabled = !Prefs.FadeEnabled; break;
                case CommandIds.Undo: Document.Undo(Now); break;
                case CommandIds.Redo: Document.Redo(Now); break;
                case CommandIds.Clear: Document.Clear(); break;
                case CommandIds.Desktop: Board = Board.Desktop; break;
                case CommandIds.White: case CommandIds.Black:
                    Board target = command == CommandIds.White ? Board.White : Board.Black;
                    Board = Board == target ? Board.Desktop : target;
                    if (Prefs.LastBoard != target) {
                        Prefs.LastBoard = target;
                        SavePreferences();
                    }
                    Visible = true;
                    break;
                case CommandIds.Import: case CommandIds.Export: DrawingFile(command); return;
                case CommandIds.Camera: Capture(Prefs.LastScreenshotMode); return;
                case CommandIds.CameraAll: Capture(ScreenshotMode.AllMonitors); return;
                case CommandIds.CameraMonitor: Capture(ScreenshotMode.CurrentMonitor); return;
                case CommandIds.CameraArea: Capture(ScreenshotMode.SelectArea); return;
                case CommandIds.CreateShape: EditShape(null); return;
                case CommandIds.Shortcuts: case CommandIds.Settings: case CommandIds.Tips: case CommandIds.About: OpenDetails(command); return;
                case CommandIds.Close: Close(); return;
            }
            if (Visible != wasVisible) RegisterKeys();
            if (!keepFlyoutOpen) Rail.HideFlyout();
            Rail.Refresh(); Overlay.RefreshMode();
            // Keep input with the flyout while it is showing the newly selected tool's controls.
            if (!keepFlyoutOpen && !Overlay.Passive && (IsDrawingOrErasingTool(tool) || tool == Tool.Select))
                Overlay.Activate();
        }
        internal void EditShape(CustomShape shape)
        {
            if (modalDialogOpen || (shape == null && Prefs.CustomShapes.Count >= ShapeSettings.Capacity)) return;
            Rail.HideFlyout();
            modalDialogOpen = true;
            RegisterKeys();
            try {
                var editor = new ShapeEditor(this, shape);
                if (editor.ShowInWorkArea() == true) {
                    var result = editor.Result;
                    if (shape == null) Prefs.CustomShapes.Add(result);
                    else Prefs.CustomShapes[Prefs.CustomShapes.IndexOf(shape)] = result;
                    if (SelectedShape == shape && shape != null) SelectedShape = result;
                    ShapesChanged();
                }
            } finally { modalDialogOpen = false; RegisterKeys(); }
        }
        internal void DeleteShape(CustomShape shape, Point topRight)
        {
            Rail.HideFlyout();
            modalDialogOpen = true;
            RegisterKeys();
            try {
                if (new ConfirmationDialog(Rail, "Delete custom shape", "Remove \"" + shape.Name + "\" from Shapes?",
                    "Delete", topRight).ShowDialog() != true) return;
                Prefs.CustomShapes.Remove(shape);
                Prefs.ShortcutOverrides.RemoveAll(o => o.Command == shape.Command);
                Prefs.DisabledShortcuts.Remove(shape.Command);
                if (SelectedShape == shape) {
                    SelectedShape = null;
                    if (Tool == Tool.Custom) Tool = Defaults.ShapeTool;
                }
                ShapesChanged();
            } finally { modalDialogOpen = false; RegisterKeys(); }
        }
        private void ShapesChanged()
        {
            RebuildBindings();
            Rail.Refresh();
            if (details != null) details.RefreshShapeShortcuts();
            SavePreferences();
        }
        private void OpenDetails(string page)
        {
            Rail.HideFlyout();
            if (details != null) { details.Select(page); details.Activate(); return; }
            details = new Details(this, page) { Owner = Rail };
            details.PreviewMouseDown += delegate { Overlay.CommitTextEdit(); };
            details.Closed += delegate { details = null; SavePreferences(); };
            details.Show();
        }
        internal bool ShowTextPicker(InkColorPicker picker)
        {
            modalDialogOpen = true;
            RegisterKeys();
            try { return picker.ShowDialog() == true; }
            finally { modalDialogOpen = false; RegisterKeys(); }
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
            if (Notice != null) Notice.Stop();
            var icon = TrayIcon.Icon;
            var menu = TrayIcon.ContextMenu;
            TrayIcon.Visible = false;
            TrayIcon.Dispose();
            menu.Dispose();
            icon.Dispose();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            if (source != null && !source.IsDisposed) {
                foreach (int id in registered.Keys) Desktop.UnregisterHotKey(source.Handle, id);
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
                    var frame = BitmapSource.Create(bmp.Width, bmp.Height, WindowsApi.DipsPerInch, WindowsApi.DipsPerInch, PixelFormats.Bgr24, null,
                        data.Scan0, checked(data.Stride*bmp.Height), data.Stride);
                    frame.Freeze(); return frame;
                } finally { bmp.UnlockBits(data); }
            }
        }
        internal BitmapSource Compose(BitmapSource desktop, Drawing.Rectangle? area = null, bool includeBackground = true)
        {
            var screen = Forms.SystemInformation.VirtualScreen;
            var bounds = area ?? screen;
            int width = desktop == null ? bounds.Width : desktop.PixelWidth;
            int height = desktop == null ? bounds.Height : desktop.PixelHeight;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) {
                if (includeBackground && desktop != null) dc.DrawImage(desktop, new Rect(0, 0, width, height));
                dc.PushTransform(new TranslateTransform(screen.Left - bounds.Left, screen.Top - bounds.Top));
                Overlay.Paint(dc, false, includeBackground);
                dc.Pop();
            }
            var result = new RenderTargetBitmap(width, height, WindowsApi.DipsPerInch, WindowsApi.DipsPerInch, PixelFormats.Pbgra32);
            result.Render(visual); result.Freeze(); return result;
        }
        private Forms.Screen ToolbarScreen
        {
            get { return Forms.Screen.FromHandle(new WindowInteropHelper(Rail).Handle); }
        }
        internal Drawing.Rectangle? BoardBounds
        {
            get { return Visible && Board != Board.Desktop ? ToolbarScreen.Bounds : (Drawing.Rectangle?)null; }
        }
        private static SaveFileDialog PngSaveDialog(string title, string prefix = CaptureSettings.NamePrefix)
        {
            return new SaveFileDialog { Title = title, Filter = CaptureSettings.FileFilter,
                AddExtension = true, DefaultExt = CaptureSettings.Extension,
                FileName = prefix + DateTime.Now.ToString(CaptureSettings.TimestampFormat),
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
        }
        private void DrawingFile(string command)
        {
            Rail.HideFlyout();
            modalDialogOpen = true;
            RegisterKeys();
            bool importing = command == CommandIds.Import;
            string title = importing ? CaptureSettings.ImportTitle : CaptureSettings.ExportTitle;
            try {
                var screen = Forms.SystemInformation.VirtualScreen;
                if (importing) {
                    var open = new OpenFileDialog { Title = title, Filter = CaptureSettings.FileFilter,
                        InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
                    if (open.ShowDialog(Rail) != true) return;
                    InkDocument drawing;
                    using (var stream = open.OpenFile()) drawing = DrawingPng.Read(stream, screen.Width, screen.Height);
                    if (drawing == null) {
                        new ConfirmationDialog(Rail, title, CaptureSettings.NotEditable).ShowDialog();
                        return;
                    }
                    ImportDrawing(drawing);
                } else {
                    var png = DrawingPng.Export(Document, Now, screen.Width, screen.Height);
                    if (png == null) {
                        new ConfirmationDialog(Rail, title, CaptureSettings.EmptyDrawing).ShowDialog();
                        return;
                    }
                    var save = PngSaveDialog(title, CaptureSettings.NamePrefix + "drawing ");
                    if (save.ShowDialog(Rail) == true) {
                        using (var stream = save.OpenFile()) png.Save(stream);
                    }
                }
            } catch (Exception e) {
                new ConfirmationDialog(Rail, title, e.Message).ShowDialog();
            } finally { modalDialogOpen = false; RegisterKeys(); }
        }
        internal void ImportDrawing(InkDocument drawing)
        {
            if (Document.Marks.Count != 0 && new ConfirmationDialog(Rail, "Replace current drawing",
                "Importing this PNG will replace the drawing on your canvas.", "Replace").ShowDialog() != true) return;
            Document.ReplaceDrawing(drawing);
            Visible = true;
            Rail.Refresh();
            Overlay.RefreshMode();
        }
        private static void CopyScreenshot(BitmapSource image, bool includeBackground)
        {
            if (includeBackground) { Clipboard.SetImage(image); return; }
            using (var png = new MemoryStream()) {
                DrawingPng.Encode(image).Save(png);
                png.Position = 0;
                var data = new DataObject();
                data.SetImage(image);
                data.SetData(CaptureSettings.ClipboardPngFormat, png, false);
                Clipboard.SetDataObject(data, true);
            }
        }
        internal void ShowCopyNotice()
        {
            if (Notice == null) Notice = new CopyNotice();
            var work = ToolbarScreen.WorkingArea;
            Notice.Show(work, Rail.CenterPixel.Y < work.Top + work.Height / 2);
        }
        private async void Capture(ScreenshotMode mode)
        {
            capturing = true; Rail.HideFlyout();
            if (Notice != null) Notice.Hide();
            bool includeBackground = Prefs.IncludeCaptureBackground;
            var output = Prefs.CaptureOutput;
            try {
                if (Prefs.LastScreenshotMode != mode) {
                    Prefs.LastScreenshotMode = mode;
                    SavePreferences();
                }

                var desktopBounds = Forms.SystemInformation.VirtualScreen;
                Drawing.Rectangle area;
                switch (mode) {
                    case ScreenshotMode.AllMonitors:
                        area = desktopBounds;
                        break;
                    case ScreenshotMode.SelectArea:
                        var selection = new ScreenshotSelection(desktopBounds, ToolbarScreen.Bounds) { Owner = Rail };
                        if (selection.ShowDialog() != true) return;
                        area = selection.Area;
                        break;
                    default:
                        area = ToolbarScreen.Bounds;
                        break;
                }
                var bounds = Drawing.Rectangle.Intersect(area, Forms.SystemInformation.VirtualScreen);
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                BitmapSource desktop = null;
                if (includeBackground && !BoardBounds.GetValueOrDefault().Contains(bounds)) {
                    try {
                        Rail.Opacity = 0; Overlay.Opacity = 0;
                        if (details != null) details.Opacity = 0;
                        await Rail.Dispatcher.InvokeAsync(delegate {}, DispatcherPriority.ApplicationIdle);
                        await System.Threading.Tasks.Task.Delay(Timing.CaptureDelayMilliseconds);
                        Desktop.DwmFlush();
                        desktop = DesktopPixels(bounds);
                    } finally { Overlay.Opacity = 1; Rail.Opacity = 1; if (details != null) details.Opacity = 1; }
                }
                var result = Compose(desktop, bounds, includeBackground);
                if (output != ScreenshotOutput.Save) {
                    try {
                        CopyScreenshot(result, includeBackground);
                        ShowCopyNotice();
                    } catch (System.Runtime.InteropServices.ExternalException) {
                        string message = output == ScreenshotOutput.Both ? CaptureSettings.ClipboardBusyWithSave : CaptureSettings.ClipboardBusy;
                        new ConfirmationDialog(Rail, AppInfo.Name, message).ShowDialog();
                    }
                }
                if (output == ScreenshotOutput.Copy) return;
                var save = PngSaveDialog(CaptureSettings.SaveTitle);
                if (save.ShowDialog(Rail) == true) {
                    using (var stream = save.OpenFile()) DrawingPng.Encode(result).Save(stream);
                }
            } catch (Exception e) {
                new ConfirmationDialog(Rail, CaptureSettings.ErrorTitle, e.Message).ShowDialog();
            } finally { capturing = false; }
        }
    }

    internal static class Program
    {
        [STAThread] private static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, AppInfo.MutexName, out first)) {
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
