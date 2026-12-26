using System;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;

namespace Wordsmith
{
    internal sealed partial class AnnotationBox
    {
        private const string RichFormat = "Wordsmith.Text.1";
        private void InstallCommands()
        {
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (s, e) => Undo(),
                (s, e) => e.CanExecute = undo.Count != 0));
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Redo, (s, e) => Redo(),
                (s, e) => e.CanExecute = redo.Count != 0));
            foreach (var command in new[] { ApplicationCommands.Copy, ApplicationCommands.Cut })
                CommandBindings.Add(new CommandBinding(command, (s, e) => {
                    if (length == 0) return;
                    try {
                        Clipboard.SetDataObject(CopyData(), true);
                        if (command == ApplicationCommands.Cut) SelectedText = "";
                    } catch (System.Runtime.InteropServices.ExternalException) { /* Clipboard busy. Keep the selection. */ }
                }, (s, e) => e.CanExecute = length > 0));
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, (s, e) => {
                try { PasteData(Clipboard.GetDataObject()); }
                catch (System.Runtime.InteropServices.ExternalException) { }
            }, (s, e) => e.CanExecute = true));
            // Keep the document limited to paragraphs and runs. RichTextBox also
            // registers native commands for lists, indentation, font sizes, etc.
            CommandManager.AddPreviewExecutedHandler(this, (s, e) => {
                var command = e.Command as RoutedCommand;
                if (command != null && command.OwnerType == typeof(EditingCommands) &&
                    (command.Name.StartsWith("Toggle", StringComparison.Ordinal) ||
                     command.Name.StartsWith("Align", StringComparison.Ordinal) ||
                     command.Name.StartsWith("Increase", StringComparison.Ordinal) ||
                     command.Name.StartsWith("Decrease", StringComparison.Ordinal) ||
                     command.Name.StartsWith("Apply", StringComparison.Ordinal) ||
                     command == EditingCommands.CorrectSpellingError)) e.Handled = true;
            });
        }

        internal DataObject CopyData()
        {
            var data = new DataObject();
            data.SetText(SelectedText);
            using (var buffer = new MemoryStream()) {
                using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, true)) {
                    writer.Write(SelectedText);
                    Value.Slice(start, length).Write(writer, 1);
                }
                data.SetData(RichFormat, new MemoryStream(buffer.ToArray()));
            }
            using (var rtf = new MemoryStream()) {
                Selection.Save(rtf, DataFormats.Rtf);
                data.SetData(DataFormats.Rtf, System.Text.Encoding.ASCII.GetString(rtf.ToArray()));
            }
            return data;
        }
        internal void PasteData(IDataObject data)
        {
            if (data == null) return;
            string text = Normalize(data.GetData(DataFormats.UnicodeText) as string ?? "");
            if (!Equation && data.GetDataPresent(RichFormat, false)) {
                var stream = data.GetData(RichFormat, false) as MemoryStream;
                if (stream != null && stream.Length <= 32 * 1024 * 1024) {
                    stream.Position = 0;
                    try {
                        using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true)) {
                            if (text.Length > 0 && reader.ReadString() == text) {
                                var clip = RichCaption.Read(reader, text);
                                Replace(clip, true);
                                return;
                            }
                        }
                    } catch (IOException) { }
                    catch (InvalidDataException) { }
                    catch (FormatException) { }
                }
            }
            if (!Equation && data.GetDataPresent(DataFormats.Rtf, false)) {
                var formatted = ReadRtf(data.GetData(DataFormats.Rtf, false) as string);
                if (formatted != null && (text.Length == 0 || formatted.Text == text)) {
                    Replace(formatted, true);
                    return;
                }
            }
            if (text.Length > 0) Replace(RichCaption.Plain(text, Typing), false);
        }

        // Convert supported text properties only. Never attach clipboard blocks,
        // embedded objects or foreign font sizes to the live editor.
        private static RichCaption ReadRtf(string rtf)
        {
            if (string.IsNullOrEmpty(rtf) || rtf.Length > 1024 * 1024 ||
                rtf.IndexOf(@"\object", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rtf.IndexOf(@"\pict", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            var doc = new FlowDocument();
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            try {
                using (var stream = new MemoryStream(Encoding.Default.GetBytes(rtf)))
                    range.Load(stream, DataFormats.Rtf);
            } catch (ArgumentException) { return null; }
            catch (FormatException) { return null; }
            catch (IOException) { return null; }
            catch (System.Windows.Markup.XamlParseException) { return null; }
            string text = new TextRange(doc.ContentStart, doc.ContentEnd).Text;
            if (text.EndsWith("\r\n", StringComparison.Ordinal)) text = text.Substring(0, text.Length - 2);
            if (text.Length == 0) return null;
            var spans = new System.Collections.Generic.List<RichCaption.Span>();
            int offset = 0;
            for (var pos = doc.ContentStart; pos != null; pos = pos.GetNextContextPosition(LogicalDirection.Forward)) {
                var context = pos.GetPointerContext(LogicalDirection.Forward);
                if (context == TextPointerContext.EmbeddedElement) return null;
                if (context == TextPointerContext.ElementEnd && (pos.Parent is Paragraph || pos.Parent is LineBreak))
                    offset += 2;
                if (context != TextPointerContext.Text) continue;
                var run = pos.Parent as Run;
                if (run == null || pos.Paragraph == null || offset >= text.Length) return null;
                var paragraph = pos.Paragraph;
                var list = paragraph.Parent as ListItem;
                var ink = run.Foreground as SolidColorBrush;
                var fill = run.Background as SolidColorBrush;
                var style = new AnnotationStyle {
                    Font = run.FontFamily.Source, Bold = run.FontWeight >= FontWeights.Bold,
                    Italic = run.FontStyle != FontStyles.Normal,
                    Direction = paragraph.FlowDirection == FlowDirection.RightToLeft ? ParagraphDirection.Rtl : ParagraphDirection.Auto,
                    Alignment = paragraph.TextAlignment == TextAlignment.Justify ? TextAlignment.Left : paragraph.TextAlignment,
                    Script = run.BaselineAlignment == BaselineAlignment.Superscript ? ScriptMode.Superscript :
                        run.BaselineAlignment == BaselineAlignment.Subscript ? ScriptMode.Subscript : ScriptMode.Normal
                };
                if (list != null && list.Parent is List)
                    style.List = ((List)list.Parent).MarkerStyle == TextMarkerStyle.Decimal ? ParagraphList.Numbers : ParagraphList.Bullets;
                if (fill != null && fill.Color.A > 0) { style.Highlight = true; style.Background = fill.Color; }
                if (run.TextDecorations != null) foreach (var d in run.TextDecorations) {
                    if (d.Location == TextDecorationLocation.Underline) style.Underline = true;
                    if (d.Location == TextDecorationLocation.Strikethrough) style.Strike = true;
                }
                spans.Add(new RichCaption.Span(offset, new TextPreset { Style = style,
                    Foreground = ink == null ? Colors.Black : ink.Color }));
                offset += pos.GetTextRunLength(LogicalDirection.Forward);
            }
            return RichCaption.Import(text, spans);
        }
    }
}
