using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Driftdock.Sys;

sealed record Clip(string? Text, BitmapSource? Picture, BitmapSource? Small, DateTime At);

/// <summary>
/// The last things copied. Kept in memory only and gone when Driftdock closes. Anything the copying program marks as
/// private (password managers do) is never read.
/// </summary>
sealed class Clips
{
    public const int Most = 25, MostPictures = 6, LongestText = 200_000;
    static readonly string[] Private = ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"];
    public List<Clip> All { get; } = [];
    public bool On { get; set; } = true;
    public event Action? Changed;
    readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(120) };
    int _tries;

    public Clips() => _settle.Tick += (_, _) => Read();
    /// <summary>Windows said something was copied. Programs often write in several steps, so wait a blink first.</summary>
    public void Copied() { if (!On) return; _tries = 0; _settle.Stop(); _settle.Start(); }

    void Read()
    {
        _settle.Stop();
        try
        {
            var d = Clipboard.GetDataObject();
            if (d is null || IsPrivate(d)) return;
            if (d.GetDataPresent(DataFormats.UnicodeText) && d.GetData(DataFormats.UnicodeText) is string t && !string.IsNullOrWhiteSpace(t)) { if (t.Length <= LongestText) Add(new(t, null, null, DateTime.Now)); }
            else if (d.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } img)
            {
                var own = new WriteableBitmap(new FormatConvertedBitmap(img, PixelFormats.Bgr32, null, 0)); own.Freeze();   // our own copy, not tied to the program it came from
                double k = Math.Min(1, 160.0 / Math.Max(own.PixelWidth, own.PixelHeight));
                var small = new WriteableBitmap(new TransformedBitmap(own, new ScaleTransform(k, k))); small.Freeze();
                Add(new(null, own, small, DateTime.Now));
            }
        }
        catch (Exception ex) when (ex is COMException or OutOfMemoryException or InvalidOperationException or NotSupportedException)
        { if (_tries++ < 4) _settle.Start(); }   // another program is holding the clipboard
    }

    internal static bool IsPrivate(IDataObject d) => Private.Any(p => d.GetDataPresent(p, false))
        || d.GetDataPresent("CanIncludeInClipboardHistory", false) && d.GetData("CanIncludeInClipboardHistory", false) is System.IO.MemoryStream { Length: >= 4 } m && BitConverter.ToInt32(m.ToArray()) == 0;

    internal void Add(Clip c)
    {
        if (c.Text is not null) All.RemoveAll(o => o.Text == c.Text);
        else if (All.Count > 0 && All[0].Picture is { } p && p.PixelWidth == c.Picture!.PixelWidth && p.PixelHeight == c.Picture.PixelHeight && c.At - All[0].At < TimeSpan.FromSeconds(1)) return;
        All.Insert(0, c);
        if (All.Count > Most) All.RemoveRange(Most, All.Count - Most);
        while (All.Count(x => x.Picture is not null) > MostPictures) All.RemoveAt(All.FindLastIndex(x => x.Picture is not null));   // pictures are big
        Changed?.Invoke();
    }

    public void CopyBack(Clip c) => Copy(c);
    public static void Copy(string text) => Copy(new Clip(text, null, null, DateTime.Now));
    static void Copy(Clip c)
    {
        for (int i = 0; i < 5; i++)
            try { if (c.Text is not null) Clipboard.SetText(c.Text); else Clipboard.SetImage(c.Picture!); return; }
            catch (COMException) { Thread.Sleep(20); }
    }
    public void Remove(Clip c) { All.Remove(c); Changed?.Invoke(); }
    public void Clear() { All.Clear(); Changed?.Invoke(); }
}
