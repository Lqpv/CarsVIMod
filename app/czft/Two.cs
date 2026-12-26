// Two.cs: the workshop's words in both languages. A text carries its Arabic and its English together (also from the
// engine's process, and in lists made at start), and the side to show is taken when it is drawn, so the language can
// be changed at any moment.
// Copyright (c) 2026 Lqpv. See the LICENSE file.
using System.Text;

namespace Czft
{
    static class Two
    {
        public static bool Ar = System.Environment.GetEnvironmentVariable("CZFT_LANG") != "en";     // (the engine is told by its caller)
        const char Open = '\uE010', Mid = '\uE011', End = '\uE012';

        public static string T(string ar, string en) { return Open + ar + Mid + en + End; }

        // The text in the language shown. Texts may stand inside one another ("not found: {0}").
        public static string S(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Open) < 0) return text;
            var b = new StringBuilder(text.Length);
            int at = 0;
            Side(text, ref at, b, true, false);
            return b.ToString();
        }

        static void Side(string t, ref int at, StringBuilder b, bool shown, bool inside)
        {
            while (at < t.Length)
            {
                char c = t[at];
                if (c == Open)
                {
                    at++;
                    Side(t, ref at, b, shown && Ar, true);
                    if (at < t.Length && t[at] == Mid) { at++; Side(t, ref at, b, shown && !Ar, true); }
                    if (at < t.Length && t[at] == End) at++;
                }
                else if (inside && (c == Mid || c == End)) return;
                else { if (shown) b.Append(c); at++; }
            }
        }
    }
}
