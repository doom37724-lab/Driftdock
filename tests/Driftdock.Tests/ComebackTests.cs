using Driftdock.Sys;

public class ComebackTests
{
    static readonly TimeSpan Short = TimeSpan.FromMinutes(1), Long = TimeSpan.FromHours(5);

    [Fact] public void Closed_on_purpose_stays_closed() { Assert.Null(Comeback.Next(true, false, Short, 0)); Assert.Null(Comeback.Next(true, false, Long, 3)); }
    [Fact] public void Signing_out_stays_closed() => Assert.Null(Comeback.Next(false, true, Long, 0));
    [Fact] public void Comes_back_three_times_in_a_row_and_then_stops()
    {
        int times = 0; for (int i = 1; i <= Comeback.Most; i++) { times = Comeback.Next(false, false, Short, times)!.Value; Assert.Equal(i, times); }
        Assert.Null(Comeback.Next(false, false, Short, times));
    }
    [Fact] public void Counts_from_new_after_it_ran_well() { Assert.Equal(1, Comeback.Next(false, false, Comeback.Settled, 3)); Assert.Equal(1, Comeback.Next(false, false, Long, 2)); }

    [Theory]
    [InlineData("", 0)] [InlineData("--back", 0)] [InlineData("--back 2", 2)] [InlineData("123 --back 3", 3)] [InlineData("--back x", 0)] [InlineData("--back -5", 0)] [InlineData("--back 99", 3)]
    public void Reads_the_number(string line, int times) => Assert.Equal(times, Comeback.Times(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Fact] public void Every_kind_of_end_has_words()
    {
        Assert.Contains("another program", Comeback.Meaning(-1)); Assert.Contains("another program", Comeback.Meaning(1)); Assert.Contains("nobody", Comeback.Meaning(0));
        Assert.Contains("memory error", Comeback.Meaning(unchecked((int)0xC0000005))); Assert.Contains("errors.log", Comeback.Meaning(unchecked((int)0xE0434352)));
        Assert.Contains("unknown", Comeback.Meaning(77)); Assert.NotEmpty(Comeback.Meaning(null));
    }
    static bool CalledOff(Func<bool> signingOut, bool letGo = false) { using var go = new ManualResetEvent(letGo); return Comeback.CalledOff(signingOut, go, TimeSpan.FromMilliseconds(400)); }
    [Fact] public void A_stopped_shutdown_brings_it_back() => Assert.True(CalledOff(() => false));
    [Fact] public void Waits_as_long_as_Windows_is_signing_out()
    {
        var t = System.Diagnostics.Stopwatch.StartNew(); Assert.True(CalledOff(() => t.ElapsedMilliseconds is < 300 or > 500 and < 900)); Assert.True(t.ElapsedMilliseconds >= 1000, $"{t.ElapsedMilliseconds}");   // the calm in between was too short to count
    }
    [Fact] public async Task Quit_is_final_while_it_waits()
    {
        Assert.False(CalledOff(() => false, true)); Comeback.LetGo();   // nobody waits: nothing happens
        using var w = Comeback.Waiting(); Assert.False(w.WaitOne(0)); var late = Task.Run(async () => { await Task.Delay(150); Comeback.LetGo(); });
        Assert.False(Comeback.CalledOff(() => true, w, TimeSpan.FromSeconds(30))); await late;
    }
    [Fact] public void The_next_wait_starts_fresh() { using (var w = Comeback.Waiting()) { Comeback.LetGo(); Assert.True(w.WaitOne(0)); } using var next = Comeback.Waiting(); Assert.False(next.WaitOne(0)); }
    [Fact] public void Says_how_long() { Assert.Equal("5 s", Comeback.Words(TimeSpan.FromSeconds(5))); Assert.Equal("12 min", Comeback.Words(TimeSpan.FromMinutes(12.5))); Assert.Equal("26 h 3 min", Comeback.Words(new(1, 2, 3, 4))); Assert.Equal("0 s", Comeback.Words(TimeSpan.FromSeconds(-9))); }
}
