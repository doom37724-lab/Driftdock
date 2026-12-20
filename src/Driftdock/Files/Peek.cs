using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;

namespace Driftdock.Files;

enum Kind { Picture, Video, Music, Pdf, Text, Other }

/// <summary>Reads files for looking only: nothing here changes or runs a file.</summary>
static class Peek
{
    static readonly HashSet<string>
        Pictures = Set(".png .jpg .jpeg .jfif .gif .bmp .webp .tif .tiff .ico .heic .heif .avif .jxr .dng"),
        Videos = Set(".mp4 .mov .mkv .webm .avi .wmv .m4v .mpg .mpeg .m2ts .3gp"),
        Sounds = Set(".mp3 .wav .flac .m4a .aac .wma .ogg .opus"),
        Texts = Set(".txt .md .log .json .xml .csv .ini .cfg .conf .yml .yaml .toml .html .css .js .ts .py .cs .cpp .c .h .java .ps1 .bat .cmd .sh .srt .vtt .svg .gd .lua .rs .go .sql .reg .inf .xaml .csproj .sln");
    static HashSet<string> Set(string all) => new(all.Split(' '), StringComparer.OrdinalIgnoreCase);

    public static Kind Of(string name)
    {
        var e = Path.GetExtension(name);
        return Pictures.Contains(e) ? Kind.Picture : Videos.Contains(e) ? Kind.Video : Sounds.Contains(e) ? Kind.Music : e.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? Kind.Pdf : Texts.Contains(e) ? Kind.Text : Kind.Other;
    }

    /// <summary>A file that only lives in the cloud would be downloaded by reading it, so it isn't read. Null: it's gone.</summary>
    public static bool? Away(string path) { try { return ((int)File.GetAttributes(path) & (0x400000 | 0x40000 | 0x1000)) != 0; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } }

    public static FileStream Read(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    static bool Expected(Exception ex) => ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or OverflowException or FileFormatException or COMException or OutOfMemoryException;

    /// <summary>A picture the right way up, no bigger than needed, and its real size in dots.</summary>
    public static (BitmapSource pic, int w, int h)? Picture(string path, int most)
    {
        try
        {
            using var s = Read(path); if (Icon(path)) { var big = Biggest(s); big.Freeze(); return (big, big.PixelWidth, big.PixelHeight); }
            var f = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; int w = f.PixelWidth, h = f.PixelHeight, turn = Turn(f);
            s.Position = 0; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (Math.Max(w, h) > most) { if (w >= h) b.DecodePixelWidth = most; else b.DecodePixelHeight = most; }
            b.Rotation = turn switch { 3 => Rotation.Rotate180, 6 => Rotation.Rotate90, 8 => Rotation.Rotate270, _ => Rotation.Rotate0 }; b.StreamSource = s; b.EndInit(); b.Freeze();
            return turn is 6 or 8 ? (b, h, w) : (b, w, h);
        }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }
    static bool Icon(string path) => path.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);
    /// <summary>An icon file holds the same picture in many sizes.</summary>
    static BitmapFrame Biggest(Stream s) => BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames.MaxBy(x => x.PixelWidth)!;
    static int Turn(BitmapFrame f) { try { return f.Metadata is BitmapMetadata m && m.GetQuery("System.Photo.Orientation") is ushort o ? o : 1; } catch (Exception ex) when (Expected(ex)) { return 1; } }

    /// <summary>The start of a text file. Null when it isn't text after all.</summary>
    public static (string text, bool more)? Words(string path, int most = 300_000)
    {
        try
        {
            using var s = Read(path); var b = new byte[(int)Math.Min(most, s.Length)]; int n = s.ReadAtLeast(b, b.Length, false); bool more = s.Length > n; var d = b.AsSpan(0, n);
            if (d is [0xFF, 0xFE, ..]) return (Encoding.Unicode.GetString(d[2..]), more);
            if (d is [0xFE, 0xFF, ..]) return (Encoding.BigEndianUnicode.GetString(d[2..]), more);
            if (d.Contains((byte)0)) return null;
            if (more && n > 0)   // don't end in the middle of a letter
            {
                int i = n - 1; while (i > 0 && i > n - 4 && (d[i] & 0xC0) == 0x80) i--;
                int need = d[i] >= 0xF0 ? 4 : d[i] >= 0xE0 ? 3 : d[i] >= 0xC0 ? 2 : 1; if (i + need > n) d = d[..i];
            }
            try { return (new UTF8Encoding(false, true).GetString(d).TrimStart('\uFEFF'), more); } catch (DecoderFallbackException) { return (Encoding.Latin1.GetString(d), more); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Size in dots, length, title: what Windows knows about a picture, song or video.</summary>
    public static async Task<List<string>> Facts(string path, Kind k)
    {
        var l = new List<string>();
        try
        {
            if (k == Kind.Picture) l.Add(await Task.Run(() => { using var s = Read(path); if (Icon(path)) { var b = Biggest(s); return $"{b.PixelWidth} x {b.PixelHeight}"; } var f = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; return Turn(f) is 6 or 8 ? $"{f.PixelHeight} x {f.PixelWidth}" : $"{f.PixelWidth} x {f.PixelHeight}"; }));
            if (k is not (Kind.Video or Kind.Music)) return l;
            var f = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            if (k == Kind.Video) { var v = await f.Properties.GetVideoPropertiesAsync(); if (v.Duration > TimeSpan.Zero) l.Add(T(v.Duration)); if (v.Height > 0) l.Add($"{v.Width} x {v.Height}"); }
            else { var m = await f.Properties.GetMusicPropertiesAsync(); if (m.Title.Length > 0) l.Add(m.Title); if (m.Artist.Length > 0) l.Add(m.Artist); if (m.Duration > TimeSpan.Zero) l.Add(T(m.Duration)); }
        }
        catch (Exception ex) when (Expected(ex)) { }
        return l;
    }
    public static string T(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{(int)t.TotalMinutes}:{t:ss}";
}
