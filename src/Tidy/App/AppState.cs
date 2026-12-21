using Avalonia.Threading;
using Tidy.Core;
using Tidy.Platform;

namespace Tidy.App;

/// Something Tidy did on its own or from the menu, said in the corner of the screen.
/// `File` is set when one file got a new name, so you can change it there.
public sealed record Notice(string Text, Run? Run = null, string? File = null, string? Detail = null);

/// Everything the windows share. Anything that touches files goes through one gate, one at a time.
public sealed class AppState
{
    public static AppState Current { get; set; } = null!;

    readonly SemaphoreSlim _gate = new(1, 1);
    readonly Automatic _auto;
    readonly Func<AppIndex> _apps;
    CancellationTokenSource? _loop;

    public Places Places { get; }
    public History History { get; }
    public IRecycleBin Bin { get; }
    public Settings Settings { get; private set; }
    /// Always raised on the window thread.
    public event Action<Notice>? Said;
    public event Action? SettingsChanged;

    public AppState(Places places, IRecycleBin bin, IPageReader pages, Func<AppIndex> apps)
    {
        (Places, Bin, _apps) = (places, bin, apps);
        History = new(places.Support);
        Settings = Settings.Load(places.Support);
        FileProblem.Log = line =>
        {
            try { System.IO.File.AppendAllText(Path.Combine(places.Support, "problems.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n"); }
            catch (Exception e) when (FileProblem.IsExpected(e)) { }
        };
        _auto = new(places.Downloads, places.Screenshots, pages, bin);
        _auto.Named += (run, file) => { History.Add(run); Say(new(Rules.SplitExt(Path.GetFileName(file)).Stem, run, file, $"Was {Rules.SplitExt(Path.GetFileName(run.Ops[0].From)).Stem}")); };
        _auto.Sorted += run => { History.Add(run); Say(new(run.Title, run)); };
    }

    /// What came of an Undo: said even with the notes switched off, since you just asked for it.
    public static Notice After(UndoReport u) => u.Why is not { } why ? new("Put back the way it was") : new(u.Restored > 0 ? "Put back what Tidy could" : "Tidy couldn’t put it back", Detail: why);
    public void Tell(Notice n) => Said?.Invoke(n);

    void Say(Notice n) { if (Settings.ShowNotices) Dispatcher.UIThread.Post(() => Said?.Invoke(n)); }

    async Task<T> OneAtATime<T>(Func<Task<T>> work)
    {
        await _gate.WaitAsync();
        try { return await Task.Run(work); } finally { _gate.Release(); }
    }

    // ---- the switches

    public void Change(Settings s)
    {
        Settings = s;
        s.Save(Places.Support);
        SettingsChanged?.Invoke();
        _ = OneAtATime(() => { _auto.Set(s.Automatic); return Task.FromResult(true); });
        Run();
    }

    /// Looks for new files once a second while any switch is on, and not at all when none is.
    public void Run()
    {
        if (!Settings.AnythingAutomatic) { _loop?.Cancel(); _loop = null; return; }
        if (_loop is not null) return;
        _loop = new();
        _ = Loop(_loop.Token);
    }

    async Task Loop(CancellationToken stop)
    {
        await OneAtATime(() => { _auto.Set(Settings.Automatic); return Task.FromResult(true); });
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
                await OneAtATime(async () => { await _auto.Look(DateTime.Now); return true; });
        }
        catch (OperationCanceledException) { }
    }

    // ---- tidying

    public Task<ScanResult> Scan(string root) => Task.Run(() => new Scanner { Apps = _apps() }.Scan(root));

    public Task<(CleanupResult Result, Run? Run)> Apply(CleanupPlan plan, Action<int, int>? progress = null) => OneAtATime(() =>
    {
        var last = 0L;
        var r = Cleanup.Apply(plan, new Mover(plan.Scan.Root, Bin), Cleanup.Confirm, (done, total) =>
        {
            // often enough to look alive, not so often that it slows the work
            var now = Environment.TickCount64;
            if (progress is null || (done < total && now - last < 40)) return;
            last = now;
            Dispatcher.UIThread.Post(() => progress(done, total));
        });
        Run? run = r.Ops.Count == 0 ? null : new(RunKind.Cleanup, Cleanup.Title(r, Places.NameOf(plan.Scan.Root)), plan.Scan.Root, r.Ops);
        if (run is not null) History.Add(run);
        return Task.FromResult((r, run));
    });

    /// Tidy in one click, from the menu: sorts everything, clears duplicates, and says so.
    public async Task QuickTidy(string root)
    {
        var place = Places.NameOf(root);
        try
        {
            var plan = CleanupPlan.Quick(await Scan(root));
            if (plan.IsEmpty) { Said?.Invoke(new(Places.IsTidy(root, "already tidy"))); return; }
            var (r, run) = await Apply(plan);
            Said?.Invoke(new(run?.Title ?? $"Nothing in {place} was moved", run, Detail: LeftAlone(r)));
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { Said?.Invoke(new($"Tidy can’t read {place}", Detail: e.Message)); }
    }

    static string? LeftAlone(CleanupResult r) => r.Problems.Count switch
    {
        0 => null,
        1 => r.Problems[0],
        var n => $"{n} files were left alone",
    };

    public async Task<UndoReport> Undo(Run run)
    {
        var rep = await OneAtATime(() =>
        {
            var chain = History.Chain(run);
            var ops = chain.SelectMany(r => r.Ops).ToList();
            var u = Tidy.Core.Undo.Reverse(ops, run.Root, Bin);
            _auto.Ignore(ops.Where(o => o.Op != OpKind.MakeFolder).Select(o => o.From));
            // some of it couldn't come back: keep Undo on offer only when none of it did
            if (u.Restored > 0 || u.Clean) foreach (var r in chain) History.MarkUndone(r.Id);
            return Task.FromResult(u);
        });
        return rep;
    }

    /// Your own name for a file Tidy just named. Says where the file is now, or null when it can't be renamed.
    public Task<string?> NameIt(string file, string typed) => OneAtATime<string?>(() =>
    {
        var name = Path.GetFileName(file);
        if (NameRules.ManualFileName(typed, name) is not { } wanted) return Task.FromResult<string?>(null);
        if (wanted == name) return Task.FromResult<string?>(file);
        try
        {
            var op = new Mover(Path.GetDirectoryName(file)!, Bin).Rename(file, wanted);
            History.Add(new(RunKind.DownloadName, $"{name} → {Path.GetFileName(op.To)}", Path.GetDirectoryName(file)!, [op]));
            return Task.FromResult(op.To);
        }
        catch (Exception e) when (FileProblem.IsExpected(e)) { FileProblem.Plain(e, name, FileProblem.Doing.Renaming); return Task.FromResult<string?>(null); }
    });
}
