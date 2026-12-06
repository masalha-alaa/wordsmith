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
        public static readonly BitmapFrame Logo = LoadLogo();
        private static BitmapFrame LoadLogo()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(AppInfo.IconResource)) {
                var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[decoder.Frames.Count-1];
                frame.Freeze();
                return frame;
            }
        }
        public static TextBlock Label(string value, double size, Brush color, bool bold = false)
        {
            var label = new TextBlock { Text = value, FontFamily = AppFonts.Family, FontSize = size, Foreground = color,
                FontWeight = bold ? AppFonts.Emphasis : AppFonts.Regular, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetClearTypeHint(label, AppFonts.Smoothing);
            return label;
        }
        internal static object LoadMarkup(string resource)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                return System.Windows.Markup.XamlReader.Load(stream);
        }
        internal static ResourceDictionary ScrollResources()
        {
            var styles = (ResourceDictionary)LoadMarkup("VerticalScroll.xaml");
            styles["ScrollThumb"] = ThemeColors.Edge;
            styles["ScrollHover"] = ThemeColors.Muted;
            return styles;
        }
        internal static ContextMenu ContextMenu()
        {
            var menu = (ContextMenu)LoadMarkup("ShapeMenu.xaml");
            menu.Background = ThemeColors.Panel; menu.Foreground = ThemeColors.Ink;
            menu.BorderBrush = ThemeColors.Edge; menu.FontFamily = AppFonts.Family; menu.FontSize = AppFonts.MenuLabel;
            menu.Resources["RowHover"] = ThemeColors.Hover;
            return menu;
        }
        public static Border Box(Brush background, double radius, double padding)
        {
            return new Border { CornerRadius = new CornerRadius(radius), Background = background,
                Padding = new Thickness(padding), SnapsToDevicePixels = true };
        }
        public static FrameworkElement Glyph(string name, Brush stroke, double size)
        {
            var canvas = new Canvas { Width = ControlLayout.GlyphViewSize, Height = ControlLayout.GlyphViewSize };
            var path = new Path { Data = Geometry.Parse(IconPaths.ByName[name]), Stroke = stroke, StrokeThickness = ControlLayout.GlyphStroke,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
        }
        public static Button Button(UIElement content, string name, Brush normal, bool outlined = false)
        {
            var button = new Button { Content = content, Background = normal, Foreground = ThemeColors.Ink,
                BorderBrush = outlined ? ThemeColors.Edge : Brushes.Transparent,
                BorderThickness = new Thickness(outlined ? ControlLayout.BorderWidth : 0), Cursor = System.Windows.Input.Cursors.Hand,
                Padding = new Thickness(0) };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            var frame = new FrameworkElementFactory(typeof(Border), ControlLayout.ButtonFrame);
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(ControlLayout.ButtonRadius));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            frame.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ThemeColors.Hover, ControlLayout.ButtonFrame));
            template.Triggers.Add(hover);
            button.Template = template;
            return button;
        }
    }
}
