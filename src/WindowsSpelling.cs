using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Wordsmith
{
    internal sealed class SpellingIssue
    {
        internal int Start;
        internal string Word, Language;
        internal string[] Suggestions;
        internal int End { get { return Start + Word.Length; } }
    }

    // One bounded cache per Wordsmith session. Repeated occurrences and repeated
    // clicks while Windows is still working share the same lookup.
    internal sealed class SpellingSuggestions
    {
        private readonly Dictionary<Tuple<string, string>, Task<string[]>> lookups =
            new Dictionary<Tuple<string, string>, Task<string[]>>();

        internal Task<string[]> For(SpellingIssue issue)
        {
            if (issue.Suggestions != null) return Task.FromResult(issue.Suggestions);
            var key = Tuple.Create(issue.Language, issue.Word);
            Task<string[]> lookup;
            if (!lookups.TryGetValue(key, out lookup) || lookup.IsFaulted) {
                if (lookups.Count >= 256) lookups.Remove(lookups.Keys.First());
                lookup = Task.Run(() => WindowsSpelling.Suggest(issue));
                lookups[key] = lookup;
            }
            return lookup;
        }
    }

    // Use the installed Windows providers. Keep the COM interfaces on the checking
    // thread and return only plain text and UTF-16 offsets to the editor.
    internal static class WindowsSpelling
    {
        // spellcheck.h, in vtable order
        [ComImport, Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")]
        private class FactoryClass { }

        [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellCheckerFactory
        {
            IEnumString SupportedLanguages();
            bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string tag);
            ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string tag);
        }

        [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellChecker
        {
            [return: MarshalAs(UnmanagedType.LPWStr)] string LanguageTag();
            IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
            IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
        }

        [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumSpellingError
        {
            ISpellingError Next();
        }

        [ComImport, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellingError
        {
            int StartIndex();
            int Length();
            int CorrectiveAction();
            [return: MarshalAs(UnmanagedType.LPWStr)] string Replacement();
        }

        private static readonly object checkGate = new object();
        private static readonly Regex words = new Regex(@"(?<![\p{L}\p{M}\p{N}_])\p{L}[\p{L}\p{M}]*(?:['’]\p{L}[\p{L}\p{M}]*)*(?![\p{L}\p{M}\p{N}_])");

        // Include every character that can join or suppress a match, including
        // combining marks, apostrophes, and digits in identifiers.
        private static bool WordPart(char c)
        {
            return c == '_' || c == '\'' || c == '’' ||
                char.GetUnicodeCategory(c) <= System.Globalization.UnicodeCategory.OtherNumber;
        }

        internal static void ExpandRange(string text, ref int start, ref int end)
        {
            while (start > 0 && WordPart(text[start - 1])) start--;
            while (end < text.Length && WordPart(text[end])) end++;
        }

        internal static IEnumerable<Match> Words(string text, int start, int end)
        {
            for (var match = words.Match(text, start, end - start); match.Success; match = match.NextMatch())
                if (match.Length <= 128) yield return match;
        }

        internal static string Language(char letter, string keyboard)
        {
            string primary = keyboard.Split('-')[0];
            if (letter >= '\u0590' && letter <= '\u05ff') return primary == "he" ? keyboard : "he-IL";
            if (letter >= '\u0600' && letter <= '\u08ff')
                return primary == "ar" || primary == "fa" || primary == "ur" ? keyboard : "ar-SA";
            if (letter <= '\u024f' && (primary == "ar" || primary == "he" || primary == "fa" || primary == "ur"))
                return "en-US";
            return keyboard;
        }

        // Slow providers can take seconds to generate alternatives. Only ask for
        // suggestions when the user opens a word's menu, outside the check queue.
        internal static string[] Suggest(SpellingIssue issue)
        {
            var result = new List<string>();
            ISpellCheckerFactory factory = null;
            ISpellChecker checker = null;
            IEnumString choices = null;
            try {
                factory = (ISpellCheckerFactory)new FactoryClass();
                checker = factory.CreateSpellChecker(issue.Language);
                choices = checker.Suggest(issue.Word);
                var next = new string[1];
                while (result.Count < 5 && choices.Next(1, next, IntPtr.Zero) == 0)
                    if (!string.IsNullOrWhiteSpace(next[0])) result.Add(next[0]);
            } catch (COMException) {
                // A provider may disappear after we checked this word.
            } finally {
                if (choices != null) Marshal.ReleaseComObject(choices);
                if (checker != null) Marshal.ReleaseComObject(checker);
                if (factory != null) Marshal.ReleaseComObject(factory);
            }
            return result.ToArray();
        }

        private enum Correction { None, Suggest, Replace, Delete }

        private static bool Misspelled(ISpellChecker checker, string word, out string[] replacement)
        {
            replacement = null;
            var errors = checker.Check(word);
            ISpellingError error = null;
            try {
                error = errors.Next();
                if (error == null || error.StartIndex() != 0 || error.Length() != word.Length) return false;
                var action = (Correction)error.CorrectiveAction();
                if (action == Correction.Replace) replacement = new[] { error.Replacement() };
                return action == Correction.Suggest || action == Correction.Replace;
            } finally {
                if (error != null) Marshal.ReleaseComObject(error);
                Marshal.ReleaseComObject(errors);
            }
        }

        internal static List<SpellingIssue> Check(IEnumerable<string> candidates, string keyboard,
            CancellationToken cancel)
        {
            var result = new List<SpellingIssue>();
            lock (checkGate) {
                if (cancel.IsCancellationRequested) return result;
                ISpellCheckerFactory factory = null;
                try {
                    factory = (ISpellCheckerFactory)new FactoryClass();
                    foreach (var group in candidates.GroupBy(word => Language(word[0], keyboard))) {
                        if (cancel.IsCancellationRequested) break;
                        try {
                            CheckLanguage(factory, group, result, cancel);
                        } catch (COMException) {
                            // Other installed languages can still be checked.
                        }
                    }
                } catch (COMException) {
                    // The Windows spelling service is optional.
                } finally { if (factory != null) Marshal.ReleaseComObject(factory); }
            }
            return result;
        }

        private static void CheckLanguage(ISpellCheckerFactory factory, IGrouping<string, string> group,
            List<SpellingIssue> result, CancellationToken cancel)
        {
            string tag = group.Key;
            if (!factory.IsSupported(tag)) {
                if (!tag.StartsWith("en-", StringComparison.OrdinalIgnoreCase) || !factory.IsSupported("en-US")) return;
                tag = "en-US";
            }
            var checker = factory.CreateSpellChecker(tag);
            try {
                foreach (string word in group) {
                    if (cancel.IsCancellationRequested) break;
                    string[] replacement;
                    if (Misspelled(checker, word, out replacement))
                        result.Add(new SpellingIssue { Word = word, Language = tag, Suggestions = replacement });
                }
            } finally { Marshal.ReleaseComObject(checker); }
        }
    }
}
