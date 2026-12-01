using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FireURQ.Runtime;

// Only the D2D object hierarchy and interface boundary are isolated in this probe.
// The ZIP class, records, constructor, accessors and runtime are production code.
public class Td2dProtoObject : TInterfacedObject { }
public interface Id2dResourcePack : IInterface
{
    int IndexOf(string path);
    int pm_GetCount();
    uint pm_GetSize(int index);
    AnsiString pm_GetName(int index);
    int Count { get; }
    bool Extract(int index, ref IntPtr target, uint capacity = 0);
}

internal static class ZipChecks
{
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine("[PASS] " + description);
    }

    internal static void Run()
    {
        var upstream = Td2dZipPack.Make(AnsiString.FromSystemText(Path.Combine(AppContext.BaseDirectory, "menu.zip")));
        int index = upstream.IndexOf("239.MENU_ALIGN.QST");
        IntPtr data = IntPtr.Zero;
        try
        {
            Check(upstream.Count == 1 && index == 0 && upstream.Extract(index, ref data), "Extract upstream 239.menu_align.qst");
            byte[] bytes = new byte[upstream.pm_GetSize(index)];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            Check(Convert.ToHexString(SHA256.HashData(bytes)) == "DE65E899FE4BDBA312A258538E9B93F4D09613CC054D87A3B4EBCCD8AF23C8F3",
                "Upstream quest SHA-256 matches independent extraction");
        }
        finally { Marshal.FreeHGlobal(data); }

        string path = Path.GetTempFileName();
        try
        {
            using (var file = File.Create(path))
            {
                file.Write(new byte[7]);
                using var archive = new ZipArchive(file, ZipArchiveMode.Create);
                using (var first = archive.CreateEntry("assets/Квест.bin", CompressionLevel.NoCompression).Open())
                    first.Write(new byte[] { 0, 123, 255 });
                archive.CreateEntry("empty.qst", CompressionLevel.NoCompression);
            }
            var pack = Td2dZipPack.__New_Create<Td2dZipPack>(path, 7);
            Check(pack.Count == 2 && pack.Name[0] == "assets\\квест.bin" && pack.IndexOf("ASSETS/КВЕСТ.BIN") == 0 &&
                pack.Find("*.wav;*.qst", 1) == 1, "Embedded ZIP offset, UTF-8 names and multiple masks");
            IntPtr owned = Marshal.AllocHGlobal(4);
            try
            {
                data = owned;
                Marshal.WriteInt32(data, -1);
                Check(!pack.Extract(0, ref data, 2) && Marshal.ReadInt32(data) == -1, "Small caller buffer stays intact");
                Check(pack.Extract(0, ref data, 4) && data == owned && Marshal.ReadByte(data, 1) == 123 &&
                    Marshal.ReadByte(data, 3) == 255, "Stored entry uses caller buffer");
            }
            finally { Marshal.FreeHGlobal(owned); }
            data = IntPtr.Zero;
            try { Check(pack.Extract(1, ref data) && data != IntPtr.Zero, "Empty resource has owned storage"); }
            finally { Marshal.FreeHGlobal(data); }
            using (var file = File.OpenWrite(path))
            {
                file.Position = pack.Files[0].FileOffset;
                file.WriteByte(42);
            }
            data = IntPtr.Zero;
            try { pack.Extract(0, ref data); throw new InvalidOperationException("Bad CRC accepted"); }
            catch (EZipFileCRCError) { Check(data == IntPtr.Zero, "CRC failure publishes no allocation"); }
            using (var file = File.OpenWrite(path))
                file.SetLength(pack.Files[0].FileOffset + 1);
            Check(!pack.Extract(0, ref data) && data == IntPtr.Zero, "Truncated payload publishes no allocation");
            try
            {
                Td2dZipPack.__New_Create<Td2dZipPack>(path, 7);
                throw new InvalidOperationException("Truncated local entry accepted");
            }
            catch (EndOfStreamException) { Check(true, "Truncated local directory entry rejected"); }
        }
        finally { File.Delete(path); }
    }
}
