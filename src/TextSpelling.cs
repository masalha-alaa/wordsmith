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
        private CancellationTokenSource session;
        private string draft;
        private Match deferred;
        private int menuRequest;
        private readonly List<SpellingIssue> skipped = new List<SpellingIssue>();
        private readonly HashSet<string> ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal void SetSpellCheck(bool enabled)
        {
            if (enabled == (spelling != null)) return;
            if (enabled) {
                spelling = new SpellingMarks(input);
                input.SelectionChanged += CaretChanged;
                input.PreviewMouseLeftButtonDown += ClickInDraft;
                input.LostKeyboardFocus += LeaveEditor;
                input.PreviewKeyDown += CancelSpellingMenu;
                layer.PreviewMouseDown += CancelSpellingMenu;
                AdornerLayer.GetAdornerLayer(input).Add(spelling);
                input.TextChanged += SpellingTextChanged;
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
                input.TextChanged -= SpellingTextChanged;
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
            RefreshSpelling();
        }

        private void StopChecks()
        {
            menuRequest++;
            session.Cancel();
            session.Dispose();
            checking.Clear();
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
            if (deferred == null || draft != input.Text) return;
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
            deferred = null;
            RefreshSpelling();
        }

        private void SpellingTextChanged(object sender, TextChangedEventArgs e)
        {
            if (draft == input.Text) return;
            menuRequest++;
            draft = input.Text;
            deferred = null;
            foreach (var change in e.Changes) {
                // Ignore once follows this occurrence through edits elsewhere in the draft.
                skipped.RemoveAll(issue => change.Offset < issue.End && change.Offset + change.RemovedLength > issue.Start);
                foreach (var issue in skipped)
                    if (change.Offset + change.RemovedLength <= issue.Start) issue.Start += change.AddedLength - change.RemovedLength;
            }

            // Bulk insertions, undo and redo supply complete text. For typing, only
            // defer the word being built. A marked word stays live until corrected.
            Match correcting = null;
            if (e.Changes.Count == 1 && e.UndoAction != UndoAction.Undo && e.UndoAction != UndoAction.Redo) {
                var edit = e.Changes.First();
                if (edit.AddedLength <= 1) {
                    var word = WindowsSpelling.Words(draft).FirstOrDefault(m => m.Index <= edit.Offset &&
                        edit.Offset + edit.AddedLength <= m.Index + m.Length);
                    if (word != null) {
                        if (spelling.Issues.Any(i => edit.Offset <= i.End && edit.Offset + edit.RemovedLength >= i.Start))
                            correcting = word;
                        else deferred = word;
                    }
                }
            }
            RefreshSpelling(correcting);
        }

        private void RefreshSpelling(Match correcting = null)
        {
            var issues = new List<SpellingIssue>();
            var uncheckedWords = new List<string>();
            var keyboard = InputLanguageManager.Current.CurrentInputLanguage.Name;
            foreach (var match in WindowsSpelling.Words(draft)) {
                if (deferred != null && match.Index == deferred.Index) continue;
                string word = match.Value;
                if (ignored.Contains(word) || studio.Prefs.SpellingWords.Contains(word, StringComparer.OrdinalIgnoreCase) ||
                    skipped.Any(s => s.Start == match.Index && s.Word == word)) continue;

                SpellingIssue result;
                if (!checkedWords.TryGetValue(word, out result)) {
                    if (checking.Add(word)) uncheckedWords.Add(word);
                    // Keep the wave visible while Windows checks an edited error.
                    if ((correcting == null || correcting.Index != match.Index) &&
                        !spelling.Issues.Any(i => i.Start == match.Index && i.Word == word)) continue;
                    result = new SpellingIssue { Language = WindowsSpelling.Language(word[0], keyboard) };
                }
                if (result != null)
                    issues.Add(new SpellingIssue { Start = match.Index, Word = word, Language = result.Language,
                        Suggestions = result.Suggestions });
            }
            spelling.Show(issues);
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
                RefreshSpelling();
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
                            input.Select(issue.Start, issue.Word.Length);
                            input.SelectedText = suggestion;
                            input.CaretIndex = issue.Start + suggestion.Length;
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
        private readonly TextBox input;
        private static readonly Pen underline = new Pen(Theme.Brush("#FF5555"), 1.4);
        internal List<SpellingIssue> Issues = new List<SpellingIssue>();

        internal SpellingMarks(TextBox input) : base(input)
        {
            this.input = input;
            IsHitTestVisible = false;
            ClipToBounds = true;
        }

        internal void Show(List<SpellingIssue> issues)
        {
            Issues = issues;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (Issues.Count == 0 || input.LineCount <= 0) return;
            int first = input.GetFirstVisibleLineIndex(), last = input.GetLastVisibleLineIndex();
            foreach (var issue in Issues) {
                int startLine = input.GetLineIndexFromCharacterIndex(issue.Start);
                int endLine = input.GetLineIndexFromCharacterIndex(issue.End - 1);
                for (int line = Math.Max(first, startLine); line <= Math.Min(last, endLine); line++) {
                    int offset = input.GetCharacterIndexFromLineIndex(line);
                    var start = input.GetRectFromCharacterIndex(Math.Max(offset, issue.Start));
                    var end = input.GetRectFromCharacterIndex(Math.Min(offset + input.GetLineLength(line), issue.End) - 1, true);
                    if (start.IsEmpty || end.IsEmpty) continue;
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
