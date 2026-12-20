using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Driftdock.Files;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>The newest files in your everyday folders: open them, or drag them out. The big window is one click away.</summary>
sealed class FilesTab(App app) : Tab(app)
{
    public override string Glyph => "\uE8B7"; public override string Name => "Files"; public override double Height => 346;
    readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal }, _list = new() { Margin = new(0, 10, 0, 0) }; readonly TextBlock _note = Make.Text("", 13, "Soft");
    List<Place> _places = []; string _at = ""; int _turn; Point? _down;

    protected override FrameworkElement Build()
    {
        var top = Make.Columns(Make.Star(), GridLength.Auto); top.Children.Add(_chips.At(0, 0));
        var row = new StackPanel { Orientation = Orientation.Horizontal }; var i = Make.Icon("\uE8A7", 13, "Accent"); i.Margin = new(0, 0, 8, 0); row.Children.Add(i); row.Children.Add(Make.Text("Open window", 12.5));
        var big = Make.Button(row, "Open the file window", () => App.OpenFiles(_at), false); big.Background = Make.Brush("Field"); big.Padding = new(12, 8, 12, 8); top.Children.Add(big.At(0, 1));
        _note.HorizontalAlignment = HorizontalAlignment.Center; _note.Margin = new(0, 70, 0, 0);
        var all = new StackPanel(); all.Children.Add(top); all.Children.Add(_list); all.Children.Add(_note); return all;
    }
    public override async void Shown()
    {
        int turn = ++_turn; _places = await Task.Run(() => Places.All().Where(p => p.Name is "Downloads" or "Desktop" or "Documents" or "Videos").ToList()); if (turn != _turn) return;
        if (!_places.Exists(p => p.Path == _at)) _at = (_places.Find(p => p.Name == "Downloads") ?? _places.FirstOrDefault())?.Path ?? ""; Fill();
    }
    public override void Hidden() { _turn++; _list.Children.Clear(); }

    async void Fill()
    {
        int turn = ++_turn; _chips.Children.Clear(); var folder = _at;
        foreach (var p in _places) { bool on = p.Path == _at; var b = Make.Button(Make.Text(p.Name, 12.5, on ? "Ink" : "Soft"), p.Name, () => { _at = p.Path; Fill(); }, false); b.Padding = new(11, 8, 11, 8); b.Margin = new(0, 0, 4, 0); if (on) b.Background = Make.Brush("Hover"); _chips.Children.Add(b); }
        if (App.Store.Now.VideoMode) { _list.Children.Clear(); _note.Text = "Your files are hidden in video mode"; return; }
        List<Entry> found = []; string note = "Nothing in here";
        try { if (folder.Length > 0) found = await Task.Run(() => Listing.Read(folder).OrderByDescending(e => e.Changed).Take(6).ToList()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { note = "This folder can't be read right now"; }
        if (turn != _turn) return; _list.Children.Clear(); _note.Text = found.Count == 0 ? note : ""; foreach (var e in found) _list.Children.Add(Line(e));
    }

    Button Line(Entry e)
    {
        var r = Make.Columns(new(30), Make.Star(), new(86), new(72)); FrameworkElement icon = e.IsFolder ? Make.Icon("\uE8B7", 17, "Accent") : Make.Image(null, 20); icon.HorizontalAlignment = HorizontalAlignment.Left; r.Children.Add(icon.At(0, 0));
        var name = Make.Text(e.Name, 13.5); name.Margin = new(0, 0, 10, 0); r.Children.Add(name.At(0, 1)); r.Children.Add(Make.Text(e.Changed.Date == DateTime.Today ? e.Changed.ToShortTimeString() : e.Changed.ToShortDateString(), 12, "Faint").At(0, 2));
        var size = Make.Text(Listing.SizeText(e.Size), 12, "Soft"); size.HorizontalAlignment = HorizontalAlignment.Right; r.Children.Add(size.At(0, 3)); if (icon is Image i) Load(i, e.Path);
        var b = Make.Button(r, e.Name, () => { App.Pill.CloseUp(false); if (e.IsFolder) App.OpenFiles(e.Path); else App.Launch(e.Path); }, false); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(9, 7, 9, 7);
        b.PreviewMouseLeftButtonDown += (_, m) => _down = m.GetPosition(b);
        b.PreviewMouseMove += (_, m) =>
        {
            if (_down is not { } p || m.LeftButton != MouseButtonState.Pressed) return; var d = m.GetPosition(b) - p; if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
            _down = null; b.ReleaseMouseCapture();   // as in the file window: Driftdock never deletes because of a drag
            try { DragDrop.DoDragDrop(b, FileClip.Data([e.Path], false), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch (System.Runtime.InteropServices.COMException) { }
        };
        return b;
    }
    static async void Load(Image i, string path) => i.Source = await Task.Run(() => Icons.Get(path, 32));
}
