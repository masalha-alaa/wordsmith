using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class InkColorPicker : Window
    {
        private readonly Border root, preview;
        private readonly Grid field, hueStrip;
        private readonly TextBox hex, red, green, blue;
        private readonly Button apply;
        private readonly TextBlock error;
        private readonly InkPalette swatches;
        private readonly Border hueMarker, fieldMarker;
        private double hue, saturation, brightness;
        private bool updating;
        internal string SelectedHex { get; private set; }

        internal InkColorPicker(Toolbar rail, Color initial, Point? shapeAnchor = null)
        {
            Owner = rail; Title = shapeAnchor.HasValue ? "Fill color" : "Custom color";
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; Width = ColorPickerLayout.Width; SizeToContent = SizeToContent.Height;
            FontFamily = AppFonts.Family; FontSize = AppFonts.MenuLabel;
            root = (Border)Theme.LoadMarkup("InkColorPicker.xaml");
            root.Resources["Surface"] = ThemeColors.Surface;
            root.Resources["Panel"] = ThemeColors.Panel;
            root.Resources["Edge"] = ThemeColors.Edge;
            root.Resources["Ink"] = ThemeColors.Ink;
            root.Resources["Muted"] = ThemeColors.Muted;
            root.Resources["HeadingSize"] = AppFonts.WindowTitle;
            Content = root;
            ((TextBlock)root.FindName("PickerTitle")).Text = Title;
            if (shapeAnchor.HasValue) {
                swatches = new InkPalette(initial) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
                swatches.ColorChosen += value => SetRgb(Theme.ColorOf(value), null);
                ((ContentPresenter)root.FindName("Swatches")).Content = swatches;
            }
            preview = (Border)root.FindName("Preview"); error = (TextBlock)root.FindName("Error");
            fieldMarker = (Border)root.FindName("FieldMarker"); hueMarker = (Border)root.FindName("HueMarker");
            field = (Grid)root.FindName("Field"); hueStrip = (Grid)root.FindName("Hue");
            hex = (TextBox)root.FindName("Hex"); red = (TextBox)root.FindName("Red");
            green = (TextBox)root.FindName("Green"); blue = (TextBox)root.FindName("Blue");
            var actions = (StackPanel)root.FindName("Actions");
            var cancel = ActionButton("Cancel", false);
            cancel.Click += delegate { DialogResult = false; };
            cancel.IsCancel = true; actions.Children.Add(cancel);
            apply = ActionButton("Apply", true); apply.IsDefault = true;
            apply.Click += delegate { DialogResult = true; }; actions.Children.Add(apply);
            ((DockPanel)root.FindName("TitleBar")).MouseLeftButtonDown += delegate { DragMove(); };
            foreach (var input in new[] { hex, red, green, blue }) input.TextChanged += ReadFields;
            foreach (var target in new[] { field, hueStrip }) {
                target.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                    target.Focus(); target.CaptureMouse(); Pick(target, e.GetPosition(target)); e.Handled = true;
                };
                target.MouseMove += delegate(object sender, MouseEventArgs e) {
                    if (target.IsMouseCaptured) Pick(target, e.GetPosition(target));
                };
                target.MouseLeftButtonUp += delegate { if (target.IsMouseCaptured) target.ReleaseMouseCapture(); };
                target.KeyDown += Adjust;
                target.SizeChanged += delegate { PositionMarkers(); };
            }
            SetRgb(initial, null);
            Loaded += delegate {
                if (shapeAnchor.HasValue) Desktop.PlaceNearPoint(this, shapeAnchor.Value);
                else Desktop.PlaceAtToolbarBottom(this, rail);
            };
        }
        private static Button ActionButton(string name, bool primary)
        {
            var button = Theme.Button(Theme.Label(name, AppFonts.MenuLabel, primary ? ThemeColors.Mint : ThemeColors.Ink, primary),
                name, primary ? ThemeColors.Active : Brushes.Transparent);
            button.Padding = ColorPickerLayout.ActionPadding;
            return button;
        }
        private void ReadFields(object sender, TextChangedEventArgs e)
        {
            if (updating) return;
            Color color;
            if (sender == hex) {
                uint rgb;
                string value = hex.Text.Trim();
                if (value.StartsWith("#")) value = value.Substring(1);
                if (value.Length != 6 || !uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb)) {
                    Invalid("Enter a six-digit hex color."); return;
                }
                color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            } else {
                byte r, g, b;
                if (!byte.TryParse(red.Text, out r) || !byte.TryParse(green.Text, out g) || !byte.TryParse(blue.Text, out b)) {
                    Invalid("Enter RGB values from 0 to 255."); return;
                }
                color = Color.FromRgb(r, g, b);
            }
            SetRgb(color, (TextBox)sender);
        }
        private void Invalid(string message)
        {
            apply.IsEnabled = false; apply.Opacity = .5;
            error.Text = message; error.Visibility = Visibility.Visible;
        }
        private void SetRgb(Color color, TextBox source)
        {
            int high = Math.Max(color.R, Math.Max(color.G, color.B));
            int low = Math.Min(color.R, Math.Min(color.G, color.B));
            if (high != low) hue = System.Drawing.Color.FromArgb(color.R, color.G, color.B).GetHue();
            saturation = high == 0 ? 0 : (high - low) / (double)high;
            brightness = high / 255.0;
            Refresh(color, source);
        }
        private void Refresh(Color color, TextBox source)
        {
            updating = true;
            SelectedHex = string.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
            if (hex != source) hex.Text = SelectedHex;
            if (red != source) red.Text = color.R.ToString();
            if (green != source) green.Text = color.G.ToString();
            if (blue != source) blue.Text = color.B.ToString();
            updating = false;
            error.Visibility = Visibility.Collapsed; apply.IsEnabled = true; apply.Opacity = 1;
            preview.Background = new SolidColorBrush(color);
            field.Background = new SolidColorBrush(FromHsv(hue, 1, 1));
            if (swatches != null) swatches.Highlight(color);
            PositionMarkers();
        }
        private void PositionMarkers()
        {
            Canvas.SetLeft(fieldMarker, MarkerOffset(saturation, field.ActualWidth, fieldMarker.Width));
            Canvas.SetTop(fieldMarker, MarkerOffset(1 - brightness, field.ActualHeight, fieldMarker.Height));
            Canvas.SetLeft(hueMarker, MarkerOffset(hue / 360, hueStrip.ActualWidth, hueMarker.Width));
        }
        private static double MarkerOffset(double fraction, double length, double marker)
        {
            return Desktop.Clamp(fraction * length - marker / 2, 0, length - marker);
        }
        private void Pick(Grid target, Point p)
        {
            double x = Desktop.Clamp(p.X / target.ActualWidth, 0, 1);
            if (target == hueStrip) hue = 360 * x;
            else { saturation = x; brightness = 1 - Desktop.Clamp(p.Y / target.ActualHeight, 0, 1); }
            Refresh(FromHsv(hue, saturation, brightness), null);
        }
        private void Adjust(object sender, KeyEventArgs e)
        {
            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int dy = e.Key == Key.Down ? -1 : e.Key == Key.Up ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            if (sender == hueStrip) hue = (hue + dx + dy + 360) % 360;
            else { saturation = Desktop.Clamp(saturation + dx * .01, 0, 1); brightness = Desktop.Clamp(brightness + dy * .01, 0, 1); }
            Refresh(FromHsv(hue, saturation, brightness), null); e.Handled = true;
        }
        private static Color FromHsv(double hue, double s, double v)
        {
            double h = hue % 360 / 60, chroma = v * s, x = chroma * (1 - Math.Abs(h % 2 - 1));
            double r = 0, g = 0, b = 0;
            switch ((int)h) {
                case 0: r = chroma; g = x; break;
                case 1: r = x; g = chroma; break;
                case 2: g = chroma; b = x; break;
                case 3: g = x; b = chroma; break;
                case 4: r = x; b = chroma; break;
                case 5: r = chroma; b = x; break;
            }
            double m = v - chroma;
            return Color.FromRgb((byte)Math.Round((r+m)*255), (byte)Math.Round((g+m)*255), (byte)Math.Round((b+m)*255));
        }
    }
}
