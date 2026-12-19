using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private readonly Popup popup = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
        private readonly List<Action> refresh = new List<Action>();

        private void Hint(FrameworkElement element, string text)
        {
            if (studio.Prefs.Tooltips) element.ToolTip = text;
        }
        private void RefreshButtons()
        {
            foreach (var update in refresh) update();
        }
        private Button ActionButton(Panel row, string title, string text, double width, Action action)
        {
            var label = Theme.Label(text, AppFonts.MenuLabel, ThemeColors.Ink);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            var button = Theme.Button(label, title, Brushes.Transparent);
            button.Focusable = false;
            button.Height = 30;
            button.Width = width;
            button.Margin = new Thickness(1);
            Hint(button, title);
            button.Click += delegate {
                popup.IsOpen = false;
                action();
                if (!popup.IsOpen && input.IsLoaded) { Apply(); input.Focus(); }
            };
            row.Children.Add(button);
            return button;
        }
        private TextBlock Toggle(Panel row, string title, string text, Action change, Func<bool> active)
        {
            var button = ActionButton(row, title, text, 30, change);
            var label = (TextBlock)button.Content;
            refresh.Add(delegate {
                button.Background = active() ? ThemeColors.Active : Brushes.Transparent;
                label.Foreground = active() ? ThemeColors.Mint : ThemeColors.Ink;
            });
            return label;
        }
        private static StackPanel Row(Panel parent)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            parent.Children.Add(row);
            return row;
        }
        private static void Divider(Panel parent)
        {
            parent.Children.Add(new Border { Background = ThemeColors.Edge, Width = 1, Margin = new Thickness(4, 5, 4, 5) });
        }
        private void BuildToolbar()
        {
            var panel = new StackPanel();
            bar.Child = panel;
            bar.BorderBrush = ThemeColors.Edge;
            bar.BorderThickness = ControlLayout.Border;
            bar.Cursor = System.Windows.Input.Cursors.Arrow;
            var first = Row(panel);
            Button fonts = null, styles = null;
            fonts = ActionButton(first, "Font family", "", 128, () => ShowMenu(fonts, FontMenu()));
            refresh.Add(() => ((TextBlock)fonts.Content).Text = style.Family.Source + " ▾");
            Divider(first);
            Toggle(first, "Bold (Ctrl+B)", "B", () => style.Bold = !style.Bold, () => style.Bold).FontWeight = FontWeights.Bold;
            Toggle(first, "Italic (Ctrl+I)", "I", () => style.Italic = !style.Italic, () => style.Italic).FontStyle = FontStyles.Italic;
            Toggle(first, "Underline (Ctrl+U)", "U", () => style.Underline = !style.Underline,
                () => style.Underline).TextDecorations = TextDecorations.Underline;
            Toggle(first, "Strikethrough", "S", () => style.Strike = !style.Strike,
                () => style.Strike).TextDecorations = TextDecorations.Strikethrough;
            Divider(first);
            styles = ActionButton(first, "Text styles", "Styles ▾", 86, () => ShowMenu(styles, StyleMenu()));

            var second = Row(panel);
            foreach (var alignment in new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right }) {
                var label = Toggle(second, "Align " + alignment.ToString().ToLowerInvariant(),
                    alignment == TextAlignment.Left ? "\uE8E4" : alignment == TextAlignment.Center ? "\uE8E3" : "\uE8E2",
                    () => style.Alignment = alignment, () => style.Alignment == alignment);
                label.FontFamily = new FontFamily("Segoe MDL2 Assets");
            }
            Button direction = null;
            direction = ActionButton(second, "Text direction", "", 63, delegate {
                var menu = new StackPanel();
                foreach (var value in new[] { ParagraphDirection.Auto, ParagraphDirection.Ltr, ParagraphDirection.Rtl }) {
                    string title = value == ParagraphDirection.Auto ? "Automatic" :
                        value == ParagraphDirection.Rtl ? "Right to left" : "Left to right";
                    ActionButton(menu, title, title, 136, () => style.Direction = value);
                }
                ShowMenu(direction, menu);
            });
            refresh.Add(() => ((TextBlock)direction.Content).Text =
                (style.Direction == ParagraphDirection.Auto ? "Auto" : style.Direction.ToString().ToUpperInvariant()) + " ▾");
            Divider(second);
            Toggle(second, "Bulleted list", "• ☰", () => ToggleList(ParagraphList.Bullets),
                () => style.List == ParagraphList.Bullets);
            Toggle(second, "Numbered list", "1 ☰", () => ToggleList(ParagraphList.Numbers),
                () => style.List == ParagraphList.Numbers).FontSize = 13;
            Divider(second);
            Swatch(second, false);
            Swatch(second, true);
            Toggle(second, "Highlight each line", "H", delegate {
                style.Highlight = !style.Highlight;
                if (style.Highlight && style.Background.A == 0) style.Background = Theme.ColorOf(InkColors.Yellow);
            }, () => style.Highlight).TextDecorations = TextDecorations.Underline;
        }
        private void ToggleList(ParagraphList value)
        {
            style.List = style.List == value ? ParagraphList.None : value;
        }
        private void Swatch(Panel row, bool fill)
        {
            string title = fill ? "Background color and opacity" : "Text color and opacity";
            var button = ActionButton(row, title, fill ? "▧" : "A", 36, delegate {
                var anchor = new Rect(bar.PointToScreen(new Point()), bar.PointToScreen(new Point(bar.ActualWidth, bar.ActualHeight)));
                var before = fill ? style.Background : color;
                var initial = before;
                if (initial.A == 0) initial.A = 255;
                var picker = new InkColorPicker(studio.Rail, initial, anchor, fill ? "Text background" : "Text color");
                Action<Color> previewColor = value => {
                    if (fill) style.Background = value;
                    else color = value;
                    Apply();
                };
                picker.ColorPicked += previewColor;
                previewColor(initial);
                previewColor(studio.ShowTextPicker(picker) ? picker.SelectedColor : before);
            });
            button.BorderThickness = new Thickness(0, 0, 0, 4);
            refresh.Add(() => button.BorderBrush = new SolidColorBrush(fill ? style.Background : color));
        }
        private void ShowMenu(Button button, StackPanel choices)
        {
            var frame = Theme.Box(ThemeColors.Panel, 7, 4);
            frame.BorderBrush = ThemeColors.Edge;
            frame.BorderThickness = ControlLayout.Border;
            frame.Child = new ScrollViewer { Content = choices, Resources = Theme.ScrollResources(),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Min(workArea.Height / 2, 360) };
            popup.PlacementTarget = button;
            popup.Child = frame;
            popup.IsOpen = true;
        }
        private StackPanel FontMenu()
        {
            var menu = new StackPanel();
            foreach (var name in AnnotationStyle.FontsAvailable) {
                var button = ActionButton(menu, name, name, 236, () => style.Font = name);
                if (name == style.Family.Source) button.Background = ThemeColors.Active;
            }
            return menu;
        }
        private StackPanel StyleMenu()
        {
            var menu = new StackPanel();
            var plain = new TextPreset { Foreground = Theme.ColorOf(studio.Prefs.Color) };
            AddPreset(menu, "Plain", plain);
            AddPreset(menu, "Label", new TextPreset { Foreground = Colors.White,
                Style = new AnnotationStyle { Bold = true, Background = Theme.ColorOf("#23483F") } });
            AddPreset(menu, "Subtitle", new TextPreset { Foreground = Colors.White,
                Style = new AnnotationStyle { Alignment = TextAlignment.Center, Background = Theme.ColorOf("#B3000000") } });
            AddPreset(menu, "Highlight", new TextPreset { Foreground = Colors.Black,
                Style = new AnnotationStyle { Highlight = true, Background = Theme.ColorOf(InkColors.Yellow) } });
            AddPreset(menu, "Code", new TextPreset { Foreground = Theme.ColorOf("#79F2C1"),
                Style = new AnnotationStyle { Font = "Consolas", Background = Theme.ColorOf("#121619") } });
            AddPreset(menu, "Warning", new TextPreset { Foreground = Colors.White,
                Style = new AnnotationStyle { Bold = true, Background = Theme.ColorOf("#BB2837") } });
            menu.Children.Add(new Border { Height = 1, Background = ThemeColors.Edge, Margin = new Thickness(4) });
            var presets = studio.Prefs.TextPresets.ToList();
            for (int i = 0; i < presets.Count; i++) {
                int index = i;
                var row = Row(menu);
                AddPreset(row, "Custom " + (i + 1), presets[i], 100);
                ActionButton(row, "Replace with current formatting", "Update", 66, () => {
                    presets[index] = CurrentPreset();
                    SaveStyles(presets);
                });
                ActionButton(row, "Remove custom style", "×", 30, () => {
                    presets.RemoveAt(index);
                    SaveStyles(presets);
                });
            }
            if (presets.Count < 5)
                ActionButton(menu, "Save current formatting", "+ Save custom style", 202, () => {
                    presets.Add(CurrentPreset());
                    SaveStyles(presets);
                });
            return menu;
        }
        private TextPreset CurrentPreset() { return new TextPreset { Foreground = color, Style = style }; }
        private void SaveStyles(List<TextPreset> presets)
        {
            studio.Prefs.TextPresets = presets.ToArray();
            studio.SavePreferences();
        }
        private void AddPreset(Panel panel, string name, TextPreset preset, double width = 202)
        {
            ActionButton(panel, name, name, width, () => { style = preset.Style; color = preset.Foreground; });
        }
    }
}
