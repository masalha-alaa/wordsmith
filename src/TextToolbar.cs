using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private readonly Popup popup = new Popup { StaysOpen = true, AllowsTransparency = true, Placement = PlacementMode.Bottom };
        private readonly List<Action> refresh = new List<Action>();
        private readonly ControlTemplate actionTemplate = Theme.ButtonTemplate(typeof(Button));

        private void Hint(FrameworkElement element, string text)
        {
            if (!studio.Prefs.Tooltips || string.IsNullOrEmpty(text)) return;
            var tip = Theme.HoverTip(text);
            tip.Placement = PlacementMode.Mouse;
            element.ToolTip = tip;
            ToolTipService.SetInitialShowDelay(element, Timing.TooltipDelayMilliseconds);
            // Disable WPF's immediate follow-up tips when moving between controls.
            ToolTipService.SetBetweenShowDelay(element, 0);
            element.ToolTipOpening += delegate(object sender, ToolTipEventArgs e) { e.Handled = !studio.Prefs.Tooltips; };
        }
        private void RefreshButtons()
        {
            foreach (var update in refresh) update();
        }
        private Button ActionButton(Panel row, string title, string text, double width, Action action, string hint = null)
        {
            var label = Theme.Label(text, AppFonts.MenuLabel, ThemeColors.Ink);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            var button = Theme.Button(label, title, Brushes.Transparent, template: actionTemplate);
            button.Focusable = false;
            button.Height = 30;
            button.Width = width;
            button.Margin = new Thickness(1);
            Hint(button, hint ?? title);
            if (action != null) button.Click += delegate {
                popup.IsOpen = false;
                action();
                if (input.IsLoaded) input.Focus();
            };
            if (row != null) row.Children.Add(button);
            return button;
        }
        private TextBlock Toggle(Panel row, string title, string text, Action change, Func<bool> active, string hint = null)
        {
            var button = ActionButton(row, title, text, 30, change, hint);
            var label = (TextBlock)button.Content;
            refresh.Add(delegate {
                bool partial = mixed.Contains(title) ||
                    (mixed.Contains("Alignment") && title.StartsWith("Align ")) ||
                    (mixed.Contains("Script") && title.EndsWith("script")) ||
                    (mixed.Contains("List") && title.EndsWith("list"));
                button.Background = partial ? ThemeColors.Hover : active() ? ThemeColors.Active : Brushes.Transparent;
                label.Foreground = partial ? ThemeColors.Muted : active() ? ThemeColors.Mint : ThemeColors.Ink;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, partial ? "Mixed" : active() ? "On" : "Off");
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
            layer.PreviewMouseDown += OutsideMenu;
            studio.Overlay.Deactivated += HideMenu;
            var fonts = MenuButton(first, "Font family", "", 116, "Font", FontMenu);
            refresh.Add(() => ((TextBlock)fonts.Content).Text = style.Equation ? "Cambria Math" : (mixed.Contains("Font family") ? "Mixed" : style.Family.Source) + " ▾");
            Divider(first);
            Toggle(first, "Bold (Ctrl+B)", "B", () => Emphasis('B'), () => style.Bold).FontWeight = FontWeights.Bold;
            Toggle(first, "Italic (Ctrl+I)", "I", () => Emphasis('I'), () => style.Italic).FontStyle = FontStyles.Italic;
            Toggle(first, "Underline (Ctrl+U)", "U", () => Emphasis('U'),
                () => style.Underline).TextDecorations = TextDecorations.Underline;
            Toggle(first, "Strikethrough", "S", () => Emphasis('S'),
                () => style.Strike, "Strikethrough (Ctrl+S)").TextDecorations = TextDecorations.Strikethrough;
            Divider(first);
            MenuButton(first, "Text styles", "Styles ▾", 82, "Apply or save a text style", StyleMenu);

            Divider(first);
            MenuButton(first, "Symbols", "Ω ▾", 44, "Insert a symbol", SymbolMenu);
            var math = ActionButton(first, "Equation mode", "∑ Math", 70, ToggleEquation,
                "Edit a standalone equation with live preview");
            refresh.Add(() => {
                math.Background = style.Equation ? ThemeColors.Active : Brushes.Transparent;
                ((TextBlock)math.Content).Foreground = style.Equation ? ThemeColors.Mint : ThemeColors.Ink;
            });

            var second = Row(panel);
            second.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var alignment in new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right }) {
                string title = "Align " + alignment.ToString().ToLowerInvariant();
                var label = Toggle(second, title,
                    alignment == TextAlignment.Left ? "\uE8E4" : alignment == TextAlignment.Center ? "\uE8E3" : "\uE8E2",
                    () => SetAlignment(alignment), () => style.Alignment == alignment,
                    alignment == TextAlignment.Center ? title : title + " (" + alignment + " Ctrl+Shift)");
                label.FontFamily = new FontFamily("Segoe MDL2 Assets");
            }
            var ordinary = Row(second);
            var direction = MenuButton(ordinary, "Text direction", "", 48, "Text direction", DirectionMenu);
            refresh.Add(() => direction.Content = mixed.Contains("Text direction") ? (object)Theme.Label("– ▾", AppFonts.MenuLabel, ThemeColors.Muted) : DirectionIcon(style.Direction, true));
            Divider(ordinary);
            Toggle(ordinary, "Numbered list", "1 ☰", () => ToggleList(ParagraphList.Numbers),
                () => style.List == ParagraphList.Numbers, "Numbered list. Shift+Enter adds an item").FontSize = 13;
            Toggle(ordinary, "Bulleted list", "• ☰", () => ToggleList(ParagraphList.Bullets),
                () => style.List == ParagraphList.Bullets, "Bullets list. Shift+Enter adds an item");
            var templates = Row(second);
            Divider(templates);
            EquationTemplates(templates);
            refresh.Add(delegate {
                ordinary.Visibility = style.Equation ? Visibility.Collapsed : Visibility.Visible;
                templates.Visibility = style.Equation ? Visibility.Visible : Visibility.Collapsed;
                fonts.IsEnabled = !style.Equation;
                fonts.Opacity = style.Equation ? .5 : 1;
            });
            Divider(second);
            Toggle(second, "Superscript", "x²", () => SetScript(ScriptMode.Superscript), () => style.Script == ScriptMode.Superscript);
            Toggle(second, "Subscript", "x₂", () => SetScript(ScriptMode.Subscript), () => style.Script == ScriptMode.Subscript);
            Divider(second);
            Swatch(second, false);
            Swatch(second, true);
            HighlightButton(second);
            Divider(second);
            var check = Toggle(second, UiText.SpellCheck, "ABC", () => SetSpellCheck(spelling == null),
                () => spelling != null, "Spell check for this edit");
            check.FontSize = 11;
            check.FontWeight = AppFonts.Emphasis;
            check.TextAlignment = TextAlignment.Center;
            check.Text = "ABC\n✓";
            check.LineHeight = 12;
            refresh.Add(delegate {
                var button = (Button)check.Parent;
                button.IsEnabled = !style.Equation;
                button.Opacity = style.Equation ? .5 : 1;
            });
            BuildEquationPreview(panel);
        }
        private void ToggleList(ParagraphList value)
        {
            var next = style.List == value ? ParagraphList.None : value;
            Paragraph(s => { s.List = next; return s; });
        }
        private void HighlightButton(Panel row)
        {
            var button = ActionButton(row, "Highlight mode", "H", 30, CycleHighlight);
            var label = (TextBlock)button.Content;
            var icon = new Grid();
            var band = new Border { Width = 22, VerticalAlignment = VerticalAlignment.Center };
            var faint = Theme.Brush("#38FFE174");
            button.Content = icon;
            icon.Children.Add(band);
            icon.Children.Add(label);
            refresh.Add(delegate {
                var mode = style.HighlightMode;
                bool active = mode != HighlightMode.Off;
                button.Background = mixed.Contains("Highlight mode") ? ThemeColors.Hover : active ? ThemeColors.Active : Brushes.Transparent;
                label.Foreground = active ? ThemeColors.Surface : ThemeColors.Ink;
                band.Background = active ? ThemeColors.Mint : faint;
                band.Height = mode == HighlightMode.Background ? 22 : 14;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button,
                    mixed.Contains("Highlight mode") ? "Mixed" :
                    mode == HighlightMode.Line ? "Line highlight" : mode == HighlightMode.Background ? "Full background" : "Off");
            });
        }
        private void Swatch(Panel row, bool fill)
        {
            string title = fill ? "Background color and opacity" : "Text color and opacity";
            var button = ActionButton(row, title, fill ? "▧" : "A", 36, delegate {
                var anchor = new Rect(bar.PointToScreen(new Point()), bar.PointToScreen(new Point(bar.ActualWidth, bar.ActualHeight)));
                var before = fill ? style.Background : color;
                var picker = new InkColorPicker(studio.Rail, before, anchor, fill ? "Text background" : "Text color",
                    fill ? "No background" : null, initiallyClear: fill && style.HighlightMode == HighlightMode.Off);
                var original = input.Value;
                var typing = input.Typing;
                bool highlight = style.Highlight || input.SelectionLength > 0 && !input.Equation;
                Action<Color, bool> setColor = (value, previewOnly) => {
                    if (fill) SetBackground(value, highlight, previewOnly);
                    else Character(p => { p.Foreground = value; return p; }, previewOnly);
                };
                picking = true;
                picker.ColorPicked += value => setColor(value, true);
                bool applied;
                try { applied = studio.ShowTextPicker(picker); }
                finally {
                    input.Format(original, typing, true);
                    picking = false;
                }
                if (applied && picker.ClearRequested) SetBackground(default(Color), false, false);
                else if (applied) {
                    setColor(picker.SelectedColor, false);
                    if (fill && picker.SelectedColor.A != 0) studio.LastHighlightColor = picker.SelectedColor;
                }
                Sync();
            });
            button.BorderThickness = new Thickness(0, 0, 0, 4);
            refresh.Add(() => button.BorderBrush = mixed.Contains(fill ? "Highlight mode" : title)
                ? ThemeColors.Muted : new SolidColorBrush(fill ? style.Background : color));
        }
        private static FrameworkElement DirectionIcon(ParagraphDirection direction, bool dropdown = false)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var pilcrow = Theme.Label("¶", 19, ThemeColors.Ink, true);
            var symbol = Theme.Label(direction == ParagraphDirection.Auto ? "A" :
                direction == ParagraphDirection.Ltr ? "→" : "←",
                direction == ParagraphDirection.Auto ? 12 : 17, ThemeColors.Ink, true);
            symbol.Margin = new Thickness(2, 0, 2, 0);
            if (direction != ParagraphDirection.Rtl) panel.Children.Add(symbol);
            panel.Children.Add(pilcrow);
            if (direction == ParagraphDirection.Rtl) panel.Children.Add(symbol);
            if (dropdown) panel.Children.Add(Theme.Label(" ▾", AppFonts.MenuLabel, ThemeColors.Ink));
            return panel;
        }

        private FrameworkElement DirectionMenu()
        {
            var menu = new StackPanel();
            foreach (var value in new[] { ParagraphDirection.Auto, ParagraphDirection.Ltr, ParagraphDirection.Rtl }) {
                string title = value == ParagraphDirection.Auto ? "Auto" :
                    value == ParagraphDirection.Rtl ? "Right to Left" : "Left to Right";
                var button = ActionButton(menu, title, title, 164, () => SetDirection(value),
                    value == ParagraphDirection.Auto ? "Follow the first letter in the text" : "Set direction to " + title);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var icon = DirectionIcon(value);
                icon.Width = 46;
                row.Children.Add(icon);
                row.Children.Add(Theme.Label(title, AppFonts.MenuLabel, ThemeColors.Ink));
                button.Content = row;
                if (value == style.Direction) button.Background = ThemeColors.Active;
            }
            return ScrollMenu(menu);
        }

        // Keep the popup open through mouse-down on its own button so Click can toggle it.
        private void OutsideMenu(object sender, MouseButtonEventArgs e)
        {
            if (!popup.IsOpen) return;
            var source = e.OriginalSource as DependencyObject;
            if (source != popup.PlacementTarget && (source == null || !popup.PlacementTarget.IsAncestorOf(source)))
                DismissMenu();
        }
        private void HideMenu(object sender, EventArgs e) { popup.IsOpen = false; }

        private Button MenuButton(Panel row, string title, string text, double width, string hint, Func<FrameworkElement> build)
        {
            var button = ActionButton(row, title, text, width, null, hint);
            button.Click += delegate {
                bool same = popup.PlacementTarget == button;
                if (DismissMenu() && same) return;
                var frame = Theme.Box(ThemeColors.Panel, 7, 4);
                frame.BorderBrush = ThemeColors.Edge;
                frame.BorderThickness = ControlLayout.Border;
                frame.Child = build();
                popup.PlacementTarget = button;
                popup.Child = frame;
                popup.IsOpen = true;
            };
            return button;
        }
        private double MenuMaxHeight { get { return Math.Min(workArea.Height / 2, 360); } }
        private ScrollViewer ScrollMenu(FrameworkElement content)
        {
            return new ScrollViewer { Content = content, Resources = Theme.ScrollResources(),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = MenuMaxHeight };
        }

        // The font and symbol menus can contain hundreds of buttons. Give WPF
        // factories for the rows so only the viewport needs controls on open.
        private sealed class MenuRows : ItemsControl
        {
            internal MenuRows(double maxHeight)
            {
                MaxHeight = maxHeight;
                Resources = Theme.ScrollResources();
                var scroll = new FrameworkElementFactory(typeof(ScrollViewer), "MenuScroll");
                scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
                scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Visible);
                var rows = new FrameworkElementFactory(typeof(VirtualizingStackPanel));
                rows.SetValue(Panel.IsItemsHostProperty, true);
                scroll.AppendChild(rows);
                Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroll };
                VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
                VirtualizingPanel.SetCacheLength(this, new VirtualizationCacheLength(0));
            }
            internal void ShowRows(IEnumerable<Func<FrameworkElement>> rows)
            {
                ItemsSource = rows.ToArray();
                var scroll = GetTemplateChild("MenuScroll") as ScrollViewer;
                if (scroll != null && scroll.VerticalOffset > 0) scroll.ScrollToTop();
            }
            protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
            {
                ((ContentPresenter)element).Content = ((Func<FrameworkElement>)item)();
            }
        }

        private IEnumerable<Func<FrameworkElement>> FontRows(string[] fonts)
        {
            if (fonts.Length == 0) yield return () => {
                var empty = Theme.Label("No matching fonts", AppFonts.MenuLabel, ThemeColors.Muted);
                empty.Margin = new Thickness(10);
                return empty;
            };
            foreach (var name in fonts) {
                yield return () => {
                    var button = ActionButton(null, name, name, 236, () => SetFont(name));
                    if (!mixed.Contains("Font family") && name == style.Family.Source) button.Background = ThemeColors.Active;
                    return button;
                };
            }
        }

        private FrameworkElement FontMenu()
        {
            var panel = new DockPanel { Width = 264 };
            var search = new TextBox { Name = "FontSearch", Background = ThemeColors.Surface, Foreground = ThemeColors.Ink,
                BorderBrush = ThemeColors.Edge, CaretBrush = ThemeColors.Mint, SelectionBrush = ThemeColors.Active,
                FontFamily = AppFonts.Family, FontSize = AppFonts.MenuLabel, Padding = new Thickness(6, 4, 6, 4) };
            System.Windows.Automation.AutomationProperties.SetName(search, "Search fonts");
            Hint(search, "Search by font name. Enter applies the first match");
            var field = new Grid { Margin = new Thickness(2, 2, 2, 5) };
            var prompt = Theme.Label("Search fonts", AppFonts.MenuLabel, ThemeColors.Muted);
            prompt.IsHitTestVisible = false;
            prompt.Margin = new Thickness(10, 0, 0, 0);
            field.Children.Add(search);
            field.Children.Add(prompt);
            DockPanel.SetDock(field, Dock.Top);
            panel.Children.Add(field);
            var menu = new MenuRows(MenuMaxHeight);
            panel.Children.Add(menu);
            var fonts = AnnotationStyle.FontsAvailable.ToArray();
            Func<string, IEnumerable<string>> matches = query =>
                fonts.Where(name => name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            menu.ShowRows(FontRows(fonts));
            bool filterPending = false;
            Action filter = delegate {
                filterPending = false;
                if (!search.IsLoaded) return;
                menu.ShowRows(FontRows(matches(search.Text.Trim()).ToArray()));
            };
            search.TextChanged += delegate {
                prompt.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                // Finish text layout now so WPF places the caret in the same frame as
                // the edit. Keep the list resize out of that frame, even during bursts.
                search.UpdateLayout();
                if (filterPending) return;
                filterPending = true;
                search.Dispatcher.BeginInvoke(filter, System.Windows.Threading.DispatcherPriority.Background);
            };
            search.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { DismissMenu(); e.Handled = true; }
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                var first = matches(search.Text.Trim()).FirstOrDefault();
                if (first == null) return;
                SetFont(first);
                DismissMenu();
            };
            search.Loaded += delegate { search.Focus(); };
            return panel;
        }
        private FrameworkElement StyleMenu()
        {
            var menu = new StackPanel();
            PopulateStyles(menu);
            return ScrollMenu(menu);
        }
        private void PopulateStyles(StackPanel menu)
        {
            menu.Children.Clear();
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
                var remove = ActionButton(row, "Remove custom style", "×", 30, null);
                remove.Click += delegate {
                    presets.RemoveAt(index);
                    SaveStyles(presets);
                    PopulateStyles(menu);
                };
            }
            if (presets.Count < 5)
                ActionButton(menu, "Save current formatting", "+ Save custom style", 202, () => {
                    presets.Add(CurrentPreset());
                    SaveStyles(presets);
                });
        }
        private TextPreset CurrentPreset() { return new TextPreset { Foreground = color, Style = style }; }
        private void SaveStyles(List<TextPreset> presets)
        {
            studio.Prefs.TextPresets = presets.ToArray();
            studio.SavePreferences();
        }
        private void AddPreset(Panel panel, string name, TextPreset preset, double width = 202)
        {
            ActionButton(panel, name, name, width, () => ApplyPreset(preset), hint: "");
        }
    }
}
