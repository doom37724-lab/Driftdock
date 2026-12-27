using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Driftdock.Sys;

public sealed record Release(Version Version, string SetupUrl, string Sha256, long Size);
public enum UpdateAnswer { NoAnswer, Newest, Newer }

/// <summary>
/// Asks GitHub for the newest Driftdock and, only when told to, downloads its installer. Sends nothing but the question.
/// The installer is taken only from this project's own releases, and is thrown away unless its SHA-256 matches.
/// </summary>
public sealed class Updates(Func<HttpMessageHandler>? handler = null)
{
    public const string Repo = "doom37724-lab/Driftdock";
    public const string Page = $"https://github.com/{Repo}/releases/latest";
    const string Latest = $"https://api.github.com/repos/{Repo}/releases/latest", Downloads = $"https://github.com/{Repo}/releases/download/";
    const long Biggest = 250_000_000;

    public static Version Mine { get; } = typeof(Updates).Assembly.GetName().Version is { } v ? new(v.Major, v.Minor, v.Build) : new(0, 0, 0);

    /// <summary>The reminder about a new version, and back: the version such a reminder is about, or null for the owner's own words.</summary>
    internal static string Note(Version v) => $"Driftdock {v} is out: open Settings to update";
    internal static Version? Noted(string text) => text.StartsWith("Driftdock ", StringComparison.Ordinal) && Version.TryParse(text.Split(' ')[1], out var v) && text == Note(v) ? v : null;

    /// <summary>A download that brings nothing for this long has stopped.</summary>
    internal TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(30);

    HttpClient Client()
    {
        var c = new HttpClient(handler?.Invoke() ?? new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10) }, true);
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Driftdock");
        return c;
    }

    public async Task<(UpdateAnswer, Release?)> Ask(Version mine)
    {
        try
        {
            using var c = Client(); c.Timeout = TimeSpan.FromSeconds(12); c.MaxResponseContentBufferSize = 512 * 1024;
            using var r = await c.GetAsync(Latest);
            if (r.StatusCode != HttpStatusCode.OK) return (UpdateAnswer.NoAnswer, null);
            var rel = Read(await r.Content.ReadAsByteArrayAsync());
            return rel is null ? (UpdateAnswer.NoAnswer, null) : rel.Version > mine ? (UpdateAnswer.Newer, rel) : (UpdateAnswer.Newest, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { return (UpdateAnswer.NoAnswer, null); }
    }

    /// <summary>Takes only a plain "v1.2.3" release with one installer from our own page and the SHA-256 GitHub worked out for it.</summary>
    internal static Release? Read(byte[] json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var o = d.RootElement;
            if (o.GetProperty("draft").GetBoolean() || o.GetProperty("prerelease").GetBoolean()) return null;
            var tag = o.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith('v') || tag.Count(ch => ch == '.') != 2 || !tag[1..].All(ch => ch is '.' or >= '0' and <= '9') || !Version.TryParse(tag[1..], out var v)) return null;
            foreach (var a in o.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() != $"Driftdock-Setup-{v}.exe") continue;
                var url = a.GetProperty("browser_download_url").GetString() ?? ""; var hash = a.GetProperty("digest").GetString() ?? ""; var size = a.GetProperty("size").GetInt64();
                if (url != $"{Downloads}{tag}/Driftdock-Setup-{v}.exe" || !hash.StartsWith("sha256:") || hash.Length != 71 || !hash[7..].All(char.IsAsciiHexDigit) || size is <= 0 or > Biggest) return null;
                return new(v, url, hash[7..], size);
            }
            return null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>The checked installer, ready to run, or null when the download failed or doesn't match.</summary>
    public async Task<string?> Download(Release r, string folder, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        var file = Path.Combine(folder, $"Driftdock-Setup-{r.Version}.exe"); bool good = false;
        try
        {
            Directory.CreateDirectory(folder);
            // the client's own time limit ends once the first answer is there, so every piece gets one of its own
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop); wait.CancelAfter(Patience);
            using var c = Client(); c.Timeout = TimeSpan.FromMinutes(15);
            using var a = await c.GetAsync(r.SetupUrl, HttpCompletionOption.ResponseHeadersRead, wait.Token);
            if (!a.IsSuccessStatusCode) return null;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var from = await a.Content.ReadAsStreamAsync(wait.Token))
            await using (var to = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buf = new byte[128 * 1024]; long got = 0; int n;
                while (true)
                {
                    wait.CancelAfter(Patience); if ((n = await from.ReadAsync(buf, wait.Token)) == 0) break;
                    if ((got += n) > r.Size) return null;
                    sha.AppendData(buf, 0, n); await to.WriteAsync(buf.AsMemory(0, n), stop); progress?.Report((double)got / r.Size);
                }
            }
            good = Convert.ToHexString(sha.GetHashAndReset()).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase);
            return good ? file : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException) { return null; }
        finally { if (!good) try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }
}
