using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wordsmith
{
    internal sealed class InkColorPicker : Window
    {
        private readonly Border preview, alphaGradient;
        private readonly Grid field, hueStrip, alphaStrip;
        private readonly TextBox hex, red, green, blue;
        private readonly Button apply;
        private readonly TextBlock error, alphaValue;
        private readonly InkPalette swatches;
        private readonly Border hueMarker, fieldMarker, alphaMarker;
        private double hue, saturation, brightness;
        private byte alpha, previousAlpha;
        private bool updating;
        internal bool ClearRequested { get; private set; }
        internal Color SelectedColor { get; private set; }
        internal event Action<Color> ColorPicked;

        internal InkColorPicker(Toolbar rail, Color initial, Rect? selectionBounds = null, string title = null, string clearLabel = null, bool initiallyClear = false)
        {
            Owner = rail; Title = title ?? (selectionBounds.HasValue ? "Fill color" : "Custom color");
            WindowStartupLocation = WindowStartupLocation.Manual;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; Width = ColorPickerLayout.Width; SizeToContent = SizeToContent.Height;
            FontFamily = AppFonts.Family; FontSize = AppFonts.MenuLabel;
            var root = (Border)Theme.LoadMarkup("InkColorPicker.xaml");
            root.Resources["Surface"] = ThemeColors.Surface;
            root.Resources["Panel"] = ThemeColors.Panel;
            root.Resources["Edge"] = ThemeColors.Edge;
            root.Resources["Ink"] = ThemeColors.Ink;
            root.Resources["Muted"] = ThemeColors.Muted;
            root.Resources["HeadingSize"] = AppFonts.WindowTitle;
            Content = root;
            ((TextBlock)root.FindName("PickerTitle")).Text = Title;
            if (selectionBounds.HasValue) {
                swatches = new InkPalette(initial, clearLabel) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
                swatches.ColorChosen += value => {
                    if (value == null) { SelectClear(); return; }
                    var color = Theme.ColorOf(value);
                    color.A = ClearRequested ? previousAlpha : alpha;
                    SetColor(color, null);
                };
                ((ContentPresenter)root.FindName("Swatches")).Content = swatches;
            }
            preview = (Border)root.FindName("Preview"); error = (TextBlock)root.FindName("Error");
            fieldMarker = (Border)root.FindName("FieldMarker"); hueMarker = (Border)root.FindName("HueMarker");
            field = (Grid)root.FindName("Field"); hueStrip = (Grid)root.FindName("Hue");
            alphaStrip = (Grid)root.FindName("Alpha"); alphaGradient = (Border)root.FindName("AlphaGradient");
            alphaMarker = (Border)root.FindName("AlphaMarker"); alphaValue = (TextBlock)root.FindName("AlphaValue");
            hex = (TextBox)root.FindName("Hex"); red = (TextBox)root.FindName("Red");
            green = (TextBox)root.FindName("Green"); blue = (TextBox)root.FindName("Blue");
            var actions = (StackPanel)root.FindName("Actions");
            var cancel = ActionButton("Cancel", false);
            cancel.Click += delegate { DialogResult = false; };
            cancel.IsCancel = true; actions.Children.Add(cancel);
            apply = ActionButton("Apply", true); apply.IsDefault = true;
            apply.Click += delegate { DialogResult = true; }; actions.Children.Add(apply);
            root.MouseLeftButtonDown += DragFromBackground;
            foreach (var input in new[] { hex, red, green, blue }) input.TextChanged += ReadFields;
            hex.LostKeyboardFocus += delegate { if (apply.IsEnabled) hex.Text = DisplayHex(SelectedColor); };
            foreach (var target in new[] { field, hueStrip, alphaStrip }) {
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
            SetColor(initial, null);
            if (initiallyClear) SelectClear();
            Loaded += delegate {
                if (selectionBounds.HasValue) Desktop.PlaceBesideSelection(this, selectionBounds.Value);
                else Desktop.PlaceAtToolbarEnd(this, rail);
            };
        }
        private void DragFromBackground(object sender, MouseButtonEventArgs e)
        {
            var hit = e.OriginalSource as Visual ?? e.Source as Visual;
            if (!CanDragFrom(hit) || e.ButtonState != MouseButtonState.Pressed) return;
            e.Handled = true;
            DragMove();
        }
        internal bool CanDragFrom(Visual hit)
        {
            for (; hit != null && hit != Content; hit = VisualTreeHelper.GetParent(hit) as Visual)
                if (hit is Control || hit == field || hit == hueStrip || hit == alphaStrip) return false;
            return hit != null;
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
                if (!TryReadHex(hex.Text, out color)) {
                    Invalid("Enter RRGGBB or RRGGBBAA."); return;
                }
            } else {
                byte r, g, b;
                if (!byte.TryParse(red.Text, out r) || !byte.TryParse(green.Text, out g) || !byte.TryParse(blue.Text, out b)) {
                    Invalid("Enter RGB values from 0 to 255."); return;
                }
                color = Color.FromArgb(ClearRequested ? previousAlpha : alpha, r, g, b);
            }
            SetColor(color, (TextBox)sender);
        }
        private static bool TryReadHex(string text, out Color color)
        {
            string value = text.Trim();
            if (value.StartsWith("#", StringComparison.Ordinal)) value = value.Substring(1);
            // The picker takes alpha last. The shared parser uses the saved alpha-first format.
            if (value.Length == 8) value = value.Substring(6) + value.Substring(0, 6);
            return Theme.TryHexColor("#" + value, out color);
        }
        private static string DisplayHex(Color color)
        {
            string saved = Theme.HexColor(color);
            return color.A == byte.MaxValue ? saved + "FF" : "#" + saved.Substring(3) + saved.Substring(1, 2);
        }
        private void Invalid(string message)
        {
            apply.IsEnabled = false; apply.Opacity = .5;
            error.Text = message; error.Visibility = Visibility.Visible;
        }
        private void SelectClear()
        {
            if (!ClearRequested) previousAlpha = alpha == 0 ? byte.MaxValue : alpha;
            alpha = 0;
            Refresh(Color.FromArgb(0, SelectedColor.R, SelectedColor.G, SelectedColor.B), null, true);
        }
        private void SetColor(Color color, TextBox source)
        {
            int high = Math.Max(color.R, Math.Max(color.G, color.B));
            int low = Math.Min(color.R, Math.Min(color.G, color.B));
            if (high != low) hue = System.Drawing.Color.FromArgb(color.R, color.G, color.B).GetHue();
            saturation = high == 0 ? 0 : (high - low) / (double)high;
            brightness = high / 255.0;
            alpha = color.A;
            Refresh(color, source);
        }
        private void Refresh(Color color, TextBox source, bool clear = false)
        {
            ClearRequested = clear;
            updating = true;
            SelectedColor = color;
            if (hex != source) hex.Text = DisplayHex(color);
            if (red != source) red.Text = color.R.ToString();
            if (green != source) green.Text = color.G.ToString();
            if (blue != source) blue.Text = color.B.ToString();
            updating = false;
            error.Visibility = Visibility.Collapsed; apply.IsEnabled = true; apply.Opacity = 1;
            preview.Background = new SolidColorBrush(color);
            field.Background = new SolidColorBrush(FromHsv(hue, 1, 1));
            var opaque = Color.FromRgb(color.R, color.G, color.B);
            alphaGradient.Background = new LinearGradientBrush(Color.FromArgb(0, color.R, color.G, color.B), opaque, 0);
            alphaValue.Text = Math.Round(alpha * (100.0 / byte.MaxValue)) + "%";
            if (swatches != null) swatches.Highlight(clear ? Colors.Transparent : opaque);
            PositionMarkers();
            if (ColorPicked != null) ColorPicked(color);
        }
        private void PositionMarkers()
        {
            Canvas.SetLeft(fieldMarker, MarkerOffset(saturation, field.ActualWidth, fieldMarker.Width));
            Canvas.SetTop(fieldMarker, MarkerOffset(1 - brightness, field.ActualHeight, fieldMarker.Height));
            Canvas.SetLeft(hueMarker, MarkerOffset(hue / 360, hueStrip.ActualWidth, hueMarker.Width));
            Canvas.SetLeft(alphaMarker, MarkerOffset(alpha / (double)byte.MaxValue, alphaStrip.ActualWidth, alphaMarker.Width));
        }
        private static double MarkerOffset(double fraction, double length, double marker)
        {
            return Desktop.Clamp(fraction * length - marker / 2, 0, length - marker);
        }
        private void Pick(Grid target, Point p)
        {
            double x = Desktop.Clamp(p.X / target.ActualWidth, 0, 1);
            if (target == hueStrip) hue = 360 * x;
            else if (target == alphaStrip) alpha = (byte)Math.Round(x * byte.MaxValue);
            else { saturation = x; brightness = 1 - Desktop.Clamp(p.Y / target.ActualHeight, 0, 1); }
            if (ClearRequested && target != alphaStrip) alpha = previousAlpha;
            Refresh(FromHsv(hue, saturation, brightness, alpha), null);
        }
        private void Adjust(object sender, KeyEventArgs e)
        {
            int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
            int dy = e.Key == Key.Down ? -1 : e.Key == Key.Up ? 1 : 0;
            if (dx == 0 && dy == 0) return;
            if (sender == hueStrip) hue = (hue + dx + dy + 360) % 360;
            else if (sender == alphaStrip) {
                double percent = Math.Round(alpha * (100.0 / byte.MaxValue));
                alpha = (byte)Math.Round(Desktop.Clamp(percent + dx + dy, 0, 100) * byte.MaxValue / 100);
            }
            else { saturation = Desktop.Clamp(saturation + dx * .01, 0, 1); brightness = Desktop.Clamp(brightness + dy * .01, 0, 1); }
            if (ClearRequested && sender != alphaStrip) alpha = previousAlpha;
            Refresh(FromHsv(hue, saturation, brightness, alpha), null); e.Handled = true;
        }
        private static Color FromHsv(double hue, double s, double v, byte alpha = byte.MaxValue)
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
            return Color.FromArgb(alpha, (byte)Math.Round((r+m)*255), (byte)Math.Round((g+m)*255), (byte)Math.Round((b+m)*255));
        }
    }
}
