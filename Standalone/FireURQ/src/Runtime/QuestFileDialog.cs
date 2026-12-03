using System.Runtime.InteropServices;

namespace FireURQ.Runtime;

internal static class QuestFileDialog
{
    [StructLayout(LayoutKind.Sequential)]
    private struct OpenFileName
    {
        public uint Size;
        public IntPtr Owner, Instance, Filter, CustomFilter;
        public uint MaxCustomFilter, FilterIndex;
        public IntPtr File;
        public uint MaxFile;
        public IntPtr FileTitle;
        public uint MaxFileTitle;
        public IntPtr InitialDirectory, Title;
        public uint Flags;
        public ushort FileOffset, ExtensionOffset;
        public IntPtr DefaultExtension, CustomData, Hook, Template, Reserved;
        public uint ReservedFlags, FlagsEx;
    }

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", ExactSpelling = true)]
    private static extern bool GetOpenFileName(ref OpenFileName dialog);

    internal static unsafe string Select(IntPtr owner, IntPtr title, IntPtr filter, IntPtr extension, bool save)
    {
        const int capacity = 10240;
        var buffer = new char[capacity];
        fixed (char* file = buffer)
        {
            // The Delphi release uses GetOpenFileName for both commands, with different flags.
            var dialog = new OpenFileName
            {
                Size = (uint)sizeof(OpenFileName), Owner = owner, Title = title, Filter = filter,
                DefaultExtension = extension, File = (IntPtr)file, MaxFile = capacity,
                Flags = 0x00800000u | 0x00200000u | (save ? 0x2u : 0x1000u)
            };
            return GetOpenFileName(ref dialog) ? new string(file) : string.Empty;
        }
    }

    internal static bool IsDirWritable(AnsiString directory)
    {
        try
        {
            string folder = directory.ToSystemText();
            if (string.IsNullOrEmpty(folder)) return false;
            string path = Path.Combine(folder, Path.GetRandomFileName());
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.DeleteOnClose);
            stream.WriteByte(1);
            stream.Flush();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
