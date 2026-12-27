using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Driftdock.Sys;

sealed record Song(string Title, string Artist, bool Playing, TimeSpan Length, TimeSpan At, DateTimeOffset AtTime, bool CanSeek)
{
    /// <summary>Players only report now and then where they are, so count on from the last report.</summary>
    public TimeSpan Position(DateTimeOffset now)
    {
        var p = Playing ? At + (now - AtTime) : At;
        return p < TimeSpan.Zero ? TimeSpan.Zero : Length > TimeSpan.Zero && p > Length ? Length : p;
    }
}

/// <summary>What Windows says is playing now, in Spotify or any other player. Windows tells us when it changes; nothing is polled.</summary>
sealed class Media(Dispatcher ui)
{
    Manager? _all; Session? _one; int _turn;
    public Song? Now { get; private set; }
    public BitmapSource? Cover { get; private set; }
    public event Action? Changed;

    /// <summary>Only for the pictures in the README.</summary>
    public void Pretend()
    {
        Now = new("Evening Tide", "The Paper Boats", true, TimeSpan.FromSeconds(214), TimeSpan.FromSeconds(83), DateTimeOffset.Now, false);
        Cover = Icons.Get(Environment.ProcessPath!, 256); Changed?.Invoke();
    }

    public async void Start()
    {
        try
        {
            _all = await Manager.RequestAsync();
            _all.CurrentSessionChanged += (_, _) => Later(Pick);
            _all.SessionsChanged += (_, _) => Later(Pick);
            Pick();
        }
        catch (Exception ex) { Log.Write("Now playing is not available", ex); }
    }

    void Later(Action a) => ui.BeginInvoke(a, DispatcherPriority.Background);

    void Pick()
    {
        var s = Best();
        // a player can start again under the same name: then the old session is dead, and only a new look brings the song back
        if (s is not null && s == _one) { Times(s); if (Now is not null) return; }
        var old = _one; _one = s;
        if (old is not null) try { old.MediaPropertiesChanged -= OnProps; old.TimelinePropertiesChanged -= OnTime; } catch (COMException) { }   // it is gone already
        if (s is null) { _turn++; Now = null; Cover = null; Changed?.Invoke(); return; }
        s.MediaPropertiesChanged += OnProps; s.TimelinePropertiesChanged += OnTime;
        Load(s);
    }

    /// <summary>
    /// Several programs can say they play something (a browser, a screen recorder). Best is one that plays right now,
    /// then one that calls it music, then the one Windows itself would pick.
    /// </summary>
    Session? Best()
    {
        try
        {
            if (_all is null) return null;
            var all = _all.GetSessions().ToList(); var first = _all.GetCurrentSession()?.SourceAppUserModelId;
            foreach (var gone in _heard.Where(h => !all.Exists(a => a == h)).ToList()) { _heard.Remove(gone); try { gone.PlaybackInfoChanged -= OnPlay; } catch (COMException) { } }
            foreach (var a in all.Where(a => !_heard.Exists(h => h == a))) { a.PlaybackInfoChanged += OnPlay; _heard.Add(a); }
            return all.MaxBy(a =>
            {
                if (a.GetPlaybackInfo() is not { } i) return -1;   // a player that is just closing has nothing to say
                return (i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? 4 : 0) + (i.PlaybackType == global::Windows.Media.MediaPlaybackType.Music ? 2 : 0) + (a.SourceAppUserModelId == first ? 1 : 0);
            });
        }
        catch (COMException) { return null; }   // a player closed while we looked
    }
    readonly List<Session> _heard = [];
    void OnProps(Session s, MediaPropertiesChangedEventArgs e) => Later(() => { if (s == _one) Load(s); });
    void OnPlay(Session s, PlaybackInfoChangedEventArgs e) => Later(Pick);
    void OnTime(Session s, TimelinePropertiesChangedEventArgs e) => Later(() => Times(s));

    async void Load(Session s)
    {
        int turn = ++_turn;
        try
        {
            var p = await s.TryGetMediaPropertiesAsync();
            if (turn != _turn || p is null) return;   // a newer song came in while we waited
            bool same = Now is not null && Now.Title == p.Title && Now.Artist == p.Artist;
            Now = new(p.Title ?? "", p.Artist ?? "", false, default, default, default, false);
            if (!same) Cover = null;
            Times(s);
            if (p.Thumbnail is null) return;
            using var stream = await p.Thumbnail.OpenReadAsync();
            using var copy = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(copy); copy.Position = 0;
            if (turn != _turn || copy.Length == 0) return;
            var img = new BitmapImage();
            img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.DecodePixelWidth = 200; img.StreamSource = copy; img.EndInit(); img.Freeze();
            Cover = img; Changed?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { if (turn == _turn) Changed?.Invoke(); }   // the player closed, or sent a broken picture
    }

    void Times(Session s)
    {
        if (s != _one || Now is null) return;
        try
        {
            var i = s.GetPlaybackInfo(); var t = s.GetTimelineProperties();
            if (i is null || t is null) { Now = null; Changed?.Invoke(); return; }   // it is just closing
            Now = Now with
            {
                Playing = i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Length = t.EndTime - t.StartTime, At = t.Position - t.StartTime, AtTime = t.LastUpdatedTime,
                CanSeek = i.Controls?.IsPlaybackPositionEnabled == true,
            };
        }
        catch (COMException) { Now = null; }
        Changed?.Invoke();
    }

    async void Try(Func<Session, Windows.Foundation.IAsyncOperation<bool>> ask)
    {
        try { if (_one is not null) await ask(_one); } catch (COMException) { }
    }
    public void Toggle() => Try(s => s.TryTogglePlayPauseAsync());
    public void Next() => Try(s => s.TrySkipNextAsync());
    public void Previous() => Try(s => s.TrySkipPreviousAsync());
    public void Seek(TimeSpan to) => Try(s => s.TryChangePlaybackPositionAsync(to.Ticks));
}
