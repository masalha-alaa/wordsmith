using System;
using System.IO;
using System.Xml.Serialization;
using System.Windows.Media;

namespace Wordsmith
{
    public sealed class Preferences
    {
        public int Width = 4;
        public string Color = "#0CBBE4";
        public int FadeIndex = 1;
        public bool FadeEnabled = false;
        public bool Shortcuts = true;
        public bool Tooltips = true;
        public bool CopyCapture = false;
        public double RailLeft = double.NaN, RailTop = double.NaN;
        internal string StoragePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wordsmith", "preferences.xml");
        internal static Preferences Load()
        {
            try {
                using (var file = File.OpenRead(new Preferences().StoragePath)) {
                    var p = (Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(file);
                    p.Width = Math.Max(1, Math.Min(64, p.Width));
                    p.FadeIndex = Math.Max(0, Math.Min(3, p.FadeIndex));
                    if (string.IsNullOrEmpty(p.Color) || !(ColorConverter.ConvertFromString(p.Color) is Color)) p.Color = "#0CBBE4";
                    return p;
                }
            } catch (Exception e) {
                if (!(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is FormatException)) throw;
                return new Preferences();
            }
        }
        internal void Save()
        {
            string path = StoragePath, temp = path + ".tmp";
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
            int steps = remainder / 120;
            remainder %= 120;
            return Math.Max(1, Math.Min(64, width + steps));
        }
        public void Reset() { remainder = 0; }
    }
}
