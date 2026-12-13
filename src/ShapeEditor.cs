using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class ShapeEditor : Window
    {
        private readonly ShapeDrawingPad pad;
        private readonly TextBox name;
        private readonly TextBlock status;
        private readonly Button save, undo, clear;
        private readonly List<CustomShape> library;
        private readonly CustomShape original;
        internal CustomShape Result { get; private set; }

        internal ShapeEditor(Studio studio, CustomShape original)
        {
            library = studio.Prefs.CustomShapes; this.original = original;
            Owner = studio.Rail; Title = original == null ? CommandIds.CreateShape : "Edit custom shape";
            Icon = Theme.Logo; FontFamily = AppFonts.Family; FontSize = AppFonts.Body;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual; Topmost = true; ShowInTaskbar = false;
            Background = ThemeColors.Blackboard;
            DpiChanged += delegate {
                if (IsVisible) Dispatcher.BeginInvoke(new Action(delegate { if (IsVisible) FitWorkArea(); }));
            };

            var content = new StackPanel { Width = ShapeSettings.PadSize + 2 };
            Content = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                Margin = DetailsLayout.BodyMargin, Child = content };
            content.Children.Add(Theme.Label(Title, AppFonts.WindowTitle, ThemeColors.Ink, true));
            var nameRow = new DockPanel { Margin = new Thickness(0, 14, 0, 12) };
            nameRow.Children.Add(Theme.Label("Name  ", AppFonts.SettingLabel, ThemeColors.Muted));
            name = new TextBox { Name = "ShapeName", MaxLength = ShapeSettings.NameLength, Text = original == null ? NextName() : original.Name,
                Background = ThemeColors.Panel, BorderBrush = ThemeColors.Edge, Foreground = ThemeColors.Ink,
                CaretBrush = ThemeColors.Mint, SelectionBrush = ThemeColors.Active, Padding = DetailsLayout.TabPadding };
            System.Windows.Automation.AutomationProperties.SetName(name, "Shape name");
            nameRow.Children.Add(name); content.Children.Add(nameRow);
            pad = new ShapeDrawingPad(original == null ? new StrokeCollection() : original.OpenDrawing()) {
                Name = "DrawingArea", SnappingEnabled = studio.Prefs.ShapeLengthSnapping,
                GridSnapping = studio.Prefs.ShapeGridSnapping };
            PreviewKeyDown += pad.OnControlChanged; PreviewKeyUp += pad.OnControlChanged;
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (!InternalShortcuts.Undo.Matches(e.Key, Keyboard.Modifiers) || name.IsKeyboardFocusWithin) return;
                pad.UndoStroke();
                e.Handled = true;
            };
            System.Windows.Automation.AutomationProperties.SetName(pad, "Shape drawing area");
            var fill = Theme.MenuCheckBox("Fill", false);
            fill.Name = "ShapeEditorFill";
            // The Fill checkbox is currently unused in the custom shape editor.
            fill.Visibility = Visibility.Collapsed;
            RoutedEventHandler toggleFill = delegate { pad.FillNewStrokes = fill.IsChecked == true; };
            fill.Checked += toggleFill; fill.Unchecked += toggleFill;
            var choices = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 3, Margin = DetailsLayout.ParagraphMargin };
            foreach (var kind in ShapeSettings.EditorTools) {
                var button = ActionButton(kind.ToString(), kind == Tool.Pen);
                button.Padding = new Thickness(0, 6, 0, 6);
                button.Click += delegate {
                    pad.SelectTool(kind);
                    fill.IsEnabled = kind == Tool.Pen || ShapeDrag.IsClosedShape(kind);
                    foreach (Button choice in choices.Children) {
                        choice.Background = choice == button ? ThemeColors.Active : Brushes.Transparent;
                        ((TextBlock)choice.Content).Foreground = choice == button ? ThemeColors.Mint : ThemeColors.Ink;
                        ((TextBlock)choice.Content).FontWeight = choice == button ? AppFonts.Emphasis : AppFonts.Regular;
                    }
                };
                choices.Children.Add(button);
            }
            content.Children.Add(choices);
            content.Children.Add(fill);
            var layers = new Grid(); layers.Children.Add(pad); layers.Children.Add(pad.Guides);
            content.Children.Add(new Border { BorderBrush = ThemeColors.Muted, BorderThickness = ControlLayout.Border, Child = layers });
            var snap = new CheckBox { Name = "ShapeLengthSnapping", Content = "Snap to matching sizes and show alignment guides",
                IsChecked = pad.SnappingEnabled, Foreground = ThemeColors.Ink, FontSize = AppFonts.SettingLabel,
                Margin = new Thickness(0, 9, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
            RoutedEventHandler toggleSnap = delegate {
                pad.SnappingEnabled = studio.Prefs.ShapeLengthSnapping = snap.IsChecked == true;
                studio.SavePreferences();
            };
            snap.Checked += toggleSnap; snap.Unchecked += toggleSnap;
            content.Children.Add(snap);
            var grid = new CheckBox { Name = "ShapeGridSnapping", Content = "Snap to grid",
                IsChecked = pad.GridSnapping, Foreground = ThemeColors.Ink, FontSize = AppFonts.SettingLabel,
                Margin = new Thickness(0, 5, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
            RoutedEventHandler toggleGrid = delegate {
                pad.GridSnapping = studio.Prefs.ShapeGridSnapping = grid.IsChecked == true;
                studio.SavePreferences();
            };
            grid.Checked += toggleGrid; grid.Unchecked += toggleGrid;
            content.Children.Add(grid);
            status = Theme.Label("", AppFonts.SettingDescription, ThemeColors.Muted);
            status.Margin = new Thickness(0, 8, 0, 0); status.TextWrapping = TextWrapping.Wrap;
            content.Children.Add(status);
            var shiftHint = Theme.Label("Hold Shift to draw circles, squares, and equilateral triangles, or snap lines and arrows to " +
                ShapeSettings.AngleStepDegrees + "\u00B0 steps.", AppFonts.SettingDescription, ThemeColors.Muted);
            shiftHint.Margin = new Thickness(0, 3, 0, 0); shiftHint.TextWrapping = TextWrapping.Wrap;
            content.Children.Add(shiftHint);
            var moveHint = Theme.Label("Ctrl-drag a shape to move it.", AppFonts.SettingDescription, ThemeColors.Muted);
            moveHint.Margin = new Thickness(0, 3, 0, 12); content.Children.Add(moveHint);
            var actions = new DockPanel(); content.Children.Add(actions);
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            undo = ActionButton("Undo stroke", false); clear = ActionButton("Clear", false);
            undo.ToolTip = InternalShortcuts.Undo.Gesture;
            undo.Click += delegate { pad.UndoStroke(); };
            clear.Click += delegate { pad.Strokes.Clear(); };
            tools.Children.Add(undo); tools.Children.Add(clear); actions.Children.Add(tools);
            var finish = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = ActionButton("Cancel", false); cancel.IsCancel = true;
            cancel.Click += delegate { DialogResult = false; };
            save = ActionButton("Save", true); save.IsDefault = true;
            save.Click += delegate { SaveShape(); };
            finish.Children.Add(cancel); finish.Children.Add(save); actions.Children.Add(finish);
            name.TextChanged += delegate { Validate(); };
            pad.Strokes.StrokesChanged += delegate { Validate(); };
            Validate();
        }
        internal bool? ShowInWorkArea()
        {
            // Move to the toolbar's DPI while hidden, then set the final bounds before showing.
            new WindowInteropHelper(this).EnsureHandle();
            Point origin = Owner.PointToScreen(new Point());
            Desktop.Place(this, origin.X, origin.Y, 1, 1);
            FitWorkArea();
            return ShowDialog();
        }
        private void FitWorkArea()
        {
            Rect area = Desktop.WorkArea(Owner.PointToScreen(new Point()));
            Desktop.Place(this, area.Left, area.Top, (int)area.Width, (int)area.Height);
        }
        private string NextName()
        {
            int number = 1;
            while (library.Exists(s => string.Equals(s.Name, "Custom shape " + number, StringComparison.OrdinalIgnoreCase))) number++;
            return "Custom shape " + number;
        }
        private static Button ActionButton(string text, bool primary)
        {
            var label = Theme.Label(text, AppFonts.MenuLabel, primary ? ThemeColors.Mint : ThemeColors.Ink, primary);
            label.TextAlignment = TextAlignment.Center;
            var button = Theme.Button(label, text, primary ? ThemeColors.Active : Brushes.Transparent);
            button.Padding = DetailsLayout.TabPadding;
            return button;
        }
        private void Validate()
        {
            string title = name.Text.Trim();
            string error = null;
            bool keepingName = original != null && string.Equals(original.Name, title, StringComparison.OrdinalIgnoreCase);
            if (title.Length == 0) error = "Enter a shape name.";
            else if (title.Length > ShapeSettings.NameLength) error = "Use " + ShapeSettings.NameLength + " characters or fewer for the shape name.";
            else if (library.Exists(s => s != original && string.Equals(s.Name, title, StringComparison.OrdinalIgnoreCase)) ||
                (!keepingName && ToolPresets.Shapes.Contains(title, StringComparer.OrdinalIgnoreCase))) error = "Choose a different shape name.";
            else if (pad.Strokes.Count == 0) error = "Draw your shape inside the frame.";
            else if (pad.Strokes.Count > ShapeSettings.MaxStrokes || pad.Strokes.Sum(s => s.StylusPoints.Count) > ShapeSettings.MaxPoints)
                error = "Drawing too detailed. Undo a stroke or clear the frame.";
            status.Text = error ?? "Each stroke will use the current ink color and width.";
            save.IsEnabled = error == null;
            save.Opacity = save.IsEnabled ? 1 : .5;
            undo.IsEnabled = clear.IsEnabled = pad.Strokes.Count > 0;
            undo.Opacity = clear.Opacity = undo.IsEnabled ? 1 : .5;
        }
        private void SaveShape()
        {
            if (!save.IsEnabled) return;
            var result = CustomShape.Create(original == null ? Guid.NewGuid().ToString("N") : original.Id, name.Text, pad.Strokes);
            if (!result.Valid()) {
                status.Text = "Draw a line inside the frame, or simplify the drawing.";
                return;
            }
            Result = result; DialogResult = true;
        }
    }
}
