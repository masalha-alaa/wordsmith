using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Wordsmith
{
    internal static class NumericInput
    {
        internal static void DigitsOnly(TextBox input, int maxLength)
        {
            input.MaxLength = maxLength;
            input.AllowDrop = false;
            Func<string, bool> acceptsDigits = text => text != null &&
                input.Text.Length - input.SelectionLength + text.Length <= input.MaxLength &&
                text.All(character => character >= '0' && character <= '9');
            input.PreviewTextInput += delegate(object sender, TextCompositionEventArgs e) {
                e.Handled = !acceptsDigits(e.Text);
            };
            DataObject.AddPastingHandler(input, delegate(object sender, DataObjectPastingEventArgs e) {
                if (!acceptsDigits(e.DataObject.GetData(DataFormats.UnicodeText) as string)) e.CancelCommand();
            });
            input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Space) e.Handled = true;
            };
        }
    }
}
