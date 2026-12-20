using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Driftdock.Files;
using Driftdock.Sys;
using Windows.Data.Pdf;

namespace Driftdock.Ui;

/// <summary>The small preview on the right.</summary>
sealed class Glance : Border
{
    readonly Border _pic = new() { Height = 110, CornerRadius = new(9) }; readonly Image _icon = new() { Width = 56, Height = 56 }; readonly TextBlock _glyph = Make.Icon("\uE8B7", 44, "Accent"), _name = Make.Text("", 13.5, bold: true);
    readonly StackPanel _facts = new() { Margin = new(2, 6, 0, 0) }; readonly Button _big; string _now = ""; int _turn;

    public Glance(FilesWindow w)
    {
        Width = 206; CornerRadius = new(12); Padding = new(12); Background = Make.Brush("Field"); Margin = new(10, 0, 0, 0);
        _name.TextWrapping = TextWrapping.Wrap; _name.MaxHeight = 76; _name.Margin = new(2, 10, 0, 0); RenderOptions.SetBitmapScalingMode(_icon, BitmapScalingMode.HighQuality);
        var g = new Grid(); g.Children.Add(_icon); g.Children.Add(_glyph); _pic.Child = g;
        _big = Make.Button(Make.Text("Space: big preview", 12.5), "Big preview", w.Look, false); _big.Background = Make.Brush("Field"); _big.Padding = new(12, 8, 12, 8); _big.Margin = new(0, 12, 0, 0); _big.IsTabStop = false;
        var all = new StackPanel(); all.Children.Add(_pic); all.Children.Add(_name); all.Children.Add(_facts); all.Children.Add(_big); Child = all;
    }

    public async void Show(Pane p)
    {
        var s = p.Chosen; var key = s is [var one] ? $"{one.E.Path}|{one.E.Changed.Ticks}|{one.Size}" : $"{s.Count}|{p.Folder}|{p.Results}";
        if (key == _now) return; _now = key; int turn = ++_turn; _facts.Children.Clear(); _big.Visibility = s.Count == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (s.Count != 1) { Put(null, null, s.Count == 0 ? "\uE8B7" : "\uE8C8"); _name.Text = s.Count > 0 ? $"{s.Count} selected" : p.Results ? "Search" : p.Folder.Length > 0 ? Places.NameOf(p.Folder) : ""; return; }
        var e = s[0].E; _name.Text = e.Name; if (s[0].Size >= 0) Fact(Listing.SizeText(s[0].Size)); Fact("Changed " + e.Changed.ToString("g"));
        if (e.IsFolder) { Put(null, null, "\uE8B7"); return; }
        await Task.Delay(60); if (turn != _turn) return;   // racing through a list with the arrow keys shouldn't load every picture
        var away = await Task.Run(() => Peek.Away(e.Path)); var (pic, icon) = await Task.Run(() => (away != false ? null : Icons.Preview(e.Path, 256), Icons.Get(e.Path, 64))); if (turn != _turn) return; Put(pic, icon, "");
        if (away != false) { Fact(away == true ? "Only in the cloud" : "Can't be read"); return; }
        var facts = await Peek.Facts(e.Path, Peek.Of(e.Name)); if (turn == _turn) facts.ForEach(Fact);
    }
    void Fact(string t) { var x = Make.Text(t, 12, "Soft"); x.Margin = new(0, 2, 0, 0); x.TextWrapping = TextWrapping.Wrap; _facts.Children.Add(x); }
    void Put(BitmapSource? pic, ImageSource? icon, string glyph)
    {
        _pic.Background = pic is null ? Make.Brush("Field") : new ImageBrush(pic) { Stretch = Stretch.Uniform }; _icon.Source = pic is null ? icon : null; _glyph.Text = glyph;
        _pic.Height = pic is null ? 110 : Math.Clamp(180.0 * pic.PixelHeight / Math.Max(1, pic.PixelWidth), 60, 220);
    }
}

/// <summary>The big preview over the whole window (Space).</summary>
sealed class Viewer : Grid, IDisposable
{
    readonly TextBlock _name = Make.Text("", 14, bold: true); readonly ContentControl _stage = new() { Focusable = false, Margin = new(24, 4, 24, 20) }; MediaElement? _media; DispatcherTimer? _tick; FileStream? _paper; Entry? _shown; int _turn;

    public Viewer(FilesWindow w)
    {
        Focusable = true; FocusVisualStyle = null; Background = Brushes.Transparent; RowDefinitions.Add(new() { Height = new(52) }); RowDefinitions.Add(new());
        var top = Make.Columns(Make.Star(), GridLength.Auto, GridLength.Auto); top.Margin = new(26, 8, 16, 0); top.Children.Add(_name.At(0, 0));
        var open = Make.Button(Make.Text("Open", 13), "Open this file", () => { if (_shown is { } e) { w.Look(); w.Open(w.Active, e); } }, false); open.Background = Make.Brush("Field"); open.Padding = new(14, 8, 14, 8); open.Focusable = false;
        var x = Make.Button(Make.Icon("\uE8BB", 12), "Close the preview", w.Look, false); x.Width = 38; x.Height = 34; x.Margin = new(8, 0, 0, 0); x.Focusable = false;
        foreach (var b in new[] { open, x }) System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        top.Children.Add(open.At(0, 1)); top.Children.Add(x.At(0, 2)); Children.Add(top.At(0)); Children.Add(_stage.At(1));
    }
    void Stop() { _tick?.Stop(); _tick = null; if (_media is { } m) { _media = null; m.Stop(); m.Close(); m.Source = null; } _paper?.Dispose(); _paper = null; }
    public void Dispose() { _turn++; Stop(); _stage.Content = null; }

    public async void Show(Entry e)
    {
        Stop(); int turn = ++_turn; _shown = e; _name.Text = e.Name; _stage.Content = null; if (e.IsFolder) { Plain(e, null); return; }
        var away = await Task.Run(() => Peek.Away(e.Path)); if (away != false) { if (turn == _turn) Plain(e, away == true ? "This file is only in the cloud. Open it to download it." : "This file is gone, or it can't be read."); return; }
        if (turn != _turn) return;
        switch (Peek.Of(e.Name))
        {
            case Kind.Picture:
                var p = await Task.Run(() => Peek.Picture(e.Path, 2600)); if (turn != _turn) return;
                if (p is not var (pic, w, h)) { Plain(e, null); return; }
                _name.Text = $"{e.Name}   {w} x {h}"; var i = new Image { Source = pic, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); _stage.Content = i; break;
            case Kind.Video: Play(e, false); break;
            case Kind.Music: Play(e, true); break;
            case Kind.Pdf: Pages(e, turn); break;
            default:
                var t = e.Size > 2_000_000 && Peek.Of(e.Name) == Kind.Other ? null : await Task.Run(() => Peek.Words(e.Path)); if (turn != _turn) return;
                if (t is not var (text, more)) { Plain(e, null); return; }
                var box = new TextBox { Text = text + (more ? "\n\n(This is only the start. Open the file to see the rest.)" : ""), IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, Padding = new(18), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = false };
                box.SetResourceReference(StyleProperty, "Reading"); box.FontFamily = new(Path.GetExtension(e.Name).ToLowerInvariant() is ".txt" or ".md" ? "Segoe UI Variable Text, Segoe UI" : "Cascadia Mono, Consolas"); _stage.Content = box; break;
        }
    }

    /// <summary>For everything without a preview of its own: Windows' picture of it, or its icon.</summary>
    async void Plain(Entry e, string? why)
    {
        int turn = _turn; var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var words = Make.Text(why ?? (e.IsFolder ? "" : "There is no preview for this kind of file."), 13.5, "Soft"); words.HorizontalAlignment = HorizontalAlignment.Center; words.Margin = new(0, 18, 0, 0);
        var pic = Make.Image(null, 128); all.Children.Add(e.IsFolder ? Make.Icon("\uE8B7", 96, "Accent") : pic); all.Children.Add(words); _stage.Content = all;
        if (e.IsFolder)
        {
            var c = await Task.Run(() => { try { var l = Listing.Read(e.Path); return $"{l.Count(x => x.IsFolder)} folders and {l.Count(x => !x.IsFolder)} files in here"; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "Windows doesn't let you look in this folder."; } });
            if (turn == _turn) words.Text = c; return;
        }
        var s = await Task.Run(() => (Peek.Away(e.Path) != false ? null : Icons.Preview(e.Path, 1024)) ?? Icons.Get(e.Path, 256)); if (turn != _turn || s is null) return; pic.Source = s;
        if (s.PixelWidth > 256) { pic.Width = pic.Height = double.NaN; pic.MaxHeight = Math.Max(200, ActualHeight - 180); }
    }

    void Play(Entry e, bool song)
    {
        int turn = _turn; bool on = true, mine = false;
        var m = _media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Volume = .6, IsMuted = App.Test, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        var icon = Make.Icon("\uE769", 18); var play = Make.Button(icon, "Play or pause", Toggle, false); play.Width = 44; play.Height = 38; play.Focusable = false;
        var line = new Slider { Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Focusable = false }; AutomationProperties.SetName(line, "Place in the file");
        var loud = new Slider { Maximum = 1, Value = .6, Width = 90, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0), Focusable = false }; AutomationProperties.SetName(loud, "Volume"); loud.ValueChanged += (_, _) => m.Volume = loud.Value;
        var at = Make.Text("", 12, "Soft"); at.Margin = new(12, 0, 16, 0); at.MinWidth = 84;
        var bar = Make.Columns(new(50), Make.Star(), GridLength.Auto, GridLength.Auto, GridLength.Auto); bar.MaxWidth = 900; bar.Margin = new(0, 12, 0, 0);
        bar.Children.Add(play.At(0, 0)); bar.Children.Add(line.At(0, 1)); bar.Children.Add(at.At(0, 2)); bar.Children.Add(Make.Icon("\uE767", 14, "Soft").At(0, 3)); bar.Children.Add(loud.At(0, 4));
        var g = new Grid(); g.RowDefinitions.Add(new()); g.RowDefinitions.Add(new() { Height = GridLength.Auto }); g.Children.Add(m.At(0)); g.Children.Add(bar.At(1));
        if (song) { var pic = Make.Image(null, 220); g.Children.Add(pic.At(0)); Cover(pic); } else m.MouseLeftButtonUp += (_, _) => Toggle();
        line.ValueChanged += (_, _) => { if (!mine && m.NaturalDuration.HasTimeSpan) m.Position = m.NaturalDuration.TimeSpan * line.Value; };
        m.MediaOpened += (_, _) => Time(); m.MediaEnded += (_, _) => { m.Position = TimeSpan.Zero; m.Pause(); on = false; icon.Text = "\uE768"; };
        m.MediaFailed += (_, _) => { if (turn == _turn) { Stop(); Plain(e, "This can't be played here. Open shows it in your own player."); } };
        _tick = new() { Interval = TimeSpan.FromMilliseconds(250) }; _tick.Tick += (_, _) => Time(); _tick.Start(); _stage.Content = g; m.Source = new Uri(e.Path); m.Play();

        void Toggle() { on = !on; if (on) m.Play(); else m.Pause(); icon.Text = on ? "\uE769" : "\uE768"; }
        async void Cover(Image pic) { var s = await Task.Run(() => Icons.Preview(e.Path, 512) ?? Icons.Get(e.Path, 256)); if (turn == _turn) pic.Source = s; }
        void Time()
        {
            if (!m.NaturalDuration.HasTimeSpan) return; var all = m.NaturalDuration.TimeSpan; at.Text = $"{Peek.T(m.Position)} / {Peek.T(all)}";
            if (!line.IsMouseCaptureWithin) { mine = true; line.Value = all > TimeSpan.Zero ? m.Position / all : 0; mine = false; }
        }
    }

    /// <summary>One page of a PDF, drawn when it comes into view. Only the last pages are kept: a long PDF would fill the memory.</summary>
    sealed class Page(PdfDocument doc, uint n, double width, Queue<Page> kept, SemaphoreSlim one) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged; ImageSource? _pic; bool _asked;
        public double Width => width; public double Height { get; } = Tall(doc, n, width);
        static double Tall(PdfDocument d, uint n, double w) { using var p = d.GetPage(n); return w * p.Size.Height / Math.Max(1, p.Size.Width); }
        public ImageSource? Pic { get { if (!_asked) { _asked = true; Draw(); } return _pic; } }
        async void Draw()
        {
            await one.WaitAsync();
            try
            {
                if (PropertyChanged is null) await Task.Delay(1); if (PropertyChanged is null) { _asked = false; return; }   // scrolled past before its turn came
                using var p = doc.GetPage(n); using var s = new global::Windows.Storage.Streams.InMemoryRandomAccessStream(); await p.RenderToStreamAsync(s, new() { DestinationWidth = (uint)(width * 1.5) });
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s.AsStream(); b.EndInit(); b.Freeze(); _pic = b; PropertyChanged?.Invoke(this, new(nameof(Pic)));
                kept.Enqueue(this); while (kept.Count > 16) { var old = kept.Dequeue(); old._pic = null; old._asked = false; }
            }
            catch (Exception) { }   // closed while drawing, or a damaged page: it stays white
            finally { one.Release(); }
        }
    }
    async void Pages(Entry e, int turn)
    {
        FileStream? file = null;
        try
        {
            file = await Task.Run(() => Peek.Read(e.Path));   // opened here, so it can be let go of the moment the preview closes
            var d = await PdfDocument.LoadFromStreamAsync(file.AsRandomAccessStream()); if (turn != _turn) { file.Dispose(); return; }
            _paper = file; double w = Math.Clamp(ActualWidth - 120, 300, 900); var kept = new Queue<Page>(); var one = new SemaphoreSlim(1);
            var l = new ListBox { ItemsSource = Enumerable.Range(0, (int)Math.Min(d.PageCount, 1000)).Select(i => new Page(d, (uint)i, w, kept, one)).ToList(), Focusable = false };
            l.SetResourceReference(StyleProperty, "Pages"); _name.Text = $"{e.Name}   {d.PageCount} {(d.PageCount == 1 ? "page" : "pages")}"; _stage.Content = l;
        }
        catch (Exception) { file?.Dispose(); if (turn == _turn) Plain(e, "This PDF can't be shown here. It may be locked with a password."); }   // Windows reports a locked or damaged PDF in many ways
    }
}
