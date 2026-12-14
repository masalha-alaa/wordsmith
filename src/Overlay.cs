using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Wordsmith
{
    internal sealed class Overlay : Window
    {
        private readonly Studio studio;
        private readonly Canvas layer = new Canvas();
        private readonly Surface surface;
        private readonly InkSelection selection;
        private readonly ContextMenu selectionMenu = Theme.ContextMenu();
        private readonly Border selectionMenuAnchor = new Border { Width = 1, Height = 1, IsHitTestVisible = false };
        private readonly MenuItem layerLabel = new MenuItem {
            IsEnabled = false, FontSize = AppFonts.MenuHint, Foreground = ThemeColors.Muted
        };
        private readonly DispatcherTimer animation;
        private Border copyNotice;
        private Mark preview;
        private InkColorPreview colorPreview;
        private NumberBadge numberPreview;
        private bool erasing, selecting, pointerInside, numberJustPlaced;
        private Point pointer, drawingStart;
        private ShapeAttachments.Anchor? drawingAnchor, drawingStartAnchor, drawingEndAnchor;
        private TextBox editor;
        private Mark textMark;
        private bool editingExistingText;
        internal Overlay(Studio studio)
        {
            this.studio = studio;
            selection = new InkSelection(studio.Document);
            Title = AppInfo.OverlayTitle;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Background = Brushes.Transparent; ShowActivated = false; ShowInTaskbar = false; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = Height = 1;
            surface = new Surface(this);
            layer.Children.Add(surface);
            layer.Children.Add(selectionMenuAnchor);
            ContextMenuService.SetPlacementTarget(surface, selectionMenuAnchor);
            ContextMenuService.SetPlacement(surface, PlacementMode.RelativePoint);
            layer.HorizontalAlignment = HorizontalAlignment.Left;
            layer.VerticalAlignment = VerticalAlignment.Top;
            Content = layer;
            DpiChanged += delegate { Dispatcher.BeginInvoke(new Action(FitDesktop)); };
            SourceInitialized += delegate {
                ((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)).AddHook(studio.WheelMessage);
                RefreshMode();
            };
            surface.MouseLeftButtonDown += Down; surface.MouseMove += Move; surface.MouseLeftButtonUp += Up;
            surface.MouseRightButtonDown += delegate { CommitTextEdit(); UpdateSelectionMode(); };
            surface.MouseRightButtonUp += RestartSteps;
            surface.ContextMenuOpening += OpenSelectionMenu;
            surface.LostMouseCapture += delegate { if (preview != null || erasing || selection.Active) FinishGesture(); };
            surface.MouseLeave += delegate { pointerInside = false; drawingAnchor = null; Redraw(); };
            PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e) { if (studio.Wheel(e.Delta)) e.Handled = true; };
            PreviewKeyDown += ModifierChanged; PreviewKeyUp += ModifierChanged;
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) {
                    if (editor != null) FinishText(false);
                    else if (preview != null) { preview = null; FinishGesture(); }
                    else if (selection.Active || selection.HasSelection) { selection.Clear(); FinishGesture(); }
                    else studio.Run(CommandIds.Cursor);
                    e.Handled = true;
                } else if (editor == null && IsKeyboardFocusWithin &&
                    SelectionDeleteShortcut.Matches(e.Key, Keyboard.Modifiers) && Selecting &&
                    selection.HasSelection && !selection.Active) {
                    selection.Delete();
                    Redraw();
                    e.Handled = true;
                }
            };
            animation = new DispatcherTimer { Interval = Timing.AnimationInterval };
            animation.Tick += delegate {
                if (!IsVisible) return;
                // The overlay can be under the pointer while another window has keyboard focus.
                UpdateSelectionMode();
                bool update = false;
                if (studio.Visible && studio.Tool == Tool.Spotlight) {
                    Point position = surface.PointFromScreen(Desktop.Pointer());
                    if (position != pointer) { pointer = position; update = true; }
                }
                double now = studio.Now;
                if (editingExistingText && textMark.Alpha(now) <= 0) FinishText(false);
                if (studio.Document.Marks.Any(m => m.Alpha(now) < 1)) {
                    if (studio.Document.RemoveExpired(now)) {
                        if (selection.Prune()) {
                            selectionMenu.IsOpen = false;
                            if (selecting && surface.IsMouseCaptured) surface.ReleaseMouseCapture();
                        } else if (selection.Moving && AltHeld) {
                            selection.Update(pointer, ShiftHeld, true, now);
                        } else if (selectionMenu.IsOpen && selectionMenu.Items.Contains(layerLabel)) {
                            layerLabel.Header = selection.LayerLabel;
                        }
                    }
                    update = true;
                }
                if (update) Redraw();
            };
            animation.Start();
            Closed += delegate { animation.Stop(); };
        }
        internal void FitDesktop()
        {
            if (!IsLoaded) return;
            var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
            Desktop.Place(this, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            // A single captured drag can cross monitors. Keep the drawing surface in desktop pixels.
            var toDip = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            layer.LayoutTransform = new ScaleTransform(toDip.M11, toDip.M22);
            layer.Width = surface.Width = bounds.Width;
            layer.Height = surface.Height = bounds.Height;
            selection.Viewport = new Size(bounds.Width, bounds.Height);
            Redraw();
        }
        internal void Redraw() { surface.InvalidateVisual(); }
        internal void ShowCopyNotice(System.Drawing.Rectangle workArea)
        {
            HideCopyNotice();
            bool bottom = studio.Rail.CenterPixel.Y < workArea.Top + workArea.Height / 2;
            var notice = Theme.Box(ThemeColors.Panel, ToolbarLayout.FlyoutRadius, 12);
            notice.Child = Theme.Label(CaptureSettings.DrawingCopied, AppFonts.CopyNotice, ThemeColors.Ink);
            notice.BorderBrush = ThemeColors.Edge;
            notice.BorderThickness = ControlLayout.Border;
            Theme.PositionScreenshotHint(notice, System.Windows.Forms.SystemInformation.VirtualScreen, workArea, bottom);
            copyNotice = notice;
            layer.Children.Add(notice);

            var fade = Timing.CopyNoticeFade;
            var fadeOut = fade + Timing.CopyNoticeHold;
            var opacity = new DoubleAnimationUsingKeyFrames();
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.Zero));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(1, fade));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(1, fadeOut));
            opacity.KeyFrames.Add(new LinearDoubleKeyFrame(0, fadeOut + fade));
            opacity.Completed += delegate { if (copyNotice == notice) HideCopyNotice(); };
            notice.BeginAnimation(OpacityProperty, opacity);
        }
        internal void HideCopyNotice()
        {
            if (copyNotice == null) return;
            layer.Children.Remove(copyNotice);
            copyNotice = null;
        }
        internal void SelectAllInk()
        {
            selectionMenu.IsOpen = false;
            if (selection.Active) FinishGesture();
            selection.SelectAll();
            UpdateCursor();
            Redraw();
        }
        internal void RecolorSelection(Color color)
        {
            if (!selection.HasSelection) return;
            CommitTextEdit();
            if (selection.Active) FinishGesture();
            selection.Recolor(color);
        }
        internal bool HasTextEditor { get { return editor != null; } }
        private bool DesktopInputEnabled { get { return studio.Tool != Tool.Cursor && studio.Tool != Tool.Spotlight; } }
        internal bool Passive { get { return !studio.Visible || (studio.Board == Board.Desktop && !DesktopInputEnabled); } }
        private bool ControlHeld { get { return IsActive ? (Keyboard.Modifiers & ModifierKeys.Control) != 0 : Desktop.ControlHeld; } }
        internal bool Selecting { get { return studio.Visible && (studio.Tool == Tool.Select || selection.Active ||
            (preview == null && ControlHeld &&
            (ToolPresets.DrawingTools.Contains(studio.Tool.ToString()) || Studio.IsShapeTool(studio.Tool)))); } }
        private Binding SelectionDeleteShortcut { get { return studio.Tool == Tool.Select
            ? InternalShortcuts.DeleteSelection : InternalShortcuts.DeleteTemporarySelection; } }
        internal void RefreshMode()
        {
            numberJustPlaced = false;
            drawingAnchor = null;
            selection.SnapAttachments = studio.Prefs.SnapShapeAttachments;
            Desktop.SetPassThrough(this, Passive);
            selectionMenu.IsOpen = false;
            UpdateSelectionMode();
            if (selecting) selection.Prune();
            UpdateCursor();
            if (studio.Tool == Tool.Spotlight && IsLoaded) pointer = surface.PointFromScreen(Desktop.Pointer());
            Redraw();
        }
        private void UpdateSelectionMode()
        {
            bool next = Selecting;
            if (selecting == next) return;
            selecting = next;
            selectionMenu.IsOpen = false;
            surface.ContextMenu = selecting ? selectionMenu : null;
            if (!selecting) selection.Clear();
            drawingAnchor = pointerInside && ConnectorSnapping ? ShapeAttachments.FindAnchor(studio.Document.Marks, pointer, studio.Now) : null;
            UpdateCursor();
            Redraw();
        }
        private void UpdateCursor()
        {
            Cursor = selecting ? selection.CursorAt(pointer) : studio.Tool == Tool.Text ? Cursors.IBeam :
                studio.Tool == Tool.Cursor || studio.Tool == Tool.Spotlight || studio.Tool == Tool.Select ? Cursors.Arrow : Cursors.Cross;
        }
        private void OpenSelectionMenu(object sender, ContextMenuEventArgs e)
        {
            if (surface.ContextMenu == null || selection.Active) { e.Handled = true; return; }
            var point = e.CursorLeft < 0 ? Mouse.GetPosition(surface) : new Point(e.CursorLeft, e.CursorTop);
            selectionMenu.Items.Clear();
            bool inside = selection.Contains(point);
            if (!inside) {
                var hit = selection.HitAt(point);
                if (hit != null && hit.CanFill) {
                    selection.SelectMark(hit);
                    inside = true;
                    Redraw();
                }
            }
            if (inside) {
                layerLabel.Header = selection.LayerLabel;
                selectionMenu.Items.Add(layerLabel);
                AddSelectionSeparator();
                AddSelectionAction("Copy", selection.Copy);
                AddSelectionAction("Duplicate", delegate { selection.Duplicate(studio.Now); });
            }
            if (selection.CanPaste) AddSelectionAction("Paste", delegate { selection.Paste(point, studio.Now); });
            if (inside) {
                AddSelectionSeparator();
                AddSelectionAction("Bring forward", delegate { selection.MoveLayer(true); }, selection.CanMoveLayer(true));
                AddSelectionAction("Bring backward", delegate { selection.MoveLayer(false); }, selection.CanMoveLayer(false));
                if (selection.HasMultipleMarks) {
                    AddSelectionSeparator();
                    if (selection.CanUngroup) AddSelectionAction("Ungroup", selection.Ungroup);
                    else AddSelectionAction("Group", selection.Group);
                }
                var fillTargets = selection.FillTargets();
                if (fillTargets != null) {
                    AddSelectionSeparator();
                    Rect bounds = selection.Bounds;
                    var screenBounds = new Rect(surface.PointToScreen(bounds.TopLeft), surface.PointToScreen(bounds.BottomRight));
                    AddSelectionAction("Fill\u2026", delegate { PickFillColor(fillTargets, screenBounds); });
                }
                var mark = selection.SelectedText;
                if (mark != null) {
                    AddSelectionSeparator();
                    AddSelectionAction("Edit text", delegate { EditText(mark); });
                }
                AddSelectionSeparator();
                AddSelectionAction(CommandIds.Delete, selection.Delete, gesture: SelectionDeleteShortcut.Gesture);
            }
            if (selectionMenu.Items.Count == 0) { e.Handled = true; return; }
            studio.Rail.HideFlyout();
            // WPF initializes popup DPI from its placement target's monitor.
            Canvas.SetLeft(selectionMenuAnchor, point.X);
            Canvas.SetTop(selectionMenuAnchor, point.Y);
            layer.UpdateLayout();
        }
        private void PickFillColor(HashSet<Mark> targets, Rect screenBounds)
        {
            selectionMenu.IsOpen = false;
            var mark = targets.FirstOrDefault(item => item.FillColor.HasValue) ?? targets.First(item => item.CanFill);
            var color = mark.FillColor ?? Color.FromRgb(mark.Color.R, mark.Color.G, mark.Color.B);
            var picker = new InkColorPicker(studio.Rail, color, screenBounds);
            if (ShowColorPicker(picker, targets)) selection.Fill(targets, picker.SelectedColor);
        }
        internal bool ShowColorPicker(InkColorPicker picker, HashSet<Mark> fillTargets = null)
        {
            if (colorPreview != null || (fillTargets == null && (!Selecting || !selection.HasSelection)))
                return picker.ShowDialog() == true;

            colorPreview = new InkColorPreview(fillTargets);
            picker.ColorPicked += QueueColorPreview;
            try { return picker.ShowDialog() == true; }
            finally {
                picker.ColorPicked -= QueueColorPreview;
                CompositionTarget.Rendering -= AdvanceColorPreview;
                bool hadPreview = colorPreview.DisplayedColor.HasValue;
                colorPreview = null;
                if (hadPreview) Redraw();
            }
        }
        private void QueueColorPreview(Color color)
        {
            bool wasWaiting = colorPreview.NeedsFrames;
            colorPreview.Request(color);
            if (wasWaiting == colorPreview.NeedsFrames) return;
            if (wasWaiting) CompositionTarget.Rendering -= AdvanceColorPreview;
            else CompositionTarget.Rendering += AdvanceColorPreview;
        }
        private void AdvanceColorPreview(object sender, EventArgs e)
        {
            if (colorPreview.Advance(((RenderingEventArgs)e).RenderingTime, studio.Now)) Redraw();
            if (!colorPreview.NeedsFrames) CompositionTarget.Rendering -= AdvanceColorPreview;
        }
        private void AddSelectionSeparator()
        {
            selectionMenu.Items.Add(new Separator {
                Style = (Style)selectionMenu.Resources[typeof(Separator)], Background = ThemeColors.Edge
            });
        }
        private void AddSelectionAction(string label, Action action, bool enabled = true, string gesture = "")
        {
            var item = new MenuItem { Header = label, IsEnabled = enabled, InputGestureText = gesture };
            item.Click += delegate { action(); Redraw(); };
            selectionMenu.Items.Add(item);
        }
        private void RestartSteps(object sender, MouseButtonEventArgs e)
        {
            UpdateSelectionMode();
            if (!studio.Visible || selecting || studio.Tool != Tool.NumberSteps) return;
            Point next = e.GetPosition(surface);
            if (next != pointer) numberJustPlaced = false;
            pointer = next; pointerInside = true;
            studio.RestartNumberSteps();
            e.Handled = true;
        }
        private void Down(object sender, MouseButtonEventArgs e)
        {
            studio.Rail.HideFlyout();
            if (!studio.Visible || studio.Tool == Tool.Cursor || studio.Tool == Tool.Spotlight) return;
            FinishText(true);
            pointer = e.GetPosition(surface); pointerInside = true;
            UpdateSelectionMode();
            if (selecting) {
                var hit = e.ClickCount == 2 ? selection.HitAt(pointer) : null;
                if (hit != null && hit.Tool == Tool.Text) {
                    EditText(hit); e.Handled = true; return;
                }
                Focus(); selection.Begin(pointer);
            }
            else if (studio.Tool == Tool.Text) { StartText(NewMark(pointer), false); e.Handled = true; return; }
            else if (studio.Tool == Tool.NumberSteps) {
                Commit(NewMark(pointer));
                numberJustPlaced = true;
                Redraw(); e.Handled = true; return;
            } else if (studio.Tool == Tool.Eraser) { erasing = true; EraseTo(pointer); }
            else {
                drawingStart = pointer;
                drawingStartAnchor = drawingAnchor = ConnectorSnapping
                    ? ShapeAttachments.FindAnchor(studio.Document.Marks, pointer, studio.Now) : null;
                drawingEndAnchor = null;
                preview = NewMark(drawingAnchor.HasValue ? drawingAnchor.Value.Position : pointer);
            }
            if (preview != null && ToolPresets.Shapes.Contains(preview.Tool.ToString())) Focus();
            surface.CaptureMouse();
            Redraw(); e.Handled = true;
        }
        private double EraseRadius { get { return Math.Max(InkSettings.MinimumEraserRadius, studio.Prefs.Width); } }
        private double StrokeWidth { get { return studio.Tool == Tool.Marker
            ? Math.Max(InkSettings.MinimumMarkerWidth, studio.Prefs.Width * InkSettings.MarkerWidthFactor) : studio.Prefs.Width; } }
        private bool ConnectorSnapping { get { return !selecting && studio.Prefs.SnapShapeAttachments && (studio.Tool == Tool.Line || studio.Tool == Tool.Arrow); } }
        private void EraseTo(Point next) { studio.Document.Erase(pointer, next, EraseRadius, studio.Prefs.PartialErase); }
        private Mark NewMark(Point p)
        {
            var mark = new Mark { Tool = studio.Tool, Color = studio.InkColor,
                CustomOutline = studio.Tool == Tool.Custom ? studio.SelectedShape.Outline : null,
                ShapeTemplate = studio.Tool == Tool.Custom ? studio.SelectedShape : null,
                Width = StrokeWidth };
            mark.UseShapeFill(studio.FillShapes);
            mark.Move(p);
            return mark;
        }
        private void Move(object sender, MouseEventArgs e)
        {
            UpdateSelectionMode();
            Point next = e.GetPosition(surface);
            if (next != pointer) numberJustPlaced = false;
            if (selection.Active) selection.Update(next, ShiftHeld, AltHeld, studio.Now);
            if (erasing) EraseTo(next);
            if (preview != null && (next-pointer).LengthSquared >= InkSettings.MinimumMoveSquared) preview.Move(DragEndpoint(next));
            else if (preview == null && ConnectorSnapping)
                drawingAnchor = ShapeAttachments.FindAnchor(studio.Document.Marks, next, studio.Now);
            pointer = next; pointerInside = true;
            if (selecting) UpdateCursor();
            Redraw();
        }
        private void Up(object sender, MouseButtonEventArgs e)
        {
            if (preview == null && !erasing && !selection.Active) return;
            Point next = e.GetPosition(surface);
            if (selection.Active) selection.Complete(next, ShiftHeld, AltHeld, studio.Now);
            if (erasing) EraseTo(next);
            if (preview != null) {
                if (ConnectorSnapping && preview.Points.Count == 1 && (next - drawingStart).LengthSquared < InkSettings.MinimumMoveSquared) {
                    preview = NewMark(drawingStart);
                    drawingStartAnchor = null;
                    preview.FinishAt(drawingStart, studio.Prefs.ClickShapeSize);
                } else preview.FinishAt(DragEndpoint(next), studio.Prefs.ClickShapeSize);
            }
            FinishGesture(); e.Handled = true;
        }
        private static bool ShiftHeld { get { return (Keyboard.Modifiers & ModifierKeys.Shift) != 0; } }
        private static bool AltHeld { get { return (Keyboard.Modifiers & ModifierKeys.Alt) != 0; } }
        private Point DragEndpoint(Point raw)
        {
            Point start = preview.Endpoint(0);
            bool shift = ShiftHeld;
            Point end = ShapeDrag.Endpoint(preview.Tool, start, raw, shift);
            if (!ConnectorSnapping) return end;
            drawingEndAnchor = drawingAnchor = ShapeAttachments.FindAnchor(studio.Document.Marks, end, studio.Now, start, shift);
            return drawingAnchor.HasValue ? drawingAnchor.Value.Position : end;
        }
        private void ModifierChanged(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.LeftCtrl || key == Key.RightCtrl) UpdateSelectionMode();
            if (key == Key.LeftAlt || key == Key.RightAlt) {
                if (selection.Moving) {
                    selection.Update(pointer, ShiftHeld, AltHeld, studio.Now); Redraw();
                    e.Handled = true;
                }
                return;
            }
            if (key != Key.LeftShift && key != Key.RightShift) return;
            if (selection.Active) { selection.Update(pointer, ShiftHeld, AltHeld, studio.Now); Redraw(); }
            if (preview != null && preview.Points.Count > 1 && ToolPresets.Shapes.Contains(preview.Tool.ToString())) {
                preview.Move(DragEndpoint(pointer)); Redraw();
            }
        }
        internal void FinishGesture()
        {
            var mark = preview; preview = null;
            drawingAnchor = null;
            selection.CancelGesture();
            if (mark != null) Commit(mark, drawingStartAnchor, drawingEndAnchor);
            drawingStartAnchor = drawingEndAnchor = null;
            if (erasing) { studio.Document.EndErase(); erasing = false; }
            if (surface.IsMouseCaptured) surface.ReleaseMouseCapture();
            UpdateSelectionMode();
            Redraw();
        }
        private void Commit(Mark mark, ShapeAttachments.Anchor? start = null, ShapeAttachments.Anchor? end = null)
        {
            mark.CompletedAt = studio.Now;
            mark.Lifetime = studio.Prefs.FadeEnabled ? ToolPresets.Lifetimes[studio.Prefs.FadeIndex] : 0;
            studio.Document.Add(mark, start, end);
        }
        private void EditText(Mark mark)
        {
            if (!studio.Document.Marks.Contains(mark)) return;
            selectionMenu.IsOpen = false;
            selection.SelectMark(mark);
            StartText(mark, true);
            Redraw();
        }
        private void StartText(Mark mark, bool existing)
        {
            textMark = mark;
            editingExistingText = existing;
            Point origin = mark.TextOrigin;
            var boxOrigin = origin - new Vector(EditorLayout.TextInset, EditorLayout.TextInset);
            var transform = mark.Placement;
            Vector offset = transform.Transform(boxOrigin) - boxOrigin;
            transform.OffsetX = offset.X; transform.OffsetY = offset.Y;
            editor = new TextBox { AcceptsReturn = true, FontFamily = AppFonts.Family, FontSize = Mark.FontSize(textMark.Width),
                Text = mark.Caption ?? "", RenderTransform = new MatrixTransform(transform), Cursor = Cursors.IBeam,
                MinWidth = EditorLayout.MinimumWidth, MinHeight = EditorLayout.MinimumHeight, Foreground = new SolidColorBrush(textMark.Color), CaretBrush = ThemeColors.Mint,
                Background = ThemeColors.Surface, BorderBrush = ThemeColors.Mint, BorderThickness = ControlLayout.Border,
                Padding = new Thickness(EditorLayout.Padding), SelectionBrush = ThemeColors.Active, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxWidth = Math.Max(EditorLayout.MinimumAvailableWidth, layer.Width-origin.X), MaxHeight = Math.Max(EditorLayout.MinimumAvailableHeight, layer.Height-origin.Y) };
            if (existing) editor.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            Canvas.SetLeft(editor, boxOrigin.X); Canvas.SetTop(editor, boxOrigin.Y);
            editor.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; FinishText(true); }
            };
            layer.Children.Add(editor);
            Activate(); editor.Focus(); Keyboard.Focus(editor);
            editor.CaretIndex = editor.Text.Length;
        }
        internal void CommitTextEdit() { if (editingExistingText) FinishText(true); }
        internal void FinishText(bool commit)
        {
            if (editor == null) return;
            string caption = editor.Text;
            bool restoreFocus = editor.IsKeyboardFocusWithin;
            layer.Children.Remove(editor); editor = null;
            if (commit && editingExistingText) {
                var edited = studio.Document.EditText(textMark, caption);
                if (Selecting) selection.SelectMark(edited);
            } else if (commit && !string.IsNullOrWhiteSpace(caption)) { textMark.Caption = caption; Commit(textMark); }
            editingExistingText = false;
            if (restoreFocus && IsActive) Focus();
            textMark = null; Redraw();
        }
        internal void Paint(DrawingContext dc, bool includePointer, bool includeBackground = true)
        {
            if (!studio.Visible) return;
            if (includeBackground) {
                if (includePointer && DesktopInputEnabled)
                    dc.DrawRectangle(ThemeColors.InputSurface, null, new Rect(0, 0, layer.Width, layer.Height));
                var board = studio.BoardBounds;
                if (board.HasValue) {
                    var desktop = System.Windows.Forms.SystemInformation.VirtualScreen;
                    var bounds = board.Value;
                    var background = studio.Board == Board.White ? ThemeColors.Whiteboard : ThemeColors.Blackboard;
                    dc.DrawRectangle(background, null, new Rect(bounds.Left - desktop.Left, bounds.Top - desktop.Top, bounds.Width, bounds.Height));
                }
            }
            var colors = includePointer && colorPreview != null && colorPreview.DisplayedColor.HasValue ? colorPreview : null;
            if (includePointer && selecting && !editingExistingText) selection.Draw(dc, studio.Now, colors);
            else studio.Document.Draw(dc, studio.Now, includePointer && editingExistingText ? textMark : null,
                colors != null && colors.FillOnly ? colors : null);
            if (!includePointer) return;
            if (preview != null) preview.Draw(dc, studio.Now);
            if (drawingAnchor.HasValue && drawingAnchor.Value.Mark.Alpha(studio.Now) > 0)
                ShapeAttachments.DrawAnchors(dc, drawingAnchor.Value.Mark);
            if (selecting) return;
            if (studio.Tool == Tool.Spotlight)
                dc.DrawEllipse(ThemeColors.SpotlightFill, new Pen(ThemeColors.SpotlightOutline, InkSettings.SpotlightBorder),
                    pointer, InkSettings.SpotlightRadius, InkSettings.SpotlightRadius);
            else if (pointerInside && !numberJustPlaced && studio.Tool == Tool.NumberSteps) {
                int number = studio.Document.NextStepNumber;
                int width = studio.Prefs.Width;
                if (numberPreview == null || numberPreview.Number != number || numberPreview.PenWidth != width)
                    numberPreview = new NumberBadge(number, width);
                numberPreview.Draw(dc, numberPreview.Outline(pointer), pointer, studio.InkColor, .52);
            }
            else if (pointerInside && (studio.Tool == Tool.Eraser || studio.Tool == Tool.Pen || studio.Tool == Tool.Marker)) {
                double radius = studio.Tool == Tool.Eraser ? EraseRadius : Math.Max(InkSettings.MinimumPointerRadius, StrokeWidth / 2.0);
                dc.DrawEllipse(null, new Pen(ThemeColors.PointerOutline, InkSettings.PointerOuterStroke), pointer, radius, radius);
                dc.DrawEllipse(null, new Pen(ThemeColors.PointerInner, InkSettings.PointerInnerStroke), pointer, radius, radius);
            }
        }
        private sealed class Surface : FrameworkElement
        {
            private readonly Overlay owner;
            internal Surface(Overlay owner) { this.owner = owner; }
            protected override void OnRender(DrawingContext context) { owner.Paint(context, true); }
        }
    }
}
