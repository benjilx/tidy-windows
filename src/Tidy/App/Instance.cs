namespace Tidy.App;

/// One Tidy at a time. Opening it again brings up the window of the one that's running.
public static class Instance
{
    public static event Action? Shown;
    static EventWaitHandle? _show;

    /// False when another Tidy is already running (and has been asked to show itself).
    public static bool Claim()
    {
        if (!OperatingSystem.IsWindows()) return true;
        _show = new(false, EventResetMode.AutoReset, @"Local\here.tidy.windows.show", out var first);
        if (!first) { _show.Set(); return false; }
        new Thread(() => { while (_show.WaitOne()) Shown?.Invoke(); }) { IsBackground = true, Name = "Show" }.Start();
        return true;
    }
}
