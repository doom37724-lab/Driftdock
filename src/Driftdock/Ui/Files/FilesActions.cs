using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Driftdock.Files;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>What the file window can do with files: open, copy, move, rename, delete, undo, and the keys and menus for it.</summary>
sealed partial class FilesWindow
{
    readonly Stack<List<Step>> _undo = new(); Viewer? _viewer; ShellMenu? _shellMenu; Action? _closeOver;

    public void Open(Pane p, Entry e)
    {
        var folder = e.IsFolder ? e.Path : Shell.FolderBehind(e.Path);
        if (folder is not null) { EndSearch(); p.Go(folder); p.FocusList(); }
        // an archive that Windows would hand to File Explorer goes to the program that is there for it
        else if ((Archives.ExplorersOwn(e.Path) && Archives.Find() is { } a ? a.Open(e.Path) : Shell.Open(e.Path)) is { } wrong) Say(wrong);
    }

    /// <summary>Unpacks archives, one after the other: into this folder, or each into a folder of its own.</summary>
    async void Extract(Archives with, List<string> archives, bool own)
    {
        int done = 0; string? last = null; var where = Path.GetDirectoryName(archives[0]) ?? ""; Say($"{with.Name} is unpacking...");
        await Work(async () => { foreach (var a in archives) { var here = Path.GetDirectoryName(a) ?? ""; var to = own ? Path.Combine(here, Archives.NameFor(a)) : here; if (await with.Extract(a, to)) { done++; last = to; } } return 0; });
        if (_undo.TryPeek(out var top) && top.Count > 0) _undo.Push([]);   // Undo must not quietly take back something older
        Again(where, own ? last : null); Say(done == archives.Count ? own && last is not null && done == 1 ? $"Unpacked to {Path.GetFileName(last)}." : "Unpacked." : done > 0 ? "Not everything was unpacked." : "It was not unpacked.");
    }

    int _jobs; bool _closing, _undoing, _deleting;
    IEnumerable<Pane> Panes => _tabs.SelectMany(t => new[] { t.Left, t.Right }).Where(p => p.Folder.Length > 0);

    /// <summary>Runs one file job. The window stays until all are done, and folders that are about to go are let go of first.</summary>
    async Task<T> Work<T>(Func<Task<T>> job, IEnumerable<string>? going = null)
    {
        _jobs++; var held = going is null ? [] : Panes.Where(p => p.Hold(going)).ToList(); if (going is not null) { _asking++; Others(true); }
        try { return await job(); }
        finally { if (going is not null && --_asking == 0) Others(false); if (--_jobs == 0 && _closing) _ = Dispatcher.BeginInvoke(Close); else { var open = Panes.ToHashSet(); held.Where(open.Contains).ToList().ForEach(p => p.Resume()); } }
    }

    /// <summary>Files were dropped. What an archive program or mail app puts in the temp folder is gone right after the drop, so that is waited for.</summary>
    /// <returns>What to tell the other side. "None" after a move: Windows has done it, the other side must not delete anything.</returns>
    public DragDropEffects Take(string[] files, string to, bool move)
    {
        var temp = Path.GetTempPath(); if (Pane.Own || !files.Any(f => f.StartsWith(temp, StringComparison.OrdinalIgnoreCase))) { _ = Dispatcher.BeginInvoke(() => Bring(files, to, move)); return move ? DragDropEffects.None : DragDropEffects.Copy; }
        var wait = new System.Windows.Threading.DispatcherFrame(); bool ok = false; Go(); System.Windows.Threading.Dispatcher.PushFrame(wait); return ok && !move ? DragDropEffects.Copy : DragDropEffects.None;
        async void Go() { try { ok = await Bring(files, to, move); } finally { wait.Continue = false; } }
    }

    /// <summary>Copies or moves things here. Windows shows the progress and asks before it replaces anything.</summary>
    public async Task<bool> Bring(IReadOnlyList<string> files, string to, bool move)
    {
        if (FileWork.IntoItself(files, to)) { Say("A folder can't go inside itself."); return false; }
        var pane = Active; var was = (pane.Folder, Chosen: pane.Selected.ConvertAll(e => e.Path)); Say(move ? "Moving..." : "Copying...");
        var r = await Work(() => move ? FileWork.Move(files, to, _h) : FileWork.Copy(files, to, _h), move ? files : null);
        // the new files get chosen only if the person hasn't gone on to something else meanwhile
        bool still = pane == Active && pane.Folder == was.Folder && (pane.Selected.ConvertAll(e => e.Path).SequenceEqual(was.Chosen) || move && pane.Selected.Count == 0);
        Done(r, r.Made.Count == 0 ? "Nothing was changed." : $"{(move ? "Moved" : "Copied")} {Count(r.Made.Count)} to {Places.NameOf(to)}.", still ? r.Made.FirstOrDefault() : null, to); return r.Finished;
    }
    static string Count(int n) => n == 1 ? "1 thing" : $"{n} things";

    /// <param name="gone">Something was deleted for good</param>
    void Done(Outcome r, string said, string? pick, string? where, bool gone = false)
    {
        // an empty job marks something that can't be taken back, so Undo doesn't quietly take back an older one instead
        if (r.Steps.Count > 0) _undo.Push(r.Steps); else if ((r.Made.Count > 0 || gone) && _undo.TryPeek(out var top) && top.Count > 0) _undo.Push([]); _undoButton.IsEnabled = _undo.Count > 0 && !_undoing;
        foreach (var p in r.Steps.SelectMany(s => new[] { s.From, s.To }).Concat(r.Made)) Sizes.Forget(p);
        Again(where, pick); if (Active.Results && r.Steps.Count > 0) Find(true);
        Say(r.Finished ? said : r.Made.Count + r.Steps.Count + r.Gone == 0 ? "Nothing was changed." : r.Gone > 0 ? "Not everything was done, and some things were deleted for good." : "Not everything was done.");
    }
    void Again(string? where, string? pick) { foreach (var p in Panes.ToList()) p.Refresh(where is not null && p == Active && FileWork.Same(p.Folder, where) ? pick : null); }

    async void Undo()
    {
        if (_undoing || _undo.Count == 0) return; if (_jobs > 0) { Say("Wait until the other job is done."); return; }
        if (_undo.Peek().Count == 0) { _undo.Pop(); Say("The last thing you did can't be undone. Press Undo again to take back the one before it."); return; }
        _undoing = true; _undoButton.IsEnabled = false; var steps = _undo.Pop(); Say("Putting it back...");
        try
        {
            bool ok = await Work(() => FileWork.Undo(steps, _h), steps.Select(s => s.To).ToList());
            if (!ok && steps.Where(s => File.Exists(s.To) || Directory.Exists(s.To)).ToList() is { Count: > 0 } left) _undo.Push(left);   // clear the way and try again
            foreach (var s in steps) { Sizes.Forget(s.From); Sizes.Forget(s.To); } Again(null, null); if (Active.Results) Find(true);
            Say(ok ? "Put back." : "Not everything could be put back: something else is in its place, or it's gone.");
        }
        finally { _undoing = false; _undoButton.IsEnabled = _undo.Count > 0; }
    }

    async void Delete(List<Entry> s)
    {
        if (s.Count == 0 || _deleting) return; _deleting = true; var paths = s.ConvertAll(e => e.Path);
        try
        {
            var r = await Work(() => FileWork.Delete(paths, _h), paths);
            // without a place in the Recycle Bin there is nothing to undo: Windows asked, and deleted it for good, also when it was stopped halfway
            Done(r, r.Steps.Count == 0 ? "Deleted." : $"{Count(r.Steps.Count)} in the Recycle Bin. Undo brings {(r.Steps.Count == 1 ? "it" : "them")} back.", null, null, r.Gone > 0);
        }
        finally { _deleting = false; }
    }

    void Copy(List<Entry> chosen, bool cut)
    {
        var s = chosen.ConvertAll(e => e.Path); if (s.Count == 0) return;
        if (!FileClip.Put(s, cut)) { Say("Another program is using the clipboard. Try again."); return; }
        CutNow = new(cut ? s : [], StringComparer.OrdinalIgnoreCase); foreach (var p in Panes) p.Light(); Say($"{Count(s.Count)} ready to paste.");
    }
    void Paste()
    {
        if (Active.Results || FileClip.Get() is not var (files, move)) return;
        if (move) { FileClip.Done(); CutNow.Clear(); } _ = Bring(files, Active.Folder, move);
    }

    async void Rename(Entry e)
    {
        int stem = e.IsFolder ? e.Name.Length : Path.GetFileNameWithoutExtension(e.Name).Length;
        if (await Ask("New name", e.Name, "Rename", stem) is not { } name || name == e.Name) return;
        var r = await Work(() => FileWork.Rename(e.Path, name, _h), [e.Path]); Done(r, "Renamed.", r.Made.FirstOrDefault(), Path.GetDirectoryName(e.Path));
    }
    async void NewFolder()
    {
        if (Active.Results) return; var f = Active.Folder; if (await Ask("New folder", "New folder", "Make it", 10) is not { } name) return;
        var r = await Work(() => FileWork.NewFolder(f, name, _h)); Done(r, "Folder made.", r.Made.FirstOrDefault(), f);
    }

    async void NewText()
    {
        if (Active.Results) return; var f = Active.Folder; if (await Ask("New text file", "New text file.txt", "Make it", 13) is not { } name) return;
        var r = await Work(() => FileWork.NewFile(f, name, _h)); Done(r, "File made.", r.Made.FirstOrDefault(), f);
    }

    /// <summary>Windows' own menu, for everything other programs added to it.</summary>
    void WindowsMenu(Pane p, List<Entry> s, bool more)
    {
        var folder = s.Count == 0 ? p.Folder : Path.GetDirectoryName(s[0].Path) ?? ""; if (_shellMenu is not null || folder.Length == 0) return;
        if (s.Exists(e => !FileWork.Same(Path.GetDirectoryName(e.Path), folder))) { Say("These are in different folders. Windows' menu works for one folder at a time."); return; }
        if (ShellMenu.For(folder, s.ConvertAll(e => e.Path), _h, more) is not { } m) { Say("Windows has no menu for this."); return; }
        using (_shellMenu = m) try { Native.GetCursorPos(out var at); m.Show(at.X, at.Y, Mine); } finally { _shellMenu = null; }
        if (s.Count == 0) p.Refresh();
        bool Mine(string word)
        {
            switch (word)   // these stay here, so Undo and the messages keep working
            {
                case "delete" when s.Count > 0: Delete(s); return true; case "rename" when s.Count == 1: Rename(s[0]); return true; case "copy" when s.Count > 0: Copy(s, false); return true; case "cut" when s.Count > 0: Copy(s, true); return true;
                case "paste": if (s.Count == 0) Paste(); else if (s is [{ IsFolder: true } into] && FileClip.Get() is var (files, move)) { if (move) { FileClip.Done(); CutNow.Clear(); } _ = Bring(files, into.Path, move); } return true;
                case "open" when s is [{ IsFolder: true } f]: Open(p, f); return true; default: return false;
            }
        }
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

    /// <param name="keys">Asked for with the keyboard: it opens at the chosen file instead of at the mouse</param>
    public void Menu(Pane p, bool keys = false)
    {
        var s = p.Selected; var paths = s.Select(e => e.Path).ToList(); var m = new ContextMenu();
        if (s.Count == 0)
        {
            if (p.Results || p.Folder.Length == 0) return;
            Add("New folder", NewFolder); Add("New text file", NewText); if (FileClip.Get() is { } c) Add($"Paste {Count(c.files.Count)}", Paste);
            Gap(); Add(Hidden ? "Don't show hidden files" : "Show hidden files", ToggleHidden); Add("Copy path", () => FileClip.Text(p.Folder)); Add("Show in File Explorer", () => Shell.InExplorer(p.Folder)); Add("Properties", () => Shell.Properties(p.Folder, _h));
        }
        else
        {
            if (s is [var e])
            {
                Add("Open", () => Open(p, e)); if (e.IsFolder) { Add("Open in a new tab", () => AddTab(e.Path)); bool there = _pins.Exists(x => FileWork.Same(x, e.Path)); Add(there ? "Take out of the list on the left" : "Keep in the list on the left", () => Pin(e.Path, !there)); } else Add("Open with...", () => Shell.OpenWith(e.Path, _h));
                if (p.Results) Add("Go to its folder", () => { EndSearch(); p.Go(Path.GetDirectoryName(e.Path)!, e.Path); }); Add("Big preview", Look); Gap();
            }
            if (s.TrueForAll(x => !x.IsFolder && Archives.Is(x.Path)) && Archives.Find() is { } zip)
            {
                var whole = Archives.Whole(paths); Add("Extract here", () => Extract(zip, whole, false)); Add(whole.Count == 1 ? $"Extract to \"{Archives.NameFor(whole[0])}\\\"" : "Extract each to its own folder", () => Extract(zip, whole, true));
                if (paths.Count == 1) Add($"Open with {zip.Name}", () => { if (zip.Open(paths[0]) is { } wrong) Say(wrong); }); Gap();
            }
            Add("Cut", () => Copy(s, true)); Add("Copy", () => Copy(s, false));   // what was right-clicked, even if the list changes meanwhile
            if (Two && !p.Results) { var other = (p == _tab.Left ? _tab.Right : _tab.Left).Folder; var name = Places.NameOf(other); Add($"Copy to {name}", () => _ = Bring(paths, other, false)); Add($"Move to {name}", () => _ = Bring(paths, other, true)); }
            if (s.Count == 1) Add("Rename", () => Rename(s[0])); Add("Delete", () => Delete(s)); Gap(); Add("Copy path", () => FileClip.Text(string.Join(Environment.NewLine, paths)));
            if (s.Count == 1) { Add("Show in File Explorer", () => Shell.InExplorer(paths[0])); Add("Properties", () => Shell.Properties(paths[0], _h)); }
        }
        bool shift = Keyboard.Modifiers == ModifierKeys.Shift; Gap(); Add("Show more options", () => Dispatcher.BeginInvoke(() => WindowsMenu(p, s, shift), System.Windows.Threading.DispatcherPriority.ContextIdle));
        if (keys) { m.PlacementTarget = Keyboard.FocusedElement as ListBoxItem ?? (UIElement)p; m.Placement = m.PlacementTarget == p ? System.Windows.Controls.Primitives.PlacementMode.Center : System.Windows.Controls.Primitives.PlacementMode.Bottom; }
        m.IsOpen = true;
        void Add(string t, Action a) => m.Items.Add(Make.Item(t.Replace("_", "__"), a));
        void Gap() => m.Items.Add(new Separator { Height = 1, Margin = new(8, 4, 8, 4), Background = Make.Brush("Hover") });
    }

    void Keys(object o, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key; var mod = Keyboard.Modifiers; bool typing = Keyboard.FocusedElement is TextBox { IsReadOnly: false };
        // holding a key down must never delete, paste or undo again and again
        if (e.IsRepeat && !typing && (k == Key.Delete || mod == ModifierKeys.Control && k is Key.V or Key.Z or Key.X)) { e.Handled = true; return; }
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
        else if (k == Key.F5) { Sizes.Forget(Active.Folder); Active.Refresh(null, true); }
        else return false;
        return true;
    }
    bool OnFiles(Key k, ModifierKeys mod)
    {
        bool ctrl = mod == ModifierKeys.Control, none = mod == ModifierKeys.None;
        if (k == Key.F6 && Two) { Activate(Active == _tab.Left ? _tab.Right : _tab.Left); Active.FocusList(); }
        else if (none && k == Key.Space) { if (Keyboard.FocusedElement is Button) return false; Look(); }
        else if (none && k == Key.Enter) { if (Keyboard.FocusedElement is Button || Active.Selected is not { Count: > 0 and < 11 } s) return false; foreach (var x in s) Open(Active, x); }
        else if ((k is Key.Left or Key.Right or Key.Up or Key.Down) && (mod is ModifierKeys.None or ModifierKeys.Shift) && Keyboard.FocusedElement is not Button && Active.Arrow(k, mod == ModifierKeys.Shift)) { }
        else if (none && k == Key.Apps || mod == ModifierKeys.Shift && k == Key.F10) Menu(Active, true);
        else if (ctrl && k == Key.H) ToggleHidden();
        else if (none && k == Key.Back) Active.Up();
        else if (none && k == Key.F2) { if (Active.Selected is [var one]) Rename(one); }
        else if (none && k == Key.Delete) Delete(Active.Selected);
        else if (ctrl && k == Key.C) Copy(Active.Selected, false);
        else if (ctrl && k == Key.X) Copy(Active.Selected, true);
        else if (ctrl && k == Key.V) Paste();
        else if (ctrl && k == Key.Z) Undo();
        else if (ctrl && k == Key.A) Active.PickAll();
        else if (mod == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.N) NewFolder();
        else return false;
        return true;
    }
}
