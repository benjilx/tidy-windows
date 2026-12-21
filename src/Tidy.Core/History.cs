using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tidy.Core;

public enum OpKind { Move, Rename, Bin, MakeFolder }

/// One change to one file.
public sealed record Operation(OpKind Op, string From, string? To = null, long Bytes = 0);

public enum RunKind { Cleanup, AutoSort, ScreenshotName, DownloadName }

/// One thing Tidy did, kept so it can be undone.
public sealed record Run(RunKind Kind, string Title, string Root, IReadOnlyList<Operation> Ops)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime Date { get; init; } = DateTime.Now;
    public bool Undone { get; init; }
}

/// The undo log: %LOCALAPPDATA%\Tidy\history.json.
public sealed class History
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    readonly Lock _lock = new();
    List<Run> _runs = [];

    public string File { get; }
    public int Keep { get; init; } = 500;
    public event Action? Changed;

    public History(string directory)
    {
        Directory.CreateDirectory(directory);
        File = Path.Combine(directory, "history.json");
        if (!System.IO.File.Exists(File)) return;
        try { _runs = JsonSerializer.Deserialize<List<Run>>(System.IO.File.ReadAllText(File), Json) ?? []; }
        catch (JsonException)
        {
            // can't read it (damaged, or written by a newer Tidy): keep it aside rather than write over it
            System.IO.File.Move(File, Path.Combine(directory, $"history-unreadable-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.json"), overwrite: true);
        }
    }

    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tidy");

    public IReadOnlyList<Run> Runs { get { lock (_lock) return _runs.ToArray(); } }

    public void Add(Run run)
    {
        lock (_lock)
        {
            _runs.Insert(0, run);
            if (_runs.Count > Keep) _runs.RemoveRange(Keep, _runs.Count - Keep);
            Save();
        }
        Changed?.Invoke();
    }

    /// The runs to undo together, oldest first. A file that got another name since goes back through every
    /// name, so undoing the first one gives you the file you started with.
    public IReadOnlyList<Run> Chain(Run run)
    {
        var chain = new List<Run> { run };
        foreach (var later in Runs.TakeWhile(r => r.Id != run.Id).Reverse())
            if (!later.Undone && chain[^1].Ops is [{ Op: OpKind.Rename, To: { } now }] && later.Ops is [{ Op: OpKind.Rename } next]
                && later.Root == run.Root && Safety.PathComparer.Equals(next.From, now)) chain.Add(later);
        return chain;
    }

    public void MarkUndone(Guid id)
    {
        lock (_lock)
        {
            _runs = _runs.Select(r => r.Id == id ? r with { Undone = true } : r).ToList();
            Save();
        }
        Changed?.Invoke();
    }

    void Save()
    {
        // written beside the old one, then swapped in, so a crash never leaves half a log
        var tmp = File + ".new";
        System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(_runs, Json));
        System.IO.File.Move(tmp, File, overwrite: true);
    }
}
