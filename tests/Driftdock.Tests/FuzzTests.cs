using System.IO;
using Driftdock.Files;

/// <summary>Hundreds of random moves, renames and deletes on made-up files, with folders that get put together, each taken back again. Every file has to end up where it was, with what was in it.</summary>
[Collection("files")]
public class FuzzTests(Xunit.Abstractions.ITestOutputHelper say)
{
    static SortedDictionary<string, string> Picture(string d) => new(Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).ToDictionary(f => f[d.Length..], File.ReadAllText), StringComparer.Ordinal);
    static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("DRIFTDOCK_ROUNDS"), out var n) ? n : 12;

    [Fact] public async Task WhateverIsDoneCanBeTakenBack()
    {
        int jobs = 0, seed = Environment.GetEnvironmentVariable("DRIFTDOCK_SEED") is { Length: > 0 } s ? int.Parse(s) : Environment.TickCount;
        for (int round = 0; round < Rounds; round++)
        {
            var r = new Random(seed + round); var d = Directory.CreateTempSubdirectory("dd-fuzz").FullName; FileWork.NoWindows = FileWork.SayYes = true; var log = new List<string> { $"seed {seed + round}" };
            try
            {
                // few folder names, so they meet often; file names are all different, so nothing is ever replaced
                int n = 0; void Fill(string at, int deep) { Directory.CreateDirectory(at); for (int i = r.Next(4); i > 0; i--) File.WriteAllText($"{at}\\file {++n} ä漢.txt", $"words {n}"); if (deep > 0) for (int i = r.Next(1, 4); i > 0; i--) Fill($"{at}\\{"pqr"[i - 1]}", deep - 1); }
                foreach (var x in "abc") Fill($"{d}\\{x}", 3);
                var before = new Stack<(SortedDictionary<string, string> was, IReadOnlyList<Step> steps)>();
                for (int k = r.Next(1, 6); k > 0; k--)
                {
                    var was = Picture(d); var all = Directory.GetFileSystemEntries(d, "*", SearchOption.AllDirectories); var dirs = Directory.GetDirectories(d, "*", SearchOption.AllDirectories); if (all.Length == 0 || dirs.Length == 0) break;
                    var some = Enumerable.Range(0, r.Next(1, 4)).Select(_ => all[r.Next(all.Length)]).Distinct().ToList(); var to = dirs[r.Next(dirs.Length)]; Outcome o; int what = r.Next(3);
                    if (what == 0) { if (FileWork.IntoItself(some, to) || some.Exists(x => some.Exists(y => x != y && x.StartsWith(y + "\\")))) continue; log.Add($"move {string.Join(" + ", some)} to {to}"); o = await FileWork.Move(some, to, 0); }
                    else if (what == 1) { var x = some[0]; var name = Directory.Exists(x) ? "pqrs"[r.Next(4)].ToString() : $"renamed {++n}.txt"; if (name == Path.GetFileName(x)) continue; log.Add($"rename {x} to {name}"); o = await FileWork.Rename(x, name, 0); }
                    else { log.Add($"delete {string.Join(" + ", some)}"); o = await FileWork.Delete(some, 0); }
                    log.Add("  " + string.Join(" | ", o.Steps.Select(t => $"{t.What} {t.From[d.Length..]} > {(t.What == Did.Deleted ? "bin" : t.To[d.Length..])}"))); jobs++;
                    if (what != 2) Assert.Equal(was.Values.Order(), Picture(d).Values.Order());   // a move or rename never loses or doubles a file
                    before.Push((was, o.Steps));
                }
                while (before.TryPop(out var b)) { bool ok = await FileWork.Undo(b.steps, 0); var now = Picture(d); if (!ok || !b.was.SequenceEqual(now)) Assert.Fail($"{(ok ? "" : "undo said no; ")}missing: {string.Join(", ", b.was.Keys.Except(now.Keys))}; extra: {string.Join(", ", now.Keys.Except(b.was.Keys))}\n{string.Join("\n", log)}"); log.Add("  taken back"); }
            }
            finally { FileWork.SayYes = false; Directory.Delete(d, true); }
        }
        say.WriteLine($"{Rounds} rounds, {jobs} jobs, all taken back");
    }
}
