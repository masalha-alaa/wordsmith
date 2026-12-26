using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Wordsmith
{
    internal sealed class Details : Window
    {
        private readonly Studio studio;
        private readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly Border pinnedHeader = new Border();
        private readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly Dictionary<string, TabContent> tabContents = new Dictionary<string, TabContent>();
        private string selectedPage;
        private Action returnToTips;
        private Button recording;
        private string editingCommand;
        private TextBlock editFeedback;
        private TextBlock shortcutStatus;
        private TextBox shortcutSearch;
        private StackPanel shortcutRows;
        private Grid shortcutWidthSamples;
        private readonly HashSet<string> shortcutWidthLabels = new HashSet<string>();
        private readonly Dictionary<string, Button> shortcutButtons = new Dictionary<string, Button>();
        private Binding[] shortcutBindings;
        private readonly HashSet<string> shortcutDisabled = new HashSet<string>();
        private readonly DispatcherTimer shortcutTimer = new DispatcherTimer { Interval = Timing.ShortcutStatusInterval };
        private readonly DispatcherTimer shortcutHintDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Timing.TooltipDelayMilliseconds) };
        private readonly DispatcherTimer shortcutHintDuration = new DispatcherTimer();
        private Button shortcutHintOwner;
        internal Details(Studio studio, string page)
        {
            this.studio = studio;
            Title = AppInfo.Name; Icon = Theme.Logo; Width = DetailsLayout.Width; Height = DetailsLayout.Height;
            WindowStartupLocation = WindowStartupLocation.Manual;
            // Loaded runs after Windows can already show the default size and location.
            SourceInitialized += delegate { ShowNearRail(); };
            Loaded += delegate {
                studio.Rail.LocationChanged += RailMoved;
                studio.Rail.SizeChanged += RailResized;
                studio.Rail.DpiChanged += RailDpiChanged;
            };
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; FontFamily = AppFonts.Family;
            var shell = Theme.Box(ThemeColors.Surface, DetailsLayout.CornerRadius, ControlLayout.BorderWidth);
            shell.BorderBrush = ThemeColors.Edge;
            shell.BorderThickness = ControlLayout.Border;
            var layout = new DockPanel(); shell.Child = layout; Content = shell;
            var titlebar = new DockPanel { Height = DetailsLayout.TitleBarHeight, Margin = DetailsLayout.TitleBarMargin, Background = Brushes.Transparent };
            var close = Theme.Button(Theme.Glyph(CommandIds.Close, ThemeColors.Muted, DetailsLayout.CloseIconSize), UiText.CloseWindow, Brushes.Transparent);
            close.Width = DetailsLayout.CloseButtonSize; close.Height = DetailsLayout.CloseButtonSize; close.Click += delegate { Close(); };
            DockPanel.SetDock(close, Dock.Right); titlebar.Children.Add(close);
            var logo = new Image { Source = Theme.Logo, Width = DetailsLayout.LogoSize, Height = DetailsLayout.LogoSize, Margin = DetailsLayout.LogoMargin };
            DockPanel.SetDock(logo, Dock.Left); titlebar.Children.Add(logo);
            titlebar.Children.Add(Theme.Label(AppInfo.Name, AppFonts.WindowTitle, ThemeColors.Ink, true));
            titlebar.MouseLeftButtonDown += delegate { DragMove(); };
            DockPanel.SetDock(titlebar, Dock.Top); layout.Children.Add(titlebar);
            foreach (string id in ToolPresets.DetailsTabs) {
                string target = id;
                var button = Theme.Button(Theme.Label(id, AppFonts.Tab, ThemeColors.Muted, true), id, Brushes.Transparent);
                button.Padding = DetailsLayout.TabPadding; button.Margin = DetailsLayout.TabMargin;
                button.Click += delegate { Select(target); }; tabs.Children.Add(button);
            }
            tabs.Margin = DetailsLayout.TabStripMargin; DockPanel.SetDock(tabs, Dock.Top); layout.Children.Add(tabs);
            var rule = new Border { Height = ControlLayout.BorderWidth, Background = ThemeColors.Edge };
            DockPanel.SetDock(rule, Dock.Top); layout.Children.Add(rule);
            DockPanel.SetDock(pinnedHeader, Dock.Top); layout.Children.Add(pinnedHeader);
            pinnedHeader.MouseWheel += delegate(object sender, MouseWheelEventArgs e) {
                var wheel = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent };
                scroll.RaiseEvent(wheel);
                e.Handled = wheel.Handled;
            };
            scroll.Resources = Theme.ScrollResources();
            layout.Children.Add(scroll);
            PreviewKeyDown += ShortcutKeyDown;
            shortcutTimer.Tick += delegate { RefreshShortcutStatus(); };
            shortcutHintDelay.Tick += delegate { ShowShortcutHint(); };
            shortcutHintDuration.Tick += delegate { CloseShortcutHint(); };
            Activated += delegate { RefreshShortcutStatus(); };
            Deactivated += delegate { shortcutTimer.Stop(); StopRecording(); CloseShortcutHint(); };
            Closed += delegate {
                studio.Rail.LocationChanged -= RailMoved;
                studio.Rail.SizeChanged -= RailResized;
                studio.Rail.DpiChanged -= RailDpiChanged;
                StopRecording();
                shortcutTimer.Stop();
                CloseShortcutHint();
            };
            Select(page);
        }
        private void RailMoved(object sender, EventArgs e) { ShowNearRail(); }
        private void RailResized(object sender, SizeChangedEventArgs e)
        {
            // Rotation changes both dimensions. Folding normally changes only one.
            if (e.WidthChanged && e.HeightChanged) ShowNearRail();
        }
        private void RailDpiChanged(object sender, DpiChangedEventArgs e) { ShowNearRail(); }
        private void ShowNearRail()
        {
            var rail = studio.Rail;
            Height = rail.Horizontal ? DetailsLayout.Height : rail.MenuButtonBottom ?? Height;
            Desktop.PlaceAtSettingsPosition(this, rail);
        }
        internal void Select(string page)
        {
            returnToTips = null;
            CloseShortcutHint();
            StopRecording();
            shortcutTimer.Stop();
            TabContent tab;
            if (!tabContents.TryGetValue(page, out tab)) {
                tab = new TabContent(page == CommandIds.Shortcuts || page == CommandIds.Tips);
                switch (page) {
                    case CommandIds.Settings: BuildSettings(tab.Body); break;
                    case CommandIds.Shortcuts: BuildShortcuts(tab); break;
                    case CommandIds.Tips: BuildTips(tab); break;
                    default: BuildAbout(tab.Body); break;
                }
                tabContents.Add(page, tab);
            }
            selectedPage = page;
            bool hasHeader = tab.Header != null;
            UseLayoutRounding = hasHeader;
            // Keep the gutter reserved when filtered results fit and the scrollbar track hides.
            scroll.VerticalScrollBarVisibility = hasHeader ? ScrollBarVisibility.Visible : ScrollBarVisibility.Auto;
            pinnedHeader.Visibility = hasHeader ? Visibility.Visible : Visibility.Collapsed;
            pinnedHeader.Child = tab.Header;
            scroll.Content = tab.Body;
            foreach (Button button in tabs.Children) {
                var label = (TextBlock)button.Content;
                bool active = label.Text == page;
                label.Foreground = active ? ThemeColors.Mint : ThemeColors.Muted;
                button.Background = active ? ThemeColors.Active : Brushes.Transparent;
            }
            scroll.ScrollToTop();
            if (tab.Search != null && tab.Search.Text.Length != 0) tab.Search.Clear();
            else if (page == CommandIds.Shortcuts) {
                if (shortcutBindings == null || !shortcutBindings.SequenceEqual(studio.Bindings) ||
                    !shortcutDisabled.SetEquals(studio.Prefs.DisabledShortcuts)) RefreshShortcutRows();
                else RefreshShortcutStatus();
            }
        }
        private sealed class TabContent
        {
            internal readonly StackPanel Body;
            internal readonly StackPanel Header;
            internal TextBox Search;

            internal TabContent(bool searchable)
            {
                Body = new StackPanel { Margin = searchable ? DetailsLayout.PinnedListMargin : DetailsLayout.BodyMargin };
                if (searchable)
                    Header = new StackPanel { Margin = DetailsLayout.PinnedHeaderMargin, Background = Brushes.Transparent };
            }
        }
        private void BuildSettings(StackPanel body)
        {
            body.Children.Add(Heading(UiText.Toolbar));
            Toggle(body, UiText.LaunchOnStartup, HelpText.LaunchOnStartup, false, StartupRegistration.SetAsync, StartupRegistration.ReadAsync);
            Toggle(body, UiText.Tooltips, HelpText.Tooltips, studio.Prefs.Tooltips, v => studio.Prefs.Tooltips = v);
            Toggle(body, UiText.GlobalShortcuts, HelpText.GlobalShortcuts, studio.Prefs.Shortcuts,
                delegate(bool v) { studio.Prefs.Shortcuts = v; studio.RegisterKeys(); });
            body.Children.Add(Heading(UiText.Screenshots));
            ScreenshotOutputSetting(body);
            body.Children.Add(Heading(UiText.Ink));
            ClickShapeSizeSetting(body);
            Toggle(body, UiText.SpellCheck, HelpText.SpellCheck, studio.Prefs.SpellCheck, v => {
                studio.Prefs.SpellCheck = v;
                studio.Overlay.SetSpellCheck(v);
            });
            Toggle(body, UiText.SnapShapeAttachments, HelpText.SnapShapeAttachments, studio.Prefs.SnapShapeAttachments, v => {
                studio.Prefs.SnapShapeAttachments = v;
                studio.Overlay.RefreshMode();
            });
            Toggle(body, UiText.RestartNumberStepsAtZero, HelpText.RestartNumberStepsAtZero,
                studio.Prefs.RestartNumberStepsAtZero, delegate(bool restartAtZero) {
                    studio.Prefs.RestartNumberStepsAtZero = restartAtZero;
                    studio.Rail.HideFlyout();
                });
        }
        private void BuildShortcuts(TabContent tab)
        {
            var reset = ShortcutIcon(IconPaths.Reset, UiText.ResetShortcuts);
            reset.Click += delegate {
                StopRecording();
                studio.ResetShortcuts();
                RefreshShortcutRows();
            };
            tab.Header.Children.Add(Heading(UiText.KeyboardShortcuts, reset));
            shortcutStatus = Theme.Label(UiText.EditShortcuts, AppFonts.Body, ThemeColors.Muted);
            shortcutStatus.TextWrapping = TextWrapping.Wrap;
            tab.Header.Children.Add(shortcutStatus);
            tab.Search = shortcutSearch = AddSearch(tab.Header, "ShortcutSearch",
                UiText.SearchShortcuts, UiText.ClearShortcutSearch, _ => RefreshShortcutRows());
            shortcutRows = new StackPanel();
            shortcutWidthSamples = new Grid { Visibility = Visibility.Hidden,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            shortcutWidthSamples.ColumnDefinitions.Add(ShortcutKeyColumn());
            var results = new Grid();
            results.Children.Add(shortcutWidthSamples);
            results.Children.Add(shortcutRows);
            tab.Body.Children.Add(results);
            Grid.SetIsSharedSizeScope(tab.Body, true);
            ReserveShortcutWidth(UiText.AssignShortcut);
            ReserveShortcutWidth(UiText.PressShortcut);
            foreach (var binding in Shortcuts.All) ReserveShortcutWidth(binding.Gesture);
        }
        private void BuildTips(TabContent tab)
        {
            var body = tab.Body;
            Tip(body, "Temporary selection", "Hold ", new KeyCap(ShortcutText.Control),
                new Run(" while using a drawing tool or a shape tool to select ink temporarily. Release "), new KeyCap(ShortcutText.Control),
                new Run(" to resume drawing."));
            Tip(body, "Select all shapes", "With ", MenuName(Studio.TitleOf(CommandIds.Select)), new Run(" active, press "),
                new KeyCap(InternalShortcuts.SelectAll.Gesture), new Run(" to select all drawings on the canvas."));
            Tip(body, "Shape alignment", "Hold ", new KeyCap(ShortcutText.Alt),
                new Run(" while dragging selected shapes, text boxes, or "), MenuName(UiText.NumberSteps),
                new Run(" badges to snap an edge or centerline to a nearby edge or centerline. Dashed mint guides show the alignment."));
            Tip(body, "Proportional scaling", "Hold ", new KeyCap(ShortcutText.Shift),
                new Run(" while placing a shape to apply proportional scaling and snap lines and arrows in " +
                    ShapeSettings.AngleStepDegrees + "\u00B0 steps."));
            Tip(body, "Recolor existing ink", "Select ink, then choose a color to apply it to the selection.");
            Tip(body, "Selection context menu", "Right-click inside a selection for more editing tools.");
            Tip(body, "Edit text in place", "With ", MenuName(Studio.TitleOf(CommandIds.Select)),
                new Run(" active, double-click a text annotation to edit it. Press "),
                new KeyCap("Enter"), new Run(" to save, "), new KeyCap("Shift+Enter"), new Run(" for a new line, or "),
                new KeyCap("Esc"), new Run(" to cancel. Drag the mint handle to wrap text or double-click it to restore automatic width."));
            Tip(body, "Mixed formatting", "Select a word to change its font, color or emphasis. With no selection, these changes apply as you type. Press ",
                new KeyCap("Ctrl+A"), new Run(" to format the whole text box. Alignment, direction and lists apply to the selected paragraphs."));
            var replacement = Tip(body, "Automatic replacement", "In regular text, type mathematical shortcuts like ", InlineCode(@"\alpha"), new Run(" or "),
                InlineCode(">="), new Run(" and press "), new KeyCap("Space"), new Run(" to get "),
                InlineCode("α"), new Run(" or "), InlineCode("≥"), new Run(". In "), MenuName("Math"),
                new Run(" mode, symbols appear as you type and the source stays unchanged. " +
                    "You can discover more shortcuts by hovering over symbols in the "), MenuName("Ω"),
                new Run(" menu with the "), MenuName(UiText.Tooltips), new Run(" setting enabled."));
            var seeAll = TipButton("See all");
            seeAll.HorizontalAlignment = HorizontalAlignment.Left;
            seeAll.Margin = new Thickness(0, 6, 0, 0);
            seeAll.Click += delegate { ShowReplacements(tab, seeAll); };
            replacement.Children.Add(seeAll);
            Tip(body, "Inline equations", "In regular text, put a LaTeX equation between dollar signs, like ",
                InlineCode(@"The slope is $\frac{a}{b}$."), new Run(" The toolbar previews the result as you type. Press "),
                new KeyCap("Enter"), new Run(" to place it. Double-click with "), MenuName(Studio.TitleOf(CommandIds.Select)),
                new Run(" to edit the source. Type "), InlineCode(@"\$"), new Run(" for a literal dollar sign."));
            Tip(body, "Undo and redo", "While using a drawing, shape, or eraser tool, press ", new KeyCap(InternalShortcuts.Undo.Gesture),
                new Run(" to undo and "), new KeyCap(InternalShortcuts.Redo.Gesture), new Run(" or "),
                new KeyCap(InternalShortcuts.RedoAlternate.Gesture), new Run(" to redo."));
            Tip(body, "Mouse-wheel sizing", "Roll the mouse wheel to adjust the shared pen size while a drawing tool, a shape tool, or ",
                MenuName("Partial Erase"), new Run(" is active."));
            Tip(body, "Pen smoothness", "With ", MenuName(CommandIds.Pen), new Run(" active, adjust "),
                MenuName(UiText.Smoothness), new Run(" in "), MenuName(UiText.DrawingTools),
                new Run(". Wordsmith smooths each new stroke when you lift the pen. At 0%, it keeps the stroke as drawn. " +
                    "Higher settings make larger corrections but may make some strokes look wavier."));
            Tip(body, "Number-step restart", "Right-click the canvas while ", MenuName(UiText.NumberSteps),
                new Run(" is active to restart numbering."));
            Tip(body, "Custom-shape management", "Right-click a saved shape in ", MenuName(UiText.Shapes),
                new Run(" to edit or delete it."));
            Tip(body, "Import and export PNG drawings", "Right-click the toolbar icon and choose ", MenuName(CommandIds.Export),
                new Run(" to save an editable PNG without the background. Choose "), MenuName(CommandIds.Import), new Run(" to restore it."));
            Tip(body, "Rotate toolbar", "Right-click the toolbar icon and choose ", MenuName(UiText.HorizontalToolbar),
                new Run(" to arrange the tools in a row, or "), MenuName(UiText.VerticalToolbar), new Run(" to stack them in a column."));
            Tip(body, "Hide toolbar in the tray", "Right-click the toolbar icon and choose ", MenuName(UiText.HideToolbar),
                new Run(". Click the Wordsmith icon in the system tray to bring the toolbar back."));
            tab.Search = AddTipSearch(tab);
        }
        private static Button TipButton(string text)
        {
            var button = Theme.Button(Theme.Label(text, AppFonts.Shortcut, ThemeColors.Mint, true), text, ThemeColors.Active);
            button.Padding = DetailsLayout.TabPadding;
            return button;
        }
        private void ShowReplacements(TabContent tips, Button seeAll)
        {
            double offset = scroll.VerticalOffset;
            var list = new TabContent(true);
            var back = TipButton("Back");
            returnToTips = delegate {
                returnToTips = null;
                pinnedHeader.Child = tips.Header;
                scroll.Content = tips.Body;
                seeAll.Focus();
                scroll.ScrollToVerticalOffset(offset);
            };
            back.Click += delegate { returnToTips(); };
            list.Header.Children.Add(Heading("Automatic replacement", back));
            var groups = MathSymbols.ReplacementGroups().ToArray();
            Action<string> filter = query => {
                list.Body.Children.Clear();
                foreach (var group in groups) {
                    bool category = group.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    var grid = new UniformGrid { Columns = 2, Margin = DetailsLayout.ParagraphMargin };
                    foreach (var entry in group.Items) {
                        if (!category && entry.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                            !entry.Value.Contains(query)) continue;
                        var cell = new DockPanel { Margin = new Thickness(0, 2, 6, 2), Background = ThemeColors.Panel };
                        var result = Theme.Label(entry.Value, 18, ThemeColors.Ink);
                        result.FontFamily = new FontFamily("Cambria Math");
                        result.TextAlignment = TextAlignment.Center;
                        result.Width = 34;
                        result.Margin = new Thickness(0, 3, 0, 3);
                        DockPanel.SetDock(result, Dock.Right);
                        cell.Children.Add(result);
                        var code = Theme.Label(entry.Key, AppFonts.Shortcut, ThemeColors.Mint);
                        code.FontFamily = new FontFamily("Consolas");
                        code.Margin = new Thickness(8, 0, 0, 0);
                        cell.Children.Add(code);
                        grid.Children.Add(cell);
                    }
                    if (grid.Children.Count == 0) continue;
                    list.Body.Children.Add(Heading(group.Title));
                    list.Body.Children.Add(grid);
                }
                if (list.Body.Children.Count == 0) Paragraph(list.Body, "No matching replacements.");
                scroll.ScrollToTop();
            };
            list.Search = AddSearch(list.Header, "ReplacementSearch", "Search replacements", "Clear replacement search", filter);
            pinnedHeader.Child = list.Header;
            scroll.Content = list.Body;
            filter("");
        }
        private void BuildAbout(StackPanel body)
        {
            var mark = new Image { Source = Theme.Logo, Height = DetailsLayout.AboutLogoSize, Width = DetailsLayout.AboutLogoSize,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = DetailsLayout.AboutLogoMargin };
            body.Children.Add(mark); body.Children.Add(Heading(AppInfo.Name));
            Paragraph(body, AppInfo.DisplayVersion);
#if STORE
            body.Children.Add(CreateStoreUpdateControls());
#endif
            Paragraph(body, HelpText.About);
        }
#if STORE
        private StackPanel CreateStoreUpdateControls()
        {
            var controls = new StackPanel { Margin = DetailsLayout.ParagraphMargin };
            var check = AboutButton(UiText.CheckForUpdates);
            var status = Theme.Label(string.Empty, AppFonts.Body, ThemeColors.Muted);
            status.TextWrapping = TextWrapping.Wrap;
            status.Margin = DetailsLayout.DescriptionMargin;
            status.Visibility = Visibility.Collapsed;
            var openStore = AboutButton(UiText.OpenMicrosoftStore);
            openStore.Margin = DetailsLayout.DescriptionMargin;
            openStore.Visibility = Visibility.Collapsed;
            controls.Children.Add(check);
            controls.Children.Add(status);
            controls.Children.Add(openStore);

            check.Click += async delegate {
                check.IsEnabled = false;
                status.Text = UiText.CheckingForUpdates;
                status.Visibility = Visibility.Visible;
                openStore.Visibility = Visibility.Collapsed;
                try {
                    bool? available = await StoreUpdates.CheckAsync(this);
                    status.Text = available == true ? UiText.UpdateAvailable
                        : available == false ? UiText.UpToDate : UiText.UpdateCheckFailed;
                    openStore.Visibility = available == true ? Visibility.Visible : Visibility.Collapsed;
                } finally { check.IsEnabled = true; }
            };
            openStore.Click += async delegate {
                openStore.IsEnabled = check.IsEnabled = false;
                try {
                    status.Text = await StoreUpdates.OpenAsync() ? UiText.UpdateAvailable : UiText.OpenStoreFailed;
                } finally { openStore.IsEnabled = check.IsEnabled = true; }
            };
            return controls;
        }
        private static Button AboutButton(string text)
        {
            var label = Theme.Label(text, AppFonts.Body, ThemeColors.Ink);
            var button = Theme.Button(label, text, ThemeColors.Panel, outlined: true);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.Padding = DetailsLayout.TabPadding;
            return button;
        }
#endif
        private TextBox AddTipSearch(TabContent tab)
        {
            var tips = tab.Body.Children.OfType<StackPanel>().Select(row => {
                var title = (TextBlock)row.Children[0];
                return new { Row = row, Title = title, Name = title.Text };
            }).ToArray();
            var noMatches = Theme.Label(UiText.NoMatchingTips, AppFonts.Body, ThemeColors.Muted);
            noMatches.Visibility = Visibility.Collapsed;
            tab.Body.Children.Add(noMatches);
            return AddSearch(tab.Header, "TipSearch", UiText.SearchTips, UiText.ClearTipSearch, query => {
                bool found = false;
                foreach (var tip in tips) {
                    bool matches = tip.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    tip.Row.Visibility = matches ? Visibility.Visible : Visibility.Collapsed;
                    if (!matches) continue;
                    HighlightSearchMatches(tip.Title, tip.Name, query);
                    found = true;
                }
                noMatches.Visibility = found ? Visibility.Collapsed : Visibility.Visible;
                scroll.ScrollToTop();
            });
        }
        private TextBox AddSearch(StackPanel header, string name, string prompt, string clearName, Action<string> filter)
        {
            var clear = ShortcutIcon(CommandIds.Close, clearName);
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            clear.VerticalAlignment = VerticalAlignment.Center;
            clear.Margin = new Thickness(0, 0, ControlLayout.BorderWidth, 0);
            clear.Visibility = Visibility.Collapsed;
            var padding = DetailsLayout.TabPadding;
            padding.Right += clear.Width;
            var search = new TextBox {
                Name = name, MaxLength = 32, FontSize = AppFonts.Shortcut,
                Background = ThemeColors.Panel, BorderBrush = ThemeColors.Edge, Foreground = ThemeColors.Ink,
                CaretBrush = ThemeColors.Mint, SelectionBrush = ThemeColors.Active,
                BorderThickness = ControlLayout.Border, Padding = padding
            };
            System.Windows.Automation.AutomationProperties.SetName(search, prompt);
            var placeholder = Theme.Label(prompt, AppFonts.Shortcut, ThemeColors.Muted);
            placeholder.IsHitTestVisible = false;
            placeholder.Margin = new Thickness(padding.Left + ControlLayout.BorderWidth, 0, 0, 0);
            var field = new Grid { Margin = DetailsLayout.SearchMargin };
            field.Children.Add(search);
            field.Children.Add(placeholder);
            field.Children.Add(clear);
            header.Children.Add(field);
            clear.Click += delegate {
                search.Focus();
                search.Clear();
            };
            search.TextChanged += delegate {
                bool empty = search.Text.Length == 0;
                placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                filter(search.Text.Trim());
            };
            return search;
        }
        private static ColumnDefinition ShortcutKeyColumn()
        {
            return new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "ShortcutKeys" };
        }
        private void ReserveShortcutWidth(string text)
        {
            if (text.Length == 0 || !shortcutWidthLabels.Add(text)) return;
            // Hidden samples keep their measured width through filtering, editing and reset.
            var label = Theme.Label(text, AppFonts.Shortcut, ThemeColors.Mint);
            label.Margin = DetailsLayout.TabPadding;
            shortcutWidthSamples.Children.Add(label);
        }
        private void RefreshShortcutRows()
        {
            CloseShortcutHint();
            StopRecording();
            shortcutTimer.Stop();
            if (shortcutBindings == null || !shortcutBindings.SequenceEqual(studio.Bindings)) {
                shortcutBindings = (Binding[])studio.Bindings.Clone();
                foreach (var binding in shortcutBindings) ReserveShortcutWidth(binding.Gesture);
            }
            shortcutDisabled.Clear();
            shortcutDisabled.UnionWith(studio.Prefs.DisabledShortcuts);
            shortcutButtons.Clear();
            shortcutRows.Children.Clear();
            string query = shortcutSearch.Text.Trim();
            foreach (var group in studio.Bindings.Take(Shortcuts.All.Length).GroupBy(ShortcutGroup))
                AddShortcutGroup(group, query);
            AddShortcutGroup(studio.Bindings.Skip(Shortcuts.All.Length), query, UiText.CustomShapes);
            if (shortcutButtons.Count == 0)
                shortcutRows.Children.Add(Theme.Label(UiText.NoMatchingShortcuts, AppFonts.Body, ThemeColors.Muted));
            scroll.ScrollToTop();
            RefreshShortcutStatus();
        }
        private static string ShortcutGroup(Binding binding)
        {
            string command = binding.Command;
            if (ToolPresets.DrawingTools.Contains(command)) return CommandIds.Draw;
            if (ToolPresets.Shapes.Contains(command)) return CommandIds.Shape;
            if (ToolPresets.Surfaces.Contains(command)) return CommandIds.Board;
            if (command.StartsWith(CommandIds.Quick, StringComparison.Ordinal)) return CommandIds.Quick;
            switch (command) {
                case CommandIds.Visible: case CommandIds.PointerMode: case CommandIds.Fade: return CommandIds.Visible;
                case CommandIds.EraseWhole: case CommandIds.ErasePartial: return CommandIds.Eraser;
                case CommandIds.Undo: case CommandIds.Redo: case CommandIds.Clear: return CommandIds.Undo;
                default: return command;
            }
        }
        private void AddShortcutGroup(IEnumerable<Binding> bindings, string query, string heading = null)
        {
            var matches = bindings.Where(b => b.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (matches.Length == 0) return;
            if (shortcutRows.Children.Count > 0)
                shortcutRows.Children.Add(new Border { Height = ControlLayout.BorderWidth, Background = ThemeColors.Edge,
                    Margin = DetailsLayout.HeadingMargin, SnapsToDevicePixels = true });
            if (heading != null) {
                var label = Theme.Label(heading, AppFonts.SectionHeading, ThemeColors.Ink, true);
                label.Margin = DetailsLayout.HeadingMargin;
                shortcutRows.Children.Add(label);
            }
            foreach (var binding in matches) ShortcutRow(binding, query);
        }
        private static void HighlightSearchMatches(TextBlock label, string name, string query)
        {
            label.Inlines.Clear();
            if (query.Length == 0) {
                label.Text = name;
                return;
            }

            int start = 0;
            int match = name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            while (match >= 0) {
                if (match > start) label.Inlines.Add(name.Substring(start, match - start));
                label.Inlines.Add(new Run(name.Substring(match, query.Length)) {
                    Background = ThemeColors.Active, Foreground = ThemeColors.Mint
                });
                start = match + query.Length;
                match = name.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
            }
            if (start < name.Length) label.Inlines.Add(name.Substring(start));
        }
        private void ShortcutRow(Binding binding, string query)
        {
            var row = new Grid { Margin = DetailsLayout.ShortcutRowMargin };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(ShortcutKeyColumn());
            var label = Theme.Label(binding.Key == Key.None ? UiText.AssignShortcut : binding.Gesture, AppFonts.Shortcut, ThemeColors.Mint);
            var button = Theme.Button(label, UiText.EditShortcutFor + binding.Name, ThemeColors.Surface);
            shortcutButtons.Add(binding.Command, button);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            ToolTipService.SetShowsToolTipOnKeyboardFocus(button, false);
            ToolTipService.SetInitialShowDelay(button, Timing.TooltipDelayMilliseconds);
            var feedback = Theme.Label("", AppFonts.SettingDescription, ThemeColors.Muted);
            feedback.TextWrapping = TextWrapping.Wrap;
            feedback.Visibility = Visibility.Collapsed;
            button.Padding = DetailsLayout.TabPadding;
            button.Click += delegate {
                StopRecording();
                editingCommand = binding.Command;
                recording = button; editFeedback = feedback;
                button.Focus();
                label.Text = UiText.PressShortcut;
                label.Foreground = ThemeColors.Mint;
                button.ToolTip = null;
                shortcutStatus.Text = studio.Prefs.CustomShapes.Exists(s => s.Command == binding.Command)
                    ? UiText.CancelCustomShortcut : UiText.CancelShortcut;
                studio.SetShortcutEditing(true);
            };
            button.LostKeyboardFocus += delegate { if (recording == button) StopRecording(); };
            var block = ShortcutIcon(IconPaths.Block, UiText.DisableShortcutFor + binding.Name);
            Action updateBlock = delegate {
                bool disabled = studio.Prefs.DisabledShortcuts.Contains(binding.Command);
                string action = (disabled ? UiText.EnableShortcutFor : UiText.DisableShortcutFor) + binding.Name;
                ((ToolTip)block.ToolTip).Content = action;
                System.Windows.Automation.AutomationProperties.SetName(block, action);
                block.Background = disabled ? ThemeColors.Active : Brushes.Transparent;
                button.IsEnabled = !disabled;
            };
            updateBlock();
            block.Click += delegate {
                StopRecording();
                studio.ToggleShortcut(binding.Command);
                updateBlock();
                RefreshShortcutStatus();
            };
            Grid.SetColumn(block, 1); row.Children.Add(block);
            Grid.SetColumn(button, 2); row.Children.Add(button);
            var name = Theme.Label("", AppFonts.ShortcutLabel, ThemeColors.Ink);
            HighlightSearchMatches(name, binding.Name, query);
            row.Children.Add(name);
            shortcutRows.Children.Add(row); shortcutRows.Children.Add(feedback);
        }
        private void RefreshShortcutStatus()
        {
            if (selectedPage != CommandIds.Shortcuts || recording != null || shortcutButtons.Count == 0) return;
            studio.RegisterKeys();
            foreach (var binding in studio.Bindings) {
                Button button;
                if (!shortcutButtons.TryGetValue(binding.Command, out button)) continue;
                if (!button.IsEnabled) {
                    ((TextBlock)button.Content).Foreground = ThemeColors.Muted;
                    button.ToolTip = null;
                    continue;
                }
                string hint = studio.ShortcutError(binding);
                Brush color = hint == null ? ThemeColors.Mint : ThemeColors.ShortcutError;
                var conflict = InternalShortcuts.Find(binding.Key, binding.Modifiers);
                if (hint == null && conflict != null) {
                    hint = string.Format(UiText.InternalShortcutConflict, conflict.Name);
                    color = ThemeColors.ShortcutWarning;
                }
                ((TextBlock)button.Content).Foreground = color;
                if (hint == null) button.ToolTip = null;
                else if (button.ToolTip == null || !Equals(((ToolTip)button.ToolTip).Content, hint))
                    button.ToolTip = Theme.HoverTip(hint);
            }
            if (IsActive) shortcutTimer.Start();
        }
        private void StopRecording()
        {
            if (recording == null) return;
            string hint = studio.ShortcutHint(editingCommand);
            ReserveShortcutWidth(hint);
            ((TextBlock)recording.Content).Text = hint.Length == 0 ? UiText.AssignShortcut : hint;
            editFeedback.Visibility = Visibility.Collapsed; editFeedback = null;
            recording = null; editingCommand = null;
            shortcutStatus.Text = UiText.EditShortcuts;
            studio.SetShortcutEditing(false);
            if (IsActive) RefreshShortcutStatus();
        }
        private void ShortcutKeyDown(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (recording == null) {
                if (key == Key.Escape) {
                    e.Handled = true;
                    if (returnToTips != null) returnToTips();
                    else Close();
                }
                return;
            }
            e.Handled = true;
            if (key == Key.Escape) { StopRecording(); return; }
            if (e.IsRepeat || key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift ||
                key == Key.RightShift || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LWin || key == Key.RWin) return;
            if (key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && studio.Prefs.CustomShapes.Exists(s => s.Command == editingCommand))
                key = Key.None;
            string error = studio.ChangeShortcut(editingCommand, key, Keyboard.Modifiers);
            if (error == null) StopRecording();
            else {
                editFeedback.Text = error;
                editFeedback.Visibility = Visibility.Visible;
                editFeedback.BringIntoView();
            }
        }
        private Button ShortcutIcon(string icon, string name)
        {
            var button = Theme.Button(Theme.Glyph(icon, ThemeColors.Muted, DetailsLayout.ShortcutIconSize), name, Brushes.Transparent);
            button.Width = button.Height = DetailsLayout.ShortcutIconButtonSize;
            var tip = Theme.HoverTip(name);
            tip.Placement = PlacementMode.Mouse;
            tip.PlacementTarget = button;
            button.ToolTip = tip;
            button.MouseEnter += delegate {
                CloseShortcutHint();
                shortcutHintOwner = button;
                shortcutHintDelay.Start();
            };
            button.MouseLeave += delegate {
                if (shortcutHintOwner == button) CloseShortcutHint();
                else tip.IsOpen = false;
            };
            button.PreviewMouseDown += delegate { CloseShortcutHint(); };
            button.ToolTipOpening += delegate(object sender, ToolTipEventArgs e) {
                // Pointer hints have their own timer. WPF still handles keyboard tooltip requests.
                if (button.IsMouseOver || shortcutHintOwner == button) e.Handled = true;
            };
            return button;
        }
        private void ShowShortcutHint()
        {
            shortcutHintDelay.Stop();
            if (shortcutHintOwner == null || !shortcutHintOwner.IsVisible) {
                CloseShortcutHint();
                return;
            }
            ((ToolTip)shortcutHintOwner.ToolTip).IsOpen = true;
            shortcutHintDuration.Interval = TimeSpan.FromMilliseconds(ToolTipService.GetShowDuration(shortcutHintOwner));
            shortcutHintDuration.Start();
        }
        private void CloseShortcutHint()
        {
            shortcutHintDelay.Stop();
            shortcutHintDuration.Stop();
            if (shortcutHintOwner != null) ((ToolTip)shortcutHintOwner.ToolTip).IsOpen = false;
            shortcutHintOwner = null;
        }
        internal void RefreshShapeShortcuts()
        {
            if (selectedPage == CommandIds.Shortcuts) RefreshShortcutRows();
        }
        private static DockPanel Heading(string text, Button action = null)
        {
            var row = new DockPanel { Margin = DetailsLayout.HeadingMargin };
            if (action != null) { DockPanel.SetDock(action, Dock.Right); row.Children.Add(action); }
            row.Children.Add(Theme.Label(text, AppFonts.SectionHeading, ThemeColors.Ink, true));
            return row;
        }
        private static void Paragraph(StackPanel body, string text)
        {
            var p = Theme.Label(text, AppFonts.Body, ThemeColors.Muted); p.TextWrapping = TextWrapping.Wrap; p.LineHeight = AppFonts.BodyLineHeight;
            p.Margin = DetailsLayout.ParagraphMargin; body.Children.Add(p);
        }
        private static StackPanel Tip(StackPanel body, string name, string description, params Inline[] continuation)
        {
            var labels = LabeledDescription(name, description);
            if (continuation.Length != 0) {
                var paragraph = (TextBlock)labels.Children[1];
                paragraph.Inlines.AddRange(continuation);
                System.Windows.Automation.AutomationProperties.SetName(paragraph, description +
                    string.Concat(continuation.Select(inline => inline is KeyCap ? ((KeyCap)inline).Gesture : ((Run)inline).Text)));
            }
            labels.Margin = DetailsLayout.ToggleRowMargin;
            body.Children.Add(labels);
            return labels;
        }
        private static Run MenuName(string text)
        {
            return new Run(text) { FontWeight = FontWeights.Bold };
        }
        private static Run InlineCode(string text)
        {
            return new Run(text) {
                FontFamily = new FontFamily("Consolas"), Foreground = ThemeColors.Mint, Background = ThemeColors.Hover
            };
        }
        private sealed class KeyCap : InlineUIContainer
        {
            internal readonly string Gesture;

            internal KeyCap(string gesture) : base(new Border {
                Background = ThemeColors.Surface, BorderBrush = ThemeColors.Edge, BorderThickness = ControlLayout.Border,
                CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 0, 4, 1), SnapsToDevicePixels = true,
                Child = Theme.Label(gesture, AppFonts.MenuHint, ThemeColors.Ink, true)
            })
            {
                Gesture = gesture;
                BaselineAlignment = BaselineAlignment.Center;
            }
        }
        private static StackPanel LabeledDescription(string name, string description)
        {
            var labels = new StackPanel(); labels.Children.Add(Theme.Label(name, AppFonts.SettingLabel, ThemeColors.Ink, true));
            var desc = Theme.Label(description, AppFonts.SettingDescription, ThemeColors.Muted);
            desc.TextWrapping = TextWrapping.Wrap;
            desc.Margin = DetailsLayout.DescriptionMargin;
            labels.Children.Add(desc);
            return labels;
        }
        private void ScreenshotOutputSetting(StackPanel body)
        {
            var row = new StackPanel { Margin = DetailsLayout.ToggleRowMargin };
            var track = Theme.Box(ThemeColors.Panel, ControlLayout.ButtonRadius + DetailsLayout.SegmentInset, DetailsLayout.SegmentInset);
            track.BorderBrush = ThemeColors.Edge;
            track.BorderThickness = ControlLayout.Border;
            var segments = new Grid { Name = "ScreenshotOutputOptions" };
            segments.ColumnDefinitions.Add(new ColumnDefinition());
            segments.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            segments.ColumnDefinitions.Add(new ColumnDefinition());
            var description = Theme.Label(string.Empty, AppFonts.SettingDescription, ThemeColors.Muted);
            description.TextWrapping = TextWrapping.Wrap;
            description.Margin = DetailsLayout.DescriptionMargin;
            AddScreenshotOutput(segments, description, ScreenshotOutput.Save, UiText.SaveScreenshot, HelpText.SaveCapture);
            AddScreenshotOutput(segments, description, ScreenshotOutput.Both, UiText.SaveAndCopyScreenshot, HelpText.SaveAndCopyCapture);
            AddScreenshotOutput(segments, description, ScreenshotOutput.Copy, UiText.CopyToClipboard, HelpText.CopyCapture);
            segments.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Left && e.Key != Key.Right) return;
                int index = segments.Children.IndexOf(e.OriginalSource as UIElement);
                if (index < 0) return;
                int step = e.Key == Key.Left ? -1 : 1;
                int count = segments.Children.Count;
                var next = (RadioButton)segments.Children[(index + step + count) % count];
                next.Focus();
                next.IsChecked = true;
                e.Handled = true;
            };
            track.Child = segments;
            row.Children.Add(track);
            row.Children.Add(description);
            body.Children.Add(row);
        }
        private void AddScreenshotOutput(Grid segments, TextBlock description, ScreenshotOutput output, string name, string help)
        {
            var option = Theme.Segment(name);
            System.Windows.Automation.AutomationProperties.SetHelpText(option, help);
            option.IsTabStop = studio.Prefs.CaptureOutput == output;
            option.IsChecked = option.IsTabStop;
            if (option.IsTabStop) description.Text = help;
            option.Checked += delegate {
                option.IsTabStop = true;
                description.Text = help;
                studio.Prefs.CaptureOutput = output;
                studio.SavePreferences();
            };
            option.Unchecked += delegate { option.IsTabStop = false; };
            Grid.SetColumn(option, segments.Children.Count);
            segments.Children.Add(option);
        }
        private void Toggle(StackPanel body, string name, string description, bool value, Action<bool> update)
        {
            Toggle(body, name, description, value, v => {
                update(v);
                studio.SavePreferences();
                return Task.FromResult(v);
            });
        }
        private void Toggle(StackPanel body, string name, string description, bool value, Func<bool, Task<bool>> update, Func<Task<bool>> read = null)
        {
            var row = new DockPanel { Margin = DetailsLayout.ToggleRowMargin };
            var thumb = new Border { Width = DetailsLayout.ThumbSize, Height = DetailsLayout.ThumbSize,
                CornerRadius = new CornerRadius(DetailsLayout.ThumbRadius) };
            var track = Theme.Box(ThemeColors.Hover, DetailsLayout.TrackRadius, DetailsLayout.TrackPadding);
            track.Width = DetailsLayout.TrackWidth;
            track.Height = DetailsLayout.TrackHeight;
            track.Child = thumb;
            var button = Theme.Button(track, name, Brushes.Transparent);
            button.Width = DetailsLayout.SwitchWidth;
            button.Height = DetailsLayout.SwitchHeight;
            button.VerticalAlignment = VerticalAlignment.Top;
            button.Margin = DetailsLayout.SwitchMargin;
            var labels = LabeledDescription(name, description);
            var descriptionLabel = (TextBlock)labels.Children[1];
            Action refresh = delegate {
                thumb.Background = value ? ThemeColors.Mint : ThemeColors.Muted;
                thumb.HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                track.Background = value ? ThemeColors.Active : ThemeColors.Hover;
                System.Windows.Automation.AutomationProperties.SetName(button, name + (value ? UiText.OnSuffix : UiText.OffSuffix));
            };
            refresh();
            if (read != null) {
                button.IsEnabled = false;
                RoutedEventHandler initialize = null;
                initialize = async delegate {
                    button.Loaded -= initialize;
                    try {
                        value = await read();
                        refresh();
                        descriptionLabel.Text = description;
                        button.IsEnabled = true;
                    } catch (Exception e) {
                        if (!StartupRegistration.IsAccessError(e)) throw;
                        descriptionLabel.Text = HelpText.StartupUnavailable;
                    }
                };
                button.Loaded += initialize;
            }
            button.Click += async delegate {
                button.IsEnabled = false;
                try {
                    bool requested = !value;
                    value = await update(requested);
                    descriptionLabel.Text = value == requested ? description : HelpText.StartupChangeFailed;
                    refresh();
                } catch (Exception e) {
                    if (read == null || !StartupRegistration.IsAccessError(e)) throw;
                    descriptionLabel.Text = HelpText.StartupChangeFailed;
                } finally { button.IsEnabled = true; }
            };
            DockPanel.SetDock(button, Dock.Right); row.Children.Add(button);
            row.Children.Add(labels); body.Children.Add(row);
        }
        private void ClickShapeSizeSetting(StackPanel body)
        {
            var row = new DockPanel();
            var units = Theme.Label(UiText.PixelSuffix, AppFonts.SettingLabel, ThemeColors.Muted);
            DockPanel.SetDock(units, Dock.Right); row.Children.Add(units);
            var input = new TextBox {
                Name = "ClickShapeSize", Text = studio.Prefs.ClickShapeSize.ToString(),
                Padding = new Thickness(DetailsLayout.ShapeSizeStepperWidth, DetailsLayout.TabPadding.Top,
                    DetailsLayout.ShapeSizeStepperWidth, DetailsLayout.TabPadding.Bottom),
                FontSize = AppFonts.SettingLabel, TextAlignment = TextAlignment.Center,
                Foreground = ThemeColors.Ink, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                CaretBrush = ThemeColors.Ink, SelectionBrush = ThemeColors.Active
            };
            System.Windows.Automation.AutomationProperties.SetName(input, UiText.ClickShapeSize);
            NumericInput.DigitsOnly(input, 3);
            Action apply = delegate {
                int value;
                if (int.TryParse(input.Text, out value) && value != studio.Prefs.ClickShapeSize) {
                    studio.Prefs.ClickShapeSize = value;
                    studio.SavePreferences();
                }
                input.Text = studio.Prefs.ClickShapeSize.ToString();
            };
            input.LostKeyboardFocus += delegate { apply(); };
            Action<int> step = delegate(int direction) {
                apply();
                input.Text = (studio.Prefs.ClickShapeSize + direction).ToString();
                apply();
            };
            input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter) { apply(); input.SelectAll(); e.Handled = true; }
                if (e.Key == Key.Up || e.Key == Key.Down) { step(e.Key == Key.Up ? 1 : -1); e.Handled = true; }
            };
            var arrows = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 1,
                Width = DetailsLayout.ShapeSizeStepperWidth, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (int direction in new[] { 1, -1 }) {
                var arrow = Theme.Button(Theme.Glyph(direction > 0 ? IconPaths.StepUp : IconPaths.StepDown, ThemeColors.Muted, 12),
                    direction > 0 ? "Increase click shape size" : "Decrease click shape size", Brushes.Transparent);
                arrow.Click += delegate { step(direction); };
                arrows.Children.Add(arrow);
            }
            var field = new Grid { Width = DetailsLayout.ShapeSizeFieldWidth };
            field.Children.Add(input); field.Children.Add(arrows);
            var border = Theme.Box(ThemeColors.Panel, ControlLayout.ButtonRadius, 0);
            border.BorderBrush = ThemeColors.Edge; border.BorderThickness = ControlLayout.Border; border.Child = field;
            DockPanel.SetDock(border, Dock.Right); row.Children.Add(border);
            row.Children.Add(Theme.Label(UiText.ClickShapeSize, AppFonts.SettingLabel, ThemeColors.Ink, true));
            body.Children.Add(row);
            Paragraph(body, string.Format(HelpText.ClickShapeSize, InkSettings.MinimumClickShapeSize, InkSettings.MaximumClickShapeSize));
        }
    }
}
