using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private SpellingMarks spelling;
        private readonly Dictionary<string, SpellingIssue> checkedWords = new Dictionary<string, SpellingIssue>();
        private readonly HashSet<string> checking = new HashSet<string>();
        private readonly List<SpellingIssue> pending = new List<SpellingIssue>();
        private CancellationTokenSource session;
        private string draft, prose;
        private Match deferred;
        private int menuRequest;
        private readonly List<SpellingIssue> skipped = new List<SpellingIssue>();
        private readonly HashSet<string> ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool spellRequested;
        internal void SetSpellCheck(bool enabled)
        {
            spellRequested = enabled;
            enabled = enabled && !style.Equation;
            if (enabled == (spelling != null)) return;
            if (enabled) {
                spelling = new SpellingMarks(input);
                input.SelectionChanged += CaretChanged;
                input.PreviewMouseLeftButtonDown += ClickInDraft;
                input.LostKeyboardFocus += LeaveEditor;
                input.PreviewKeyDown += CancelSpellingMenu;
                layer.PreviewMouseDown += CancelSpellingMenu;
                AdornerLayer.GetAdornerLayer(input).Add(spelling);
                input.Edited += SpellingTextChanged;
                InputLanguageManager.Current.InputLanguageChanged += KeyboardChanged;
                input.ContextMenu = Theme.ContextMenu();
                input.ContextMenuOpening += SpellingMenu;
                StartChecks();
            } else {
                StopChecks();
                input.SelectionChanged -= CaretChanged;
                input.PreviewMouseLeftButtonDown -= ClickInDraft;
                input.LostKeyboardFocus -= LeaveEditor;
                input.PreviewKeyDown -= CancelSpellingMenu;
                layer.PreviewMouseDown -= CancelSpellingMenu;
                input.Edited -= SpellingTextChanged;
                InputLanguageManager.Current.InputLanguageChanged -= KeyboardChanged;
                input.ContextMenuOpening -= SpellingMenu;
                input.ContextMenu.IsOpen = false;
                input.ClearValue(FrameworkElement.ContextMenuProperty);
                var adorners = AdornerLayer.GetAdornerLayer(input);
                if (adorners != null) adorners.Remove(spelling);
                spelling = null;
                skipped.Clear();
            }
            RefreshButtons();
        }

        private void StartChecks()
        {
            session = new CancellationTokenSource();
            draft = input.Text;
            prose = draft == literalCaption ? draft : InlineMath.Prose(draft);
            RefreshSpelling(0, draft.Length);
        }

        private void StopChecks()
        {
            menuRequest++;
            session.Cancel();
            session.Dispose();
            checking.Clear();
            pending.Clear();
            checkedWords.Clear();
            deferred = null;
        }

        private void KeyboardChanged(object sender, InputLanguageEventArgs e)
        {
            StopChecks();
            StartChecks();
        }

        private void CaretChanged(object sender, RoutedEventArgs e)
        {
            if (input.Busy || deferred == null || draft != input.Text) return;
            if (input.CaretIndex >= deferred.Index && input.CaretIndex <= deferred.Index + deferred.Length) return;
            FinishWord();
        }

        private void ClickInDraft(object sender, MouseButtonEventArgs e)
        {
            // Clicking empty space after the word can leave the caret at the
            // same character, in which case WPF raises no selection change.
            if (deferred == null) return;
            int index = input.GetCharacterIndexFromPoint(e.GetPosition(input), false);
            if (index < deferred.Index || index >= deferred.Index + deferred.Length) FinishWord();
        }

        private void LeaveEditor(object sender, KeyboardFocusChangedEventArgs e)
        {
            menuRequest++;
            FinishWord();
        }

        private void FinishWord()
        {
            if (deferred == null) return;
            var word = deferred;
            deferred = null;
            RefreshSpelling(word.Index, word.Index + word.Length);
        }

        private void SpellingTextChanged(object sender, AnnotationBox.Edit e)
        {
            string text = input.Text;
            if (draft == text) return;
            string nextProse = text == literalCaption ? text : InlineMath.Prose(text);
            menuRequest++;
            int delta = text.Length - draft.Length;
            var typing = e.Typing ? e : null;
            int start = e.Offset;
            int end = start + e.AddedLength;
            // A delimiter edit can expose or hide text outside the edited word.
            if (!ReferenceEquals(prose, draft) || !ReferenceEquals(nextProse, text)) {
                if (string.CompareOrdinal(prose, 0, nextProse, 0, start) != 0) {
                    start = 0;
                    while (start < e.Offset && prose[start] == nextProse[start]) start++;
                }
                if (string.CompareOrdinal(prose, end - delta, nextProse, end, text.Length - end) != 0) {
                    end = text.Length;
                    while (end > e.Offset + e.AddedLength && prose[end - delta - 1] == nextProse[end - 1]) end--;
                }
            }
            WindowsSpelling.ExpandRange(text, ref start, ref end);

            // An edit elsewhere can arrive before the caret-change event.
            if (deferred != null && (deferred.Index < start || deferred.Index >= end - delta)) FinishWord();
            deferred = null;
            draft = text;
            prose = nextProse;
            // Ignore once follows this occurrence through edits elsewhere in the draft.
            skipped.RemoveAll(issue => e.Offset < issue.End && e.Offset + e.RemovedLength > issue.Start);
            foreach (var issue in skipped)
                if (e.Offset + e.RemovedLength <= issue.Start) issue.Start += delta;
            RefreshSpelling(start, end, delta, typing);
        }

        // Both lists are ordered by UTF-16 offset. Correct words need no position.
        private static int FirstAt(List<SpellingIssue> items, int offset)
        {
            int low = 0, high = items.Count;
            while (low < high) {
                int mid = low + (high - low) / 2;
                if (items[mid].Start < offset) low = mid + 1;
                else high = mid;
            }
            return low;
        }

        private static int ClearRange(List<SpellingIssue> items, int start, int end, int delta)
        {
            int first = FirstAt(items, start);
            int after = FirstAt(items, end - delta);
            items.RemoveRange(first, after - first);
            if (delta != 0)
                for (int i = first; i < items.Count; i++) items[i].Start += delta;
            return first;
        }

        private bool Excluded(int start, string word)
        {
            return ignored.Contains(word) || studio.Prefs.SpellingWords.Contains(word, StringComparer.OrdinalIgnoreCase) ||
                skipped.Any(s => s.Start == start && s.Word == word);
        }

        private void RefreshSpelling(int start, int end, int delta = 0, AnnotationBox.Edit typing = null)
        {
            var issues = spelling.Issues;
            SpellingIssue correcting = null;
            if (typing != null) {
                int index = FirstAt(issues, typing.Offset);
                if (index > 0 && issues[index - 1].End >= typing.Offset) correcting = issues[index - 1];
                else if (index < issues.Count && issues[index].Start <= typing.Offset + typing.RemovedLength)
                    correcting = issues[index];
            }
            int visibleIndex = ClearRange(issues, start, end, delta);
            int pendingIndex = ClearRange(pending, start, end, delta);
            var uncheckedWords = new List<string>();
            var keyboard = InputLanguageManager.Current.CurrentInputLanguage.Name;
            foreach (var match in WindowsSpelling.Words(prose, start, end)) {
                bool edited = typing != null && match.Index <= typing.Offset &&
                    typing.Offset + typing.AddedLength <= match.Index + match.Length;
                if (edited && correcting == null) {
                    deferred = match;
                    continue;
                }
                string word = match.Value;
                if (Excluded(match.Index, word)) continue;

                SpellingIssue result;
                if (!checkedWords.TryGetValue(word, out result)) {
                    if (checking.Add(word)) uncheckedWords.Add(word);
                    pending.Insert(pendingIndex++, new SpellingIssue { Start = match.Index, Word = word });
                    // Keep the wave visible while Windows checks an edited error.
                    if (!edited && (correcting == null || correcting.Word != word ||
                        (correcting.Start != match.Index && correcting.Start + delta != match.Index))) continue;
                    result = new SpellingIssue { Language = WindowsSpelling.Language(word[0], keyboard) };
                }
                if (result != null)
                    issues.Insert(visibleIndex++, new SpellingIssue { Start = match.Index, Word = word,
                        Language = result.Language, Suggestions = result.Suggestions });
            }
            spelling.InvalidateVisual();
            if (uncheckedWords.Count != 0) CheckWords(uncheckedWords, keyboard, session.Token);
        }

        private async void CheckWords(List<string> words, string keyboard, CancellationToken token)
        {
            var errors = await Task.Run(() => WindowsSpelling.Check(words, keyboard, token));
            if (token.IsCancellationRequested) return;
            await input.Dispatcher.InvokeAsync(delegate {
                if (token.IsCancellationRequested) return;
                foreach (var word in words) {
                    checking.Remove(word);
                    checkedWords[word] = null;
                }
                foreach (var error in errors) checkedWords[error.Word] = error;
                // Only surviving occurrences receive results, at their current offsets.
                pending.RemoveAll(item => {
                    SpellingIssue result;
                    if (!checkedWords.TryGetValue(item.Word, out result)) return false;
                    int index = FirstAt(spelling.Issues, item.Start);
                    if (index < spelling.Issues.Count && spelling.Issues[index].Start == item.Start)
                        spelling.Issues.RemoveAt(index);
                    if (result != null && !Excluded(item.Start, item.Word)) {
                        item.Language = result.Language;
                        item.Suggestions = result.Suggestions;
                        spelling.Issues.Insert(index, item);
                    }
                    return true;
                });
                spelling.InvalidateVisual();
            });
        }

        private void CancelSpellingMenu(object sender, InputEventArgs e) { menuRequest++; }

        private async void SpellingMenu(object sender, ContextMenuEventArgs e)
        {
            var menu = input.ContextMenu;
            int request = ++menuRequest;
            bool keyboard = e.CursorLeft < 0;
            var point = Mouse.GetPosition(input);
            int index = keyboard ? input.CaretIndex : input.GetCharacterIndexFromPoint(point, false);
            var issue = spelling.Issues.FirstOrDefault(item => item.Start <= index && index < item.End);
            e.Handled = true;
            string[] suggestions = null;
            if (issue != null) {
                var lookup = studio.Suggestions.For(issue);
                // Open only once. A slow provider can finish caching after the
                // deadline without moving commands under the pointer.
                if (!lookup.IsCompleted) await Task.WhenAny(lookup, Task.Delay(500));
                if (request != menuRequest || spelling == null || !input.IsVisible) return;
                issue = spelling.Issues.FirstOrDefault(item => item.Start <= index && index < item.End);
                if (issue == null) return;
                if (lookup.Status == TaskStatus.RanToCompletion) suggestions = lookup.Result;
            }
            PopulateMenu(menu, issue, suggestions);
            menu.PlacementTarget = input;
            menu.Placement = PlacementMode.RelativePoint;
            if (keyboard) point = input.GetRectFromCharacterIndex(index).BottomLeft;
            menu.PlacementRectangle = new Rect(point, new Size());
            menu.IsOpen = true;
        }

        private void PopulateMenu(ContextMenu menu, SpellingIssue issue, string[] suggestions)
        {
            menu.Items.Clear();
            if (issue != null) {
                if (suggestions != null) {
                    if (suggestions.Length == 0)
                        menu.Items.Add(new MenuItem { Header = "No suggestions", Foreground = ThemeColors.Muted, IsEnabled = false });
                    foreach (var suggestion in suggestions) {
                        menu.Items.Add(SpellingCommand(suggestion, issue, delegate {
                            // Only replace the changed letters. The matching prefix and
                            // suffix may have different formatting within the same word.
                            int at = issue.Start, prefix = 0, suffix = 0;
                            string word = issue.Word;
                            int limit = Math.Min(word.Length, suggestion.Length);
                            while (prefix < limit && word[prefix] == suggestion[prefix]) prefix++;
                            while (suffix < limit - prefix &&
                                word[word.Length - 1 - suffix] == suggestion[suggestion.Length - 1 - suffix]) suffix++;
                            input.Select(at + prefix, word.Length - prefix - suffix);
                            input.SelectedText = suggestion.Substring(prefix, suggestion.Length - prefix - suffix);
                            input.CaretIndex = at + suggestion.Length;
                        }));
                    }
                    Theme.AddSeparator(menu);
                }
                menu.Items.Add(SpellingCommand("Ignore", issue, delegate {
                    skipped.Add(issue);
                    spelling.Issues.RemoveAll(i => i.Start == issue.Start);
                }));
                menu.Items.Add(SpellingCommand("Ignore all", issue, delegate {
                    ignored.Add(issue.Word);
                    spelling.Issues.RemoveAll(item => ignored.Contains(item.Word));
                }));
                menu.Items.Add(SpellingCommand("Add to dictionary", issue, delegate {
                    studio.Prefs.SpellingWords.Add(issue.Word);
                    studio.SavePreferences();
                    spelling.Issues.RemoveAll(item => string.Equals(item.Word, issue.Word, StringComparison.OrdinalIgnoreCase));
                }));
                Theme.AddSeparator(menu);
            }
            foreach (var command in new[] { ApplicationCommands.Cut, ApplicationCommands.Copy,
                ApplicationCommands.Paste, ApplicationCommands.SelectAll }) {
                var item = new MenuItem { Header = command.Text, Command = command, CommandTarget = input };
                if (!command.CanExecute(null, input)) item.Foreground = ThemeColors.Muted;
                menu.Items.Add(item);
            }
        }

        private MenuItem SpellingCommand(string name, SpellingIssue issue, Action action)
        {
            var item = new MenuItem { Header = name };
            item.Click += delegate {
                if (spelling == null || !spelling.Issues.Any(i => i.Start == issue.Start && i.Word == issue.Word)) return;
                input.Focus();
                action();
                spelling.InvalidateVisual();
            };
            return item;
        }
    }

    // An editor-only adorner follows the TextBox through rotation and scaling.
    // Neither the stored annotation nor the screenshot renderer sees it.
    internal sealed class SpellingMarks : Adorner
    {
        private readonly AnnotationBox input;
        private static readonly Pen underline = new Pen(Theme.Brush("#FF5555"), 1.4);
        internal readonly List<SpellingIssue> Issues = new List<SpellingIssue>();

        internal SpellingMarks(AnnotationBox input) : base(input)
        {
            this.input = input;
            IsHitTestVisible = false;
            ClipToBounds = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Issues.Count == 0 || !input.IsArrangeValid) return;
            foreach (var issue in Issues) {
                for (int index = issue.Start; index < issue.End;) {
                    var pointer = input.Pointer(index);
                    var start = pointer.GetCharacterRect(LogicalDirection.Forward);
                    var end = input.GetRectFromCharacterIndex(issue.End - 1, true);
                    if (start.IsEmpty || end.IsEmpty) break;
                    if (end.Top > start.Bottom - 1) {
                        var next = pointer.GetLineStartPosition(1);
                        if (next == null || next.CompareTo(pointer) <= 0) break;
                        end = next.GetCharacterRect(LogicalDirection.Backward);
                        int nextIndex = input.Offset(next);
                        if (nextIndex <= index) break;
                        index = nextIndex;
                    } else index = issue.End;
                    if (end.IsEmpty) break;
                    double left = Math.Min(start.X, end.X), right = Math.Max(start.X, end.X);
                    double y = start.Bottom - 2.5;
                    var wave = new StreamGeometry();
                    using (var path = wave.Open()) {
                        path.BeginFigure(new Point(left, y), false, false);
                        double step = -1.2;
                        for (double x = left; x < right; x += 2) {
                            path.LineTo(new Point(Math.Min(x + 2, right), y + step), true, false);
                            step = -step;
                        }
                    }
                    dc.DrawGeometry(null, underline, wave);
                }
            }
        }
    }
}
