using System;
using System.Collections.Generic;
using System.Linq;

namespace Wordsmith
{
    // The picker, Space shortcuts and equation reader use the same vocabulary.
    internal static class MathSymbols
    {
        internal sealed class Section
        {
            internal readonly string Title;
            internal readonly Dictionary<string, string> Items = new Dictionary<string, string>();
            internal Section(string title) { Title = title; }
            internal Section(string title, string entries) : this(title)
            {
                foreach (var entry in entries.Split(' ')) Items.Add(entry.Substring(1), entry.Substring(0, 1));
            }
        }

        internal static readonly Section[] Sections = {
            new Section("Operators", "±pm ∓mp ×times ÷div ⋅cdot ∗ast ∘circ √sqrt ∞infty ∑sum ∏prod ∫int ∬iint ∭iiint ∮oint ∂partial ∇nabla %percent °degree ′prime"),
            new Section("Relations", "≠neq ≈approx ≡equiv ≤leq ≥geq ≪ll ≫gg ∝propto ≅cong ∼sim ≃simeq ⊥perp ∥parallel ∠angle △triangle …ldots ⋯cdots"),
            new Section("Greek", "αalpha βbeta γgamma δdelta εepsilon ζzeta ηeta θtheta ιiota κkappa λlambda μmu νnu ξxi οomicron πpi ρrho σsigma τtau υupsilon φphi χchi ψpsi ωomega ϵvarepsilon ϑvartheta ϕvarphi ςvarsigma"),
            new Section("Greek capitals", "ΑAlpha ΒBeta ΓGamma ΔDelta ΕEpsilon ΖZeta ΗEta ΘTheta ΙIota ΚKappa ΛLambda ΜMu ΝNu ΞXi ΟOmicron ΠPi ΡRho ΣSigma ΤTau ΥUpsilon ΦPhi ΧChi ΨPsi ΩOmega"),
            new Section("Arrows", "→to ←leftarrow ↔leftrightarrow ⇒Rightarrow ⇐Leftarrow ⇔Leftrightarrow ↑uparrow ↓downarrow ↦mapsto ↗nearrow ↘searrow ↕updownarrow"),
            new Section("Sets and logic", "∈in ∉notin ∋ni ⊂subset ⊃supset ⊆subseteq ⊇supseteq ∪cup ∩cap ∅emptyset ∀forall ∃exists ¬neg ∧land ∨lor ℕN ℤZ ℚQ ℝR ℂC")
        };

        private static readonly Dictionary<string, string> shortcuts = new Dictionary<string, string> {
            { "<=>", "⇔" }, { "<->", "↔" }, { "=>", "⇒" }, { "->", "→" }, { "<-", "←" },
            { ">=", "≥" }, { "<=", "≤" }, { "!=", "≠" }, { "+-", "±" }, { "-+", "∓" }
        };
        // Match <-> before <- and <=> before <= in equation source.
        private static readonly string[] operators = shortcuts.Keys.OrderByDescending(key => key.Length).ToArray();
        private static readonly Dictionary<string, string> commands = Sections.SelectMany(s => s.Items)
            .ToDictionary(item => item.Key, item => item.Value);

        static MathSymbols()
        {
            commands.Add("rightarrow", "→");
            commands.Add("le", "≤");
            commands.Add("ge", "≥");
            commands.Add("ne", "≠");
            commands.Add("dots", "…");
        }

        internal static string Symbol(string name)
        {
            string value;
            return commands.TryGetValue(name, out value) ? value : null;
        }

        internal static IEnumerable<Section> ReplacementGroups()
        {
            var shorthand = new Section("Shorthand operators");
            foreach (var pair in shortcuts) shorthand.Items.Add(pair.Key, pair.Value);
            yield return shorthand;

            // Include aliases without duplicating buttons in the symbol picker.
            var names = commands.ToLookup(pair => pair.Value, pair => pair.Key);
            foreach (var group in Sections.GroupBy(s => ReplacementTitle(s.Title))) {
                var section = new Section(group.Key);
                // Keep lowercase and uppercase Greek commands next to each other.
                var symbols = group.SelectMany(s => s.Items)
                    .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .SelectMany(pair => pair.Select(item => item.Value));
                foreach (var symbol in symbols)
                    foreach (var name in names[symbol])
                        section.Items.Add(@"\" + name, symbol);
                yield return section;
            }
        }

        private static string ReplacementTitle(string title)
        {
            switch (title) {
                case "Operators": return "Mathematical operators";
                case "Relations": return "Relations and geometry";
                case "Greek": case "Greek capitals": return "Greek letters";
                default: return title;
            }
        }

        internal static string ReadOperator(string source, ref int position)
        {
            foreach (string key in operators) {
                if (source[position] != key[0] || source.Length - position < key.Length) continue;
                if (string.CompareOrdinal(source, position, key, 0, key.Length) != 0) continue;
                position += key.Length;
                return shortcuts[key];
            }
            return null;
        }

        internal static string Replacement(string text, int end, out int start)
        {
            start = end;
            while (start > 0 && end - start < 24 && char.IsLetter(text[start - 1])) start--;
            if (start > 0 && text[start - 1] == '\\') {
                --start;
                if (start > 0 && text[start - 1] == '\\') return null;
                return Symbol(text.Substring(start + 1, end - start - 1));
            }
            for (int length = Math.Min(operators[0].Length, end); length >= 2; length--) {
                start = end - length;
                string value;
                if (shortcuts.TryGetValue(text.Substring(start, length), out value)) return value;
            }
            return null;
        }

        // Ordinary annotations remain editable Unicode text. Equations use
        // raised and lowered layout boxes for arbitrary expressions instead.
        private const string Plain = "0123456789+-=()abcdefghijklmnopqrstuvwxyz";
        private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼⁽⁾ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖqʳˢᵗᵘᵛʷˣʸᶻ";
        private const string Lowered = "₀₁₂₃₄₅₆₇₈₉₊₋₌₍₎ₐbcdₑfgₕᵢⱼₖₗₘₙₒₚqᵣₛₜᵤᵥwₓyz";

        internal static string Script(string value, bool upper)
        {
            var map = upper ? Raised : Lowered;
            bool restore = value.All(c => Plain.IndexOf(c) < 0 || map.Contains(c));
            var result = value.ToCharArray();
            for (int i = 0; i < result.Length; i++) {
                char c = result[i];
                int index = Plain.IndexOf(c);
                if (index < 0) index = Raised.IndexOf(c);
                if (index < 0) index = Lowered.IndexOf(c);
                if (index < 0 || map[index] == Plain[index]) continue;
                result[i] = restore && map[index] == c ? Plain[index] : map[index];
            }
            return new string(result);
        }
    }
}
