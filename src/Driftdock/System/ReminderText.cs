using System.Text.RegularExpressions;

namespace Driftdock.Sys;

/// <summary>Reads a reminder typed in plain words: "pizza in 12 min", "call mum at 6pm", "bins tomorrow 8:30".</summary>
public static partial class ReminderText
{
    [GeneratedRegex(@"\bin\s+(?:(\d{1,3})|half\s+an|an?)\s*(minutes?|mins?|m|hours?|hrs?|h|days?|d)\b", RegexOptions.IgnoreCase)] private static partial Regex In();
    [GeneratedRegex(@"\b(?:(tomorrow|today|tonight)\s*)?(?:at\s+)?(\d{1,2})(?::(\d{2}))?\s*(am|pm)\b|\b(?:(tomorrow|today|tonight)\s*)?(?:at\s+)?(\d{1,2}):(\d{2})\b|\b(?:(tomorrow|today|tonight)\s+)?at\s+(\d{1,2})\b", RegexOptions.IgnoreCase)] private static partial Regex At();
    [GeneratedRegex(@"\b(tomorrow|tonight)\b", RegexOptions.IgnoreCase)] private static partial Regex Day();

    /// <summary>The text and the time, or null when no time was found (the app then asks for one).</summary>
    public static (string text, DateTime due)? Read(string typed, DateTime now)
    {
        var m = In().Match(typed);
        if (m.Success)
        {
            double n = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : m.Value.Contains("half", StringComparison.OrdinalIgnoreCase) ? .5 : 1;
            var unit = char.ToLowerInvariant(m.Groups[2].Value[0]);
            if (n == 0) return null;
            return (Rest(typed, m), now + (unit == 'm' ? TimeSpan.FromMinutes(n) : unit == 'h' ? TimeSpan.FromHours(n) : TimeSpan.FromDays(n)));
        }
        m = At().Match(typed);
        if (m.Success)
        {
            string G(params int[] i) => i.Select(x => m.Groups[x]).FirstOrDefault(g => g.Success)?.Value ?? "";
            string day = G(1, 5, 8).ToLowerInvariant(), half = m.Groups[4].Value.ToLowerInvariant();
            int h = int.Parse(G(2, 6, 9)), min = int.TryParse(G(3, 7), out var mm) ? mm : 0;
            if (min > 59 || h > 23 || half != "" && h is 0 or > 12 && half != "") return null;
            string left = Rest(typed, m);
            if (day == "" && Day().Match(left) is { Success: true } t) { day = t.Value.ToLowerInvariant(); left = Rest(left, t); }
            if (half == "pm" && h < 12) h += 12; else if (half == "am" && h == 12) h = 0;
            else if (half == "" && day == "tonight" && h is > 0 and < 12) h += 12;
            var due = now.Date.AddHours(h).AddMinutes(min);
            if (day == "tomorrow") due = due.AddDays(1);
            else if (due <= now && half == "" && h < 12 && due.AddHours(12) > now) due = due.AddHours(12);   // "at 6" in the afternoon is this evening
            else if (due <= now) due = due.AddDays(1);
            return (left, due);
        }
        m = Day().Match(typed);
        if (!m.Success) return null;
        var at = m.Value.Equals("tonight", StringComparison.OrdinalIgnoreCase) ? now.Date.AddHours(20) : now.Date.AddDays(1).AddHours(9);
        return at <= now ? null : (Rest(typed, m), at);
    }

    static string Rest(string typed, Match m)
    {
        var s = Regex.Replace(typed.Remove(m.Index, m.Length), @"\s+", " ").Trim(' ', ',', '.', '-');
        s = Regex.Replace(s, @"^remind me( to)?\s*", "", RegexOptions.IgnoreCase);
        return s.Length == 0 ? "Reminder" : char.ToUpper(s[0]) + s[1..];
    }

    public static string When(DateTime due, DateTime now)
    {
        var left = due - now;
        if (left < TimeSpan.FromMinutes(1)) return left < TimeSpan.Zero ? "now" : "in less than a minute";
        if (left < TimeSpan.FromMinutes(60)) return $"in {(int)Math.Ceiling(left.TotalMinutes)} min";
        if (due.Date == now.Date) return $"today {due:t}";
        return due.Date == now.Date.AddDays(1) ? $"tomorrow {due:t}" : $"{due:ddd d MMM} {due:t}";
    }
}
