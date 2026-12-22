using System;
using System.Collections.Generic;
using System.Linq;

namespace Wordsmith
{
    // Offsets refer to the original TextBox string, including CRLF and both delimiters.
    internal struct InlineMath
    {
        internal int Start, End;
        internal bool Closed;
        internal bool Contains(int caret) { return Start < caret && (Closed ? caret < End : caret <= End); }

        internal static bool HasMarkup(string text)
        {
            return text.Contains(@"\$") || Scan(text).Any(span => span.Closed);
        }

        // Keep offsets identical to the editor for underlines, suggestions and undo.
        internal static string Prose(string text)
        {
            char[] masked = null;
            foreach (var span in Scan(text)) {
                if (masked == null) masked = text.ToCharArray();
                for (int i = span.Start; i < span.End; i++) masked[i] = ' ';
            }
            return masked == null ? text : new string(masked);
        }

        internal static IEnumerable<InlineMath> Scan(string text)
        {
            if (text.IndexOf('$') < 0) yield break;
            int start = -1;
            for (int i = 0; i <= text.Length; i++) {
                if (i == text.Length || text[i] == '\r' || text[i] == '\n') {
                    if (start >= 0 && !LooksLikePrice(text, start + 1, i))
                        yield return new InlineMath { Start = start, End = i };
                    start = -1;
                    continue;
                }
                if (text[i] == '\\' && i + 1 < text.Length && (text[i + 1] == '$' || text[i + 1] == '\\')) {
                    i++;
                    continue;
                }
                if (text[i] != '$') continue;
                if (start >= 0) {
                    // In "$5 and $10" the second dollar is another price, not a closing delimiter.
                    bool newAmount = i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]) &&
                        (char.IsDigit(text[i + 1]) || char.IsWhiteSpace(text[i - 1])) && LooksLikePrice(text, start + 1, i);
                    if (!newAmount) {
                        yield return new InlineMath { Start = start, End = i + 1, Closed = true };
                        start = -1;
                        continue;
                    }
                    start = -1;
                }
                if (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])) continue;
                if (text[i + 1] == '$') { i++; continue; }
                start = i;
            }
        }

        private static bool LooksLikePrice(string text, int start, int end)
        {
            if (!char.IsDigit(text[start])) return false;
            int i = start;
            while (i < end && (char.IsDigit(text[i]) || text[i] == '.' || text[i] == ',')) i++;
            if (i == end) return true;
            if (text[i] == '-' || text[i] == '–') return i + 1 == end;
            if (!char.IsWhiteSpace(text[i])) return false;
            while (i < end && char.IsWhiteSpace(text[i])) i++;
            return i == end || char.IsLetter(text[i]);
        }
    }
}
