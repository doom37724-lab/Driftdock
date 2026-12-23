using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Driftdock.Sys;

public enum Ask { Status, Open, Start, Graphics, Scene, Video, Volume, Mute }
/// <param name="Page">For Open: which page of the pill</param>
/// <param name="Step">For Volume: how many percent up or down</param>
public sealed record Order(Ask What, int Page = 0, int Step = 0, string App = "", Scene? Scene = null);

/// <summary>
/// Lets another program of the same person on this PC, like D6Deck's keys, press Driftdock's buttons. It is a line inside
/// Windows, not on the network, and knows only the short list below: nothing that opens files, runs programs or types.
/// </summary>
public sealed class Remote(Func<Order, object> answer) : IDisposable
{
    public static string Name => (App.Test ? "Driftdock-Test-" : "Driftdock-") + Process.GetCurrentProcess().SessionId;
    static readonly string[] Pages = ["music", "search", "files", "notes", "quick", "weather"];
    const int Longest = 200; readonly CancellationTokenSource _end = new();

    public static Order? Read(string line)
    {
        var w = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); if (line.Length > Longest) return null;
        return w switch
        {
            ["status"] => new(Ask.Status), ["start"] => new(Ask.Start), ["graphics"] => new(Ask.Graphics), ["video"] => new(Ask.Video), ["scene"] => new(Ask.Scene),
            ["open", var p] when Array.IndexOf(Pages, p) is >= 0 and var i => new(Ask.Open, i),
            ["scene", var s] when !char.IsDigit(s[0]) && Enum.TryParse<Scene>(s, true, out var scene) => new(Ask.Scene, Scene: scene),
            ["volume", var n, var app] when int.TryParse(n, System.Globalization.NumberStyles.AllowLeadingSign, null, out var step) && Math.Abs(step) <= 100 => new(Ask.Volume, Step: step, App: app),
            ["mute", ..] when w.Length > 1 => new(Ask.Mute, App: string.Join(' ', w[1..])),
            _ => null
        };
    }
    /// <summary>The app whose name was meant: the same name first, else one that has it in its name.</summary>
    internal static AppSound? Find(IReadOnlyList<AppSound> all, string name) => all.FirstOrDefault(a => a.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) ?? all.FirstOrDefault(a => a.Name.Contains(name, StringComparison.CurrentCultureIgnoreCase));

    public void Start() => _ = Task.Run(async () =>
    {
        int fails = 0;
        while (!_end.IsCancellationRequested)
        {
            try
            {
                using var p = new NamedPipeServerStream(Name, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await p.WaitForConnectionAsync(_end.Token); fails = 0;
                using var soon = CancellationTokenSource.CreateLinkedTokenSource(_end.Token); soon.CancelAfter(2000);   // one that connects and says nothing can't keep others waiting
                var got = new byte[Longest + 2]; int n = 0; while (n < got.Length && Array.IndexOf(got, (byte)'\n', 0, n) < 0) { int k = await p.ReadAsync(got.AsMemory(n), soon.Token); if (k == 0) break; n += k; }
                int end = Array.IndexOf(got, (byte)'\n', 0, n);
                object say = end >= 0 && Read(Encoding.UTF8.GetString(got, 0, end)) is { } o ? answer(o) : new { ok = false, why = "unknown" };
                await p.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(say) + "\n"), soon.Token); await Task.Run(p.WaitForPipeDrain).WaitAsync(soon.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException) { if (++fails == 5) Log.Write("D6Deck can't reach Driftdock", ex); try { await Task.Delay(Math.Min(fails, 30) * 1000, _end.Token); } catch (OperationCanceledException) { } }
        }
    });
    public void Dispose() => _end.Cancel();
}
