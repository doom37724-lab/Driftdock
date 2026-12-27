using System.IO;
using System.Runtime.InteropServices;

namespace Driftdock.Files;

public enum Did { Moved, Renamed, Deleted }
/// <summary>One thing that can be taken back: where it was, and where it is now (for a delete: its place in the Recycle Bin).</summary>
public sealed record Step(Did What, string From, string To);
/// <param name="Gone">How many things were deleted for good, also when the job was stopped halfway</param>
public sealed record Outcome(bool Finished, List<Step> Steps, List<string> Made, int Gone = 0);

/// <summary>
/// Copy, move, rename and delete, all done by Windows' own file engine (the one File Explorer uses). It shows the normal
/// progress window, asks before replacing anything, and asks for admin rights when a place needs them.
/// Delete always means the Recycle Bin; where there is none, Windows asks before deleting for good.
/// </summary>
public static class FileWork
{
    [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")] class Engine { }
    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        uint Advise(ISink s); void Unadvise(uint c); void SetOperationFlags(uint f); void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m); void SetProgressDialog(nint d); void SetProperties(nint p);
        void SetOwnerWindow(nint h); void ApplyPropertiesToItem(nint i); void ApplyPropertiesToItems(nint i);
        void RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string name, ISink? s); void RenameItems(nint i, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem(IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, ISink? s); void MoveItems(nint i, IShellItem to);
        void CopyItem(IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, ISink? s); void CopyItems(nint i, IShellItem to);
        void DeleteItem(IShellItem i, ISink? s); void DeleteItems(nint i);
        void NewItem(IShellItem to, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, ISink? s);
        [PreserveSig] int PerformOperations(); [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { nint BindToHandler(nint c, ref Guid a, ref Guid b); IShellItem GetParent(); [PreserveSig] int GetDisplayName(uint kind, out nint name); uint GetAttributes(uint mask); int Compare(IShellItem o, uint h); }
    [ComImport, Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISink
    {
        [PreserveSig] int StartOperations(); [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRenameItem(uint f, IShellItem i, nint n); [PreserveSig] int PostRenameItem(uint f, IShellItem i, nint n, int hr, IShellItem? made);
        [PreserveSig] int PreMoveItem(uint f, IShellItem i, IShellItem to, nint n); [PreserveSig] int PostMoveItem(uint f, IShellItem i, IShellItem to, nint n, int hr, IShellItem? made);
        [PreserveSig] int PreCopyItem(uint f, IShellItem i, IShellItem to, nint n); [PreserveSig] int PostCopyItem(uint f, IShellItem i, IShellItem to, nint n, int hr, IShellItem? made);
        [PreserveSig] int PreDeleteItem(uint f, IShellItem i); [PreserveSig] int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem? made);
        [PreserveSig] int PreNewItem(uint f, IShellItem to, nint n); [PreserveSig] int PostNewItem(uint f, IShellItem to, nint n, nint t, uint a, int hr, IShellItem? made);
        [PreserveSig] int UpdateProgress(uint total, uint done); [PreserveSig] int ResetTimer(); [PreserveSig] int PauseTimer(); [PreserveSig] int ResumeTimer();
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern IShellItem SHCreateItemFromParsingName(string path, nint bind, ref Guid iid);

    // undo: allowed; new folders: don't ask; warn when something would be gone for good; delete = Recycle Bin
    const uint AllowUndo = 0x40, NoMkdirAsk = 0x200, NoAsk = 0x10, WarnForGood = 0x4000, Recycle = 0x80000, NewNameIfTaken = 0x8, Silent = 0x4 | 0x400;

    /// <summary>For tests: no windows at all, and anything that would need a question fails instead.</summary>
    internal static bool NoWindows;

    /// <summary>For tests: answers Yes to "put these folders together?".</summary>
    internal static bool SayYes;

    /// <summary>For tests: deletes for good, as on a drive without a Recycle Bin.</summary>
    internal static bool ForGood;

    /// <summary>
    /// Writes down what really happened to each item, which can differ from what was asked (skipped, renamed, put together).
    /// Windows can report a folder and then everything in it before the folder is done, so the places are kept on a stack.
    /// </summary>
    sealed class Notes : ISink
    {
        readonly List<Step> _steps = []; public readonly List<string> Made = []; public int Gone; readonly Stack<(string from, string? there)> _now = new();
        const int PutTogether = 0x270006;   // what Windows answers when a rename joined two folders, also for the folders inside them
        static string Path(IShellItem i) { if (i.GetDisplayName(0x80058000, out var p) != 0) return ""; try { return Marshal.PtrToStringUni(p) ?? ""; } finally { Marshal.FreeCoTaskMem(p); } }

        int Before(IShellItem i, string? there = null) { _now.Push((Path(i), there)); return 0; }
        int After(Did d, int hr, IShellItem? made)
        {
            if (!_now.TryPop(out var was) || hr < 0 || made is null) return 0;
            var to = Path(made); if (to == "" || was.from == "" || to == was.from) return 0;
            if (d != Did.Deleted && _now.Count == 0) Made.Add(to);
            // put together with a folder that was already there: that folder didn't move, only the things in it did
            if (was.there is not null && (Same(was.there, to) || hr == PutTogether)) return 0;
            _steps.Add(new(d, was.from, to)); return 0;
        }
        public int PreRenameItem(uint f, IShellItem i, nint n)
        {
            // inside two folders being joined Windows gives no new name; "there" is then only a sign that this is a folder
            var from = Path(i); var target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(from) ?? "", Marshal.PtrToStringUni(n) ?? "");
            return Before(i, Directory.Exists(from) && Directory.Exists(target) && !Same(from, target) ? target : null);
        }
        public int PostRenameItem(uint f, IShellItem i, nint n, int hr, IShellItem? made) => After(Did.Renamed, hr, made);
        public int PreDeleteItem(uint f, IShellItem i) => Before(i);
        public int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem? made)
        {
            // Windows also says yes to a folder before what is in it is gone, so only what really isn't there any more counts
            if (hr >= 0 && made is null && _now.TryPeek(out var was) && was.from.Length > 0 && !Exists(was.from)) Gone++; return After(Did.Deleted, hr, made);
        }
        public int PreMoveItem(uint f, IShellItem i, IShellItem to, nint n)
        {
            var from = Path(i); var name = n == 0 ? "" : Marshal.PtrToStringUni(n) ?? ""; var target = System.IO.Path.Combine(Path(to), name.Length > 0 ? name : System.IO.Path.GetFileName(from));
            return Before(i, Directory.Exists(from) && Directory.Exists(target) && !Same(from, target) ? target : null);
        }
        public int PostMoveItem(uint f, IShellItem i, IShellItem to, nint n, int hr, IShellItem? made) => After(Did.Moved, hr, made);
        int _copies;   // only the things asked for count, not all that is in them
        public int PreCopyItem(uint f, IShellItem i, IShellItem to, nint n) { _copies++; return 0; }
        public int PostCopyItem(uint f, IShellItem i, IShellItem to, nint n, int hr, IShellItem? made) { if (--_copies <= 0 && hr >= 0 && made is not null) Made.Add(Path(made)); return 0; }
        public int PreNewItem(uint f, IShellItem to, nint n) => 0;
        public int PostNewItem(uint f, IShellItem to, nint n, nint t, uint a, int hr, IShellItem? made) { if (hr >= 0 && made is not null) Made.Add(Path(made)); return 0; }
        public int StartOperations() => 0; public int FinishOperations(int hr) => 0; public int UpdateProgress(uint t, uint d) => 0; public int ResetTimer() => 0; public int PauseTimer() => 0; public int ResumeTimer() => 0;

        /// <summary>What undo has to do. A folder that moved whole is one step; one that left something behind is undone piece by piece.</summary>
        public List<Step> Steps()
        {
            static bool In(string p, string dir) => p.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
            var all = _steps.Where(s => s.What != Did.Moved || !(Directory.Exists(s.To) && Directory.Exists(s.From))).ToList();
            var whole = all.Where(s => s.What != Did.Renamed && (s.What == Did.Deleted || Directory.Exists(s.To))).ToList();
            return all.Where(s => !whole.Exists(w => w != s && w.What == s.What && In(s.From, w.From) && (s.What == Did.Deleted || In(s.To, w.To)))).ToList();
        }
    }

    static IShellItem Item(string path) { var iid = typeof(IShellItem).GUID; return SHCreateItemFromParsingName(path, 0, ref iid); }

    static Task<Outcome> Run(nint owner, uint flags, Action<IFileOperation> fill)
    {
        var done = new TaskCompletionSource<Outcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            var notes = new Notes();
            try
            {
                var op = (IFileOperation)new Engine(); if (owner != 0) op.SetOwnerWindow(owner);
                op.SetOperationFlags(flags | (NoWindows ? Silent : 0) | (SayYes ? NoAsk : 0)); op.Advise(notes); fill(op);
                int hr = op.PerformOperations(); done.SetResult(new(hr >= 0 && !op.GetAnyOperationsAborted(), notes.Steps(), notes.Made, notes.Gone));
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException) { Sys.Log.Write("A file job stopped", ex); done.SetResult(new(false, notes.Steps(), notes.Made, notes.Gone)); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = false };   // quitting Driftdock halfway lets a copy finish
        t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
    }

    public static Task<Outcome> Copy(IReadOnlyList<string> what, string to, nint owner) =>
        Run(owner, AllowUndo | NoMkdirAsk | (what.All(w => Same(Path.GetDirectoryName(w), to)) ? NewNameIfTaken : 0), op => { var d = Item(to); foreach (var w in what) op.CopyItem(Item(w), d, null, null); });

    public static Task<Outcome> Move(IReadOnlyList<string> what, string to, nint owner) =>
        Run(owner, AllowUndo | NoMkdirAsk, op => { var d = Item(to); foreach (var w in what.Where(w => !Same(Path.GetDirectoryName(w), to))) op.MoveItem(Item(w), d, null, null); });

    public static Task<Outcome> Rename(string what, string name, nint owner) => Run(owner, AllowUndo, op => op.RenameItem(Item(what), name, null));
    public static Task<Outcome> Delete(IReadOnlyList<string> what, nint owner) => Run(owner, ForGood ? NoAsk : AllowUndo | Recycle | NoAsk | WarnForGood, op => { foreach (var w in Outer(what)) op.DeleteItem(Item(w), null); });
    /// <summary>Leaves out what is inside another thing on the list: it goes, and comes back, with that folder.</summary>
    internal static List<string> Outer(IReadOnlyList<string> what)
    {
        var all = what.Select(w => w.TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return what.Where(w => { for (var p = Path.GetDirectoryName(w.TrimEnd('\\')); p is not null; p = Path.GetDirectoryName(p)) if (all.Contains(p)) return false; return true; }).ToList();
    }
    public static Task<Outcome> NewFolder(string where, string name, nint owner) => Run(owner, AllowUndo | NewNameIfTaken, op => op.NewItem(Item(where), 0x10, name, null, null));

    public static Task<Outcome> NewFile(string where, string name, nint owner) => Run(owner, AllowUndo | NewNameIfTaken, op => op.NewItem(Item(where), 0x80, name, null, null));

    public static bool Same(string? a, string? b) => string.Equals(a?.TrimEnd('\\'), b?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    /// <summary>True when a folder would end up inside itself.</summary>
    public static bool IntoItself(IEnumerable<string> what, string to) => what.Any(w => Same(w, to) || to.StartsWith(w.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Takes back one job, last step first. Never replaces anything: if the old place is taken by now, Windows asks.</summary>
    public static async Task<bool> Undo(IReadOnlyList<Step> steps, nint owner)
    {
        var back = steps.Reverse().ToList(); bool ok = true;
        var trash = back.Where(s => s.What == Did.Deleted).ToList(); if (trash.Count > 0) ok &= await Restore(trash);
        foreach (var s in back.Where(s => s.What == Did.Renamed)) ok &= Exists(s.To) && (await Run(owner, AllowUndo, op => op.RenameItem(Item(s.To), Path.GetFileName(s.From), null))).Finished;
        // strictly in order: a folder must not go back before the things that were put into it later
        var moved = back.Where(s => s.What == Did.Moved).ToList();
        for (int i = 0; i < moved.Count;)
        {
            var dir = Path.GetDirectoryName(moved[i].From)!; var g = moved.Skip(i).TakeWhile(s => Same(Path.GetDirectoryName(s.From), dir)).ToList(); i += g.Count;
            var here = g.Where(s => Exists(s.To)).ToList(); ok &= here.Count == g.Count; if (here.Count == 0) continue;
            // a folder that went to another drive, or was put together with another, is gone by now
            try { Directory.CreateDirectory(dir); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ok = false; continue; }
            ok &= (await Run(owner, AllowUndo | NoMkdirAsk, op => { var d = Item(dir); foreach (var s in here) op.MoveItem(Item(s.To), d, Path.GetFileName(s.From), null); })).Finished;
        }
        return ok;
    }
    static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

    /// <summary>Uses the Recycle Bin's own "Restore", so nothing half-forgotten is left in it.</summary>
    static Task<bool> Restore(List<Step> steps)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try
            {
                var want = steps.ToDictionary(s => s.To, s => s.From, StringComparer.OrdinalIgnoreCase); int left = 0;
                // "Restore" would ask about replacing; if something new sits in the old place, leave both alone
                foreach (var s in steps.Where(s => Exists(s.From))) { want.Remove(s.To); left++; }
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!; var found = new List<(dynamic item, string from)>();
                foreach (dynamic i in shell.NameSpace(10).Items()) { if (want.Count == found.Count) break; string p = i.Path; if (want.TryGetValue(p, out var from)) found.Add((i, from)); }
                foreach (var (i, from) in found)
                {
                    i.InvokeVerb("undelete");
                    for (int n = 0; n < 200 && !Exists(from); n++) { Thread.Sleep(25); Pump(); }
                    if (!Exists(from)) left++;
                }
                done.SetResult(left == 0 && found.Count == want.Count);
            }
            catch (Exception ex) { Sys.Log.Write("Could not restore from the Recycle Bin", ex); done.SetResult(false); }
        }) { IsBackground = false };
        t.SetApartmentState(ApartmentState.STA); t.Start(); return done.Task;
    }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint H; public uint M; public nint W, L; public uint T; public int X, Y; }
    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG m, nint h, uint a, uint b, uint r);
    [DllImport("user32.dll")] static extern nint DispatchMessageW(ref MSG m);
    static void Pump() { while (PeekMessageW(out var m, 0, 0, 0, 1)) DispatchMessageW(ref m); }
}
