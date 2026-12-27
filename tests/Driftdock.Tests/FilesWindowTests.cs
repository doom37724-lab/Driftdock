using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Driftdock.Files;
using Driftdock.Ui;
using static Driftdock.Tests.ExplorerTests;

namespace Driftdock.Tests;

/// <summary>What a file window does for the other windows and programs around it, and what it keeps in memory.</summary>
[Collection("files")]
public class FilesWindowTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("driftdock-win-").FullName; const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    public FilesWindowTests() => FileWork.NoWindows = true;
    public void Dispose() { FileWork.NoWindows = false; Directory.Delete(_d, true); }
    string Dir(string name) => Directory.CreateDirectory(Path.Combine(_d, name)).FullName;
    static string Put(string dir, string name, string text = "x") { var p = Path.Combine(dir, name); File.WriteAllText(p, text); return p; }
    static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any)!.GetValue(o)!;
    static object? Do(object o, string name, params object?[] with) => o.GetType().GetMethod(name, Any)!.Invoke(o, with);
    static void Until(Func<bool> ok, string what) { for (int i = 0; i < 300 && !ok(); i++) Pump(20); Assert.True(ok(), what); }
    static void With(string folder, Action<FilesWindow> a) => OneApp.Run(() => { (FilesState.Read() with { Two = false, Right = folder, Icons = 0 }).Save(); var w = OneApp.Window(folder); try { a(w); } finally { w.Close(); Pump(50); } });

    static DragEventArgs Drag(RoutedEvent what, UIElement on, IDataObject data, DragDropKeyStates keys = DragDropKeyStates.None)
    {
        var all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link; var e = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), Any, null, [data, keys, all, on, new Point(1, 1)], null)!;
        e.RoutedEvent = what; e.Effects = all; on.RaiseEvent(e); return e;   // all three: what WPF answers for a drop nobody took
    }

    [Fact] public void FilesCanBeDroppedOnATab()
    {
        string one = Dir("one"), two = Dir("two"), a = Put(two, "a.txt"), b = Put(two, "b.txt"); With(one, w =>
        {
            w.AddTab(two); Pump(50); Button Tab(int i) => (Button)((Grid)Get<StackPanel>(w, "_heads").Children[i]).Children[0]; Assert.Equal(two, w.Active.Folder);
            Drag(DragDrop.DragEnterEvent, Tab(0), FileClip.Data([a], false)); Assert.Equal(one, w.Active.Folder);
            var e = Drag(DragDrop.DragOverEvent, Tab(0), FileClip.Data([a], false)); Assert.True(e.Handled); Assert.Equal(DragDropEffects.Move, e.Effects); Assert.True(File.Exists(a));
            e = Drag(DragDrop.DropEvent, Tab(0), FileClip.Data([a], false)); Assert.True(e.Handled); Assert.Equal(DragDropEffects.None, e.Effects); Assert.True(File.Exists(Path.Combine(one, "a.txt"))); Assert.False(File.Exists(a));   // moved here, so the other side must not delete anything
            e = Drag(DragDrop.DropEvent, Tab(0), FileClip.Data([b], false), DragDropKeyStates.ControlKey); Assert.Equal(DragDropEffects.Copy, e.Effects); Assert.True(File.Exists(Path.Combine(one, "b.txt"))); Assert.True(File.Exists(b));
            foreach (var what in new[] { DragDrop.DragOverEvent, DragDrop.DropEvent })
            {
                e = Drag(what, Tab(0), new DataObject("only words")); Assert.True(e.Handled); Assert.Equal(DragDropEffects.None, e.Effects);
                e = Drag(what, Tab(0), FileClip.Data([one], false)); Assert.Equal(DragDropEffects.None, e.Effects);   // a folder into itself
                e = Drag(what, Get<TextBlock>(w, "_status"), FileClip.Data([b], false)); Assert.True(e.Handled); Assert.Equal(DragDropEffects.None, e.Effects);   // where nothing takes files
            }
        });
    }

    [Fact] public void PicturesNobodySeesAreLetGo()
    {
        string d = Dir("many"), other = Dir("other"); for (int i = 0; i < 80; i++) Put(d, $"File {i}.txt"); Put(other, "x.txt"); With(d, w =>
        {
            w.Zoom(1); var p = w.Active; Until(() => p.Rows.Count == 80, "80 files"); List<Row> Seen() => p.Rows.Where(r => r.OnScreen).ToList(); int Kept() => ((ICollection)typeof(Row).GetField("Kept", Any)!.GetValue(null)!).Count;
            Until(() => Seen().Count > 0 && Seen().All(r => r.Big is not null), "pictures"); var was = p.Rows.ToList(); var seen = Seen(); var pics = seen.Select(r => r.Big).ToList(); Assert.InRange(seen.Count, 1, 79);

            // read again after one file changed: only that one is new, and what was chosen stays chosen
            p.Pick([seen[0], seen[1]]); Put(d, seen[1].Name, "longer than before"); var changed = seen[1]; p.Refresh(); Until(() => !p.Rows.Contains(changed), "read again"); Pump(100);
            Assert.Equal(79, p.Rows.Count(was.Contains)); Assert.Equal(new[] { changed.Name, seen[0].Name }.Order(), p.Chosen.Select(r => r.Name).Order()); Assert.All(p.Chosen, r => Assert.Contains(r, p.Rows)); Assert.False(changed.OnScreen); Assert.Same(pics[0], seen[0].Big);
            var gone = Path.Combine(d, "not here.txt"); p.Refresh(gone); Pump(300); Assert.Empty(p.Chosen);   // asked for a file that isn't there: nothing else stays chosen
            p.Refresh(Path.Combine(d, seen[0].Name)); Until(() => p.Chosen.Count == 1, "chosen"); Assert.Same(seen[0], p.Chosen[0]);
            p.SortOn(SortBy.Name, true); Pump(100); Assert.InRange(Seen().Count, 1, 79); p.Refresh(null, true); Until(() => !p.Rows.Contains(seen[0]), "all new"); Pump(100); Assert.All(was, r => Assert.False(r.OnScreen));

            // somewhere else: none of the old ones counts as seen, and their pictures can go
            Until(() => Seen().All(r => r.Big is not null), "pictures again"); was = p.Rows.ToList(); p.Go(other); Until(() => p.Rows.Count == 1 && p.Rows[0].Big is not null, "the other folder"); Assert.All(was, r => Assert.False(r.OnScreen));
            Row.Free(0); Assert.Equal(1, Kept()); Assert.NotNull(p.Rows[0].Big);   // the one that can be seen stays
            w.AddTab(d); var q = w.Active; Until(() => q.Rows.Any(r => r.OnScreen), "second tab"); var last = q.Rows.ToList(); Do(w, "CloseTab", Get<object>(w, "_tab")); Pump(50); Assert.All(last, r => Assert.False(r.OnScreen));
            w.Zoom(-1); Pump(50); Assert.All(p.Rows, r => Assert.False(r.OnScreen));
        });
    }

    static bool Watches(Pane p) => p.GetType().GetField("_eye", Any)!.GetValue(p) is not null;
    [Fact] public void OnlyFoldersThatCanBeSeenAreWatched()
    {
        string deep = Dir(@"proj\renders"), other = Dir("other"); With(deep, w =>
        {
            Do(w, "SetTwo", false); var first = w.Active; Until(() => Watches(first), "watched"); w.AddTab(other); var second = w.Active; Assert.True(Watches(second)); Assert.False(Watches(first)); first.Resume(); Assert.False(Watches(first));   // after a file job neither
            Put(deep, "new.txt"); Directory.Move(Path.Combine(_d, "proj"), Path.Combine(_d, "proj2")); Directory.Move(Path.Combine(_d, "proj2"), Path.Combine(_d, "proj"));   // what File Explorer does
            Do(w, "Use", Get<IList>(w, "_tabs")[0]); Assert.True(Watches(first)); Assert.False(Watches(second)); Until(() => first.Rows.Count == 1, "looked at again");
            Put(deep, "more.txt"); Until(() => first.Rows.Count == 2, "follows changes again");
            Do(w, "SetTwo", true); var right = (Pane)Get<object>(w, "_tab").GetType().GetField("Right")!.GetValue(Get<object>(w, "_tab"))!; right.Go(other); Assert.True(Watches(right)); Do(w, "SetTwo", false); Assert.False(Watches(right)); Assert.True(Watches(first));
        });
    }

    [Fact] public void AnotherFileWindowLetsGoOfAFolderThatMoves()
    {
        string deep = Dir(@"proj\renders"), to = Dir("to"), start = Dir("start"); With(deep, b =>
        {
            Do(b, "SetTwo", false); Until(() => Watches(b.Active), "watched"); var a = OneApp.Window(start);
            try
            {
                Do(a, "Others", true); Assert.False(Watches(b.Active)); Assert.True(Watches(a.Active)); b.AddTab(to); Assert.True(Watches(b.Active)); Do(b, "Use", Get<IList>(b, "_tabs")[0]); Assert.False(Watches(b.Active));   // not again before the other one is done
                Do(a, "Others", false); Until(() => Watches(b.Active), "watched again"); var tab = Get<IList>(b, "_tabs")[1]!; var far = (Pane)tab.GetType().GetField("Left")!.GetValue(tab)!; var place = typeof(Pane).GetProperty("Folder")!;
                place.SetValue(far, @"\\nowhere\share"); Do(a, "Others", true); place.SetValue(far, to); Assert.False(Watches(b.Active)); Assert.False(Get<bool>(far, "_held"));   // a network folder isn't looked for afterwards: that could hang the window
                Do(a, "Others", false); Until(() => Watches(b.Active), "watched again");
                var job = a.Bring([Path.Combine(_d, "proj")], to, true); Until(() => job.IsCompleted, "moved"); Assert.True(job.Result); Assert.True(Directory.Exists(Path.Combine(to, @"proj\renders"))); Assert.False(Directory.Exists(deep));
                Until(() => b.Active.Folder == _d && Watches(b.Active), "went up to a folder that is still there");
            }
            finally { a.Close(); }
        });
    }

    [Fact] public void ADeleteForGoodThatStopsHalfwayIsToldAndNotUndone()
    {
        string d = Dir("del"), sub = Dir(@"del\sub"), a = Put(sub, "a.txt"), old = Put(d, "old.txt"); With(d, w =>
        {
            Until(() => w.Active.Rows.Count == 2, "two things"); var undo = Get<Stack<List<Step>>>(w, "_undo"); string Says() => Get<TextBlock>(w, "_status").Text;
            var job = w.Bring([old], Dir("moved"), true); Until(() => job.IsCompleted && undo.Count == 1, "something older to undo"); Entry Sub() => w.Active.Rows.Single(r => r.Name == "sub").E; Until(() => w.Active.Rows.Count == 1, "read again"); FileWork.ForGood = true;
            try
            {
                using (new FileStream(Path.Combine(sub, "zz.txt"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    Do(w, "Delete", new List<Entry> { Sub() }); Until(() => !File.Exists(a) && !Get<bool>(w, "_deleting"), "deleted some"); Assert.Contains("for good", Says()); Assert.Equal(2, undo.Count); Assert.Empty(undo.Peek());
                    Do(w, "Undo"); Assert.Contains("can't be undone", Says()); Assert.False(File.Exists(old)); Assert.Single(undo);   // the older move isn't taken back by surprise
                    Do(w, "Delete", new List<Entry> { Sub() }); Until(() => !Get<bool>(w, "_deleting"), "nothing left it could delete"); Assert.Equal("Nothing was changed.", Says()); Assert.Single(undo);
                }
            }
            finally { FileWork.ForGood = false; }
        });
    }

    static string Kept => Path.Combine(Driftdock.Sys.Store.Folder, "files.json");
    [Fact] public async Task PinnedFoldersSurviveWindowsThatSaveTogether()
    {
        var had = new FilesState { Pins = ["mine"], W = 900 }; had.Save();
        using (new FileStream(Kept, FileMode.Open, FileAccess.Read, FileShare.None)) { Assert.Null(FilesState.TryRead()); Assert.Equal(["mine", "new"], FilesState.Change(had, s => s with { Pins = [.. s.Pins, "new"] }).Pins); }
        var held = new FileStream(Kept, FileMode.Open, FileAccess.Read, FileShare.None); var read = Task.Run(FilesState.TryRead); await Task.Delay(25); held.Dispose(); Assert.Equal(["mine"], (await read)!.Pins);   // a moment later it works
        File.WriteAllText(Kept, "{ broken"); Assert.Null(FilesState.TryRead()); Assert.Empty(FilesState.Read().Pins); File.Delete(Kept); Assert.Empty(FilesState.TryRead()!.Pins);
        had.Save(); await Task.WhenAll(Enumerable.Range(0, 6).Select(t => Task.Run(() => { for (int i = 0; i < 8; i++) FilesState.Change(new(), s => s with { Pins = [.. s.Pins, $"{t}-{i}"] }); })));
        var now = FilesState.Read(); Assert.Equal(49, now.Pins.Count); Assert.Equal(49, now.Pins.Distinct().Count()); Assert.Equal(900, now.W);
        // a window that only looks, because it came to the front, must not make a save get lost
        had.Save(); bool stop = false; var look = Task.Run(() => { while (!Volatile.Read(ref stop)) { FilesState.TryRead(); Thread.Sleep(1); } }); for (int i = 0; i < 150; i++) FilesState.Change(new(), s => s with { Pins = [.. s.Pins, $"{i}"] }); Volatile.Write(ref stop, true); await look; Assert.Equal(151, FilesState.Read().Pins.Count);
    }
    [Fact] public void AWindowThatClosesKeepsThePins()
    {
        string d = Dir("pins"), keep = Dir("keep"); new FilesState().Save(); FileStream? held = null;
        try { With(d, w => { Do(w, "Pin", keep, true); Do(w, "Pin", keep, true); Assert.Equal([keep], FilesState.Read().Pins); held = new(Kept, FileMode.Open, FileAccess.Read, FileShare.None); }); } finally { held?.Dispose(); }
        Assert.Equal([keep], FilesState.Read().Pins); With(d, w => { FilesState.Change(new(), s => s with { Pins = [.. s.Pins, d] }); }); Assert.Equal([keep, d], FilesState.Read().Pins);   // what another window pinned meanwhile stays too
        With(d, w => Do(w, "Pin", keep, false)); Assert.Equal([d], FilesState.Read().Pins); File.Delete(Kept);
    }

    [Fact] public void TheFolderItWasStartedInIsLeft()
    {
        var was = Environment.CurrentDirectory; var f = Put(Dir("start"), "a.txt");
        try { Environment.CurrentDirectory = _d; Assert.Equal(f, FilesApp.Settle(@"start\a.txt")); Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.CurrentDirectory, true); Assert.Equal("shell:x", FilesApp.Settle("shell:x")); Assert.Null(FilesApp.Settle(null)); }
        finally { Environment.CurrentDirectory = was; }
    }
}
