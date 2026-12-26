using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    // WPF handles shaping, navigation, selection, accessibility and IME input.
    // Keep the document a projection of the same runs that are saved and painted.
    internal sealed partial class AnnotationBox : RichTextBox
    {
        internal sealed class Edit : EventArgs
        {
            internal int Offset, RemovedLength, AddedLength;
            internal bool Typing;
        }
        private struct Snapshot
        {
            internal RichCaption Value;
            internal TextPreset Typing;
            internal int Start, Length;
        }
        private readonly List<Snapshot> undo = new List<Snapshot>(), redo = new List<Snapshot>();
        private bool projecting, group;
        private int start, length;
        internal RichCaption Value { get; private set; }
        internal TextPreset Typing { get; private set; }
        internal event EventHandler<Edit> Edited;
        internal event Action Changed;
        internal bool Busy { get { return projecting; } }
        internal bool Equation;
        internal string Text {
            get { return Value.Text; }
            set {
                var next = RichCaption.Plain(Normalize(value), Typing).WithPaper(Value.Paper);
                Set(next, 0, 0, false);
            }
        }
        internal string SelectedText {
            get { return Text.Substring(start, length); }
            set { Replace(RichCaption.Plain(Normalize(value), Typing), false); }
        }
        internal int SelectionStart { get { return start; } }
        internal int SelectionLength { get { return length; } }
        internal int CaretIndex {
            get { return length == 0 ? start : Offset(CaretPosition); }
            set { Select(value, 0); }
        }
        internal static string Normalize(string value)
        {
            return value.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        }

        internal AnnotationBox(Mark mark)
        {
            IsUndoEnabled = false;
            AllowDrop = false;
            IsDocumentEnabled = false;
            IsInactiveSelectionHighlightEnabled = true;
            FontSize = Mark.FontSize(mark.Width);
            Document.ColumnWidth = double.PositiveInfinity;
            Document.FontSize = FontSize;
            Padding = new Thickness(EditorLayout.Padding);
            Equation = mark.Style.Equation;
            Value = mark.Rich ?? RichCaption.Plain(Normalize(mark.Caption ?? ""),
                new TextPreset { Style = mark.Style, Foreground = mark.Color });
            Typing = Value.At(0);
            Project();
            InstallCommands();
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            // RichTextBox adds horizontal page padding when its view is created.
            // The editor already reserves the inset outside the measured line.
            Document.PagePadding = new Thickness(0);
        }

        // Reuse one document walk for all the spelling marks on a frame.
        // WPF pointers include markup positions, stored offsets do not.
        private struct Segment
        {
            internal TextPointer Pointer;
            internal int Start, End;
        }
        private readonly List<Segment> segments = new List<Segment>();

        internal TextPointer Pointer(int index)
        {
            index = Math.Max(0, Math.Min(Text.Length, index));
            if (segments.Count == 0) {
                int at = 0;
                foreach (Paragraph p in Document.Blocks) {
                    if (p.Inlines.Count == 0)
                        segments.Add(new Segment { Pointer = p.ContentStart, Start = at, End = at });
                    foreach (Run run in p.Inlines) {
                        int end = at + run.ContentStart.GetOffsetToPosition(run.ContentEnd);
                        segments.Add(new Segment { Pointer = run.ContentStart, Start = at, End = end });
                        at = end;
                    }
                    at += 2;
                }
            }
            int low = 0, high = segments.Count;
            while (low < high) {
                int mid = low + (high - low) / 2;
                if (segments[mid].End < index) low = mid + 1;
                else high = mid;
            }
            if (low == segments.Count) return Document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
            var part = segments[low];
            return part.Pointer.GetPositionAtOffset(Math.Max(0, index - part.Start), LogicalDirection.Forward);
        }
        internal int Offset(TextPointer position)
        {
            if (position == null) return -1;
            int total = 0;
            foreach (var block in Document.Blocks) {
                if (position.CompareTo(block.ContentStart) <= 0) return total;
                var p = (Paragraph)block;
                foreach (var inline in p.Inlines) {
                    if (position.CompareTo(inline.ContentStart) <= 0) return total;
                    if (position.CompareTo(inline.ContentEnd) <= 0)
                        return total + inline.ContentStart.GetOffsetToPosition(position);
                    total += inline.ContentStart.GetOffsetToPosition(inline.ContentEnd);
                }
                if (position.CompareTo(p.ContentEnd) <= 0 || p.NextBlock == null) return total;
                total += 2;
            }
            return total;
        }
        internal void TypeText(string text)
        {
            // The committed selection is authoritative. Comparing the old
            // and new strings would move an edit across repeated characters.
            int from = start, removed = length;
            var previous = Value;
            var next = previous.Replace(from, removed, RichCaption.Plain(text, Typing), Typing);
            Remember(text.Length == 1 && !char.IsWhiteSpace(text[0]));
            bool boundary = from < Text.Length && previous.Index(from) != previous.Index(from - 1);
            bool rebuild = removed != 0 || boundary || !Typing.Equals(previous.TypingAt(from));
            Value = next;
            start = from + text.Length;
            length = 0;
            if (rebuild) Project();
            else {
                projecting = true;
                try {
                    using (DeclareChangeBlock()) {
                        Selection.Text = text;
                        CaretPosition = Selection.End;
                    }
                } finally { projecting = false; }
            }
            Notify(previous.Text, from, removed, text.Length == 1);
        }
        internal void Select(int index, int count)
        {
            var first = Pointer(index);
            Selection.Select(first, count == 0 ? first : Pointer(index + count));
        }
        internal int GetCharacterIndexFromPoint(Point point, bool snap)
        {
            return Offset(GetPositionFromPoint(point, snap));
        }
        internal Rect GetRectFromCharacterIndex(int index, bool trailing = false)
        {
            return Pointer(index + (trailing ? 1 : 0)).GetCharacterRect(trailing ? LogicalDirection.Backward : LogicalDirection.Forward);
        }

        protected override void OnSelectionChanged(RoutedEventArgs e)
        {
            if (!projecting && Value != null) {
                int next = Offset(Selection.Start), end = Offset(Selection.End);
                if (next >= 0 && end <= Text.Length && (start != next || length != end - next)) {
                    group = false;
                    start = next;
                    length = end - start;
                    Typing = length == 0 ? Value.TypingAt(start) : Value.At(start);
                    if (Changed != null) Changed();
                }
            }
            base.OnSelectionChanged(e);
        }
        private Snapshot Current()
        {
            return new Snapshot { Value = Value, Start = start, Length = length, Typing = Typing };
        }
        private void Remember(bool typing)
        {
            if (!typing || !group) {
                if (undo.Count == 100) undo.RemoveAt(0);
                undo.Add(Current());
            }
            group = typing;
            redo.Clear();
        }
        private void Restore(List<Snapshot> from, List<Snapshot> to)
        {
            if (from.Count == 0) return;
            var snapshot = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add(Current());
            group = false;
            Set(snapshot.Value, snapshot.Start, snapshot.Length, false, snapshot.Typing);
        }
        internal new void Undo() { Restore(undo, redo); }
        internal new void Redo() { Restore(redo, undo); }

        internal void Format(RichCaption value, TextPreset typing, bool preview = false)
        {
            if (!preview && (!Value.Same(value) || !Typing.Equals(typing))) Remember(false);
            Set(value, start, length, false, typing);
        }
        private void Replace(RichCaption insert, bool paste)
        {
            RichCaption value;
            if (!Equation && length > 0 && length == Text.Length && insert.Text.Length == 0 &&
                Typing.Style.List != ParagraphList.None) {
                // Cutting or deleting the whole list includes its last marker.
                var format = Typing;
                format.Style.List = ParagraphList.None;
                value = RichCaption.Plain("", format).WithPaper(Value.Paper);
            } else value = Value.Replace(start, length, insert, Typing, paste);
            Remember(false);
            Set(value, start + insert.Text.Length, 0, !paste && insert.Text.Length <= 1);
        }
        private void Set(RichCaption value, int position, int count, bool typing, TextPreset? format = null)
        {
            var old = Value;
            int from = start, removed = length;
            Value = value;
            start = position;
            length = count;
            Typing = format ?? (count == 0 ? value.TypingAt(position) : value.At(position));
            if (!old.Same(value)) Project();
            else if (from != start || removed != length) Select(start, length);
            Notify(old.Text, from, removed, typing);
        }

        private void Notify(string old, int from, int removed, bool typing)
        {
            if (Edited != null && old != Text) {
                int added = Text.Length - old.Length + removed;
                if (added < 0 || from + added > Text.Length || !typing) {
                    from = 0;
                    while (from < old.Length && from < Text.Length && old[from] == Text[from]) from++;
                    int suffix = 0;
                    while (suffix < Math.Min(old.Length, Text.Length) - from &&
                        old[old.Length - 1 - suffix] == Text[Text.Length - 1 - suffix]) suffix++;
                    removed = old.Length - from - suffix;
                    added = Text.Length - from - suffix;
                }
                Edited(this, new Edit { Offset = from, RemovedLength = removed, AddedLength = added, Typing = typing });
            }
            if (Changed != null) Changed();
        }

        protected override void OnTextChanged(TextChangedEventArgs e)
        {
            if (segments != null) segments.Clear();
            if (!projecting && Value != null) {
                var text = new TextRange(Document.ContentStart, Document.ContentEnd).Text;
                if (text.EndsWith("\r\n", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 2);
                if (text != Text) SyncInput(text);
            }
            base.OnTextChanged(e);
        }

        private void SyncInput(string text)
        {
            string old = Text;
            int caret = Math.Min(text.Length, Offset(Selection.Start));
            // Native deletion, drag selection and IME composition reach this path.
            int from = Math.Max(0, Math.Min(Math.Min(start, caret), old.Length));
            if (from > 0 && string.CompareOrdinal(old, 0, text, 0, from) != 0) {
                from = 0;
                while (from < caret && from < old.Length && text[from] == old[from]) from++;
            }
            int suffix = 0;
            while (suffix < Math.Min(text.Length - Math.Max(caret, from), old.Length - Math.Max(start + length, from)) &&
                text[text.Length - suffix - 1] == old[old.Length - suffix - 1]) suffix++;
            int removed = old.Length - from - suffix;
            string inserted = text.Substring(from, text.Length - from - suffix);
            bool typing = removed == 0 && inserted.Length == 1 && !char.IsWhiteSpace(inserted[0]);
            Remember(typing);
            var next = Value.Replace(from, removed, RichCaption.Plain(inserted, Typing), Typing);
            bool reflow = !Typing.Equals(Value.TypingAt(from)) || removed > 0 && Value.Count > 1 ||
                inserted.Contains("\n") || Value.Count > 1 && from < old.Length && Value.Index(from) != Value.Index(from - 1);
            Value = next;
            start = caret;
            length = 0;
            if (inserted.Length == 0) Typing = Value.TypingAt(start);
            if (reflow) Project();
            Notify(old, from, removed, inserted.Length <= 1);
        }

        private void Project()
        {
            projecting = true;
            try {
                using (DeclareChangeBlock()) {
                    Document.Blocks.Clear();
                    int offset = 0;
                    foreach (string part in Text.Split('\n')) {
                        int end = offset + part.TrimEnd('\r').Length;
                        var paragraph = new Paragraph { Margin = new Thickness(0) };
                        Document.Blocks.Add(paragraph);
                        int i = Value.Index(offset), at = offset;
                        do {
                            int stop = Math.Min(end, Value.End(i));
                            var format = Value[i].Format;
                            var s = format.Style;
                            var run = new Run(Text.Substring(at, stop - at)) {
                                FontFamily = s.Family, FontWeight = s.Weight, FontStyle = s.Slant,
                                Foreground = new SolidColorBrush(format.Foreground), TextDecorations = s.Decorations
                            };
                            if (s.Highlight) run.Background = new SolidColorBrush(s.Background);
                            if (s.Script != ScriptMode.Normal) {
                                run.FontSize = FontSize * .72;
                                run.BaselineAlignment = s.Script == ScriptMode.Superscript ?
                                    BaselineAlignment.Superscript : BaselineAlignment.Subscript;
                            }
                            paragraph.Inlines.Add(run);
                            at = stop;
                            i++;
                        } while (at < end);
                        offset += part.Length + 1;
                    }
                    segments.Clear();
                    Select(start, length);
                }
            } finally { projecting = false; }
        }
    }
}
