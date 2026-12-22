using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Xml.Serialization;
using System.Windows.Media;

namespace Wordsmith
{
    public sealed class ShortcutOverride
    {
        public string Command;
        public Key Key;
        public ModifierKeys Modifiers;
    }

    public enum ScreenshotMode { CurrentMonitor, AllMonitors, SelectArea }
    internal enum ScreenshotOutput { Save, Both, Copy }

    public sealed class Preferences
    {
        public bool SpellCheck;
        public List<string> SpellingWords = new List<string>();
        public TextPreset[] TextPresets = new TextPreset[0];
        public int Width = Defaults.PenWidth;
        private int penSmoothness = Defaults.PenSmoothness;
        public int PenSmoothness {
            get { return penSmoothness; }
            set { penSmoothness = InkSettings.SnapPenSmoothness(value); }
        }
        [XmlElement("SmoothPenStrength")]
        public int LegacyPenSmoothness {
            get { return PenSmoothness; }
            set { PenSmoothness = value; }
        }
        public bool ShouldSerializeLegacyPenSmoothness() { return false; }
        private int clickShapeSize = Defaults.ClickShapeSize;
        public int ClickShapeSize {
            get { return clickShapeSize; }
            set { clickShapeSize = Math.Max(InkSettings.MinimumClickShapeSize, Math.Min(InkSettings.MaximumClickShapeSize, value)); }
        }
        public string Color = Defaults.InkColor;
        public string[] QuickColors = (string[])ToolPresets.Quick.Clone();
        public int FadeIndex = Defaults.FadeIndex;
        public bool FadeEnabled = Defaults.FadeEnabled;
        public bool RestartNumberStepsAtZero;
        public bool PartialErase;
        public bool SnapShapeAttachments = true;
        public bool ShapeLengthSnapping = true;
        public bool ShapeGridSnapping;
        public List<CustomShape> CustomShapes = new List<CustomShape>();
        public List<ShortcutOverride> ShortcutOverrides = new List<ShortcutOverride>();
        public List<string> DisabledShortcuts = new List<string>();
        public bool Shortcuts = Defaults.ShortcutsEnabled;
        public bool Tooltips = Defaults.TooltipsEnabled;
        public bool CopyCapture = Defaults.CopyCapture;
        // Older preferences omit this field and always open the save dialog.
        public bool SaveCapture = Defaults.SaveCapture;
        internal ScreenshotOutput CaptureOutput {
            get {
                if (!CopyCapture) return ScreenshotOutput.Save;
                return SaveCapture ? ScreenshotOutput.Both : ScreenshotOutput.Copy;
            }
            set {
                CopyCapture = value == ScreenshotOutput.Both || value == ScreenshotOutput.Copy;
                SaveCapture = value != ScreenshotOutput.Copy;
            }
        }
        public bool IncludeCaptureBackground = true;
        public ScreenshotMode LastScreenshotMode = ScreenshotMode.CurrentMonitor;
        public Board LastBoard = Defaults.BoardTool;
        public bool HorizontalToolbar;
        public double RailLeft = double.NaN, RailTop = double.NaN;
        internal string StoragePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Name, AppInfo.PreferencesFile);
        internal static Preferences Load()
        {
            try {
                using (var file = File.OpenRead(new Preferences().StoragePath)) {
                    var p = (Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(file);
                    p.Width = Math.Max(InkSettings.MinimumWidth, Math.Min(InkSettings.MaximumWidth, p.Width));
                    p.FadeIndex = Math.Max(0, Math.Min(ToolPresets.Lifetimes.Length - 1, p.FadeIndex));
                    if (p.LastBoard == Board.Desktop) p.LastBoard = Defaults.BoardTool;
                    if (string.IsNullOrEmpty(p.Color) || !(ColorConverter.ConvertFromString(p.Color) is Color)) p.Color = Defaults.InkColor;
                    p.ValidateQuickColors();
                    p.TextPresets = (p.TextPresets ?? new TextPreset[0]).Take(5).ToArray();
                    // The original Eraser shortcut now selects whole-mark erase.
                    foreach (var binding in p.ShortcutOverrides)
                        if (binding != null && binding.Command == CommandIds.Eraser) binding.Command = CommandIds.EraseWhole;
                    if (p.DisabledShortcuts.Remove(CommandIds.Eraser)) p.DisabledShortcuts.Add(CommandIds.EraseWhole);
                    const string retiredPenCommand = "SmoothPen";
                    p.ShortcutOverrides.RemoveAll(binding => binding != null && binding.Command == retiredPenCommand);
                    p.DisabledShortcuts.RemoveAll(command => command == retiredPenCommand);
                    var ids = new HashSet<string>();
                    // Keep shapes saved before the editor's name limit was reduced.
                    p.CustomShapes.RemoveAll(s => s == null || ids.Count >= ShapeSettings.Capacity ||
                        !s.Valid(ShapeSettings.LegacyNameLength) || !ids.Add(s.Id));
                    return p;
                }
            } catch (Exception e) {
                if (!(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is FormatException)) throw;
                return new Preferences();
            }
        }
        private void ValidateQuickColors()
        {
            if (QuickColors != null && QuickColors.Length == ToolPresets.Quick.Length) {
                var colors = QuickColors.Select(NormalizeQuickColor).ToArray();
                if (colors.All(color => color != null) && colors.Distinct().Count() == colors.Length &&
                    colors.Count(color => !ToolPresets.Palette.Contains(color)) <= 1) {
                    QuickColors = colors;
                    return;
                }
            }
            QuickColors = (string[])ToolPresets.Quick.Clone();
        }
        private static string NormalizeQuickColor(string hex)
        {
            Color color;
            return Theme.TryHexColor(hex, out color) ? Theme.HexColor(color) : null;
        }
        internal void Save()
        {
            string path = StoragePath, temp = path + AppInfo.TempFileSuffix;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var file = File.Create(temp)) new XmlSerializer(typeof(Preferences)).Serialize(file, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
    internal sealed class WheelSizer
    {
        private int remainder;
        public int Apply(int width, int delta)
        {
            remainder += delta;
            int steps = remainder / WindowsApi.WheelDelta;
            remainder %= WindowsApi.WheelDelta;
            return Math.Max(InkSettings.MinimumWidth, Math.Min(InkSettings.MaximumWidth, width + steps));
        }
        public void Reset() { remainder = 0; }
    }
}
