#if TEST_QUEST_CODE
using FireURQ.Runtime;
using System.Runtime.InteropServices;

internal static class QuestFileChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("FireURQ-").FullName;
        try
        {
            string sentinel = Path.Combine(root, "$furqch$.$$$");
            File.WriteAllText(sentinel, "keep");
            bool Writable(string path) => f2UtilsModule.IsDirWritable(AnsiString.FromSystemText(path));
            if (!Writable(root) || Writable(Path.Combine(root, "absent")) || Writable(sentinel) ||
                Directory.GetFileSystemEntries(root).Length != 1 || File.ReadAllText(sentinel) != "keep")
                throw new InvalidDataException("Directory writability or temporary file ownership changed.");

            var layout = typeof(QuestFileDialog).GetNestedType("OpenFileName", System.Reflection.BindingFlags.NonPublic)!;
            int size = IntPtr.Size == 8 ? 152 : 88;
            int fileOffset = IntPtr.Size == 8 ? 48 : 28;
            if (Marshal.SizeOf(layout) != size || Marshal.OffsetOf(layout, "File") != fileOffset)
                throw new InvalidDataException("Unexpected OPENFILENAMEW layout.");
            Console.WriteLine("Quest directory writability, cleanup and native file dialog layout passed.");
        }
        finally { Directory.Delete(root, true); }
    }
}
#endif
