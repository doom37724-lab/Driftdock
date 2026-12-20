using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Driftdock.Files;

namespace Driftdock.Ui;

/// <summary>What the file window can do with files: open, copy, move, rename, delete, undo, and the keys and menus for it.</summary>
sealed partial class FilesWindow
{
    readonly Stack<List<Step>> _undo = new(); Viewer? _viewer; Action? _closeOver;

    public void Open(Pane p, Entry e)
    {
        var folder = e.IsFolder ? e.Path : Shell.FolderBehind(e.Path);
        if (folder is not null) { EndSearch(); p.Go(folder); p.FocusList(); }
        else if (Shell.Open(e.Path) is { } wrong) Say(wrong);
    }

    /// <summary>Copies or moves things here. Windows shows the progress and asks before it replaces anything.</summary>
    public async void Bring(IReadOnlyList<string> files, string to, bool move)
    {
        if (FileWork.IntoItself(files, to)) { Say("A folder can't go inside itself."); return; }
        Say(move ? "Moving..." : "Copying..."); var r = await (move ? FileWork.Move(files, to, _h) : FileWork.Copy(files, to, _h));
        Done(r, r.Made.Count == 0 ? "Nothing was changed." : $"{(move ? "Moved" : "Copied")} {Count(r.Made.Count)} to {Places.NameOf(to)}.", r.Made.FirstOrDefault(), to);
    }
    static string Count(int n) => n == 1 ? "1 thing" : $"{n} things";

    void Done(Outcome r, string said, string? pick, string? where)
    {
        if (r.Steps.Count > 0) { _undo.Push(r.Steps); _undoButton.IsEnabled = true; }
        foreach (var p in r.Steps.SelectMany(s => new[] { s.From, s.To }).Concat(r.Made)) Sizes.Forget(p);
        Again(where, pick); if (Active.Results && r.Steps.Count > 0) Find();
        Say(r.Finished ? said : r.Made.Count + r.Steps.Count == 0 ? "Nothing was changed." : "Not everything was done.");
    }
    void Again(string? where, string? pick) { foreach (var t in _tabs) foreach (var p in new[] { t.Left, t.Right }) if (p.Folder.Length > 0) p.Refresh(where is not null && p == Active && FileWork.Same(p.Folder, where) ? pick : null); }

    async void Undo()
    {
        if (_undo.Count == 0) return; var steps = _undo.Pop(); _undoButton.IsEnabled = _undo.Count > 0; Say("Putting it back...");
        bool ok = await FileWork.Undo(steps, _h); foreach (var s in steps) { Sizes.Forget(s.From); Sizes.Forget(s.To); } Again(null, null);
        Say(ok ? "Put back." : "Not everything could be put back: something else is in its place, or it's gone.");
    }

    async void Delete()
    {
        var s = Active.Selected; if (s.Count == 0) return; var r = await FileWork.Delete(s.Select(e => e.Path).ToList(), _h);
        // without a place in the Recycle Bin there is nothing to undo: Windows asked, and deleted it for good
        Done(r, r.Steps.Count == 0 ? "Deleted." : $"{Count(r.Steps.Count)} in the Recycle Bin. Undo brings {(r.Steps.Count == 1 ? "it" : "them")} back.", null, null);
    }

    void Copy(bool cut)
    {
        var s = Active.Selected.Select(e => e.Path).ToList(); if (s.Count == 0) return;
        if (!FileClip.Put(s, cut)) { Say("Another program is using the clipboard. Try again."); return; }
        CutNow = new(cut ? s : [], StringComparer.OrdinalIgnoreCase); _tab.Left.Light(); _tab.Right.Light(); Say($"{Count(s.Count)} ready to paste.");
    }
    void Paste()
    {
        if (Active.Results || FileClip.Get() is not var (files, move)) return;
        if (move) { FileClip.Done(); CutNow.Clear(); } Bring(files, Active.Folder, move);
    }

    async void Rename()
    {
        if (Active.Selected is not [var e]) return; int stem = e.IsFolder ? e.Name.Length : Path.GetFileNameWithoutExtension(e.Name).Length;
        if (await Ask("New name", e.Name, "Rename", stem) is not { } name || name == e.Name) return;
        var r = await FileWork.Rename(e.Path, name, _h); Done(r, "Renamed.", r.Made.FirstOrDefault(), Path.GetDirectoryName(e.Path));
    }
    async void NewFolder()
    {
        if (Active.Results) return; var f = Active.Folder; if (await Ask("New folder", "New folder", "Make it", 10) is not { } name) return;
        var r = await FileWork.NewFolder(f, name, _h); Done(r, "Folder made.", r.Made.FirstOrDefault(), f);
    }

    // ---- questions and the big preview lie over the whole window
    Task<string?> Ask(string title, string text, string ok, int select)
    {
        var done = new TaskCompletionSource<string?>(); var box = new TextBox { Text = text, Padding = new(12, 9, 12, 9), Margin = new(0, 12, 0, 0) }; System.Windows.Automation.AutomationProperties.SetName(box, title);
        var wrong = Make.Text("", 12.5, "Accent"); wrong.Margin = new(2, 8, 0, 0); wrong.TextWrapping = TextWrapping.Wrap;
        var yes = Make.Button(Make.Text(ok, 13, bold: true), ok, Yes, false); var no = Make.Button(Make.Text("Cancel", 13), "Cancel", () => End(null), false);
        yes.Background = Make.Brush("Hover"); no.Background = Make.Brush("Field"); yes.Padding = no.Padding = new(18, 9, 18, 9); yes.Margin = new(8, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 14, 0, 0) }; row.Children.Add(no); row.Children.Add(yes);
        var all = new StackPanel { Width = 400, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        all.Children.Add(Make.Text(title, 18, bold: true)); all.Children.Add(box); all.Children.Add(wrong); all.Children.Add(row);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Yes(); } };
        Cover(all, () => End(null)); if (!App.Quiet) box.Focus(); box.Select(0, Math.Min(select, text.Length)); return done.Task;
        void Yes() { if (Listing.BadName(box.Text.Trim()) is { } bad) wrong.Text = bad; else End(box.Text.Trim()); }
        void End(string? r) { Uncover(); done.TrySetResult(r); }
    }
    void Cover(UIElement e, Action close) { _closeOver = close; _over.Children.Clear(); _over.Children.Add(e); _over.Opacity = 0; _over.Visibility = Visibility.Visible; Make.Fade(_over, 1, 130); _body.IsEnabled = false; }
    void Uncover() { _closeOver = null; _over.Visibility = Visibility.Collapsed; _over.Children.Clear(); _body.IsEnabled = true; Active.FocusList(); }

    /// <summary>Space: the big preview, or back from it.</summary>
    public void Look()
    {
        if (_viewer is { } v) { v.Dispose(); _viewer = null; Uncover(); return; }
        if (Active.Selected is not { Count: > 0 } s) return; _viewer = new(this); Cover(_viewer, Look); _viewer.Show(s[0]); if (!App.Quiet) _viewer.Focus();
    }
    void NextLook(int by)
    {
        var rows = Active.Rows; if (rows.Count == 0) return; var chosen = Active.Chosen.FirstOrDefault(); int i = chosen is null ? 0 : rows.IndexOf(chosen);
        var n = rows[Math.Clamp(i + by, 0, rows.Count - 1)]; if (n == chosen) return; Active.Pick([n]); _viewer!.Show(n.E);
    }

    public void Menu(Pane p)
    {
        var s = p.Selected; var paths = s.Select(e => e.Path).ToList(); var m = new ContextMenu();
        if (s.Count == 0)
        {
            if (p.Results || p.Folder.Length == 0) return;
            Add("New folder", NewFolder); if (FileClip.Get() is { } c) Add($"Paste {Count(c.files.Count)}", Paste);
            Gap(); Add("Copy path", () => FileClip.Text(p.Folder)); Add("Show in File Explorer", () => Shell.InExplorer(p.Folder)); Add("Properties", () => Shell.Properties(p.Folder, _h));
        }
        else
        {
            if (s is [var e])
            {
                Add("Open", () => Open(p, e)); if (e.IsFolder) Add("Open in a new tab", () => AddTab(e.Path)); else Add("Open with...", () => Shell.OpenWith(e.Path, _h));
                if (p.Results) Add("Go to its folder", () => { EndSearch(); p.Go(Path.GetDirectoryName(e.Path)!, e.Path); }); Add("Big preview", Look); Gap();
            }
            Add("Cut", () => Copy(true)); Add("Copy", () => Copy(false));
            if (Two && !p.Results) { var other = (p == _tab.Left ? _tab.Right : _tab.Left).Folder; var name = Places.NameOf(other); Add($"Copy to {name}", () => Bring(paths, other, false)); Add($"Move to {name}", () => Bring(paths, other, true)); }
            if (s.Count == 1) Add("Rename", Rename); Add("Delete", Delete); Gap(); Add("Copy path", () => FileClip.Text(string.Join(Environment.NewLine, paths)));
            if (s.Count == 1) { Add("Show in File Explorer", () => Shell.InExplorer(paths[0])); Add("Properties", () => Shell.Properties(paths[0], _h)); }
        }
        m.IsOpen = true;
        void Add(string t, Action a) => m.Items.Add(Make.Item(t.Replace("_", "__"), a));
        void Gap() => m.Items.Add(new Separator { Height = 1, Margin = new(8, 4, 8, 4), Background = Make.Brush("Hover") });
    }

    void Keys(object o, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key; var mod = Keyboard.Modifiers; bool typing = Keyboard.FocusedElement is TextBox { IsReadOnly: false };
        e.Handled = _closeOver is not null ? Covered(k, typing) : Always(k, mod) || !typing && OnFiles(k, mod);
    }
    bool Covered(Key k, bool typing)
    {
        if (k == Key.Escape) { _closeOver!(); return true; }
        if (_viewer is null || typing) return false;
        if (k == Key.Space) Look(); else if (k is Key.Left or Key.Up) NextLook(-1); else if (k is Key.Right or Key.Down) NextLook(1); else return false;
        return true;
    }
    bool Always(Key k, ModifierKeys mod)
    {
        bool ctrl = mod == ModifierKeys.Control, alt = mod == ModifierKeys.Alt;
        if (ctrl && k == Key.T) AddTab(Active.Folder);
        else if (ctrl && k == Key.W) CloseTab(_tab);
        else if (k == Key.Tab && (mod & ModifierKeys.Control) != 0) Use(_tabs[(_tabs.IndexOf(_tab) + ((mod & ModifierKeys.Shift) != 0 ? _tabs.Count - 1 : 1)) % _tabs.Count]);
        else if (ctrl && k is Key.F or Key.E && ctrl) { _search.Focus(); _search.SelectAll(); }
        else if (ctrl && k == Key.L || alt && k == Key.D) Active.EditPath();
        else if (k == Key.F3) SetTwo(!Two);
        else if (alt && k == Key.P) TogglePreview();
        else if (k == Key.Escape && _search.Text.Length > 0) { EndSearch(); Active.FocusList(); }
        else if (alt && k == Key.Left) Active.Back();
        else if (alt && k == Key.Right) Active.Forward();
        else if (alt && k == Key.Up) Active.Up();
        else if (k == Key.F5) { Sizes.Forget(Active.Folder); Active.Refresh(); }
        else return false;
        return true;
    }
    bool OnFiles(Key k, ModifierKeys mod)
    {
        bool ctrl = mod == ModifierKeys.Control, none = mod == ModifierKeys.None;
        if (k == Key.F6 && Two) { Activate(Active == _tab.Left ? _tab.Right : _tab.Left); Active.FocusList(); }
        else if (none && k == Key.Space) { if (Keyboard.FocusedElement is Button) return false; Look(); }
        else if (none && k == Key.Enter) { if (Keyboard.FocusedElement is Button || Active.Selected is not { Count: > 0 and < 11 } s) return false; foreach (var x in s) Open(Active, x); }
        else if (none && k == Key.Back) Active.Up();
        else if (none && k == Key.F2) Rename();
        else if (none && k == Key.Delete) Delete();
        else if (ctrl && k == Key.C) Copy(false);
        else if (ctrl && k == Key.X) Copy(true);
        else if (ctrl && k == Key.V) Paste();
        else if (ctrl && k == Key.Z) Undo();
        else if (ctrl && k == Key.A) Active.PickAll();
        else if (mod == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.N) NewFolder();
        else return false;
        return true;
    }
}
