namespace Tidy.Core;

/// What went wrong with a file, in plain words: what happened and what you can do about it.
public static class FileProblem
{
    public enum Doing { Binning, Moving, Renaming }

    /// Where Tidy writes the technical version of every problem (problems.log in its folder).
    public static Action<string>? Log;

    const int SharingViolation = unchecked((int)0x80070020), LockViolation = unchecked((int)0x80070021);
    const int AccessDenied = unchecked((int)0x80070005);

    /// Open in another program: Windows won't move or rename it until it's closed.
    public static bool IsInUse(Exception e) => e.HResult is SharingViolation or LockViolation;
    public static bool IsPermission(Exception e) => e is UnauthorizedAccessException || e.HResult == AccessDenied;
    static bool IsMissing(Exception e) => e is FileNotFoundException or DirectoryNotFoundException;

    public static string Plain(Exception e, string name, Doing doing, string? folder = null)
    {
        Log?.Invoke($"{name} | {doing} | {e.GetType().Name} 0x{e.HResult:X8} | {e.Message}");
        if (IsMissing(e)) return $"{name} wasn’t there anymore: it was moved or deleted after Tidy looked.";
        if (IsInUse(e)) return $"{name} is open in another app. Close it there, then tidy again.";
        if (IsPermission(e))
            return doing switch
            {
                Doing.Binning => $"{name}: Windows didn’t let Tidy move it to the Recycle Bin. Delete it in File Explorer.",
                Doing.Moving => $"{name}: Windows didn’t let Tidy move it into {folder}. Move it in File Explorer.",
                _ => $"{name}: Windows didn’t let Tidy rename it. Rename it in File Explorer.",
            };
        return $"{name}: {e.Message}";
    }

    /// Things that can go wrong with one file. Anything else is a bug and should surface.
    public static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or TidyException or System.Runtime.InteropServices.COMException;
}
