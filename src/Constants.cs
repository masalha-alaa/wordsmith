using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal static class AppFonts
    {
        internal const string FamilyName = "Segoe UI";
        internal static readonly FontFamily Family = new FontFamily(FamilyName);
        internal static readonly FontWeight Regular = FontWeights.Normal;
        internal static readonly FontWeight Emphasis = FontWeights.SemiBold;
        internal static readonly Typeface AnnotationFace = new Typeface(Family, FontStyles.Normal, Regular, FontStretches.Normal);
        internal const ClearTypeHint Smoothing = ClearTypeHint.Enabled;
        internal const TextFormattingMode MenuLabelFormatting = TextFormattingMode.Display;

        // WPF font sizes are in device-independent pixels.
        internal const double MenuLabel = 15;           // Menu option text, such as "Short" or "Medium".
        internal const double CopyNotice = 17;
        internal const double MenuHint = 13;            // Right-hand menu text, such as "5 s", "8 px", or a keyboard shortcut.
        internal const double MenuHeading = 15;         // Title at the top of a menu, such as "Fading ink".
        internal const double TooltipHeading = 15;      // Tool name on the first line of a hover tooltip.
        internal const double TooltipDetail = 14;       // Shortcut or instruction below the tool name in a tooltip.
        internal const double WindowTitle = 18;         // The "Wordsmith" title above the Settings, Shortcuts, and About tabs.
        internal const double Tab = 14;                 // Names of the Settings, Shortcuts, and About tabs.
        internal const double Shortcut = 14;            // Key combination in the Shortcuts tab, such as "Ctrl+Shift+3".
        internal const double ShortcutLabel = 14;       // Action name beside that key combination, such as "Pen".
        internal const double SectionHeading = 18;      // Section titles inside a tab, such as "Toolbar" or "Keyboard shortcuts".
        internal const double Body = 15;                // Paragraph text in Settings, Shortcuts, and About.
        internal const double SettingLabel = 15;        // Name beside a settings switch, such as "Tooltips".
        internal const double SettingDescription = 14;  // Explanatory text beneath a settings switch name.
        internal const double BodyLineHeight = 20;      // Height of each line in a paragraph, in device-independent pixels.

        internal const double AnnotationBase = 16;      // Starting font size for text drawn on screen, before adding the pen-width contribution.
        internal const double AnnotationWidthFactor = 2;// Font-size units added per unit of pen width. A width of 4 adds 8 to the base.
        internal const double AnnotationMaximum = 162;  // Upper limit on the calculated annotation font size.
        internal const double GeometryPixelsPerDip = 1; // Pixels per device-independent pixel used to build annotation text outlines (1 = 96 DPI).
    }

    internal static class ShapeSettings
    {
        internal const int Capacity = 5;
        internal const int NameLength = 18;
        internal const int LegacyNameLength = 28;
        internal const int MaxStrokes = 64;
        internal const int MaxPoints = 8192;
        internal const double PadSize = 360;
        internal const double SnapDistance = 16;
        internal const int AngleStepDegrees = 15;
        internal const int EllipseSegments = 96;
        internal const double MoveHitRadius = 4;
        internal const double StrokeWidth = 3;
        internal static readonly Tool[] EditorTools = { Tool.Line, Tool.Arrow, Tool.Pen, Tool.Rectangle, Tool.Ellipse, Tool.Triangle };
    }

    internal static class ColorPickerLayout
    {
        internal const double Width = 280;
        internal static readonly Thickness ActionPadding = new Thickness(14, 7, 14, 7);
    }

    internal static class ThemeColors
    {
        internal static readonly Brush ShortcutError = Theme.Brush("#FF9090");
        internal static readonly Brush ShortcutWarning = Theme.Brush("#FFD76B");
        internal static readonly Brush Surface = Theme.Brush("#191F25");
        internal static readonly Brush Panel = Theme.Brush("#20282F");
        internal static readonly Brush Edge = Theme.Brush("#38454D");
        internal static readonly Brush Hover = Theme.Brush("#303D44");
        internal static readonly Brush Active = Theme.Brush("#23483F");
        internal static readonly Brush Mint = Theme.Brush("#79F2C1");
        internal static readonly Brush Ink = Theme.Brush("#E8F1F0");
        internal static readonly Brush Muted = Theme.Brush("#A5B5B9");
        internal static readonly Brush SwatchOutline = Theme.Brush("#789095");
        internal static readonly Brush Blackboard = Theme.Brush("#121619");
        internal static readonly Brush InputSurface = Theme.Brush("#01000000");
        internal static readonly Brush SelectionFill = Theme.Brush("#2279F2C1");
        internal static readonly Brush SpotlightFill = Theme.Brush("#55FFE174");
        internal static readonly Brush SpotlightOutline = Theme.Brush("#BCFFE174");
        internal static readonly Brush PointerOutline = Theme.Brush("#AA172128");
        internal static readonly Brush Whiteboard = Brushes.White;
        internal static readonly Brush PointerInner = Brushes.White;
    }

    internal static class InkColors
    {
        internal const string Cyan = "#0CBBE4";
        internal const string Yellow = "#FFF000";
        internal const string Magenta = "#EC008C";
        internal const string Gray = "#BAC3C5";
        internal const string Black = "#000000";
    }

    internal static class ToolPresets
    {
        internal static readonly int[] Widths = { 2, 4, 8, 14, 22 };
        internal static readonly string[] SizeNames = { "Fine", "Small", "Medium", "Large", "Very large" };
        internal static readonly double[] Lifetimes = { 2, 5, 10, 20 };
        internal static readonly string[] FadeNames = { "Short", "Medium", "Long", "Very long" };
        internal static readonly string[] Quick = { InkColors.Cyan, InkColors.Yellow, InkColors.Magenta, InkColors.Gray };
        internal static readonly string[] Palette = { "#29BF69", "#39F334", "#286A9D", InkColors.Cyan,
            "#B61018", "#DE4441", "#8B005C", InkColors.Magenta, "#E8BD11", InkColors.Yellow, "#BA5007", "#E28223",
            "#FFFFFF", "#585D62", InkColors.Gray, InkColors.Black };
        internal static readonly string[] DrawingRows = new[] { CommandIds.Pointer, CommandIds.Fade, CommandIds.Draw, CommandIds.Shape, CommandIds.Eraser, CommandIds.Size };
        internal static readonly string[] ActionRows = new[] { CommandIds.Undo, CommandIds.Redo, CommandIds.Clear, CommandIds.Board, CommandIds.Camera, CommandIds.Menu };
        internal static readonly string[] PointerModes = new[] { CommandIds.Cursor, CommandIds.Spotlight, CommandIds.Select };
        internal static readonly string[] DrawingTools = new[] { CommandIds.Pen, CommandIds.SmoothPen, CommandIds.Marker, CommandIds.Text, CommandIds.NumberSteps };
        internal static readonly string[] Shapes = new[] { CommandIds.Line, CommandIds.Arrow, CommandIds.Rectangle, CommandIds.Ellipse, CommandIds.Triangle };
        internal static readonly string[] Surfaces = new[] { CommandIds.Desktop, CommandIds.White, CommandIds.Black };
        internal static readonly string[] MenuItems = new[] { CommandIds.Settings, CommandIds.Shortcuts, CommandIds.Tips, CommandIds.About, CommandIds.Close };
        internal static readonly string[] DetailsTabs = new[] { CommandIds.Settings, CommandIds.Shortcuts, CommandIds.Tips, CommandIds.About };
    }

    internal static class Defaults
    {
        internal const int PenWidth = 4;
        internal const int SmoothPenStrength = 65;
        internal const int ClickShapeSize = 32;
        internal const int FadeIndex = 1;
        internal const bool FadeEnabled = false;
        internal const bool ShortcutsEnabled = true;
        internal const bool TooltipsEnabled = true;
        internal const bool CopyCapture = false;
        internal const bool SaveCapture = true;
        internal const string InkColor = InkColors.Cyan;
        internal const Tool PointerTool = Tool.Cursor;
        internal const Board Surface = Board.Desktop;
        internal const bool Visible = true;
        internal const Tool DrawTool = Tool.Pen;
        internal const Tool ShapeTool = Tool.Line;
        internal const Board BoardTool = Board.White;
    }

    internal static class InkSettings
    {
        internal const double FadeSeconds = 1;
        internal const double MinimumArrowLength = .1;
        internal const int MinimumClickShapeSize = 4;
        internal const int MaximumClickShapeSize = 512;
        internal const double ArrowHeadLengthFraction = .55;
        internal const double MinimumArrowHeadLength = 12;
        internal const double ArrowHeadWidthFactor = 3.2;
        internal const double ArrowWingFactor = .54;
        internal const double HighlighterOpacity = .38;
        internal const int UndoLimit = 100;
        internal const int MinimumWidth = 1;
        internal const int MaximumWidth = 64;
        internal const double MinimumEraserRadius = 8;
        internal const double MinimumMarkerWidth = 10;
        internal const double MarkerWidthFactor = 3;
        internal const double MinimumMoveSquared = .20;
        internal const int MaximumSmoothPenStrength = 100;
        internal const int SmoothPenStrengthStep = 5;
        internal const double SmoothPenMaxShift = 2;
        internal const double SmoothPenCornerDistance = 1.5;
        internal const double SmoothPenCornerAngle = 60;
        internal const double SpotlightBorder = 1.5;
        internal const double SpotlightRadius = 24;
        internal const double SelectionHitRadius = 6;
        internal const double SelectionPadding = 7;
        internal static readonly Vector DuplicateOffset = new Vector(8, 8);
        internal const double MinimumPointerRadius = 1;
        internal const double PointerOuterStroke = 2.5;
        internal const double PointerInnerStroke = 1;

        internal static int SnapSmoothPenStrength(double value)
        {
            double strength = Math.Max(0, Math.Min(MaximumSmoothPenStrength, value));
            return (int)Math.Round(strength / SmoothPenStrengthStep, MidpointRounding.AwayFromZero) * SmoothPenStrengthStep;
        }
    }

    internal static class Timing
    {
        internal static readonly TimeSpan ShortcutStatusInterval = TimeSpan.FromSeconds(2);
        internal static readonly TimeSpan CollapseDuration = TimeSpan.FromMilliseconds(180);
        internal static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(100);
        internal static readonly TimeSpan DismissDelay = TimeSpan.FromMilliseconds(350);
        internal const int TooltipDelayMilliseconds = 600;
        internal static readonly TimeSpan AnimationInterval = TimeSpan.FromMilliseconds(30);
        internal const double ColorPreviewInterval = 1.0 / 30;
        internal const double ColorPreviewSlowFrame = .04;
        internal const int CaptureDelayMilliseconds = 90;
        internal static readonly TimeSpan CopyNoticeHold = TimeSpan.FromSeconds(2.5);
        internal static readonly TimeSpan CopyNoticeFade = TimeSpan.FromMilliseconds(200);
    }

    internal static class ToolbarLayout
    {
        internal const double ThicknessLimit = 50;
        internal const double LogoSize = 32;
        internal const double GripRadius = 5;
        internal const double GripHeight = 44;
        internal const int QuickColorColumns = 2;
        internal const double QuickColorWidth = 38;
        internal const double QuickColorHeight = 36;
        internal static readonly Thickness QuickColorMargin = new Thickness(0, 1, 0, 4);
        internal const double QuickDotSize = 13;
        internal const double CornerRadius = 12;
        internal const double Padding = 4;
        internal const double DotOutlineWidth = .7;
        internal const double MinimumViewLength = 150;
        internal const double ScreenMargin = 12;
        internal const double DefaultRightMargin = 18;
        internal const double GripAnchorY = 18;
        internal static readonly Thickness DividerMargin = new Thickness(7, 4, 7, 4);
        internal static readonly Thickness TooltipPadding = new Thickness(9, 5, 9, 5);
        internal const double ButtonWidth = 40;
        internal const double SwatchButtonHeight = 27;
        internal const double ButtonHeight = 33;
        internal const double MinimumPenCircle = 16;
        internal const double MaximumPenCircle = 30;
        internal static readonly Thickness ButtonMargin = new Thickness(0, .5, 0, .5);
        internal const double SwatchRadius = 4;
        internal const double SwatchWidth = 29;
        internal const double SwatchHeight = 15;
        internal const double IconSize = 19;
        internal const double GroupDotSize = 2.5;
        internal static readonly Thickness GroupDotMargin = new Thickness(0, 0, 4, 4);
        internal static readonly Thickness FlyoutHeadingMargin = new Thickness(7, 3, 7, 6);
        internal const int PaletteColumns = 4;
        internal const double PaletteDotSize = 24;
        internal const double PaletteButtonWidth = 37;
        internal const double PaletteButtonHeight = 34;
        internal const double PalettePinSize = 14;
        internal const double PalettePinGlyphSize = 9;
        internal const double FlyoutRadius = 9;
        internal const double FlyoutPadding = 5;
        internal const double FlyoutGap = 0;
        internal const double FlyoutOffset = 3;
        internal const double DialogGap = 8;
        internal static readonly Thickness OptionMargin = new Thickness(6, 0, 7, 0);
        internal const double CheckIconSize = 13;
        internal static readonly Thickness CheckMargin = new Thickness(0, 0, 7, 0);
        internal static readonly Thickness OptionIconMargin = new Thickness(0, 0, 7, 0);
        internal static readonly Thickness OptionLabelMargin = new Thickness(0, 0, 9, 0);
        internal const double OptionHeight = 32;
        internal const double MinimumOptionWidth = 178;
    }

    internal static class DetailsLayout
    {
        internal const double Width = 410;
        internal const double Height = 482;
        internal const double ScrollBarWidth = 12;
        internal static readonly Thickness BodyMargin = new Thickness(19, 17, 19, 18);
        internal static readonly Thickness PinnedHeaderMargin = new Thickness(BodyMargin.Left, BodyMargin.Top, BodyMargin.Right + ScrollBarWidth, 0);
        internal static readonly Thickness PinnedListMargin = new Thickness(BodyMargin.Left, 0, BodyMargin.Right, BodyMargin.Bottom);
        internal const double CornerRadius = 12;
        internal const double TitleBarHeight = 54;
        internal static readonly Thickness TitleBarMargin = new Thickness(14, 0, 9, 0);
        internal const double ShortcutIconSize = 16;
        internal const double ShortcutIconButtonSize = 27;
        internal const double CloseIconSize = 16;
        internal const double CloseButtonSize = 32;
        internal const double LogoSize = 28;
        internal static readonly Thickness LogoMargin = new Thickness(0, 0, 9, 0);
        internal static readonly Thickness TabStripMargin = new Thickness(13, 0, 13, 10);
        internal static readonly Thickness TabPadding = new Thickness(10, 5, 10, 6);
        internal static readonly Thickness TabMargin = new Thickness(0, 0, 3, 0);
        internal static readonly Thickness ShortcutRowMargin = new Thickness(0, 3, 0, 3);
        internal static readonly Thickness SearchMargin = new Thickness(0, 8, 0, 8);
        internal const double AboutLogoSize = 70;
        internal static readonly Thickness AboutLogoMargin = new Thickness(0, 4, 0, 10);
        internal static readonly Thickness HeadingMargin = new Thickness(0, 4, 0, 8);
        internal static readonly Thickness ParagraphMargin = new Thickness(0, 0, 0, 13);
        internal static readonly Thickness ToggleRowMargin = new Thickness(0, 2, 0, 12);
        internal const double SegmentHeight = 32;
        internal const double SegmentInset = 2;
        internal const double ThumbSize = 13;
        internal const double ThumbRadius = 7;
        internal const double TrackRadius = 9;
        internal const double TrackPadding = 2;
        internal const double TrackWidth = 33;
        internal const double TrackHeight = 17;
        internal const double SwitchWidth = 43;
        internal const double ShapeSizeFieldWidth = 90;
        internal const double ShapeSizeStepperWidth = 22;
        internal const double SwitchHeight = 32;
        internal static readonly Thickness SwitchMargin = new Thickness(8, 0, 0, 0);
        internal static readonly Thickness DescriptionMargin = new Thickness(0, 3, 0, 0);
    }

    internal static class EditorLayout
    {
        internal const double MinimumWidth = 90;
        internal const double MinimumHeight = 30;
        internal const double Padding = 2;
        internal const double MinimumAvailableWidth = 100;
        internal const double MinimumAvailableHeight = 50;
        internal const double TextInset = Padding + ControlLayout.BorderWidth;
    }

    internal static class ControlLayout
    {
        internal const double GlyphViewSize = 24;
        internal const double GlyphStroke = 1.65;
        internal const double ButtonRadius = 6;
        internal const double BorderWidth = 1;
        internal static readonly Thickness Border = new Thickness(BorderWidth);
        internal const string ButtonFrame = "Frame";
        internal const double CheckBoxSize = 15;
        internal const double CheckBoxRadius = 3;
        internal const double CheckBoxGlyphSize = 9;
        internal static readonly Thickness CheckBoxLabelMargin = new Thickness(5, 0, 0, 0);
        internal const string CheckBoxIndicator = "Indicator";
        internal const string CheckBoxMark = "CheckMark";
    }

    internal static class AppInfo
    {
        internal const string ReleaseVersion = "1.1.9";
        internal const string Name = "Wordsmith";
        internal const string Description = "Windows desktop annotation toolbar";
        internal const string Version = ReleaseVersion + ".0";
        internal const string IconResource = "Wordsmith.ico";
        internal const string PreferencesFile = "preferences.xml";
        internal const string TempFileSuffix = ".tmp";
        internal const string OverlayTitle = Name + " ink";
        internal const string MutexName = @"Local\Wordsmith.DesktopInk.1";
        internal const string DisplayVersion = "Version " + ReleaseVersion;
    }

    internal static class CaptureSettings
    {
        internal const string DrawingCopied = "Drawing copied";
        internal const string ClipboardBusy = "The clipboard is busy. Try taking the screenshot again.";
        internal const string ClipboardBusyWithSave = "The clipboard is busy. You can still save the PNG.";
        internal const string ClipboardPngFormat = "PNG";
        internal const string SaveTitle = "Save annotated screenshot";
        internal const string ImportTitle = "Import drawing";
        internal const string ExportTitle = "Export drawing";
        internal const string NotEditable = "Only editable PNGs saved with Wordsmith's Export command can be restored.";
        internal const string InvalidDrawing = "This file could not be read as an editable Wordsmith PNG. It may be damaged or from a newer version.";
        internal const string EmptyDrawing = "Draw something before exporting.";
        internal const string FileFilter = "PNG image (*.png)|*.png";
        internal const string Extension = ".png";
        internal const string TimestampFormat = "yyyy-MM-dd HH-mm-ss";
        internal const string NamePrefix = AppInfo.Name + " ";
        internal const string ErrorTitle = AppInfo.Name + " screenshot";
        internal const string SelectAreaHint = "Drag to select an area. Press Esc to cancel.";
    }

    internal static class CommandIds
    {
        internal const string Visible = "Visible";
        internal const string Import = "Import";
        internal const string Export = "Export";
        internal const string Pointer = "Pointer";
        internal const string PointerMode = "PointerMode";
        internal const string Cursor = "Cursor";
        internal const string Spotlight = "Spotlight";
        internal const string Select = "Select";
        internal const string SelectAll = "SelectAll";
        internal const string Draw = "Draw";
        internal const string Pen = "Pen";
        internal const string SmoothPen = "SmoothPen";
        internal const string Marker = "Marker";
        internal const string Text = "Text";
        internal const string NumberSteps = "NumberSteps";
        internal const string Shape = "Shape";
        internal const string CreateShape = "Create custom shape";
        internal const string Line = "Line";
        internal const string Ellipse = "Ellipse";
        internal const string Rectangle = "Rectangle";
        internal const string Triangle = "Triangle";
        internal const string Arrow = "Arrow";
        internal const string Eraser = "Eraser";
        internal const string EraseWhole = "EraseWhole";
        internal const string ErasePartial = "ErasePartial";
        internal const string Size = "Size";
        internal const string Undo = "Undo";
        internal const string Redo = "Redo";
        internal const string Delete = "Delete";
        internal const string Clear = "Clear";
        internal const string Board = "Board";
        internal const string Desktop = "Desktop";
        internal const string White = "White";
        internal const string Black = "Black";
        internal const string Camera = "Camera";
        internal const string CameraAll = "CameraAll";
        internal const string CameraMonitor = "CameraMonitor";
        internal const string CameraArea = "CameraArea";
        internal const string Menu = "Menu";
        internal const string Palette = "Palette";
        internal const string Fade = "Fade";
        internal const string FadeOff = "FadeOff";
        internal const string Quick = "Quick";
        internal const string Shortcuts = "Shortcuts";
        internal const string Settings = "Settings";
        internal const string Tips = "Tips";
        internal const string About = "About";
        internal const string Close = "Close";
    }

    internal static class Shortcuts
    {
        internal static readonly Binding[] All = {
            new Binding(CommandIds.Visible, UiText.ShowHideInk, Key.D1),
            new Binding(CommandIds.PointerMode, UiText.CursorModes, Key.D2),
            new Binding(CommandIds.Pen, CommandIds.Pen, Key.D3),
            new Binding(CommandIds.SmoothPen, UiText.SmoothPen, Key.D9),
            new Binding(CommandIds.Marker, UiText.Highlighter, Key.D4),
            new Binding(CommandIds.EraseWhole, "Erase whole mark", Key.D5),
            new Binding(CommandIds.ErasePartial, UiText.PartialErase, Key.D6),
            new Binding(CommandIds.Undo, CommandIds.Undo, Key.D7),
            new Binding(CommandIds.Redo, CommandIds.Redo, Key.D8),
            new Binding(CommandIds.Clear, UiText.ClearScreen, Key.C),
            new Binding(CommandIds.Fade, UiText.FadingInk, Key.F),
            new Binding(CommandIds.Text, CommandIds.Text, Key.X),
            new Binding(CommandIds.NumberSteps, UiText.NumberSteps, Key.N),
            new Binding(CommandIds.Line, CommandIds.Line, Key.L),
            new Binding(CommandIds.Ellipse, CommandIds.Ellipse, Key.E),
            new Binding(CommandIds.Rectangle, CommandIds.Rectangle, Key.R),
            new Binding(CommandIds.Triangle, CommandIds.Triangle, Key.T),
            new Binding(CommandIds.Arrow, CommandIds.Arrow, Key.A),
            new Binding(CommandIds.White, UiText.Whiteboard, Key.W),
            new Binding(CommandIds.Black, UiText.Blackboard, Key.B),
            new Binding(CommandIds.Camera, UiText.TakeScreenshot, Key.Snapshot),
            new Binding(CommandIds.Quick + "0", UiText.QuickColorPrefix + "1", Key.D1, true),
            new Binding(CommandIds.Quick + "1", UiText.QuickColorPrefix + "2", Key.D2, true),
            new Binding(CommandIds.Quick + "2", UiText.QuickColorPrefix + "3", Key.D3, true),
            new Binding(CommandIds.Quick + "3", UiText.QuickColorPrefix + "4", Key.D4, true)
        };
    }

    internal static class InternalShortcuts
    {
        internal static readonly Binding Undo = new Binding(CommandIds.Undo, "undoing drawing edits", Key.Z, ModifierKeys.Control);
        internal static readonly Binding Redo = new Binding(CommandIds.Redo, "redoing drawing edits", Key.Y, ModifierKeys.Control);
        internal static readonly Binding RedoAlternate = new Binding(CommandIds.Redo, Redo.Name, Key.Z, ModifierKeys.Control | ModifierKeys.Shift);
        internal static readonly Binding SelectAll = new Binding(CommandIds.SelectAll, "selecting all drawings", Key.A, ModifierKeys.Control);
        internal static readonly Binding DeleteSelection = new Binding(CommandIds.Delete, "deleting selected drawings", Key.Delete, ModifierKeys.None);
        internal static readonly Binding DeleteTemporarySelection = new Binding(CommandIds.Delete, DeleteSelection.Name, Key.Delete, ModifierKeys.Control);

        private static readonly Binding[] All = {
            Undo,
            Redo,
            RedoAlternate,
            SelectAll,
            DeleteSelection,
            DeleteTemporarySelection
        };

        internal static Binding Find(Key key, ModifierKeys modifiers)
        {
            return Array.Find(All, binding => binding.Matches(key, modifiers));
        }
    }

    internal static class ShortcutText
    {
        internal const string Alt = "Alt";
        internal const string Control = "Ctrl";
        internal const string Shift = "Shift";
        internal const string Windows = "Win";
        internal const string PrintScreen = "PrtSc";
    }

    internal static class UiText
    {
        internal const string PixelSuffix = " px";
        internal const string SecondsSuffix = " s";
        internal const string Off = "Off";
        internal const string DragToolbar = "Drag to move the toolbar";
        internal const string HorizontalToolbar = "Horizontal toolbar";
        internal const string VerticalToolbar = "Vertical toolbar";
        internal const string HideToolbar = "Hide toolbar";
        internal const string QuickColorPrefix = "Quick color ";
        internal const string CloseWindow = "Close window";
#if STORE
        internal const string CheckForUpdates = "Check for updates";
        internal const string CheckingForUpdates = "Checking\u2026";
        internal const string UpToDate = "You\u2019re up to date.";
        internal const string UpdateAvailable = "An update is available.";
        internal const string UpdateCheckFailed = "Couldn\u2019t check for updates. Try again.";
        internal const string OpenMicrosoftStore = "Open Microsoft Store";
        internal const string OpenStoreFailed = "Couldn\u2019t open Microsoft Store. Try again.";
#endif
        internal const string InkVisibility = "Ink visibility";
        internal const string HighlightedCursor = "Highlighted cursor";
        internal const string DrawingTools = "Drawing tools";
        internal const string SmoothPen = "Smooth Pen";
        internal const string Smoothness = "Smoothness";
        internal const string NumberSteps = "Number steps";
        internal const string NextNumber = "Next number";
        internal const string RestartSteps = "Restart at {0}";
        internal const string RestartNumberStepsAtZero = "Restart Number steps at 0";
        internal const string SnapShapeAttachments = "Attach shapes";
        internal const string Shapes = "Shapes";
        internal const string Highlighter = "Highlighter";
        internal const string FadingInk = "Fading ink";
        internal const string PenSize = "Pen size";
        internal const string WholeMark = "Whole mark";
        internal const string PartialErase = "Partial erase";
        internal const string DrawingSurface = "Drawing surface";
        internal const string Whiteboard = "Whiteboard";
        internal const string Blackboard = "Blackboard";
        internal const string ClearScreen = "Clear screen";
        internal const string TakeScreenshot = "Take screenshot";
        internal const string IncludeBackground = "Include background";
        internal const string AllMonitors = "All monitors";
        internal const string CurrentMonitor = "Current monitor";
        internal const string SelectArea = "Select an area";
        internal const string CloseToolbar = "Exit";
        internal const string CustomColor = "Custom color\u2026";
        internal const string CustomColorSwatch = "Custom color swatch";
        internal const string ApplyQuickColors = "Apply quick colors";
        internal const string InkColors = "Ink colors";
        internal const string ShowHideInk = "Show / hide ink";
        internal const string CursorModes = "Cycle pointer modes";
        internal const string Toolbar = "Toolbar";
        internal const string LaunchOnStartup = "Launch on Windows startup";
        internal const string Tooltips = "Tooltips";
        internal const string GlobalShortcuts = "Global shortcuts";
        internal const string Screenshots = "Screenshots";
        internal const string SaveScreenshot = "Save screenshot";
        internal const string SaveAndCopyScreenshot = "Both";
        internal const string CopyToClipboard = "Copy to clipboard";
        internal const string Ink = "Ink";
        internal const string ClickShapeSize = "Click shape size";
        internal const string EditShortcuts = "Select a shortcut to change it.";
        internal const string CancelShortcut = "Press a new shortcut, or Esc to cancel.";
        internal const string CancelCustomShortcut = "Press keys. Delete unassigns. Esc cancels.";
        internal const string AssignShortcut = "Assign";
        internal const string PressShortcut = "Press keys…";
        internal const string InvalidShortcut = "Include Ctrl, Alt, Shift, or Win, or use a function key.";
        internal const string ReservedShortcut = "Shortcut already registered by Windows or another app.";
        internal const string UnavailableShortcut = "Windows could not register this global shortcut.";
        internal const string InternalShortcutConflict = "Shortcut takes priority over Wordsmith’s built-in shortcut for {0}.";
        internal const string AssignedShortcut = "Already assigned to {0}.";
        internal const string DisableShortcutFor = "Disable shortcut for ";
        internal const string EnableShortcutFor = "Enable shortcut for ";
        internal const string ResetShortcuts = "Restore default shortcuts";
        internal const string EditShortcutFor = "Edit shortcut for ";
        internal const string KeyboardShortcuts = "Keyboard shortcuts";
        internal const string SearchShortcuts = "Search shortcuts";
        internal const string ClearShortcutSearch = "Clear shortcut search";
        internal const string NoMatchingShortcuts = "No matching shortcuts.";
        internal const string SearchTips = "Search tips";
        internal const string ClearTipSearch = "Clear tip search";
        internal const string NoMatchingTips = "No matching tips.";
        internal const string CustomShapes = "Custom shapes";
        internal const string OnSuffix = " on";
        internal const string OffSuffix = " off";

        internal static readonly Dictionary<string, string> ToolTitles = new Dictionary<string, string> {
            { CommandIds.Visible, UiText.InkVisibility },
            { CommandIds.Pointer, CommandIds.Pointer },
            { CommandIds.Spotlight, UiText.HighlightedCursor },
            { CommandIds.Select, "Select shapes" },
            { CommandIds.Draw, UiText.DrawingTools },
            { CommandIds.Shape, UiText.Shapes },
            { CommandIds.SmoothPen, UiText.SmoothPen },
            { CommandIds.Marker, UiText.Highlighter },
            { CommandIds.NumberSteps, UiText.NumberSteps },
            { CommandIds.Fade, UiText.FadingInk },
            { CommandIds.Size, UiText.PenSize },
            { CommandIds.Board, UiText.DrawingSurface },
            { CommandIds.White, UiText.Whiteboard },
            { CommandIds.Black, UiText.Blackboard },
            { CommandIds.Clear, UiText.ClearScreen },
            { CommandIds.Camera, UiText.TakeScreenshot },
            { CommandIds.Menu, AppInfo.Name },
            { CommandIds.Close, UiText.CloseToolbar },
            { CommandIds.Palette, UiText.InkColors }
        };
    }

    internal static class HelpText
    {
        internal const string LaunchOnStartup = "Open Wordsmith when you sign in to Windows.";
        internal const string StartupUnavailable = "Windows could not read the startup setting.";
        internal const string StartupChangeFailed = "Windows could not change this setting. Check Apps → Startup in Windows Settings.";
        internal const string Tooltips = "Show tool names and shortcuts on hover.";
        internal const string GlobalShortcuts = "Use Wordsmith shortcuts in any app. When ink is hidden, only the show/hide shortcut stays active.";
        internal const string SaveCapture = "Opens the PNG save dialog.";
        internal const string SaveAndCopyCapture = "Copies to the clipboard and opens the save dialog.";
        internal const string CopyCapture = "Copies the screenshot to the clipboard.";
        internal const string RestartNumberStepsAtZero = "Start Number steps at 0 when Wordsmith opens, when you click Restart, or when you right-click the canvas with Number steps active. Turn this off to start at 1.";
        internal const string SnapShapeAttachments = "Attach line and arrow ends to other shapes by snapping them to a shape’s anchor points. The shapes stay connected when you move either one.";
        internal const string ClickShapeSize = "Size of a shape placed with one click ({0} to {1} px).";
        internal const string About = "A desktop annotation tool for Windows. Draw over the screen, mark up a presentation, or sketch on a whiteboard or blackboard.";
    }

    internal static class WindowsApi
    {
        internal const int WheelDelta = 120;
        internal const int PassThroughStyles = 0x20 | 0x08000000; // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE
        internal const int ExtendedStyleIndex = -20;
        internal const uint HotkeyNoRepeat = 0x4000u;
        internal const int HotkeyAlreadyRegistered = 1409;
        internal const int HotkeyMessage = 0x0312;
        internal const int MouseWheelMessage = 0x020A;
        internal const int HighWordShift = 16;
        internal const double DipsPerInch = 96;
        internal const string User32 = "user32.dll";
        internal const string Shcore = "shcore.dll";
        internal const uint NearestMonitor = 2;
        internal const int EffectiveMonitorDpi = 0;
        internal const uint KeepWindowSize = 1, KeepWindowOrder = 4, KeepWindowFocus = 16;
        internal const string DwmApi = "dwmapi.dll";
    }

    internal static class IconPaths
    {
        internal const string Check = "Check";
        internal const string Hidden = "Hidden";
        internal const string Block = "Block";
        internal const string Reset = "Reset";
        internal const string StepUp = "StepUp", StepDown = "StepDown";

        // All rail glyphs share a 24-unit coordinate system and round stroke terminals.
        internal static readonly Dictionary<string,string> ByName = new Dictionary<string,string> {
            {CommandIds.Visible,"M2,12 Q6,5 12,5 Q18,5 22,12 Q18,19 12,19 Q6,19 2,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12"},
            {IconPaths.Block,"M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 Z M5.6,5.6 L18.4,18.4"},
            {IconPaths.Reset,"M3,5 V11 H9 M3.4,10 A8.6,8.6 0 1 1 5.1,18"},
            {IconPaths.StepUp,"M5,15 L12,8 L19,15"}, {IconPaths.StepDown,"M5,9 L12,16 L19,9"},
            {IconPaths.Hidden,"M3,3 L21,21 M5,8 Q3,10 2,12 Q7,19 12,19 Q15,19 17,17 M8,6 Q16,2 22,12 L20,15"},
            {CommandIds.Select,"M3,8 V3 H8 M12,3 H17 M21,3 V8 M3,12 V17 M3,21 H8 M11,10 L21,15 L17,16 L16,21 Z"},
            {CommandIds.Cursor,"M5,3 L20,13 L13,14 L10,21 Z"},
            {CommandIds.Spotlight,"M3,12 A9,9 0 1 1 16,20 M8,9 L21,15 L15,16 L13,22 Z"},
            {CommandIds.Fade,"M17,4 L19,2 M9,2 L15,2 M12,4 A8.5,8.5 0 1 1 5,17 M4,14 L3.5,12 M4,9 L5,7 M8,5 L8.8,4.5 M12,8 L12,12 L15,10"},
            {CommandIds.Pen,"M4,20 L5.5,14.5 L16,4 Q17.5,2.5 19,4 L20,5 Q21.5,6.5 20,8 L9.5,18.5 Z M14,6 L18,10 M5.5,14.5 L9.5,18.5"},
            {CommandIds.SmoothPen,"M5,15 L6.5,11 L15,2.5 Q16.5,1 18,2.5 L20,4.5 Q21.5,6 20,7.5 L11.5,16 L7.5,17 Z M6.5,11 L11.5,16 M13.5,4 L18.5,9 M3,22 C5.5,22 5.5,19 8,19 C10.5,19 11.5,22 14,22 C16.5,22 17,19 20,19"},
            {CommandIds.Marker,"M4,20 L5,15 L9,11 L8,10 L15,3 L21,9 L14,16 L13,15 L9,19 Z M9,11 L13,15 M3,22 L12,22"},
            {CommandIds.Text,"M3,6 L3,4 L21,4 L21,6 M12,4 L12,20 M8,20 L16,20"},
            {CommandIds.NumberSteps,"M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 Z M9.5,9 L12,7.5 V16.5 M9.5,16.5 H14.5"},
            {CommandIds.Line,"M4,20 L20,4"},
            {CommandIds.Ellipse,"M21,12 A9,7.5 0 1 1 3,12 A9,7.5 0 1 1 21,12"},
            {CommandIds.Rectangle,"M3,5 L21,5 L21,19 L3,19 Z"},
            {CommandIds.Triangle,"M12,4 L21,20 L3,20 Z"},
            {CommandIds.Arrow,"M4,20 L20,4 M11,4 L20,4 L20,13"},
            {CommandIds.Eraser,"M3,14 L13,4 Q14,3 15,4 L21,10 L11,20 L8,20 Z M8,9 L16,17 M10,20 L21,20"},
            {CommandIds.Redo,"M15,5 L21,11 L15,16 M20,11 L10,11 Q3,11 3,19"},
            {CommandIds.Undo,"M9,5 L3,11 L9,16 M4,11 L14,11 Q21,11 21,19"},
            {CommandIds.Clear,"M4,6 L20,6 M9,6 L9,3 L15,3 L15,6 M6,7 L7,21 L17,21 L18,7 M10,10 L10.5,17 M14,10 L13.5,17"},
            {CommandIds.Board,"M3,4 L21,4 L21,16 L3,16 Z M9,17 L6,21 M15,17 L18,21 M6,7 L18,7"},
            {CommandIds.Camera,"M3,7 L8,7 L10,4 L14,4 L16,7 L21,7 L21,19 L3,19 Z M15.5,12.5 A3.5,3.5 0 1 1 8.5,12.5 A3.5,3.5 0 1 1 15.5,12.5"},
            {CommandIds.Menu,"M4,12 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0 M11,12 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0 M18,12 a1,1 0 1 0 2,0 a1,1 0 1 0 -2,0"},
            {IconPaths.Check,"M4,12 L9,17 L20,6"}, {CommandIds.Close,"M6,6 L18,18 M18,6 L6,18"},
            {CommandIds.Settings,"M3,7 L9,7 M14,7 L21,7 M3,17 L13,17 M18,17 L21,17 M14,7 A2.5,2.5 0 1 1 9,7 A2.5,2.5 0 1 1 14,7 M18,17 A2.5,2.5 0 1 1 13,17 A2.5,2.5 0 1 1 18,17"},
            {CommandIds.Shortcuts,"M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M9,9 Q9,6 12,6 Q17,6 14,11 Q12,12 12,14 M12,17 L12,17.3"},
            {CommandIds.About,"M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,11 L12,17 M12,7 L12,7.2"}
        };
    }
}
