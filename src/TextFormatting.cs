using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private readonly HashSet<string> mixed = new HashSet<string>();
        private bool picking, toolbarInitialized;
        private RichCaption displayed;

        // Inline equations render as a single glyph run. A selection inside
        // the source styles the entire formula without moving the selection.
        private RichCaption ChangeSelection(RichCaption value, Func<TextPreset, TextPreset> change)
        {
            int first = input.SelectionStart, end = first + input.SelectionLength;
            foreach (var formula in InlineMath.Scan(value.Text)) {
                if (formula.Start >= end) break;
                if (formula.Closed && formula.End > first) {
                    first = Math.Min(first, formula.Start);
                    end = Math.Max(end, formula.End);
                }
            }
            return value.Change(first, end, change);
        }

        private void Character(Func<TextPreset, TextPreset> change, bool previewOnly = false)
        {
            var value = input.Value;
            if (input.Equation || value.Text.Length == 0)
                value = value.Change(0, value.Text.Length + 1, change);
            else if (input.SelectionLength > 0)
                value = ChangeSelection(value, change);
            input.Format(value, change(input.Typing), previewOnly);
        }

        private void Paragraph(Func<AnnotationStyle, AnnotationStyle> change)
        {
            var value = input.Value;
            int first = value.ParagraphStart(input.SelectionStart);
            int end = value.ParagraphEnd(input.SelectionStart + Math.Max(0, input.SelectionLength - 1));
            Func<TextPreset, TextPreset> apply = p => RichCaption.Paragraph(p, change(p.Style));
            input.Format(value.Change(first, end, apply), apply(input.Typing));
        }

        private bool DeleteListMarker(Key key)
        {
            // Markers are painted outside the editable text. Native Backspace
            // would just reduce the paragraph margin and leave list mode on.
            if (input.Equation || input.Typing.Style.List == ParagraphList.None) return false;
            if (input.SelectionLength > 0) {
                if (input.SelectionLength != input.Text.Length) return false;
                input.SelectedText = "";
                return true;
            }
            int at = input.CaretIndex;
            if (at > 0 && input.Text[at - 1] != '\n') return false;
            if (key == Key.Delete && at < input.Text.Length && input.Text[at] != '\r') return false;
            Paragraph(s => { s.List = ParagraphList.None; return s; });
            return true;
        }

        private void Emphasis(char property)
        {
            var before = style;
            Character(p => {
                switch (property) {
                    case 'B': p.Style.Bold = !before.Bold; break;
                    case 'I': p.Style.Italic = !before.Italic; break;
                    case 'U': p.Style.Underline = !before.Underline; break;
                    case 'S': p.Style.Strike = !before.Strike; break;
                }
                return p;
            });
        }
        private void SetFont(string name)
        {
            Character(p => { p.Style.Font = name; return p; });
        }
        private void SetAlignment(TextAlignment value)
        {
            Paragraph(s => { s.Alignment = value; return s; });
        }
        private void SetDirection(ParagraphDirection value)
        {
            Paragraph(s => { s.Direction = value; return s; });
        }
        private void ApplyPreset(TextPreset preset)
        {
            var value = input.Value;
            bool selection = input.SelectionLength > 0 && !input.Equation;
            if (selection && preset.Style.Background != default(Color)) preset.Style.Highlight = true;
            if (!selection) {
                value = value.WithPaper(preset.Style.Highlight ? default(Color) : preset.Style.Background);
                if (!preset.Style.Highlight) preset.Style.Background = default(Color);
            }
            Func<TextPreset, TextPreset> change = p => selection ? RichCaption.Paragraph(preset, p.Style) : preset;
            value = selection ? ChangeSelection(value, change) : value.Change(0, value.Text.Length + 1, change);
            input.Format(value, change(input.Typing));
        }

        private void SetBackground(Color value, bool highlight, bool previewOnly)
        {
            var caption = input.Value;
            bool selection = input.SelectionLength > 0 && !input.Equation;
            // Editing the box fill from an unhighlighted caret should leave
            // any independently highlighted words alone.
            if (!selection && !highlight && !style.Highlight && !input.Equation) {
                input.Format(caption.WithPaper(value), input.Typing, previewOnly);
                return;
            }
            Func<TextPreset, TextPreset> change = p => {
                p.Style.Highlight = highlight;
                p.Style.Background = highlight ? value : default(Color);
                return p;
            };
            if (!selection || (!highlight && (value != default(Color) || !style.Highlight)))
                caption = caption.WithPaper(highlight ? default(Color) : value);
            caption = selection ? ChangeSelection(caption, change) : caption.Change(0, caption.Text.Length + 1, change);
            input.Format(caption, change(input.Typing), previewOnly);
        }
        private void CycleHighlight()
        {
            var next = style;
            if (style.HighlightMode == HighlightMode.Background && style.Background.A != 0)
                studio.LastHighlightColor = style.Background;
            next.CycleHighlight(studio.LastHighlightColor);
            SetBackground(next.Background, next.Highlight, false);
        }

        private void Sync()
        {
            var value = input.Value;
            if (picking) { displayed = value; UpdateLayout(); return; }
            var selected = input.Typing;
            var previous = style;
            var ink = color;
            bool wasMixed = mixed.Count > 0;
            style = selected.Style;
            style.Equation = input.Equation;
            color = selected.Foreground;
            mixed.Clear();
            if (input.SelectionLength > 0) {
                int end = input.SelectionStart + input.SelectionLength;
                for (int i = value.Index(input.SelectionStart) + 1; i < value.Count && value[i].Start < end; i++) {
                    var other = value[i].Format;
                    var s = other.Style;
                    if (s.Bold != selected.Style.Bold) mixed.Add("Bold (Ctrl+B)");
                    if (s.Italic != selected.Style.Italic) mixed.Add("Italic (Ctrl+I)");
                    if (s.Underline != selected.Style.Underline) mixed.Add("Underline (Ctrl+U)");
                    if (s.Strike != selected.Style.Strike) mixed.Add("Strikethrough");
                    if (s.Script != selected.Style.Script) mixed.Add("Script");
                    if (s.Family.Source != selected.Style.Family.Source) mixed.Add("Font family");
                    if (s.List != selected.Style.List) mixed.Add("List");
                    if (s.Alignment != selected.Style.Alignment) mixed.Add("Alignment");
                    if (s.Direction != selected.Style.Direction) mixed.Add("Text direction");
                    if (s.Background != selected.Style.Background || s.Highlight != selected.Style.Highlight) mixed.Add("Highlight mode");
                    if (other.Foreground != color) mixed.Add("Text color and opacity");
                }
            }
            if (mixed.Contains("Bold (Ctrl+B)")) style.Bold = false;
            if (mixed.Contains("Italic (Ctrl+I)")) style.Italic = false;
            if (mixed.Contains("Underline (Ctrl+U)")) style.Underline = false;
            if (mixed.Contains("Strikethrough")) style.Strike = false;
            if (mixed.Contains("List")) style.List = ParagraphList.None;
            if (mixed.Contains("Script")) style.Script = ScriptMode.Normal;
            if (mixed.Contains("Highlight mode")) style.ClearBackground();
            if (!style.Highlight) style.Background = value.Paper;
            if (displayed != value) {
                displayed = value;
                UpdateLayout();
            }
            if (wasMixed || mixed.Count > 0 || !style.Equals(previous) || color != ink || !toolbarInitialized) {
                toolbarInitialized = true;
                RefreshButtons();
            }
        }
    }
}
