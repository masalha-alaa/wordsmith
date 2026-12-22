using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal sealed class InkPalette : StackPanel
    {
        private sealed class Swatch
        {
            internal string Color;
            internal Button Button;
            internal Ellipse Dot;
            internal Border Tick;
            internal readonly TranslateTransform Nudge = new TranslateTransform();
        }

        private readonly string[] saved, pins;
        private readonly List<Swatch> swatches = new List<Swatch>();
        private readonly Swatch custom;
        private readonly Button apply;
        internal readonly TextBlock PinCount;
        private Color inkColor;

        internal event Action<string> ColorChosen;
        internal event Action CustomColorRequested;
        internal event Action<string[]> QuickColorsApplied;
        internal string CustomColor { get { return custom.Color; } }

        internal InkPalette(Color color, string clearLabel = null) : this(null, null, color, clearLabel) { }

        internal InkPalette(string[] quickColors, string recentCustomColor, Color inkColor, string clearLabel = null)
        {
            this.inkColor = inkColor;
            saved = quickColors;
            pins = quickColors == null ? null : (string[])quickColors.Clone();

            var grid = new UniformGrid { Columns = ToolbarLayout.PaletteColumns };
            if (clearLabel != null) {
                var clear = AddSwatch(clearLabel, null);
                clear.Button.Visibility = Visibility.Visible;
                var content = (Grid)clear.Button.Content;
                content.Children.Add(new Border { Height = 2, Margin = new Thickness(1, 0, 1, 0),
                    VerticalAlignment = VerticalAlignment.Center, Background = ThemeColors.Ink,
                    RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(-45) });
                clear.Button.Click += delegate { ColorChosen(null); };
                grid.Children.Add(clear.Button);
            }
            for (int i = 0; i < ToolPresets.Palette.Length; i++) {
                if (clearLabel != null && i == 1) continue;
                string color = ToolPresets.Palette[i];
                grid.Children.Add(AddSwatch(color, color).Button);
            }
            Children.Add(grid);
            if (pins == null) { Refresh(); return; }

            var customRow = new DockPanel { Height = ToolbarLayout.PaletteButtonHeight };
            custom = AddSwatch(UiText.CustomColorSwatch, pins.FirstOrDefault(color => !ToolPresets.Palette.Contains(color)) ?? recentCustomColor);
            DockPanel.SetDock(custom.Button, Dock.Right);
            customRow.Children.Add(custom.Button);
            var label = Theme.Label(UiText.CustomColor, AppFonts.MenuLabel, ThemeColors.Ink);
            label.HorizontalAlignment = HorizontalAlignment.Left;
            label.Margin = ToolbarLayout.OptionMargin;
            var picker = Theme.Button(label, UiText.CustomColor, Brushes.Transparent);
            picker.Click += delegate { CustomColorRequested(); };
            customRow.Children.Add(picker);
            Children.Add(customRow);

            var actions = new DockPanel { Height = ToolbarLayout.OptionHeight };
            apply = Theme.Button(Theme.Label("Apply", AppFonts.MenuLabel, ThemeColors.Mint, true), UiText.ApplyQuickColors, ThemeColors.Active);
            apply.Padding = ToolbarLayout.OptionMargin;
            apply.Click += delegate { if (apply.IsEnabled) QuickColorsApplied((string[])pins.Clone()); };
            DockPanel.SetDock(apply, Dock.Right);
            actions.Children.Add(apply);
            PinCount = Theme.Label("", AppFonts.MenuHint, ThemeColors.Muted);
            PinCount.Margin = ToolbarLayout.OptionMargin;
            actions.Children.Add(PinCount);
            Children.Add(actions);
            Refresh();
        }

        internal void SetCustomColor(string color)
        {
            int slot = CustomColor == null ? -1 : Array.IndexOf(pins, CustomColor);
            if (slot >= 0 && CustomColor != color) pins[slot] = pins.Contains(color) ? null : color;
            inkColor = Theme.ColorOf(color);
            SetSwatchColor(custom, ToolPresets.Palette.Contains(color) ? null : color);
            Refresh();
        }

        private Swatch AddSwatch(string name, string color)
        {
            var swatch = new Swatch();
            swatch.Dot = Toolbar.ColorDot(null, ToolbarLayout.PaletteDotSize);
            var content = new Grid { Width = ToolbarLayout.PaletteDotSize, Height = ToolbarLayout.PaletteDotSize, RenderTransform = swatch.Nudge };
            content.Children.Add(swatch.Dot);
            swatch.Button = Theme.Button(content, name, Brushes.Transparent);
            swatch.Button.Width = ToolbarLayout.PaletteButtonWidth;
            swatch.Button.Height = ToolbarLayout.PaletteButtonHeight;
            swatch.Button.Click += delegate { if (swatch.Color != null) ColorChosen(swatch.Color); };
            if (pins != null) AddPin(swatch, content);
            SetSwatchColor(swatch, color);
            swatches.Add(swatch);
            return swatch;
        }

        private void AddPin(Swatch swatch, Panel content)
        {
            swatch.Tick = Theme.Box(ThemeColors.Surface, ToolbarLayout.PalettePinSize / 2, 0);
            swatch.Tick.Width = swatch.Tick.Height = ToolbarLayout.PalettePinSize;
            swatch.Tick.HorizontalAlignment = HorizontalAlignment.Right;
            swatch.Tick.VerticalAlignment = VerticalAlignment.Bottom;
            swatch.Tick.Child = Theme.Glyph(IconPaths.Check, ThemeColors.Mint, ToolbarLayout.PalettePinGlyphSize);
            content.Children.Add(swatch.Tick);
            swatch.Button.PreviewMouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                TogglePin(swatch.Color); e.Handled = true;
            };
            swatch.Button.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Apps && !(e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)) return;
                TogglePin(swatch.Color); e.Handled = true;
            };
            AutomationProperties.SetHelpText(swatch.Button, "Right-click or press the Menu key to toggle the pin.");
        }

        private static void SetSwatchColor(Swatch swatch, string color)
        {
            swatch.Color = color;
            swatch.Dot.Fill = color == null ? Brushes.Transparent : Theme.Brush(color);
            swatch.Button.Visibility = color == null ? Visibility.Hidden : Visibility.Visible;
        }

        private void TogglePin(string color)
        {
            if (color == null) return;
            int slot = Array.IndexOf(pins, color);
            if (slot >= 0) pins[slot] = null;
            else {
                slot = Array.IndexOf(pins, null);
                if (slot < 0) {
                    if (SystemParameters.ClientAreaAnimation) NudgePins();
                    return;
                }
                pins[slot] = color;
            }
            Refresh();
        }

        private void Refresh()
        {
            foreach (var swatch in swatches) {
                bool active = swatch.Color == null ? pins == null && inkColor.A == 0 : Theme.ColorOf(swatch.Color) == inkColor;
                swatch.Button.Background = active ? ThemeColors.Active : Brushes.Transparent;
                if (pins != null) {
                    int slot = swatch.Color == null ? -1 : Array.IndexOf(pins, swatch.Color);
                    swatch.Tick.Visibility = slot >= 0 ? Visibility.Visible : Visibility.Hidden;
                    AutomationProperties.SetItemStatus(swatch.Button, slot >= 0 ? UiText.QuickColorPrefix + (slot + 1) : "Unpinned");
                }
            }
            if (pins == null) return;
            int count = pins.Count(color => color != null);
            PinCount.Text = count + " of " + pins.Length + " pinned";
            apply.IsEnabled = count == pins.Length && !pins.SequenceEqual(saved);
            apply.Opacity = apply.IsEnabled ? 1 : .5;
        }

        internal void Highlight(Color color)
        {
            if (inkColor == color) return;
            inkColor = color;
            Refresh();
        }

        private void NudgePins()
        {
            var animation = new DoubleAnimation(-2, 2, TimeSpan.FromMilliseconds(65)) {
                AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), FillBehavior = FillBehavior.Stop
            };
            foreach (var swatch in swatches)
                if (swatch.Tick.Visibility == Visibility.Visible) swatch.Nudge.BeginAnimation(TranslateTransform.XProperty, animation);
        }
    }
}
