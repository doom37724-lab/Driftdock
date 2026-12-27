using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using Driftdock.Files;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>One line in a folder list. Its icon is only fetched when the line is first seen.</summary>
sealed class Row(Entry e) : INotifyPropertyChanged
{
    static readonly Dictionary<string, ImageSource?> Kinds = new(StringComparer.OrdinalIgnoreCase); static readonly SemaphoreSlim Two = new(2);
    static readonly HashSet<string> Own = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".lnk", ".ico", ".url", ".cur", ".ani", ".scr", ".msc", "" };
    public event PropertyChangedEventHandler? PropertyChanged; void Tell(string p) => PropertyChanged?.Invoke(this, new(p));

    public Entry E { get; } = e; public string Name => E.Name; public bool IsFolder => E.IsFolder; public bool IsFile => !E.IsFolder;
    public string When => E.Changed.Date == DateTime.Today ? E.Changed.ToShortTimeString() : E.Changed.ToShortDateString();   // asked each time: a line can outlive the day
    /// <summary>In search results: the folder it is in.</summary>
    public string Where { get; init; } = "";
    long _size = e.Size; public long Size { get => _size; set { if (_size == value) return; _size = value; Tell(nameof(SizeText)); } }
    public string SizeText => Listing.SizeText(Size);
    double _part; public double Part { get => _part; set { if (_part == value) return; _part = value; Tell(nameof(Part)); } }
    double _seen = 1; public double Seen { get => _seen; set { if (_seen == value) return; _seen = value; Tell(nameof(Seen)); } }
    bool _drop; public bool Drop { get => _drop; set { if (_drop == value) return; _drop = value; Tell(nameof(Drop)); } }
    ImageSource? _icon; bool _asked;
    public ImageSource? Icon { get { if (!_asked && IsFile) { _asked = true; Fetch(); } return _icon; } }

    async void Fetch()
    {
        var ext = Path.GetExtension(E.Name); bool own = Own.Contains(ext);
        if (!own) lock (Kinds) if (Kinds.TryGetValue(ext, out _icon)) return;
        await Two.WaitAsync(); ImageSource? i; try { i = await Task.Run(() => Icons.Get(E.Path, 32)); } finally { Two.Release(); }
        if (!own) lock (Kinds) Kinds[ext] = i;
        _icon = i; Tell(nameof(Icon));
    }
    // ---- the big icons
    static readonly SemaphoreSlim Three = new(3); static readonly LinkedList<Row> Kept = new();
    /// <summary>Set while the line is among the big icons that can be seen: what was scrolled past isn't loaded any more.</summary>
    public bool OnScreen;
    ImageSource? _big; bool _bigAsked; public ImageSource? Big { get { if (!_bigAsked && IsFile) { _bigAsked = true; FetchBig(); } return _big; } }
    async void FetchBig()
    {
        await Task.Delay(40); await Three.WaitAsync(); ImageSource? i = null; bool skip = !OnScreen;
        try { if (!skip) i = await Task.Run(() => (Peek.Away(E.Path) == false ? Icons.Preview(E.Path, 192) : null) ?? Icons.Get(E.Path, 96)); } finally { Three.Release(); }
        if (skip) { _bigAsked = false; return; }
        _big = i; Tell(nameof(Big)); Kept.AddLast(this); Free(400);
    }
    /// <summary>Forgets the oldest pictures nobody sees until only that many are left: thousands of photos would fill the memory.</summary>
    internal static void Free(int most)
    {
        for (var n = Kept.First; n is not null && Kept.Count > most;) { var (r, next) = (n.Value, n.Next); if (!r.OnScreen) { Kept.Remove(n); r._big = null; r._bigAsked = false; } n = next; }
    }
    public override string ToString() => Name;   // what screen readers say
}
