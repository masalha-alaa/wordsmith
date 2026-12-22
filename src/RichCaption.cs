using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Wordsmith
{
    public enum ScriptMode { Normal, Superscript, Subscript }

    // Immutable snapshots. Offsets are UTF-16 positions in the editable source,
    // never WPF element positions or positions in the rendered math.
    internal sealed class RichCaption
    {
        internal struct Span
        {
            internal readonly int Start;
            internal readonly TextPreset Format;
            internal Span(int start, TextPreset format) { Start = start; Format = format; }
        }
        internal readonly string Text;
        internal readonly Color Paper;
        private readonly Span[] runs;
        internal int Count { get { return runs.Length; } }
        internal Span this[int index] { get { return runs[index]; } }
        internal int End(int index) { return index + 1 < Count ? runs[index + 1].Start : Text.Length; }
        internal bool NeedsRanges {
            get {
                var first = runs[0].Format.Style;
                if (Count > 1 || first.Script != ScriptMode.Normal ||
                    (Paper != default(Color) && first.Highlight)) return true;
                // Legacy layouts resolve Auto once per box.
                if (first.Direction != ParagraphDirection.Auto || Text.IndexOf('\n') < 0) return false;
                var flow = first.Flow(Text);
                return Text.Split('\n').Any(line => first.Flow(line) != flow);
            }
        }

        private RichCaption(string text, Color paper, Span[] spans)
        {
            Text = text;
            Paper = paper;
            runs = spans;
        }
        internal static RichCaption Plain(string text, TextPreset format)
        {
            Color paper = default(Color);
            if (!format.Style.Highlight) {
                paper = format.Style.Background;
                format.Style.Background = default(Color);
            }
            format.Style.Equation = false;
            return new RichCaption(text, paper, new[] { new Span(0, format) });
        }
        internal static RichCaption Import(string text, IEnumerable<Span> spans)
        {
            var result = new List<Span>();
            foreach (var span in spans) Add(result, span.Start, span.Format);
            if (result.Count == 0) return null;
            if (result[0].Start > 0) result[0] = new Span(0, result[0].Format);
            return new RichCaption(text, default(Color), result.ToArray());
        }
        internal RichCaption WithPaper(Color value) { return new RichCaption(Text, value, runs); }
        internal bool Same(RichCaption other)
        {
            return other != null && Text == other.Text && Paper == other.Paper &&
                (runs == other.runs || runs.SequenceEqual(other.runs));
        }
        internal int Index(int offset)
        {
            int low = 0, high = runs.Length;
            while (low + 1 < high) {
                int mid = (low + high) / 2;
                if (runs[mid].Start <= offset) low = mid;
                else high = mid;
            }
            return low;
        }
        internal TextPreset At(int offset) { return runs[Index(offset)].Format; }
        internal int ParagraphStart(int position)
        {
            return position == 0 ? 0 : Text.LastIndexOf('\n', position - 1) + 1;
        }
        internal int ParagraphEnd(int position)
        {
            int end = Text.IndexOf('\n', position);
            return end < 0 ? Text.Length + 1 : end + 1;
        }
        internal TextPreset TypingAt(int offset)
        {
            return At(offset == 0 || Text[offset - 1] == '\n' ? offset : offset - 1);
        }
        private static void Add(List<Span> result, int offset, TextPreset format)
        {
            if (result.Count > 0 && result[result.Count - 1].Start == offset) result.RemoveAt(result.Count - 1);
            if (result.Count == 0 || !result[result.Count - 1].Format.Equals(format))
                result.Add(new Span(offset, format));
        }
        // The extra position after the last character holds an empty final paragraph.
        private void Copy(List<Span> result, int start, int end, int shift, Func<TextPreset, TextPreset> change = null)
        {
            if (start >= end) return;
            for (int i = Index(start); i < Count && runs[i].Start < end; i++) {
                var format = runs[i].Format;
                Add(result, Math.Max(start, runs[i].Start) + shift, change == null ? format : change(format));
            }
        }
        internal RichCaption Change(int start, int end, Func<TextPreset, TextPreset> change)
        {
            var result = new List<Span>(Count + 2);
            Copy(result, 0, start, 0);
            Copy(result, start, end, 0, change);
            if (end < Text.Length || end == Text.Length && Text.EndsWith("\n", StringComparison.Ordinal))
                Copy(result, end, Text.Length + 1, 0);
            return new RichCaption(Text, Paper, result.ToArray());
        }
        internal RichCaption Slice(int start, int length)
        {
            var result = new List<Span>();
            int end = start + length;
            if (end == Text.Length && Text.EndsWith("\n", StringComparison.Ordinal)) end++;
            Copy(result, start, end, -start);
            return new RichCaption(Text.Substring(start, length), default(Color), result.ToArray());
        }
        internal static TextPreset Paragraph(TextPreset value, AnnotationStyle paragraph)
        {
            value.Style.List = paragraph.List;
            value.Style.Direction = paragraph.Direction;
            value.Style.Alignment = paragraph.Alignment;
            return value;
        }
        internal RichCaption Replace(int start, int removed, RichCaption insert, TextPreset typing, bool paste = false)
        {
            int end = start + removed;
            var text = Text.Remove(start, removed).Insert(start, insert.Text);
            // Appending to (or editing within) the last run needs no new spans.
            if (!paste && start >= runs[Count - 1].Start && typing.Equals(runs[Count - 1].Format) &&
                (Count == 1 || start > runs[Count - 1].Start || insert.Text.Length > 0))
                return new RichCaption(text, Paper, runs);
            var result = new List<Span>(Count + insert.Count);
            Copy(result, 0, start, 0);
            int offset = start + insert.Text.Length;
            bool startsLine = start == 0 || Text[start - 1] == '\n';
            // Deleting whole paragraphs leaves the next paragraph intact,
            // including its list marker, alignment and direction.
            if (startsLine && removed > 0 && insert.Text.Length == 0 && Text[end - 1] == '\n') {
                Copy(result, end, Text.Length + 1, -removed);
                return new RichCaption(text, Paper, result.ToArray());
            }
            var first = paste && startsLine ? insert.At(0).Style : At(start).Style;
            int split = Math.Min(insert.ParagraphEnd(0), insert.Text.Length);
            insert.Copy(result, 0, split, start, p => Paragraph(p, first));
            insert.Copy(result, split, insert.Text.Length, start);
            var last = insert.Text.Contains("\n") ? insert.At(insert.Text.Length).Style : first;
            int next = ParagraphEnd(end);
            if (end < Text.Length) {
                Copy(result, end, next, offset - end, p => Paragraph(p, last));
                Copy(result, next, Text.Length + 1, offset - end);
            } else if (text.Length == 0 || text[text.Length - 1] == '\n')
                Add(result, offset, Paragraph(paste ? insert.At(insert.Text.Length) : typing, last));
            return new RichCaption(text, Paper, result.ToArray());
        }

        internal void Write(BinaryWriter writer, double alpha)
        {
            writer.Write(Count);
            Mark.WriteColor(writer, Paper, alpha);
            foreach (var span in runs) {
                writer.Write(span.Start);
                var s = span.Format.Style;
                writer.Write(s.Font ?? "");
                writer.Write((byte)((s.Bold ? 1 : 0) | (s.Italic ? 2 : 0) | (s.Underline ? 4 : 0) |
                    (s.Strike ? 8 : 0) | (s.Highlight ? 16 : 0)));
                writer.Write((byte)s.Script);
                writer.Write((byte)s.Alignment);
                writer.Write((byte)s.Direction);
                writer.Write((byte)s.List);
                Mark.WriteColor(writer, span.Format.Foreground, alpha);
                Mark.WriteColor(writer, s.Background, alpha);
            }
        }
        internal static RichCaption Read(BinaryReader reader, string text)
        {
            int count = reader.ReadInt32();
            if (count < 1 || count > text.Length + 1 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / 18)
                throw new InvalidDataException();
            var paper = Mark.ReadColor(reader);
            var result = new List<Span>();
            int previous = -1;
            for (int i = 0; i < count; i++) {
                int start = reader.ReadInt32();
                string font = reader.ReadString();
                byte flags = reader.ReadByte();
                var style = new AnnotationStyle { Font = font == "" ? null : font, Bold = (flags & 1) != 0,
                    Italic = (flags & 2) != 0, Underline = (flags & 4) != 0, Strike = (flags & 8) != 0,
                    Highlight = (flags & 16) != 0, Script = (ScriptMode)reader.ReadByte(),
                    Alignment = (TextAlignment)reader.ReadByte(), Direction = (ParagraphDirection)reader.ReadByte(),
                    List = (ParagraphList)reader.ReadByte() };
                var color = Mark.ReadColor(reader);
                style.Background = Mark.ReadColor(reader);
                if (start <= previous || start > text.Length || (i == 0 && start != 0) || flags > 31 ||
                    style.Script > ScriptMode.Subscript || style.Alignment > TextAlignment.Center ||
                    style.Direction > ParagraphDirection.Rtl || style.List > ParagraphList.Numbers ||
                    (start < text.Length && (char.IsLowSurrogate(text[start]) || (start > 0 &&
                        text[start] == '\n' && text[start - 1] == '\r')))) throw new InvalidDataException();
                previous = start;
                Add(result, start, new TextPreset { Style = style, Foreground = color });
            }
            return new RichCaption(text, paper, result.ToArray());
        }
    }
}
