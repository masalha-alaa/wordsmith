using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal static class Theme
    {
        public static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        public static SolidColorBrush Brush(string hex)
        {
            var brush = new SolidColorBrush(ColorOf(hex));
            brush.Freeze();
            return brush;
        }
        public static readonly Brush Surface = Brush("#191F25"), Panel = Brush("#20282F"),
            Edge = Brush("#38454D"), Hover = Brush("#303D44"), Active = Brush("#23483F"),
            Mint = Brush("#79F2C1"), Ink = Brush("#E8F1F0"), Muted = Brush("#B8C8CC");
        public static readonly FontFamily UiFont = new FontFamily(
            System.IO.Packaging.PackUriHelper.Create(new System.Uri("application:///")), "./assets/fonts/#Inter");
        public static readonly Typeface TextFace = new Typeface("Segoe UI");
        public static readonly BitmapFrame Logo = LoadLogo();
        private static BitmapFrame LoadLogo()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Wordsmith.ico")) {
                var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[decoder.Frames.Count-1];
                frame.Freeze();
                return frame;
            }
        }
        public static TextBlock Label(string value, double size, Brush color, bool bold = false)
        {
            var label = new TextBlock { Text = value, FontFamily = UiFont, FontSize = size, Foreground = color,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            // UI labels sit inside solid panels. Let Windows apply its font smoothing
            // there even when the outer window has transparent corners.
            RenderOptions.SetClearTypeHint(label, ClearTypeHint.Enabled);
            TextOptions.SetTextFormattingMode(label, TextFormattingMode.Ideal);
            return label;
        }
        public static Border Box(Brush background, double radius, double padding)
        {
            return new Border { CornerRadius = new CornerRadius(radius), Background = background,
                Padding = new Thickness(padding), SnapsToDevicePixels = true };
        }
        // All rail glyphs share a 24-unit coordinate system and round stroke terminals.
        private static readonly Dictionary<string,string> icons = new Dictionary<string,string> {
            {"Visible","M2,12 Q6,5 12,5 Q18,5 22,12 Q18,19 12,19 Q6,19 2,12 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12"},
            {"Hidden","M3,3 L21,21 M5,8 Q3,10 2,12 Q7,19 12,19 Q15,19 17,17 M8,6 Q16,2 22,12 L20,15"},
            {"Cursor","M5,3 L20,13 L13,14 L10,21 Z"},
            {"Spotlight","M3,12 A9,9 0 1 1 16,20 M8,9 L21,15 L15,16 L13,22 Z"},
            {"Fade","M17,4 L19,2 M9,2 L15,2 M12,4 A8.5,8.5 0 1 1 5,17 M4,14 L3.5,12 M4,9 L5,7 M8,5 L8.8,4.5 M12,8 L12,12 L15,10"},
            {"Pen","M4,20 L5.5,14.5 L16,4 Q17.5,2.5 19,4 L20,5 Q21.5,6.5 20,8 L9.5,18.5 Z M14,6 L18,10 M5.5,14.5 L9.5,18.5"},
            {"Marker","M4,20 L5,15 L9,11 L8,10 L15,3 L21,9 L14,16 L13,15 L9,19 Z M9,11 L13,15 M3,22 L12,22"},
            {"Text","M3,6 L3,4 L21,4 L21,6 M12,4 L12,20 M8,20 L16,20"},
            {"Line","M4,20 L20,4"},
            {"Ellipse","M21,12 A9,7.5 0 1 1 3,12 A9,7.5 0 1 1 21,12"},
            {"Rectangle","M3,5 L21,5 L21,19 L3,19 Z"},
            {"Arrow","M4,20 L20,4 M11,4 L20,4 L20,13"},
            {"Eraser","M3,14 L13,4 Q14,3 15,4 L21,10 L11,20 L8,20 Z M8,9 L16,17 M10,20 L21,20"},
            {"Undo","M9,5 L3,11 L9,16 M4,11 L14,11 Q21,11 21,19"},
            {"Clear","M4,6 L20,6 M9,6 L9,3 L15,3 L15,6 M6,7 L7,21 L17,21 L18,7 M10,10 L10.5,17 M14,10 L13.5,17"},
            {"Board","M3,4 L21,4 L21,16 L3,16 Z M9,17 L6,21 M15,17 L18,21 M6,7 L18,7"},
            {"Camera","M3,7 L8,7 L10,4 L14,4 L16,7 L21,7 L21,19 L3,19 Z M15.5,12.5 A3.5,3.5 0 1 1 8.5,12.5 A3.5,3.5 0 1 1 15.5,12.5"},
            {"Menu","M4,6 L20,6 M4,12 L20,12 M4,18 L16,18"},
            {"Check","M4,12 L9,17 L20,6"}, {"Close","M6,6 L18,18 M18,6 L6,18"},
            {"Settings","M3,7 L9,7 M14,7 L21,7 M3,17 L13,17 M18,17 L21,17 M14,7 A2.5,2.5 0 1 1 9,7 A2.5,2.5 0 1 1 14,7 M18,17 A2.5,2.5 0 1 1 13,17 A2.5,2.5 0 1 1 18,17"},
            {"Help","M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M9,9 Q9,6 12,6 Q17,6 14,11 Q12,12 12,14 M12,17 L12,17.3"},
            {"About","M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,11 L12,17 M12,7 L12,7.2"}
        };
        public static FrameworkElement Glyph(string name, Brush stroke, double size)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            var path = new Path { Data = Geometry.Parse(icons[name]), Stroke = stroke, StrokeThickness = 1.65,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
        }
        public static Button Button(UIElement content, string name, Brush normal, bool outlined = false)
        {
            var button = new Button { Content = content, Background = normal, Foreground = Ink,
                BorderBrush = outlined ? Edge : Brushes.Transparent,
                BorderThickness = new Thickness(outlined ? 1 : 0), Cursor = System.Windows.Input.Cursors.Hand,
                Padding = new Thickness(0), FocusVisualStyle = null };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            var frame = new FrameworkElementFactory(typeof(Border), "Frame");
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            frame.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Hover, "Frame"));
            template.Triggers.Add(hover);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Mint, "Frame"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "Frame"));
            template.Triggers.Add(focus);
            button.Template = template;
            return button;
        }
    }
}
