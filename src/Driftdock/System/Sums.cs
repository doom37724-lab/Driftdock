using System.Globalization;
using System.Text.RegularExpressions;

namespace Driftdock.Sys;

/// <summary>Works out a sum typed into search: "12*4.5", "(3+4)/2", "20% of 80", "50+10%". Anything else is not a sum.</summary>
public static partial class Sums
{
    [GeneratedRegex(@"^\d{4}([-/.])\d{1,2}\1\d{1,2}$|^\d{1,2}([-/.])\d{1,2}\2\d{4}$|^(19|20)\d{2}-(0[1-9]|1[0-2])$|^\+?(\d{1,3}-)?\d{3}-\d{3,4}(-\d{4})$")] private static partial Regex DateOrPhone();
    [GeneratedRegex(@"(?<=\d),(?=\d{3}(\D|$))")] private static partial Regex Thousands();

    /// <summary>The answer, or null when it isn't a sum (a word, a lone number, a date, or something like 5/0).</summary>
    public static string? Answer(string typed)
    {
        var t = typed.Trim().TrimStart('=').TrimEnd('=').Trim().ToLowerInvariant();
        if (t.Length is 0 or > 100 || DateOrPhone().IsMatch(t)) return null;
        t = Regex.Replace(t, @"(?<=[\d)%])\s*(x|\u00D7)\s*(?=[\d(.])", "*").Replace('\u00F7', '/').Replace('\u2212', '-');
        t = Regex.Replace(t, @"(?<=%)\s*of\s+", "*"); t = Thousands().Replace(t, "");
        if (!t.All(c => char.IsAsciiDigit(c) || "+-*/^%(). ".Contains(c)) || !t.Any(char.IsAsciiDigit)) return null;
        if (!Regex.IsMatch(t, @"[\d)%]\s*[-+*/^]|%")) return null;   // only a number
        try
        {
            var p = new Parser(t); var v = p.Sum(); if (!p.AtEnd) return null;
            return Math.Round(v, 10).ToString("0.##########", CultureInfo.InvariantCulture);
        }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException) { return null; }
    }

    sealed class Parser(string t)
    {
        int _at, _deep;
        char Now { get { while (_at < t.Length && t[_at] == ' ') _at++; return _at < t.Length ? t[_at] : '\0'; } }
        public bool AtEnd => Now == '\0';
        bool Take(char c) { if (Now != c) return false; _at++; return true; }

        public decimal Sum()
        {
            if (++_deep > 40) throw new FormatException();
            var (v, _) = Times();
            while (Now is '+' or '-')
            {
                int sign = t[_at++] == '+' ? 1 : -1; var (b, percent) = Times();
                v += sign * (percent ? v * b : b);   // 50+10% is 55, like on a calculator
            }
            _deep--; return v;
        }
        (decimal v, bool percent) Times()
        {
            var (v, percent) = Power();
            while (Now is '*' or '/') { bool times = t[_at++] == '*'; var b = Power().v; v = times ? v * b : v / b; percent = false; }
            return (v, percent);
        }
        (decimal v, bool percent) Power()
        {
            if (Take('-')) { var (n, p) = Power(); return (-n, p); }
            if (Take('+')) return Power();
            var v = One(); bool percent = false;
            if (Take('^')) { if (++_deep > 40) throw new FormatException(); v = (decimal)Math.Pow((double)v, (double)Power().v); _deep--; }
            if (Take('%')) { v /= 100; percent = true; }
            return (v, percent);
        }
        decimal One()
        {
            if (Take('(')) { var v = Sum(); return Take(')') || AtEnd ? v : throw new FormatException(); }   // the last ) may still be coming
            _ = Now; int from = _at; while (_at < t.Length && (char.IsAsciiDigit(t[_at]) || t[_at] == '.')) _at++;
            return decimal.Parse(t.AsSpan(from, _at - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
    }
}
