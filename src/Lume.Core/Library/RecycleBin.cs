using System.Runtime.InteropServices;

namespace Lume.Core.Library;

/// <summary>
/// Manda uma pasta para a Lixeira. Nunca apaga de vez: se o Windows for apagar em vez de guardar
/// (disco sem Lixeira, Lixeira desligada), a operação é cancelada.
/// </summary>
public static class RecycleBin
{
    private const string Failed = "Não foi possível mandar o livro para a Lixeira. Feche o que estiver usando os arquivos dele e tente de novo. Nada foi apagado.";

    public static void Send(string folder)
    {
        folder = Path.GetFullPath(folder);
        if (OperatingSystem.IsWindows()) SendOnWindows(folder);
        else if (OperatingSystem.IsMacOS())
        {
            var trash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".Trash");
            Directory.Move(folder, Path.Combine(trash, $"{Path.GetFileName(folder)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}"));
        }
        else throw new IOException(Failed);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void SendOnWindows(string folder)
    {
        Exception? error = null;
        // o Shell do Windows exige uma linha própria, do tipo STA
        var thread = new Thread(() =>
        {
            try
            {
                var operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
                try
                {
                    var id = typeof(IShellItem).GUID;
                    SHCreateItemFromParsingName(folder, IntPtr.Zero, ref id, out var item);
                    // sem janelas; "reciclar ao apagar" e desistir na primeira falha
                    Check(operation.SetOperationFlags(0x0004 | 0x0010 | 0x0040 | 0x0400 | 0x00080000 | 0x00100000));
                    Check(operation.DeleteItem(item, new OnlyRecycle()));
                    Check(operation.PerformOperations());
                }
                finally { Marshal.FinalReleaseComObject(operation); }
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null || Directory.Exists(folder)) throw new IOException(Failed, error);
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    /// <summary>Avisa antes de cada item: sem o sinal de "vai para a Lixeira", cancela.</summary>
    private sealed class OnlyRecycle : IFileOperationProgressSink
    {
        public int PreDeleteItem(uint flags, IShellItem item) => (flags & 0x80) != 0 ? 0 : unchecked((int)0x80004004);
        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IShellItem item, string? name) => 0;
        public int PostRenameItem(uint flags, IShellItem item, string? name, int result, IShellItem? created) => 0;
        public int PreMoveItem(uint flags, IShellItem item, IShellItem folder, string? name) => 0;
        public int PostMoveItem(uint flags, IShellItem item, IShellItem folder, string? name, int result, IShellItem? created) => 0;
        public int PreCopyItem(uint flags, IShellItem item, IShellItem folder, string? name) => 0;
        public int PostCopyItem(uint flags, IShellItem item, IShellItem folder, string? name, int result, IShellItem? created) => 0;
        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created) => 0;
        public int PreNewItem(uint flags, IShellItem folder, string? name) => 0;
        public int PostNewItem(uint flags, IShellItem folder, string? name, string? template, uint attributes, int result, IShellItem? created) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }
}

// Interfaces do Shell do Windows: a ordem dos métodos é a do sistema e não pode mudar.

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
}

[ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFileOperation
{
    [PreserveSig] int Advise(IFileOperationProgressSink sink, out uint cookie);
    [PreserveSig] int Unadvise(uint cookie);
    [PreserveSig] int SetOperationFlags(uint flags);
    [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
    [PreserveSig] int SetProgressDialog(IntPtr dialog);
    [PreserveSig] int SetProperties(IntPtr properties);
    [PreserveSig] int SetOwnerWindow(IntPtr window);
    [PreserveSig] int ApplyPropertiesToItem(IShellItem item);
    [PreserveSig] int ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);
    [PreserveSig] int RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink? sink);
    [PreserveSig] int RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string name);
    [PreserveSig] int MoveItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
    [PreserveSig] int MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
    [PreserveSig] int CopyItem(IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
    [PreserveSig] int CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem folder);
    [PreserveSig] int DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
    [PreserveSig] int DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);
    [PreserveSig] int NewItem(IShellItem folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);
    [PreserveSig] int PerformOperations();
    [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
}

[ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFileOperationProgressSink
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int result);
    [PreserveSig] int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
    [PreserveSig] int PreMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostMoveItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
    [PreserveSig] int PreCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostCopyItem(uint flags, IShellItem item, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, int result, IShellItem? created);
    [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
    [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created);
    [PreserveSig] int PreNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name);
    [PreserveSig] int PostNewItem(uint flags, IShellItem folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int result, IShellItem? created);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}
