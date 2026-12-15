using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Cup1d;

/// <summary>
/// Cupid's maths: understands spoken maths ("what's twelve times seven", "half of 30", "square root of 81",
/// "15 percent of 200", "add 5 and 9", "subtract 3 from 10", "2 to the power of 8", "(4 + 6) / 2") and works it out.
/// </summary>
public static class MathSolver
{
    private static readonly Dictionary<string, long> Small = new()
    {
        ["zero"] = 0, ["oh"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17,
        ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fourty"] = 40, ["fifty"] = 50, ["sixty"] = 60,
        ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };
    private static readonly Dictionary<string, long> Big = new() { ["hundred"] = 100, ["thousand"] = 1000, ["million"] = 1000000, ["billion"] = 1000000000 };

    /// <summary>The answer as a sentence, or null if this isn't a maths question.</summary>
    public static string? Solve(string question)
    {
        string t = " " + question.ToLowerInvariant().Trim().TrimEnd('?', '.', '!') + " ";
        t = t.Replace("×", " * ").Replace("÷", " / ").Replace("−", " - ").Replace(",", "");
        t = Regex.Replace(t, @"\s(hey cupid|cupid|please|can you|could you|tell me|do you know|what's|whats|what is|what are|how much is|how much are|calculate|solve|work out|figure out|equals?|is equal to|the answer to|the answer of)\s", " ");
        t = Regex.Replace(t, @"\s(what's|whats|what is|how much is|calculate|solve)\s", " ");
        t = Words(t);   // number words -> digits
        string n = @"(-?\d+(?:\.\d+)?)";

        // Phrases first.
        t = Regex.Replace(t, @"\b(?:the )?square root of " + n, "sqrt($1)");
        t = Regex.Replace(t, @"\b(?:the )?cube root of " + n, "cbrt($1)");
        t = Regex.Replace(t, n + @" squared", "($1^2)");
        t = Regex.Replace(t, n + @" cubed", "($1^3)");
        t = Regex.Replace(t, n + @" ?(?:percent|%) of " + n, "($1/100*$2)");
        t = Regex.Replace(t, @"\bhalf of " + n, "($1/2)");
        t = Regex.Replace(t, @"\b(?:a )?quarter of " + n, "($1/4)");
        t = Regex.Replace(t, @"\b(?:double|twice) " + n, "($1*2)");
        t = Regex.Replace(t, @"\btriple " + n, "($1*3)");
        t = Regex.Replace(t, @"\badd " + n + @" (?:and|to|plus) " + n, "($1+$2)");
        t = Regex.Replace(t, @"\bsubtract " + n + @" from " + n, "($2-$1)");
        t = Regex.Replace(t, @"\btake (?:away )?" + n + @" from " + n, "($2-$1)");
        t = Regex.Replace(t, @"\bmultiply " + n + @" (?:by|and|times) " + n, "($1*$2)");
        t = Regex.Replace(t, @"\bdivide " + n + @" (?:by|into) " + n, "($1/$2)");
        t = Regex.Replace(t, @"\bsum of " + n + @" and " + n, "($1+$2)");
        t = Regex.Replace(t, @"\bdifference (?:between|of) " + n + @" and " + n, "($1-$2)");
        t = Regex.Replace(t, @"\bproduct of " + n + @" and " + n, "($1*$2)");

        // Operator words.
        t = Regex.Replace(t, @"\s(plus|and|add)\s", " + ");
        t = Regex.Replace(t, @"\s(minus|take away|subtract|less)\s", " - ");
        t = Regex.Replace(t, @"\s(times|multiplied by|x|multiply by)\s", " * ");
        t = Regex.Replace(t, @"\s(divided by|over|divide by|out of)\s", " / ");
        t = Regex.Replace(t, @"\s(to the power of|to the|raised to|power)\s", " ^ ");
        t = Regex.Replace(t, @"\s(mod|modulo|remainder)\s", " % ");
        t = t.Replace("open bracket", "(").Replace("close bracket", ")");
        t = t.Trim();

        // Only digits, operators, brackets and our two functions may be left, with at least one operation.
        if (!Regex.IsMatch(t, @"^[\d\s\.\+\-\*/\^%\(\)a-z]*$")) return null;
        string bare = Regex.Replace(t, @"sqrt|cbrt", "");
        if (Regex.IsMatch(bare, "[a-z]")) return null;
        if (!Regex.IsMatch(t, @"[\+\-\*/\^%]|sqrt|cbrt") || !Regex.IsMatch(t, @"\d")) return null;
        if (Regex.IsMatch(t, @"^-?\d+(\.\d+)?$")) return null;

        double v;
        try { v = new Parser(t).Run(); }
        catch (DivideByZeroException) { return "You can't divide by zero!"; }
        catch (Exception) { return null; }
        if (double.IsNaN(v) || double.IsInfinity(v)) return "That one doesn't have a normal answer.";
        return Pretty(t) + " is " + Num(v) + ".";
    }

    public static string Num(double d)
    {
        if (Math.Abs(d - Math.Round(d)) < 1e-9 && Math.Abs(d) < 1e15) return ((long)Math.Round(d)).ToString("#,0", CultureInfo.InvariantCulture);
        return Math.Round(d, 4).ToString("#,0.####", CultureInfo.InvariantCulture);
    }

    // "12*7" -> "12 times 7" (so Cupid says what it worked out)
    private static string Pretty(string expr)
    {
        string s = Regex.Replace(expr, @"\((-?[\d.]+)/100\*(-?[\d.]+)\)", "$1 percent of $2");
        s = Regex.Replace(s, @"\((-?[\d.]+)/2\)", "half of $1");
        s = s.Replace("sqrt(", "the square root of (").Replace("cbrt(", "the cube root of (");
        s = Regex.Replace(s, @"\s*\*\s*", " times ");
        s = Regex.Replace(s, @"\s*/\s*", " divided by ");
        s = Regex.Replace(s, @"\s*\+\s*", " plus ");
        s = Regex.Replace(s, @"(?<=[\d\)])\s*-\s*", " minus ");
        s = Regex.Replace(s, @"\s*\^\s*2(?!\d)", " squared");
        s = Regex.Replace(s, @"\s*\^\s*", " to the power of ");
        s = Regex.Replace(s, @"\s*%\s*", " mod ");
        // drop brackets that only wrap one number
        s = Regex.Replace(s, @"\((-?\d+(?:\.\d+)?)\)", "$1");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;
    }

    // ---- number words to digits: "two hundred and five" -> 205, "three point five" -> 3.5 ----
    private static string Words(string text)
    {
        var tokens = Regex.Split(text.Trim(), @"\s+").ToList();
        var outp = new List<string>();
        int i = 0;
        while (i < tokens.Count)
        {
            string w = tokens[i].Replace("-", " ").Trim();
            if (w.Contains(' ')) { tokens.RemoveAt(i); tokens.InsertRange(i, w.Split(' ')); continue; }
            if (!IsNumWord(w)) { outp.Add(tokens[i]); i++; continue; }
            long total = 0, cur = 0;
            int j = i;
            bool any = false;
            while (j < tokens.Count)
            {
                string x = tokens[j];
                if (Small.TryGetValue(x, out long sv)) { cur += sv; any = true; j++; }
                else if (x == "hundred" && any) { cur = Math.Max(1, cur) * 100; j++; }
                else if (Big.TryGetValue(x, out long bv) && any) { total += Math.Max(1, cur) * bv; cur = 0; j++; }
                else if (x == "and" && any && j + 1 < tokens.Count && Small.ContainsKey(tokens[j + 1]) && (j > 0 && (tokens[j - 1] == "hundred" || Big.ContainsKey(tokens[j - 1])))) j++;
                else break;
            }
            string num = (total + cur).ToString(CultureInfo.InvariantCulture);
            // decimals: "point five" / "point two five"
            if (j < tokens.Count && tokens[j] == "point" && j + 1 < tokens.Count && Small.TryGetValue(tokens[j + 1], out _))
            {
                var sb = new StringBuilder(num + ".");
                j++;
                while (j < tokens.Count && Small.TryGetValue(tokens[j], out long d) && d < 10) { sb.Append(d); j++; }
                num = sb.ToString();
            }
            if (i > 0 && tokens[i - 1] == "negative") { outp.RemoveAt(outp.Count - 1); num = "-" + num; }
            outp.Add(num);
            i = j;
        }
        return " " + string.Join(" ", outp) + " ";
    }

    private static bool IsNumWord(string w) => Small.ContainsKey(w) && w != "oh";

    // ---- a small calculator: + - * / % ^, brackets, sqrt(), cbrt(), and minus signs ----
    private sealed class Parser
    {
        private readonly string s;
        private int p;
        public Parser(string text) { s = text.Replace(" ", ""); }

        public double Run()
        {
            double v = Sum();
            if (p != s.Length) throw new FormatException();
            return v;
        }

        private double Sum()
        {
            double v = Product();
            while (p < s.Length && (s[p] == '+' || s[p] == '-'))
            {
                char op = s[p++];
                double r = Product();
                v = op == '+' ? v + r : v - r;
            }
            return v;
        }

        private double Product()
        {
            double v = Power();
            while (p < s.Length && (s[p] == '*' || s[p] == '/' || s[p] == '%' || s[p] == '('))
            {
                char op = s[p] == '(' ? '*' : s[p++];   // "2(3+4)" means times
                double r = Power();
                if ((op == '/' || op == '%') && Math.Abs(r) < 1e-12) throw new DivideByZeroException();
                v = op == '*' ? v * r : op == '/' ? v / r : v % r;
            }
            return v;
        }

        private double Power()
        {
            double b = Unary();
            if (p < s.Length && s[p] == '^') { p++; double e = Power(); return Math.Pow(b, e); }
            return b;
        }

        private double Unary()
        {
            if (p < s.Length && s[p] == '-') { p++; return -Unary(); }
            if (p < s.Length && s[p] == '+') { p++; return Unary(); }
            return Atom();
        }

        private double Atom()
        {
            if (s.Length - p >= 5 && (s.Substring(p, 5) == "sqrt(" || s.Substring(p, 5) == "cbrt("))
            {
                bool sq = s[p] == 's';
                p += 4;
                double inner = Atom();
                return sq ? Math.Sqrt(inner) : Math.Cbrt(inner);
            }
            if (p < s.Length && s[p] == '(')
            {
                p++;
                double v = Sum();
                if (p >= s.Length || s[p] != ')') throw new FormatException();
                p++;
                return v;
            }
            int start = p;
            while (p < s.Length && (char.IsDigit(s[p]) || s[p] == '.')) p++;
            if (start == p) throw new FormatException();
            return double.Parse(s[start..p], CultureInfo.InvariantCulture);
        }
    }
}
