using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Driftdock.Sys;

public class ReminderTests
{
    static readonly DateTime Now = new(2026, 12, 19, 15, 0, 0);   // a Saturday afternoon
    [Theory]
    [InlineData("pizza in 12 min", "Pizza", "2026-12-19 15:12")]
    [InlineData("in 2 hours check the oven", "Check the oven", "2026-12-19 17:00")]
    [InlineData("stretch in half an hour", "Stretch", "2026-12-19 15:30")]
    [InlineData("stretch in an hour", "Stretch", "2026-12-19 16:00")]
    [InlineData("remind me to call mum at 6pm", "Call mum", "2026-12-19 18:00")]
    [InlineData("call mum at 6", "Call mum", "2026-12-19 18:00")]
    [InlineData("bins tomorrow 8:30", "Bins", "2026-12-20 08:30")]
    [InlineData("bins at 8:30 tomorrow", "Bins", "2026-12-20 08:30")]
    [InlineData("movie tonight at 9", "Movie", "2026-12-19 21:00")]
    [InlineData("movie at 9 tonight", "Movie", "2026-12-19 21:00")]
    [InlineData("wake up at 7am", "Wake up", "2026-12-20 07:00")]
    [InlineData("pay rent tomorrow", "Pay rent", "2026-12-20 09:00")]
    [InlineData("meeting 14:00", "Meeting", "2026-12-20 14:00")]
    [InlineData("in 5 min", "Reminder", "2026-12-19 15:05")]
    [InlineData("snack at 12am", "Snack", "2026-12-20 00:00")]
    // hours and minutes together
    [InlineData("oven in 1 hour 30 minutes", "Oven", "2026-12-19 16:30")]
    [InlineData("oven in 1 hour and 30 min", "Oven", "2026-12-19 16:30")]
    [InlineData("oven in 2 hrs, 5 mins", "Oven", "2026-12-19 17:05")]
    [InlineData("oven in 1 hour, and 30 minutes", "Oven", "2026-12-19 16:30")]
    [InlineData("in 1 hour, run 30 minutes", "Run 30 minutes", "2026-12-19 16:00")]
    [InlineData("oven in 1h 30m", "Oven", "2026-12-19 16:30")]
    [InlineData("in an hour and 15 minutes call mum", "Call mum", "2026-12-19 16:15")]
    [InlineData("in 0 hours 20 minutes tea", "Tea", "2026-12-19 15:20")]
    [InlineData("oven in an hour and a half", "Oven", "2026-12-19 16:30")]
    [InlineData("oven in 2 hours and a half", "Oven", "2026-12-19 17:30")]
    [InlineData("egg in a minute and a half", "Egg", "2026-12-19 15:01:30")]
    [InlineData("in a day and a half plants", "Plants", "2026-12-21 03:00")]
    // a number that says something else stays in the text
    [InlineData("run 30 minutes at 6pm", "Run 30 minutes", "2026-12-19 18:00")]
    [InlineData("in 1 hour run 30 minutes", "Run 30 minutes", "2026-12-19 16:00")]
    [InlineData("in 1 hour and run 30 minutes", "And run 30 minutes", "2026-12-19 16:00")]
    [InlineData("in an hour 20 minute nap", "20 minute nap", "2026-12-19 16:00")]
    [InlineData("in 10 min 30 min walk", "30 min walk", "2026-12-19 15:10")]
    [InlineData("in 2 days 30 minutes run", "30 minutes run", "2026-12-21 15:00")]
    [InlineData("in 1 hour 2 eggs", "2 eggs", "2026-12-19 16:00")]
    [InlineData("in 2 hours read friday report", "Read friday report", "2026-12-19 17:00")]
    public void Reads(string typed, string text, string due) => Assert.Equal((text, DateTime.Parse(due)), ReminderText.Read(typed, Now));
    [Theory]
    [InlineData("buy milk")]
    [InlineData("buy 12 eggs")]
    [InlineData("at 25:00 x")]
    [InlineData("x 13pm")]
    [InlineData("x 10:75")]
    [InlineData("in 0 min x")]
    [InlineData("dentist on friday")]
    [InlineData("friday report")]
    [InlineData("")]
    public void AsksWhenThereIsNoTime(string typed) => Assert.Null(ReminderText.Read(typed, Now));

    static readonly DateTime Monday = new(2026, 12, 21, 12, 0, 0);
    [Theory]
    [InlineData("dentist on friday at 3pm", "Dentist", "2026-12-25 15:00")]
    [InlineData("on Friday at 3pm dentist", "Dentist", "2026-12-25 15:00")]
    [InlineData("remind me on friday at 3pm to call mum", "Call mum", "2026-12-25 15:00")]
    [InlineData("on friday call mum at 3pm", "Call mum", "2026-12-25 15:00")]
    [InlineData("dentist at 3pm on friday", "Dentist", "2026-12-25 15:00")]
    [InlineData("dentist next friday 15:00", "Dentist", "2026-12-25 15:00")]
    [InlineData("dentist on next friday, at 15:00", "Dentist", "2026-12-25 15:00")]
    [InlineData("dentist this fri at 3pm", "Dentist", "2026-12-25 15:00")]
    [InlineData("dentist friday 3pm", "Dentist", "2026-12-25 15:00")]
    [InlineData("dentist thurs 3pm", "Dentist", "2026-12-24 15:00")]
    [InlineData("dentist 3pm friday", "Dentist", "2026-12-25 15:00")]
    [InlineData("dentist tuesday at 8", "Dentist", "2026-12-22 08:00")]
    [InlineData("brunch on sun at 11am", "Brunch", "2026-12-27 11:00")]
    [InlineData("report by friday at 3pm", "Report", "2026-12-25 15:00")]
    [InlineData("party friday night at 9", "Party", "2026-12-25 21:00")]
    [InlineData("run on friday morning at 7", "Run", "2026-12-25 07:00")]
    [InlineData("read friday report on wednesday at 3pm", "Read friday report", "2026-12-23 15:00")]
    // today's own weekday: today while there is time, or else a week later
    [InlineData("gym on monday at 6pm", "Gym", "2026-12-21 18:00")]
    [InlineData("gym on monday at 6", "Gym", "2026-12-21 18:00")]
    [InlineData("gym on monday at 9am", "Gym", "2026-12-28 09:00")]
    [InlineData("gym on monday morning at 9", "Gym", "2026-12-28 09:00")]
    [InlineData("gym next monday at 6pm", "Gym", "2026-12-28 18:00")]
    // as before: here the weekday belongs to the text, or another day was named
    [InlineData("read friday report at 3pm", "Read friday report", "2026-12-21 15:00")]
    [InlineData("friday report at 3pm", "Friday report", "2026-12-21 15:00")]
    [InlineData("ask about friday at 3pm", "Ask about friday", "2026-12-21 15:00")]
    [InlineData("ask about next friday at 3pm", "Ask about next friday", "2026-12-21 15:00")]
    [InlineData("go over friday's plan at 3pm", "Go over friday's plan", "2026-12-21 15:00")]
    [InlineData("work on friday's plan at 3pm", "Work on friday's plan", "2026-12-21 15:00")]
    [InlineData("see where the cat sat at 3pm", "See where the cat sat", "2026-12-21 15:00")]
    [InlineData("money at 3pm", "Money", "2026-12-21 15:00")]
    [InlineData("prepare friday meeting tomorrow at 3pm", "Prepare friday meeting", "2026-12-22 15:00")]
    public void ReadsAWeekday(string typed, string text, string due) => Assert.Equal((text, DateTime.Parse(due), Every.Once), ReminderText.ReadAll(typed, Monday));
}

public class RepeatTests
{
    static readonly DateTime Now = new(2026, 12, 19, 15, 0, 0);   // a Saturday afternoon
    [Theory]
    [InlineData("vitamins every day at 9am", "Vitamins", "2026-12-20 09:00", Every.Day)]
    [InlineData("vitamins every day at 9", "Vitamins", "2026-12-20 09:00", Every.Day)]
    [InlineData("walk every evening at 7", "Walk", "2026-12-19 19:00", Every.Day)]
    [InlineData("every day vitamins", "Vitamins", "2026-12-20 09:00", Every.Day)]
    [InlineData("stretch every evening", "Stretch", "2026-12-19 18:00", Every.Day)]
    [InlineData("stand up every weekday 10:30", "Stand up", "2026-12-21 10:30", Every.Weekday)]
    [InlineData("bins every monday at 18:00", "Bins", "2026-12-21 18:00", Every.Week)]
    [InlineData("call mum every saturday at 6pm", "Call mum", "2026-12-19 18:00", Every.Week)]
    [InlineData("call mum every saturday at 1pm", "Call mum", "2026-12-26 13:00", Every.Week)]
    [InlineData("pizza in 12 min", "Pizza", "2026-12-19 15:12", Every.Once)]
    [InlineData("report for friday every day at 9", "Report for friday", "2026-12-20 09:00", Every.Day)]
    [InlineData("check friday every day at 9", "Check friday", "2026-12-20 09:00", Every.Day)]
    public void Reads(string typed, string text, string due, Every every) => Assert.Equal((text, DateTime.Parse(due), every), ReminderText.ReadAll(typed, Now));
    [Theory] [InlineData("buy milk")] [InlineData("water every plant")] public void StillAsks(string typed) => Assert.Null(ReminderText.ReadAll(typed, Now));

    static DateTime? Next(string due, Every e, string now) => ReminderText.Next(new(Guid.Empty, "x", DateTime.Parse(due), e), DateTime.Parse(now));
    [Fact] public void ComesBack()
    {
        Assert.Null(Next("2026-12-19 09:00", Every.Once, "2026-12-19 09:01"));
        Assert.Equal(DateTime.Parse("2026-12-20 09:00"), Next("2026-12-19 09:00", Every.Day, "2026-12-19 09:01"));
        Assert.Equal(DateTime.Parse("2026-12-24 09:00"), Next("2026-12-19 09:00", Every.Day, "2026-12-23 12:00"));      // the PC was off for days: once, not four times
        Assert.Equal(DateTime.Parse("2026-12-21 09:00"), Next("2026-12-18 09:00", Every.Weekday, "2026-12-18 09:01"));  // Friday, then Monday
        Assert.Equal(DateTime.Parse("2026-12-28 18:00"), Next("2026-12-21 18:00", Every.Week, "2026-12-21 18:00"));
        Assert.Equal(DateTime.Parse("2027-01-04 18:00"), Next("2026-12-21 18:00", Every.Week, "2026-12-28 18:00"));     // answered exactly on the next one
    }
    [Fact] public void OldAndNewSettingsBothRead()
    {
        var d = Directory.CreateTempSubdirectory("driftdock-store-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(d, "settings.json"), """{ "Reminders": [ { "Id": "6f9619ff-8b86-d011-b42d-00c04fc964ff", "Text": "Old", "Due": "2026-12-20T09:00:00" } ] }""");
            var s = new Store(d); Assert.Equal(Every.Once, s.Now.Reminders.Single().Every); Assert.Empty(s.Now.Kept);
            s.Set(x => x with { Kept = ["my address"], Reminders = [new(Guid.NewGuid(), "New", DateTime.Now, Every.Weekday)] });
            var again = new Store(d); Assert.Equal(["my address"], again.Now.Kept); Assert.Equal(Every.Weekday, again.Now.Reminders.Single().Every);
        }
        finally { Directory.Delete(d, true); }
    }
}

public class SumTests
{
    [Theory]
    [InlineData("12*4.5", "54")] [InlineData("(3+4)/2", "3.5")] [InlineData("2+3*4", "14")] [InlineData("10-4-3", "3")] [InlineData("100-20-30", "50")] [InlineData("1000-50", "950")] [InlineData("2^3^2", "512")] [InlineData("-2^2", "-4")]
    [InlineData("20% of 80", "16")] [InlineData("50+10%", "55")] [InlineData("80-25%", "60")] [InlineData("200*10%", "20")] [InlineData("1,250 * 2", "2500")] [InlineData("3 x 4", "12")]
    [InlineData("0.1+0.2", "0.3")] [InlineData("=7*6=", "42")] [InlineData("10/4", "2.5")] [InlineData("(1+2", "3")] [InlineData("100000*100000", "10000000000")] [InlineData("5*-3", "-15")]
    public void Works(string typed, string answer) => Assert.Equal(answer, Sums.Answer(typed));
    [Theory]
    [InlineData("")] [InlineData("42")] [InlineData("-5")] [InlineData("notepad")] [InlineData("7 zip")] [InlineData("5/0")] [InlineData("5+")] [InlineData("2026-12-21")] [InlineData("12/24/2026")] [InlineData("2026-12")] [InlineData("555-123-4567")]
    [InlineData("1.2.3+4")] [InlineData("3 4+1")] [InlineData("9^9^9^9")] [InlineData("()")] [InlineData("c++")] [InlineData("notes 2+2")]
    public void IsNotASum(string typed) => Assert.Null(Sums.Answer(typed));
    [Fact] public void DeepBracketsDoNotCrash() => Assert.Null(Sums.Answer(new string('(', 90) + "1+1"));
    [Fact] public void TheAnswerComesFirstInSearch() => Assert.Equal("54", Search.Apps("12*4.5")[0].Answer);
}

public class PaletteTests
{
    static byte[] Dots(params (int n, byte r, byte g, byte b)[] c) => c.SelectMany(x => Enumerable.Repeat(new byte[] { x.b, x.g, x.r, 255 }, x.n).SelectMany(v => v)).ToArray();
    [Fact] public void RedOnBlackIsRed() { var a = Palette.From(Dots((700, 0, 0, 0), (300, 200, 10, 12))).Accent; Assert.True(a.R > 200 && a.R > a.G + 60 && a.R > a.B + 60); }
    [Fact] public void BlueWins() { var a = Palette.From(Dots((600, 10, 50, 220), (100, 220, 30, 30))).Accent; Assert.True(a.B > a.R + 40); }
    [Fact] public void GreyHasNoColour() => Assert.Equal(Scheme.Neutral, Palette.From(Dots((500, 120, 120, 120), (500, 20, 20, 20))));
    [Fact] public void MoonlightIsCoolAndIconsDoNotCount()
    {
        var s = Palette.From(Dots((700, 10, 12, 12), (200, 60, 72, 72), (90, 200, 240, 232), (3, 250, 30, 30)));
        Assert.NotEqual(Scheme.Neutral, s); Assert.True(s.Accent.G > s.Accent.R + 8 && s.Accent.B > s.Accent.R + 8);
    }
    [Fact] public void NothingIsNeutral() => Assert.Equal(Scheme.Neutral, Palette.From([]));
    [Fact] public void EveryHueReadsOnGlass()
    {
        for (int h = 0; h < 360; h += 5)
        {
            double r = h * Math.PI / 180; byte C(double o) => (byte)Math.Clamp(128 + 127 * Math.Cos(r - o), 0, 255);
            var s = Palette.From(Dots((100, C(0), C(2.094), C(4.189))));
            Assert.True((Palette.Luminance(s.Accent) + .05) / (Palette.Luminance(s.Tint) + .05) > 4.5, $"hue {h}");
        }
    }
    [Fact] public void TwoColouredPictureGivesBoth()
    {
        var s = Palette.From(Dots((500, 220, 20, 20), (300, 20, 40, 220)));
        Assert.True(s.Accent.R > s.Accent.B && s.Accent2.B > s.Accent2.R);
    }
    [Fact] public void BrightPictureGetsMoreCover() => Assert.True(Palette.From(Dots((900, 250, 250, 250), (100, 250, 60, 60))).Cover > Palette.From(Dots((900, 5, 5, 5), (100, 200, 20, 20))).Cover);
    [Fact] public void AnyOwnGradientStaysReadable()
    {
        for (int r = 0; r < 256; r += 51) for (int g = 0; g < 256; g += 51) for (int b = 0; b < 256; b += 51)
        {
            var s = Palette.FromPair(new((byte)r, (byte)g, (byte)b), new((byte)b, (byte)r, (byte)g));
            foreach (var t in new[] { s.Tint, s.Tint2 }) Assert.True(1.05 / (Palette.Luminance(t) + .05) > 7, $"{r} {g} {b}");
            Assert.True((Palette.Luminance(s.Accent) + .05) / (Palette.Luminance(s.Tint) + .05) > 2.5, $"accent {r} {g} {b}");
        }
    }
    [Theory] [InlineData("#F05C62", true)] [InlineData(" f05c62", true)] [InlineData("#F05", false)] [InlineData("red", false)] [InlineData("-12345", false)] [InlineData(null, false)]
    public void ReadsColourCodes(string? t, bool ok) => Assert.Equal(ok, Rgb.Read(t) is not null);
}

public class SearchTests
{
    static Found A(string n) => new(n, "App", n, true);
    [Fact] public void BestFirst() => Assert.Equal(["Spotify", "Open Spot", "Hotspot"], Search.Rank([A("Hotspot"), A("Open Spot"), A("Spotify"), A("Paint")], "spot").Select(a => a.Name));
    [Fact] public void Initials() => Assert.Equal("Visual Studio Code", Search.Rank([A("Visual Studio Code"), A("Notes")], "vsc").Single().Name);
    [Fact] public void EmptyFindsNothing() => Assert.Empty(Search.Rank([A("x")], "  "));
    [Fact] public void TypedMarksCannotChangeTheQuestion()
    {
        var q = Search.Query("a' OR 1=1 -- \"x")!;
        Assert.DoesNotContain("--", q); Assert.Contains("\"a*\"", q); Assert.Contains("\"11*\"", q);
        Assert.Null(Search.Query("'\"*;--"));
    }
}

public class FullScreenTests
{
    static Native.RECT R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
    static readonly Native.RECT S = R(0, 0, 2560, 1440), W = R(0, 0, 2560, 1392);
    [Fact] public void Game() => Assert.Equal(Front.FullScreen, FullScreen.Judge(S, S, W, false, false));
    [Fact] public void MaximizedBrowser() => Assert.Equal(Front.Maximized, FullScreen.Judge(R(-8, -8, 2568, 1400), S, W, true, true));
    [Fact] public void MaximizedWithHiddenTaskbar() => Assert.Equal(Front.Maximized, FullScreen.Judge(R(-8, -8, 2568, 1448), S, S, true, true));
    [Fact] public void FullScreenVideo() => Assert.Equal(Front.FullScreen, FullScreen.Judge(S, S, W, true, false));
    [Fact] public void MaximizedOverTheWholeScreen() => Assert.Equal(Front.Maximized, FullScreen.Judge(S, S, S, true, true));
    [Fact] public void Window() => Assert.Equal(Front.Normal, FullScreen.Judge(R(100, 100, 900, 700), S, W, false, true));
}

public class ClipTests
{
    static Clip T(string s) => new(s, null, null, DateTime.Now);
    [Fact] public void SameTextMovesUp() { var c = new Clips(); c.Add(T("a")); c.Add(T("b")); c.Add(T("a")); Assert.Equal(["a", "b"], c.All.Select(x => x.Text)); }
    [Fact] public void KeepsAFew() { var c = new Clips(); for (int i = 0; i < 60; i++) c.Add(T("" + i)); Assert.Equal(Clips.Most, c.All.Count); Assert.Equal("59", c.All[0].Text); }
    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing", 1, true)]
    [InlineData("CanIncludeInClipboardHistory", 0, true)]
    [InlineData("CanIncludeInClipboardHistory", 1, false)]
    public void PasswordManagersAreLeftAlone(string mark, int v, bool hidden)
    {
        var d = new DataObject(); d.SetData(DataFormats.UnicodeText, "secret"); d.SetData(mark, new MemoryStream(BitConverter.GetBytes(v)));
        Assert.Equal(hidden, Clips.IsPrivate(d));
    }
}

public class StoreTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("dd").FullName;
    public void Dispose() => Directory.Delete(_d, true);
    [Fact] public void Remembers() { new Store(_d).Set(s => s with { VideoMode = true, Reminders = [new(Guid.NewGuid(), "x", DateTime.Now)] }); var b = new Store(_d).Now; Assert.True(b.VideoMode); Assert.Single(b.Reminders); }
    [Fact] public void BrokenFileIsKeptAside() { File.WriteAllText(_d + "/settings.json", "{oops"); Assert.True(new Store(_d).Now.DockOn); Assert.True(File.Exists(_d + "/settings.json.broken")); }
    [Fact] public async Task WaitsWhenSomethingElseReadsTheFile()
    {
        var s = new Store(_d); s.Set(x => x with { VideoMode = true });
        var open = new FileStream(_d + "/settings.json", FileMode.Open, FileAccess.Read, FileShare.Read); var let = Task.Run(async () => { await Task.Delay(50); open.Dispose(); });
        s.Set(x => x with { DockOn = false }); await let; Assert.False(new Store(_d).Now.DockOn);
    }
    string F => _d + "/settings.json";
    /// <summary>Settings with one reminder, read once more so there is a copy from that start.</summary>
    void Good() { new Store(_d).Set(s => s with { VideoMode = true, FilesPinned = true, Pins = [new("Mine", "mine.exe")], Reminders = [new(Guid.NewGuid(), "x", DateTime.Now)] }); _ = new Store(_d); }
    [Theory] [InlineData("")] [InlineData("\0\0\0\0\0\0\0\0")] [InlineData("{\"DockOn\": true, \"Remi")] [InlineData("null")]
    public void ADamagedFileCostsNothing(string left)
    {
        Good(); File.WriteAllText(F, left); var s = new Store(_d); Assert.True(s.Now.VideoMode); Assert.Single(s.Now.Reminders); Assert.Equal("Mine", s.Now.Pins!.Single().Name); Assert.Equal(left, File.ReadAllText(F + ".broken"));
        Assert.Single(new Store(_d).Now.Reminders);   // the damaged one never takes the place of the copy
        s.Set(x => x with { DockOn = false }); var b = new Store(_d).Now; Assert.False(b.DockOn); Assert.Single(b.Reminders);
    }
    [Fact] public async Task TheCopyIsWaitedForToo()
    {
        Good(); File.WriteAllText(F, ""); var open = new FileStream(F + ".bak", FileMode.Open, FileAccess.Read, FileShare.None); var let = Task.Run(async () => { await Task.Delay(200); open.Dispose(); });
        Assert.Single(new Store(_d).Now.Reminders); await let;
    }
    [Theory] [InlineData("")] [InlineData("\0\0\0\0")] public void ADamagedFileWithoutACopyStartsAfresh(string left)
    {
        File.WriteAllText(F, left); var s = new Store(_d); Assert.Equal(new Settings().HotkeyKey, s.Now.HotkeyKey); s.Set(x => x with { VideoMode = true }); Assert.True(new Store(_d).Now.VideoMode);
    }
    [Fact] public async Task AFileThatIsShutForAMomentIsWaitedFor()
    {
        Good(); File.Delete(F + ".bak"); var open = new FileStream(F, FileMode.Open, FileAccess.Read, FileShare.None); var let = Task.Run(async () => { await Task.Delay(200); open.Dispose(); });
        Assert.Single(new Store(_d).Now.Reminders); await let;
    }
    [Theory] [InlineData(true)] [InlineData(false)] public void AFileThatStaysShutIsNeverWrittenOver(bool copy)
    {
        Good(); if (!copy) File.Delete(F + ".bak"); var was = File.ReadAllText(F); Store s; int told = 0;
        using (new FileStream(F, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            s = new Store(_d); s.Changed += () => told++; Assert.Equal(copy ? 1 : 0, s.Now.Reminders.Count); Assert.False(s.Again());
        }
        s.Set(x => x with { Pins = [], FilesPinned = true }); Assert.Equal(was, File.ReadAllText(F));   // what Driftdock does by itself at the start
        Assert.True(s.Again()); Assert.Equal(2, told); Assert.Single(s.Now.Reminders); Assert.Equal("Mine", s.Now.Pins!.Single().Name); Assert.False(s.Again());
        s.Set(x => x with { DockOn = false }); Assert.False(new Store(_d).Now.DockOn);
    }
    [Fact] public void NoFileAtAllIsANewStart() { var s = new Store(_d); Assert.Empty(s.Now.Reminders); Assert.False(s.Again()); s.Set(x => x with { VideoMode = true }); Assert.True(new Store(_d).Now.VideoMode); }
    [Fact] public void EmptyWordsInTheFile() { File.WriteAllText(_d + "/settings.json", "{\"Reminders\":null}"); Assert.Empty(new Store(_d).Now.Reminders); }
}

public class UpdateTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("dd").FullName;
    public void Dispose() => Directory.Delete(_d, true);
    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(f(r)); }
    static readonly byte[] File1 = Encoding.ASCII.GetBytes("installer");
    static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static string Json(string tag = "v9.1.0", string? url = null, string? hash = null, string draft = "false") =>
        $$"""{"draft":{{draft}},"prerelease":false,"tag_name":"{{tag}}","assets":[{"name":"Driftdock-Setup-{{tag.TrimStart('v')}}.exe","size":9,"digest":"sha256:{{hash ?? Sha(File1)}}","browser_download_url":"{{url ?? $"https://github.com/{Updates.Repo}/releases/download/{tag}/Driftdock-Setup-{tag.TrimStart('v')}.exe"}}"}]}""";
    static Release? R(string j) => Updates.Read(Encoding.UTF8.GetBytes(j));

    [Fact] public void ReadsAGoodRelease() => Assert.Equal(new Version(9, 1, 0), R(Json())!.Version);
    [Fact] public void OtherAddressIsRefused() => Assert.Null(R(Json(url: "https://example.com/Driftdock-Setup-9.1.0.exe")));
    [Fact] public void NoHashIsRefused() => Assert.Null(R(Json(hash: "")));
    [Theory] [InlineData("9.1.0")] [InlineData("v9.1")] [InlineData("v9.1.0-beta")] [InlineData("v../../x")] public void OddTagsAreRefused(string t) => Assert.Null(R(Json(t)));
    [Fact] public void DraftIsRefused() => Assert.Null(R(Json(draft: "true")));
    [Fact] public void NonsenseIsRefused() { Assert.Null(R("[]")); Assert.Null(R("hello")); Assert.Null(R("{}")); }
    [Fact] public async Task OldReleaseIsNotNewer()
    {
        var u = new Updates(() => new Fake(_ => new(HttpStatusCode.OK) { Content = new StringContent(Json("v0.9.0")) }));
        Assert.Equal(UpdateAnswer.Newest, (await u.Ask(new(0, 10, 0))).Item1); Assert.Equal(UpdateAnswer.Newer, (await u.Ask(new(0, 8, 9))).Item1);
    }
    [Fact] public async Task OfflineIsNoAnswer() => Assert.Equal(UpdateAnswer.NoAnswer, (await new Updates(() => new Fake(_ => throw new HttpRequestException())).Ask(new(0, 1, 0))).Item1);
    [Theory] [InlineData("installer", true)] [InlineData("tampered!", false)] [InlineData("far too long", false)] [InlineData("short", false)]
    public async Task OnlyTheRightFileIsKept(string body, bool ok)
    {
        var u = new Updates(() => new Fake(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(body)) }));
        var f = await u.Download(R(Json())!, _d);
        Assert.Equal(ok, f is not null); Assert.Equal(ok ? 1 : 0, Directory.GetFiles(_d).Length);
    }

    /// <summary>Gives its bytes one by one with a pause before each, and then nothing more, like a connection that died without a word.</summary>
    sealed class Slow(byte[] b, int pause, bool dies) : Stream
    {
        int _at;
        public override async ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken c = default) { if (_at == b.Length) { if (dies) await Task.Delay(-1, c); return 0; } await Task.Delay(pause, c); to.Span[0] = b[_at++]; return 1; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => throw new NotSupportedException(); public override long Position { get => _at; set => throw new NotSupportedException(); }
        public override void Flush() { } public override int Read(byte[] a, int o, int n) => throw new NotSupportedException(); public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] a, int o, int n) => throw new NotSupportedException();
    }
    static Updates From(byte[] b, int pause, bool dies, int patience) => new(() => new Fake(_ => new(HttpStatusCode.OK) { Content = new StreamContent(new Slow(b, pause, dies)) })) { Patience = TimeSpan.FromMilliseconds(patience) };
    [Fact] public async Task ADownloadThatStopsIsGivenUpAndCanBeTriedAgain()
    {
        Assert.Null(await From(File1[..4], 1, true, 300).Download(R(Json())!, _d).WaitAsync(TimeSpan.FromSeconds(10))); Assert.Empty(Directory.GetFiles(_d));
        Assert.NotNull(await From(File1, 1, false, 5000).Download(R(Json())!, _d));
    }
    [Fact] public async Task ASlowOneMayTakeItsTime() => Assert.NotNull(await From(File1, 150, false, 1000).Download(R(Json())!, _d));   // longer than its patience altogether, never in between
    [Fact] public async Task ClosingSettingsStopsIt()
    {
        using var stop = new CancellationTokenSource(200); Assert.Null(await From(File1[..4], 1, true, 60_000).Download(R(Json())!, _d, null, stop.Token).WaitAsync(TimeSpan.FromSeconds(10))); Assert.Empty(Directory.GetFiles(_d));
    }
    [Fact] public void KnowsItsOwnReminders()
    {
        Assert.Equal(new Version(0, 8, 0), Updates.Noted("Driftdock 0.8.0 is out: open Settings to update")); Assert.Equal(new Version(1, 2, 3), Updates.Noted(Updates.Note(new(1, 2, 3))));
        foreach (var own in new[] { "Driftdock ", "Driftdock", "Driftdock demo for Sam", "Driftdock 0.8.0 is out", "Driftdock 0.8.0 is out: open Settings to update!", "Tell Sam Driftdock 0.8.0 is out: open Settings to update", "" }) Assert.Null(Updates.Noted(own));
    }
}

public class EndTaskTests
{
    /// <summary>A real program that hangs on purpose (its window is never shown, so it takes nothing from you): it stops answering, and End task still ends it.</summary>
    [Fact] public void EndsAProgramThatHangs()
    {
        var ps = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = 'dd-hang-test'; $null = $f.Handle; Start-Sleep 600\"") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            nint w = 0; for (int i = 0; i < 300 && w == 0; i++) { Thread.Sleep(50); w = Driftdock.Sys.Native.FindWindowW(null, "dd-hang-test"); }
            Assert.NotEqual(0, w); Assert.Equal(ps.Id, AppWindows.Owner(w));
            Assert.Equal(1, AppWindows.End([w])); Assert.True(ps.WaitForExit(5000));
        }
        finally { if (!ps.HasExited) ps.Kill(); }
    }
    [Theory] [InlineData("explorer")] [InlineData("driftdock")] [InlineData("applicationframehost")] [InlineData("")]
    public void NeverEndsWindowsOwnParts(string name) => Assert.True(AppWindows.Kept(name));
    [Fact] public void LeavesExplorerAlone() { var w = Driftdock.Sys.Native.FindWindowW("Shell_TrayWnd", null); Assert.Equal(0, AppWindows.End([w])); }
}
