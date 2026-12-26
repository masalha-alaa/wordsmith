using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private readonly Border equationPanel = Theme.Box(ThemeColors.Surface, 6, 4);
        private readonly Canvas equationCanvas = new Canvas();
        private readonly Image mixedPreview = new Image { IsHitTestVisible = false };
        private readonly Path equationInk = new Path(), equationFill = new Path();
        private readonly TextBlock equationHint = Theme.Label("", AppFonts.MenuHint, ThemeColors.Muted);

        private void ToggleEquation()
        {
            style.Equation = input.Equation = !input.Equation;
            displayed = null;
            toolbarInitialized = false;
            Sync();
            SetSpellCheck(spellRequested);
        }

        private void InsertText(string value, int caret, int length = 0)
        {
            int start = input.SelectionStart;
            input.SelectedText = value;
            input.Select(start + caret, length);
        }

        private void SetScript(ScriptMode value)
        {
            if (style.Equation || InlineMath.Scan(input.Text).Any(span =>
                span.Contains(input.SelectionStart) && span.Contains(input.SelectionStart + input.SelectionLength))) {
                Template(value == ScriptMode.Superscript ? "^" : "_", "2", "");
            } else {
                var next = style.Script == value ? ScriptMode.Normal : value;
                Character(p => { p.Style.Script = next; return p; });
            }
        }

        private bool MathSpace()
        {
            if (style.Equation) return false;
            if (style.Script != ScriptMode.Normal && input.SelectionLength == 0)
                Character(p => { p.Style.Script = ScriptMode.Normal; return p; });
            if (input.SelectionLength != 0) return false;
            int end = input.CaretIndex, start;
            string replacement = MathSymbols.Replacement(input.Text, end, out start);
            if (replacement == null || InlineMath.Scan(input.Text).Any(span => span.Contains(end))) return false;
            input.Select(start, end - start);
            InsertText(replacement, replacement.Length);
            return true;
        }

        private void MathInput(object sender, TextCompositionEventArgs e)
        {
            // RichTextBox otherwise queues a burst of characters until after
            // the next Space has already inspected the shortcut at the caret.
            if (e.Text.Length == 0 || char.IsControl(e.Text[0]) || e.TextComposition is System.Windows.Documents.FrameworkTextComposition) return;
            e.Handled = true;
            if (e.Text == " " && MathSpace()) return;
            input.TypeText(e.Text);
        }

        private FrameworkElement SymbolMenu()
        {
            var menu = new MenuRows(MenuMaxHeight);
            menu.ShowRows(SymbolRows());
            return menu;
        }

        private IEnumerable<Func<FrameworkElement>> SymbolRows()
        {
            const int columns = 10;
            var mathFont = new FontFamily("Cambria Math");
            foreach (var section in MathSymbols.Sections) {
                yield return () => {
                    var heading = Theme.Label(section.Title, AppFonts.MenuHint, ThemeColors.Muted, true);
                    heading.Margin = new Thickness(6, 6, 0, 3);
                    return heading;
                };
                for (int i = 0; i < section.Items.Count; i += columns) {
                    var entries = section.Items.Skip(i).Take(columns).ToArray();
                    yield return () => {
                        var group = new UniformGrid { Columns = columns };
                        foreach (var entry in entries) {
                            string symbol = entry.Value;
                            var button = ActionButton(group, symbol, symbol, 30,
                                () => InsertText(symbol, symbol.Length), symbol + "   \\" + entry.Key);
                            var label = (TextBlock)button.Content;
                            label.FontFamily = mathFont;
                            label.FontSize = 18;
                        }
                        return group;
                    };
                }
            }
        }

        private void EquationTemplates(Panel row)
        {
            ActionButton(row, "Fraction", "½", 30, () => Template(@"\frac", "a", "{b}"), "Fraction   \\frac{a}{b}");
            ActionButton(row, "Square root", "√", 30, () => Template(@"\sqrt", "x", ""), "Square root   \\sqrt{x}");
            ActionButton(row, "Summation", "∑", 30, () => Template(@"\sum_{i=1}^{n}", "i", ""), "Sum with limits");
            ActionButton(row, "Integral", "∫", 30, () => Template(@"\int_{0}^{1}", "x", @"\,dx"), "Integral with limits");
        }

        private void Template(string prefix, string placeholder, string suffix)
        {
            bool selected = input.SelectionLength > 0;
            string body = selected ? input.SelectedText : placeholder;
            string expression = prefix + "{" + body + "}" + suffix;
            if (!selected) InsertText(expression, prefix.Length + 1, body.Length);
            else if (suffix == "{b}") InsertText(expression, expression.Length - 2, 1);
            else InsertText(expression, expression.Length);
        }

        private void BuildEquationPreview(Panel panel)
        {
            equationPanel.Margin = new Thickness(2, 5, 2, 2);
            equationPanel.Visibility = Visibility.Collapsed;
            equationPanel.BorderBrush = ThemeColors.Edge;
            equationPanel.BorderThickness = ControlLayout.Border;
            equationCanvas.Children.Add(equationFill);
            equationCanvas.Children.Add(equationInk);
            equationCanvas.Children.Add(mixedPreview);
            equationInk.Name = "EquationPreview";
            equationInk.IsHitTestVisible = false;
            var content = new Grid { MinHeight = 50, MaxWidth = 440 };
            content.RowDefinitions.Add(new RowDefinition());
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.Children.Add(new Viewbox { Child = equationCanvas, StretchDirection = StretchDirection.DownOnly,
                MaxHeight = Math.Min(130, workArea.Height * .2), Margin = new Thickness(4) });
            equationHint.HorizontalAlignment = HorizontalAlignment.Center;
            equationHint.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(equationHint);
            equationPanel.Child = content;
            panel.Children.Add(equationPanel);
            bar.SizeChanged += delegate { PositionControls(); };
        }

        private static Color Over(Color top, Color bottom)
        {
            double alpha = top.A / 255.0;
            return Color.FromRgb((byte)Math.Round(top.R * alpha + bottom.R * (1 - alpha)),
                (byte)Math.Round(top.G * alpha + bottom.G * (1 - alpha)),
                (byte)Math.Round(top.B * alpha + bottom.B * (1 - alpha)));
        }

        private static double PreviewContrast(Color ink, Color fill, Brush panel)
        {
            var paper = Over(fill, ((SolidColorBrush)panel).Color);
            var text = Over(ink, paper);
            double a = Theme.Luminance(paper) + .05, b = Theme.Luminance(text) + .05;
            return Math.Max(a, b) / Math.Min(a, b);
        }

        private void UpdateEquationPreview()
        {
            var format = Style;
            var foreground = Color;
            bool inline = !format.Equation && input.Text != literalCaption &&
                (input.Text.Contains(@"\$") || InlineMath.Scan(input.Text).Any());
            equationPanel.Visibility = format.Equation || inline ? Visibility.Visible : Visibility.Collapsed;
            if (!format.Equation && !inline) return;
            var layout = inline && Rich != null ? new TextLayout(Rich, input.FontSize, wrap, new Point(), true) :
                new TextLayout(input.Text, format, input.FontSize, wrap, new Point(), previewInline: inline);
            bool valid = layout.EquationError == null;
            equationCanvas.Visibility = valid ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetRow(equationHint, inline ? 1 : 0);
            // Keep the inline message row in layout even when the closing dollar is present.
            equationHint.Visibility = !valid || layout.InlineNotice != null ? Visibility.Visible :
                inline ? Visibility.Hidden : Visibility.Collapsed;
            if (!valid) {
                equationPanel.Background = ThemeColors.Surface;
                equationHint.Foreground = input.Text.Length == 0 ? ThemeColors.Muted : ThemeColors.ShortcutError;
                equationHint.Text = input.Text.Length == 0 ? @"Type an equation, e.g.   \frac{a}{b} + x^2" :
                    layout.EquationError + "   ·   Shows as source until corrected";
                return;
            }
            // Prefer the toolbar surface at 3:1 contrast or better, including translucent ink.
            double contrast = PreviewContrast(foreground, format.Background, ThemeColors.Surface);
            equationPanel.Background = contrast < 3 && PreviewContrast(foreground, format.Background, ThemeColors.Whiteboard) > contrast
                ? ThemeColors.Whiteboard : ThemeColors.Surface;
            if (inline) {
                equationHint.Text = layout.InlineNotice ?? " ";
                equationHint.Foreground = equationPanel.Background == ThemeColors.Surface ? ThemeColors.Muted : ThemeColors.Blackboard;
            }
            equationCanvas.Width = layout.Frame.Width;
            equationCanvas.Height = layout.Frame.Height;
            equationInk.Data = layout.Painted == null ? layout.Letters : null;
            equationInk.Fill = new SolidColorBrush(foreground);
            mixedPreview.Source = layout.Painted == null ? null : new DrawingImage(layout.Painted);
            if (layout.Painted != null && !layout.Painted.Bounds.IsEmpty) {
                Canvas.SetLeft(mixedPreview, layout.Painted.Bounds.X);
                Canvas.SetTop(mixedPreview, layout.Painted.Bounds.Y);
            }
            equationFill.Data = layout.Background;
            equationFill.Fill = new SolidColorBrush(layout.Painted == null ? format.Background : input.Value.Paper);
        }
    }
}
