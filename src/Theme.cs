using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Wordsmith
{
    internal static class Theme
    {
        public static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        internal static bool TryHexColor(string hex, out Color color)
        {
            color = default(Color);
            uint value;
            if (hex == null || (hex.Length != 7 && hex.Length != 9) || hex[0] != '#' ||
                !uint.TryParse(hex.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)) return false;
            byte alpha = hex.Length == 9 ? (byte)(value >> 24) : byte.MaxValue;
            color = Color.FromArgb(alpha, (byte)(value >> 16), (byte)(value >> 8), (byte)value);
            return true;
        }
        internal static double Luminance(Color color)
        {
            // ScRGB channels are already linear.
            return .2126 * color.ScR + .7152 * color.ScG + .0722 * color.ScB;
        }
        internal static string HexColor(Color color)
        {
            string rgb = string.Format(CultureInfo.InvariantCulture, "{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
            return color.A == byte.MaxValue ? "#" + rgb : "#" + color.A.ToString("X2", CultureInfo.InvariantCulture) + rgb;
        }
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
        internal static ToolTip HoverTip(string text)
        {
            return new ToolTip { Content = text, Background = ThemeColors.Panel, BorderBrush = ThemeColors.Edge,
                Foreground = ThemeColors.Ink, FontFamily = AppFonts.Family, FontSize = AppFonts.TooltipDetail };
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
            styles["ScrollBarWidth"] = DetailsLayout.ScrollBarWidth;
            styles["ScrollThumb"] = ThemeColors.Edge;
            styles["ScrollHover"] = ThemeColors.Muted;
            return styles;
        }
        internal static void AddSeparator(ContextMenu menu)
        {
            menu.Items.Add(new Separator {
                Style = (Style)menu.Resources[typeof(Separator)], Background = ThemeColors.Edge
            });
        }
        internal static ContextMenu ContextMenu()
        {
            var menu = (ContextMenu)LoadMarkup("ShapeMenu.xaml");
            menu.Background = ThemeColors.Panel; menu.Foreground = ThemeColors.Ink;
            menu.BorderBrush = ThemeColors.Edge; menu.FontFamily = AppFonts.Family; menu.FontSize = AppFonts.MenuLabel;
            menu.Resources["RowHover"] = ThemeColors.Hover;
            menu.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                // WPF temporarily ignores mouse entry after a menu item receives a keydown.
                if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl) e.Handled = true;
            };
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
        internal static CheckBox MenuCheckBox(string label, bool isChecked)
        {
            var checkbox = new CheckBox {
                Content = label, IsChecked = isChecked, Foreground = ThemeColors.Ink,
                FontFamily = AppFonts.Family, FontSize = AppFonts.MenuLabel, Cursor = System.Windows.Input.Cursors.Hand,
                Height = ToolbarLayout.OptionHeight, Padding = ToolbarLayout.OptionMargin, FocusVisualStyle = null
            };
            System.Windows.Automation.AutomationProperties.SetName(checkbox, label);

            var frame = new FrameworkElementFactory(typeof(Border), ControlLayout.ButtonFrame);
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(ControlLayout.ButtonRadius));
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderThicknessProperty, ControlLayout.Border);
            frame.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            frame.AppendChild(row);

            var box = new FrameworkElementFactory(typeof(Border), ControlLayout.CheckBoxIndicator);
            box.SetValue(FrameworkElement.WidthProperty, ControlLayout.CheckBoxSize);
            box.SetValue(FrameworkElement.HeightProperty, ControlLayout.CheckBoxSize);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(ControlLayout.CheckBoxRadius));
            box.SetValue(Border.BackgroundProperty, ThemeColors.Surface);
            box.SetValue(Border.BorderBrushProperty, ThemeColors.Muted);
            box.SetValue(Border.BorderThicknessProperty, ControlLayout.Border);
            box.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            row.AppendChild(box);

            var mark = new FrameworkElementFactory(typeof(Path), ControlLayout.CheckBoxMark);
            mark.SetValue(Path.DataProperty, Geometry.Parse(IconPaths.ByName[IconPaths.Check]));
            mark.SetValue(Shape.StretchProperty, Stretch.Uniform);
            mark.SetValue(Shape.StrokeProperty, ThemeColors.Mint);
            mark.SetValue(Shape.StrokeThicknessProperty, ControlLayout.GlyphStroke);
            mark.SetValue(Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            mark.SetValue(Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            mark.SetValue(Shape.StrokeLineJoinProperty, PenLineJoin.Round);
            mark.SetValue(FrameworkElement.WidthProperty, ControlLayout.CheckBoxGlyphSize);
            mark.SetValue(FrameworkElement.HeightProperty, ControlLayout.CheckBoxGlyphSize);
            mark.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            mark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            mark.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
            box.AppendChild(mark);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, ControlLayout.CheckBoxLabelMargin);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(presenter);

            var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = frame };
            var checkedState = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
            checkedState.Setters.Add(new Setter(Border.BackgroundProperty, ThemeColors.Active, ControlLayout.CheckBoxIndicator));
            checkedState.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeColors.Mint, ControlLayout.CheckBoxIndicator));
            checkedState.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, ControlLayout.CheckBoxMark));
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ThemeColors.Hover, ControlLayout.ButtonFrame));
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BackgroundProperty, ThemeColors.Hover, ControlLayout.ButtonFrame));
            template.Triggers.Add(checkedState);
            template.Triggers.Add(hover);
            template.Triggers.Add(focus);
            checkbox.Template = template;
            return checkbox;
        }
        public static Button Button(UIElement content, string name, Brush normal, bool outlined = false,
            ControlTemplate template = null)
        {
            var button = new Button { Content = content, Background = normal, Foreground = ThemeColors.Ink,
                BorderBrush = outlined ? ThemeColors.Edge : Brushes.Transparent,
                BorderThickness = new Thickness(outlined ? ControlLayout.BorderWidth : 0), Cursor = System.Windows.Input.Cursors.Hand,
                Padding = new Thickness(0) };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            button.Template = template ?? ButtonTemplate(typeof(Button));
            return button;
        }
        internal static RadioButton Segment(string name)
        {
            var label = Label(name, AppFonts.SettingLabel, ThemeColors.Muted, true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var option = new RadioButton { Content = label, Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent, BorderThickness = ControlLayout.Border, FocusVisualStyle = null,
                Cursor = Cursors.Hand, MinHeight = DetailsLayout.SegmentHeight, Padding = DetailsLayout.TabPadding };
            System.Windows.Automation.AutomationProperties.SetName(option, name);
            var template = ButtonTemplate(typeof(RadioButton));
            var selected = new Trigger { Property = RadioButton.IsCheckedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, ThemeColors.Active, ControlLayout.ButtonFrame));
            template.Triggers.Add(selected);
            option.Template = template;
            option.Checked += delegate { label.Foreground = ThemeColors.Mint; };
            option.Unchecked += delegate { label.Foreground = ThemeColors.Muted; };
            return option;
        }
        internal static ControlTemplate ButtonTemplate(System.Type targetType)
        {
            var frame = new FrameworkElementFactory(typeof(Border), ControlLayout.ButtonFrame);
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(ControlLayout.ButtonRadius));
            frame.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            frame.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            frame.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            frame.AppendChild(presenter);
            var template = new ControlTemplate(targetType) { VisualTree = frame };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, ThemeColors.Hover, ControlLayout.ButtonFrame));
            template.Triggers.Add(hover);
            return template;
        }
    }
}
