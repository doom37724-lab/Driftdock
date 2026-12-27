using System.Text.RegularExpressions;

namespace Driftdock.Sys;

/// <summary>Reads a reminder typed in plain words: "pizza in 12 min", "call mum at 6pm", "bins tomorrow 8:30".</summary>
public static partial class ReminderText
{
    [GeneratedRegex(@"\bin\s+(?:(\d{1,3})|(?<half>half)\s+an|an?)\s*(minutes?|mins?|m|hours?|hrs?|h|days?|d)\b(?:(\s+and\s+a\s+half\b)|(?<=h|hrs?|hours?)\s*,?\s*(?:and\b)?\s*(\d{1,3})\s*(?:minutes|minute(?!\s+\w)|mins?|m)\b)?", RegexOptions.IgnoreCase)] private static partial Regex In();   // not "in an hour 20 minute nap"
    [GeneratedRegex(@"\b(?:(tomorrow|today|tonight)\s*)?(?:at\s+)?(\d{1,2})(?::(\d{2}))?\s*(am|pm)\b|\b(?:(tomorrow|today|tonight)\s*)?(?:at\s+)?(\d{1,2}):(\d{2})\b|\b(?:(tomorrow|today|tonight)\s+)?at\s+(\d{1,2})\b", RegexOptions.IgnoreCase)] private static partial Regex At();
    [GeneratedRegex(@"\b(tomorrow|tonight)\b", RegexOptions.IgnoreCase)] private static partial Regex Day();
    // "about friday" and "until friday" say what it is about, not when; "every fri" asks for something this can't do
    [GeneratedRegex(@"(?<!\b(?:on|by|next|this|about|for|from|until|till|before|after|every|each|other)\s+)\b((?:(?:on|by|next|this)\s+)*)((?:mon|tues|wednes|thurs|fri|satur|sun)day|mon|tues?|wed|thu(?:rs?)?|fri|sat|sun)\b(?!['\u2019-])(?:\s+(morning|afternoon|evening|night)\b)?", RegexOptions.IgnoreCase)] private static partial Regex Weekday();

    [GeneratedRegex(@"\b(?:every|each)\s+(day|morning|evening|weekday|workday|week|(?:mon|tues|wednes|thurs|fri|satur|sun)day)s?\b", RegexOptions.IgnoreCase)] private static partial Regex Again();

    /// <summary>Like <see cref="Read"/>, and also "every day at 9", "every weekday 7:30" and "every monday at 18:00". Without a time that is 9 in the morning.</summary>
    public static (string text, DateTime due, Every every)? ReadAll(string typed, DateTime now)
    {
        var m = Again().Match(typed);
        if (!m.Success) return Read(typed, now) is var (t, d) ? (t, d, Every.Once) : null;
        var word = m.Groups[1].Value.ToLowerInvariant(); var left = typed.Remove(m.Index, m.Length);
        // Read as if the day had just begun: "every day at 9" typed at noon means 9 in the morning, not tonight.
        if (Read(left, In().IsMatch(left) ? now : now.Date, false) is var (text, due))
        {
            if (word == "evening" && due.Hour < 12) due = due.AddHours(12);
            if (due <= now) due = due.AddDays(1);
        }
        else
        {
            text = Rest(left, Match.Empty); due = now.Date.AddHours(word == "evening" ? 18 : 9); if (due <= now) due = due.AddDays(1);
        }
        if (word is "weekday" or "workday") return (text, Skip(due), Every.Weekday);
        if (word == "week") return (text, due, Every.Week);
        if (!Enum.TryParse<DayOfWeek>(word, true, out var on)) return (text, due, Every.Day);
        while (due.DayOfWeek != on) due = due.AddDays(1);
        return (text, due, Every.Week);
    }
    static DateTime Skip(DateTime d) { while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1); return d; }

    /// <summary>When a repeating reminder comes next, after now: days the PC was off are skipped. Null for a reminder that comes once.</summary>
    public static DateTime? Next(Reminder r, DateTime now)
    {
        if (r.Every == Every.Once) return null;
        int step = r.Every == Every.Week ? 7 : 1; var due = r.Due.AddDays(step);
        if (due <= now) due = due.AddDays(Math.Ceiling((now - due).TotalDays / step) * step);
        if (due <= now) due = due.AddDays(step);
        return r.Every == Every.Weekday ? Skip(due) : due;
    }
    public static string Often(Reminder r) => r.Every switch { Every.Day => ", every day", Every.Weekday => ", every weekday", Every.Week => $", every {r.Due:dddd}", _ => "" };

    /// <summary>The text and the time, or null when no time was found (the app then asks for one).</summary>
    /// <param name="weekdays">Whether "on friday" counts; not in a reminder that repeats, which has its own day</param>
    public static (string text, DateTime due)? Read(string typed, DateTime now, bool weekdays = true)
    {
        var m = In().Match(typed);
        if (m.Success)
        {
            double n = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : m.Groups["half"].Success ? .5 : 1;
            var unit = char.ToLowerInvariant(m.Groups[2].Value[0]);
            if (m.Groups[3].Success) n += .5;
            var wait = (unit == 'm' ? TimeSpan.FromMinutes(n) : unit == 'h' ? TimeSpan.FromHours(n) : TimeSpan.FromDays(n)) + TimeSpan.FromMinutes(m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0);
            return wait == TimeSpan.Zero ? null : (Rest(typed, m), now + wait);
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
            var on = day == "" && weekdays ? On(typed, m) : null; int ahead = 0;
            if (on is not null)
            {
                left = Rest(on.Index < m.Index ? typed.Remove(m.Index, m.Length).Remove(on.Index, on.Length) : typed.Remove(on.Index, on.Length).Remove(m.Index, m.Length), Match.Empty);
                while (!now.AddDays(ahead).DayOfWeek.ToString().StartsWith(on.Groups[2].Value[..3], StringComparison.OrdinalIgnoreCase)) ahead++;
                if (ahead == 0 && on.Groups[1].Value.Contains("next", StringComparison.OrdinalIgnoreCase)) ahead = 7;
                if (half == "" && on.Groups[3].Success) { half = on.Groups[3].Value.Equals("morning", StringComparison.OrdinalIgnoreCase) ? "am" : "pm"; if (half == "pm" && h is > 0 and < 12) h += 12; }
            }
            if (half == "pm" && h < 12) h += 12; else if (half == "am" && h == 12) h = 0;
            else if (half == "" && day == "tonight" && h is > 0 and < 12) h += 12;
            var due = now.Date.AddHours(h).AddMinutes(min);
            if (day == "tomorrow") due = due.AddDays(1);
            else if (ahead > 0) due = due.AddDays(ahead);
            else if (due <= now && half == "" && h < 12 && due.AddHours(12) > now) due = due.AddHours(12);   // "at 6" in the afternoon is this evening
            else if (due <= now) due = due.AddDays(on is null ? 1 : 7);
            return (left, due);
        }
        m = Day().Match(typed);
        if (!m.Success) return null;
        var at = m.Value.Equals("tonight", StringComparison.OrdinalIgnoreCase) ? now.Date.AddHours(20) : now.Date.AddDays(1).AddHours(9);
        return at <= now ? null : (Rest(typed, m), at);
    }

    /// <summary>The weekday that says when: right next to the time, or anywhere with "on", "next" or "this". In "read friday report at 3pm" it only belongs to the text.</summary>
    static Match? On(string typed, Match time)
    {
        var all = Weekday().Matches(typed).Where(w => w.Groups[1].Length > 0 || w.Groups[2].Value.ToLowerInvariant() is not ("sat" or "sun" or "wed")).ToList();   // "the cat sat at 3pm"
        bool Beside(int a, int b) => a <= b && typed[a..b].All(c => c is ' ' or ',');
        return all.Find(w => Beside(w.Index + w.Length, time.Index)) ?? all.Find(w => Beside(time.Index + time.Length, w.Index)) ?? all.Find(w => w.Groups[1].Length > 0 && !w.Groups[1].Value.StartsWith("by", StringComparison.OrdinalIgnoreCase));
    }

    static string Rest(string typed, Match m)
    {
        var s = Regex.Replace((m.Success ? typed.Remove(m.Index, m.Length) : typed), @"\s+", " ").Trim(' ', ',', '.', '-');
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
