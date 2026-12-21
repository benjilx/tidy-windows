#if WINDOWS
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Tidy.Core;

namespace Tidy.Platform;

/// The Windows Recycle Bin, through the shell's own file operation. It answers with where each file
/// landed, so Undo can bring it back.
public sealed class WindowsBin : IRecycleBin
{
    const uint Silent = 0x4, NoConfirm = 0x10, AllowUndo = 0x40, NoErrorUi = 0x400, NoConfirmMkdir = 0x200, RecycleOnDelete = 0x80000, EarlyFailure = 0x100000;

    public string? Send(string path)
    {
        CheckFree(path);
        string? landed = null;
        Exception? failed = null;
        // the shell wants a single-threaded apartment
        var t = new Thread(() => { try { landed = Recycle(path); } catch (Exception e) { failed = e; } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (failed is not null) throw failed;
        if (Safety.Exists(path)) throw new IOException("Windows left the file where it was.");
        return landed;
    }

    /// C:\$Recycle.Bin\<you>\$Rxxxxxx.pdf
    public bool Holds(string path)
    {
        var parts = Path.GetFullPath(path).Split('\\');
        return parts.Length >= 4 && parts[1].Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) && parts[^1].StartsWith("$R", StringComparison.OrdinalIgnoreCase);
    }

    /// The bin keeps a small note beside each file with where it came from. The file is back, so its note goes.
    public void Restored(string landed)
    {
        var name = Path.GetFileName(landed);
        var note = Path.Combine(Path.GetDirectoryName(landed)!, "$I" + name[2..]);
        try { if (name.StartsWith("$R", StringComparison.OrdinalIgnoreCase) && File.Exists(note)) File.Delete(note); }
        catch (Exception e) when (FileProblem.IsExpected(e)) { }
    }

    /// Asks Windows whether the file can go before trying: open in another app is an ordinary answer
    /// with its own words, not a failure halfway.
    static void CheckFree(string path)
    {
        using var h = CreateFile(path, 0x00010000 /* delete */, 7, 0, 3, 0x02000000, 0);
        if (h.IsInvalid) Marshal.ThrowExceptionForHR(Marshal.GetHRForLastWin32Error());
    }

    static string? Recycle(string path)
    {
        var id = typeof(IShellItem).GUID;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, 0, ref id, out var item));
        var op = (IFileOperation)new FileOperation();
        var sink = new Sink();
        try
        {
            op.SetOperationFlags(Silent | NoConfirm | AllowUndo | NoErrorUi | NoConfirmMkdir | RecycleOnDelete | EarlyFailure);
            op.DeleteItem(item, sink);
            var hr = op.PerformOperations();
            if (sink.NoBin) throw new TidyException($"{Path.GetFileName(path)}: this drive has no Recycle Bin, so Tidy left it where it is.");
            if (sink.Result < 0) Marshal.ThrowExceptionForHR(sink.Result);
            Marshal.ThrowExceptionForHR(hr);
            return sink.Landed;
        }
        finally
        {
            Marshal.FinalReleaseComObject(op);
            Marshal.FinalReleaseComObject(item);
        }
    }

    sealed class Sink : IFileOperationProgressSink
    {
        const uint RecycleIfPossible = 0x80;
        const int Abort = unchecked((int)0x80004004);
        public bool NoBin;
        public int Result;
        public string? Landed;

        /// The one thing Tidy must never do is delete for good. If Windows is about to, stop it here.
        public int PreDeleteItem(uint flags, IShellItem item)
        {
            if ((flags & RecycleIfPossible) != 0) return 0;
            NoBin = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created)
        {
            Result = result;
            if (created is not null && created.GetDisplayName(0x80058000, out var p) == 0)
            {
                Landed = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
            }
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IShellItem item, string name) => 0;
        public int PostRenameItem(uint flags, IShellItem item, string name, int result, IShellItem? created) => 0;
        public int PreMoveItem(uint flags, IShellItem item, IShellItem to, string? name) => 0;
        public int PostMoveItem(uint flags, IShellItem item, IShellItem to, string? name, int result, IShellItem? created) => 0;
        public int PreCopyItem(uint flags, IShellItem item, IShellItem to, string? name) => 0;
        public int PostCopyItem(uint flags, IShellItem item, IShellItem to, string? name, int result, IShellItem? created) => 0;
        public int PreNewItem(uint flags, IShellItem to, string? name) => 0;
        public int PostNewItem(uint flags, IShellItem to, string? name, string? template, uint attributes, int result, IShellItem? created) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("shell32", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
    class FileOperation;

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, ref Guid handler, ref Guid id, out nint result);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint kind, out nint name);
        [PreserveSig] int GetAttributes(uint mask, out uint attributes);
        [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        uint Advise(IFileOperationProgressSink sink);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint window);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink? sink);
        void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
        void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem to);
        void CopyItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
        void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem to);
        void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
        void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);
        void NewItem(IShellItem to, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);
        [PreserveSig] int PerformOperations();
        [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, int result, IShellItem? created);
        [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
        [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
        [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created);
        [PreserveSig] int PreNewItem(uint flags, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name);
        [PreserveSig] int PostNewItem(uint flags, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int result, IShellItem? created);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
#endif
