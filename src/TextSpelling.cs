using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Wordsmith
{
    internal sealed partial class TextEditor
    {
        private SpellingMarks spelling;
        private readonly DispatcherTimer spellingDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private CancellationTokenSource pendingCheck;
        private readonly List<SpellingIssue> skipped = new List<SpellingIssue>();
        private readonly HashSet<string> ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal void SetSpellCheck(bool enabled)
        {
            if (enabled == (spelling != null)) return;
            if (enabled) {
                spelling = new SpellingMarks(input);
                spellingDelay.Tick += CheckDraft;
                AdornerLayer.GetAdornerLayer(input).Add(spelling);
                input.TextChanged += SpellingTextChanged;
                InputLanguageManager.Current.InputLanguageChanged += KeyboardChanged;
                input.ContextMenu = Theme.ContextMenu();
                input.ContextMenuOpening += SpellingMenu;
                ScheduleCheck();
            } else {
                CancelCheck();
                spellingDelay.Tick -= CheckDraft;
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

        private void KeyboardChanged(object sender, InputLanguageEventArgs e) { ScheduleCheck(); }

        private void SpellingTextChanged(object sender, TextChangedEventArgs e)
        {
            // Ignore once follows this occurrence through edits elsewhere in the draft.
            foreach (var change in e.Changes) {
                skipped.RemoveAll(issue => change.Offset < issue.End && change.Offset + change.RemovedLength > issue.Start);
                foreach (var issue in skipped)
                    if (change.Offset + change.RemovedLength <= issue.Start) issue.Start += change.AddedLength - change.RemovedLength;
            }
            ScheduleCheck();
        }

        private void CancelCheck()
        {
            spellingDelay.Stop();
            if (pendingCheck == null) return;
            pendingCheck.Cancel();
            pendingCheck = null;
        }

        private void ScheduleCheck()
        {
            CancelCheck();
            spelling.Show(new List<SpellingIssue>());
            if (!string.IsNullOrWhiteSpace(input.Text)) spellingDelay.Start();
        }

        private async void CheckDraft(object sender, EventArgs e)
        {
            spellingDelay.Stop();
            using (var request = new CancellationTokenSource()) {
                pendingCheck = request;
                var token = request.Token;
                try {
                    var source = input.Text;
                    string language = InputLanguageManager.Current.CurrentInputLanguage.Name;
                    var dictionary = new HashSet<string>(studio.Prefs.SpellingWords, StringComparer.OrdinalIgnoreCase);
                    dictionary.UnionWith(ignored);
                    var issues = await Task.Run(() => WindowsSpelling.Check(source, language, dictionary, token), token);
                    if (token.IsCancellationRequested) return;
                    issues.RemoveAll(issue => skipped.Any(s => s.Start == issue.Start && s.Word == issue.Word));
                    spelling.Show(issues);
                } catch (OperationCanceledException) {
                    // A newer draft superseded this request.
                } finally {
                    if (pendingCheck == request) pendingCheck = null;
                }
            }
        }

        private void SpellingMenu(object sender, ContextMenuEventArgs e)
        {
            var menu = input.ContextMenu;
            menu.Items.Clear();
            int index = e.CursorLeft < 0 ? input.CaretIndex : input.GetCharacterIndexFromPoint(Mouse.GetPosition(input), false);
            var issue = spelling.Issues.FirstOrDefault(item => item.Start <= index && index < item.End);
            if (issue != null) {
                var status = new MenuItem { Header = "Checking spelling…", Foreground = ThemeColors.Muted, IsEnabled = false };
                menu.Items.Add(status);
                LoadSuggestions(menu, status, issue);
                Theme.AddSeparator(menu);
                menu.Items.Add(SpellingCommand("Ignore", issue, delegate {
                    skipped.Add(issue);
                    spelling.Issues.Remove(issue);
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

        private async void LoadSuggestions(ContextMenu menu, MenuItem status, SpellingIssue issue)
        {
            var suggestions = issue.Suggestions ?? await Task.Run(() => WindowsSpelling.Suggest(issue));
            if (spelling == null || !menu.Items.Contains(status) || !spelling.Issues.Contains(issue)) return;
            issue.Suggestions = suggestions;
            if (suggestions.Length == 0) {
                status.Header = "No suggestions";
                return;
            }
            menu.Items.Remove(status);
            int index = 0;
            foreach (var suggestion in suggestions) {
                var item = SpellingCommand(suggestion, issue, delegate {
                    input.Select(issue.Start, issue.Word.Length);
                    input.SelectedText = suggestion;
                    input.CaretIndex = issue.Start + suggestion.Length;
                });
                menu.Items.Insert(index++, item);
            }
        }

        private MenuItem SpellingCommand(string name, SpellingIssue issue, Action action)
        {
            var item = new MenuItem { Header = name };
            item.Click += delegate {
                if (spelling == null || !spelling.Issues.Contains(issue)) return;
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
