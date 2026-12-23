
namespace Driftdock.Sys;

public sealed record Site(string Name, string Url);

/// <summary>Website addresses typed into search, and the ones the owner keeps. Nothing is looked up online: it only reads what was typed.</summary>
public static class Sites
{
    public const int Most = 8;
    // these ends are also website endings somewhere, but here they nearly always mean a file
    static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase) { "txt", "md", "py", "cs", "js", "ts", "sh", "rs", "pl", "ps", "exe", "zip", "rar", "7z", "msi", "bat", "cmd", "ps1", "dll", "ini", "log", "lnk", "json", "xml", "html", "htm", "css", "csv", "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "jpg", "jpeg", "png", "gif", "webp", "svg", "ico", "bmp", "psd", "mp3", "mp4", "mov", "mkv", "avi", "wav", "ogg", "flac", "webm", "blend", "gd", "tscn", "iso", "java", "cpp", "torrent" };

    /// <summary>The website this is, or null when it's something else.</summary>
    public static Site? Read(string typed)
    {
        var t = typed.Trim(); if (t.Length is < 4 or > 2000 || t.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '\\' or '"' or '<' or '>')) return null;
        bool said = t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        if (!Uri.TryCreate(said ? t : "https://" + t, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.UserInfo.Length > 0) return null;   // name@site can hide where a link goes
        if (u.HostNameType != UriHostNameType.Dns) return said && u.HostNameType == UriHostNameType.IPv4 ? Made(u) : null;
        var parts = u.Host.Split('.'); var end = parts[^1];
        if (parts.Length < 2) return said ? Made(u) : null;
        if (parts.Any(p => p.Length == 0) || end.Length < 2 || !end.StartsWith("xn--", StringComparison.OrdinalIgnoreCase) && !end.All(char.IsLetter)) return null;
        if (!said && !t.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && !t.Contains('/') && Files.Contains(end)) return null;
        return Made(u);
    }
    static Site Made(Uri u)
    {
        var host = u.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.IdnHost[4..] : u.IdnHost; var name = (u.IsDefaultPort ? host : $"{host}:{u.Port}") + u.AbsolutePath.TrimEnd('/');
        return new(name.Length > 60 ? name[..57] + "..." : name, u.AbsoluteUri);
    }
    public static bool Same(Site a, Site b) => string.Equals(a.Url.TrimEnd('/'), b.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    /// <summary>Only real web addresses come back from the settings file, whatever somebody wrote in it.</summary>
    internal static List<Site> Clean(IEnumerable<Site?>? all) => [.. (all ?? []).Select(s => s?.Url is { } u ? Read(u) : null).OfType<Site>().DistinctBy(s => s.Url.TrimEnd('/').ToLowerInvariant()).Take(Most)];
}
