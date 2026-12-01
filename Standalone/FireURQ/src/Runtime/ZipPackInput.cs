using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace FireURQ.Runtime;

internal static class ZipPackInput
{
    private const uint LocalSignature = 0x04034b50;
    private static readonly uint[] CrcTable = CreateCrcTable();
    private static readonly Encoding Oem = CodePagesEncodingProvider.Instance.GetEncoding(
        OperatingSystem.IsWindows() ? (int)GetOEMCP() : 866)!;

    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    // D2D accepts local headers at an explicit pack offset, including packs without a central directory.
    internal static TLocalFile[] ReadDirectory(TStream stream)
    {
        var entries = new List<TLocalFile>();
        byte[] signature = new byte[4];
        byte[] fields = new byte[26];
        while (stream.Size - stream.Position >= 4)
        {
            stream.ReadBuffer(signature, 4);
            if (BinaryPrimitives.ReadUInt32LittleEndian(signature) != LocalSignature)
            {
                if (entries.Count > 0) break;
                continue;
            }

            stream.ReadBuffer(fields, fields.Length);
            var header = new TCommonFileHeader
            {
                VersionNeededToExtract = BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(0)),
                GeneralPurposeBitFlag = BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(2)),
                CompressionMethod = BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(4)),
                LastModFileTimeDate = BinaryPrimitives.ReadUInt32LittleEndian(fields.AsSpan(6)),
                Crc32 = BinaryPrimitives.ReadUInt32LittleEndian(fields.AsSpan(10)),
                CompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(fields.AsSpan(14)),
                UncompressedSize = BinaryPrimitives.ReadUInt32LittleEndian(fields.AsSpan(18)),
                FilenameLength = BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(22)),
                ExtraFieldLength = BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(24))
            };
            if ((header.GeneralPurposeBitFlag & 9) != 0)
                throw new InvalidDataException("Encrypted entries and ZIP data descriptors are unsupported.");
            byte[] name = new byte[header.FilenameLength], extra = new byte[header.ExtraFieldLength];
            stream.ReadBuffer(name, name.Length);
            stream.ReadBuffer(extra, extra.Length);
            var encoding = (header.GeneralPurposeBitFlag & 0x800) != 0 ? Encoding.UTF8 : Oem;
            if (header.CompressedSize > stream.Size - stream.Position)
                throw new EndOfStreamException();
            entries.Add(new TLocalFile
            {
                LocalFileHeaderSignature = LocalSignature, CommonFileHeader = header,
                filename = AnsiString.FromSystemText(Normalize(encoding.GetString(name))),
                extrafield = AnsiString.FromBytes(extra), FileOffset = checked((uint)stream.Position)
            });
            stream.Seek(header.CompressedSize, 1);
        }
        return entries.ToArray();
    }

    private static string Normalize(string path) => path.Replace('/', '\\').ToLowerInvariant();

    internal static int Find(TLocalFile[] entries, string patterns, int start)
    {
        var masks = patterns.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(mask => System.IO.Enumeration.FileSystemName.TranslateWin32Expression(Normalize(mask))).ToArray();
        for (int i = start; i < entries.Length; i++)
        {
            string name = entries[i].filename.ToSystemText();
            foreach (string mask in masks)
                if (System.IO.Enumeration.FileSystemName.MatchesWin32Expression(mask, name, true)) return i;
        }
        return -1;
    }

    internal static int IndexOf(TLocalFile[] entries, string path)
    {
        string normalized = Normalize(path);
        return Array.FindIndex(entries, e => e.filename.ToSystemText() == normalized);
    }

    internal static unsafe bool Extract(string path, TLocalFile entry, ref IntPtr target, uint capacity)
    {
        var header = entry.CommonFileHeader;
        if (capacity != 0 && capacity < header.UncompressedSize) return false;
        int length = checked((int)header.UncompressedSize);
        using var file = File.OpenRead(path);
        file.Position = entry.FileOffset;
        if (header.CompressedSize > file.Length - file.Position) return false;
        if (header.CompressionMethod != 0 && header.CompressionMethod != 8)
            throw new InvalidDataException($"Unsupported ZIP compression method {header.CompressionMethod}.");
        if (header.CompressionMethod == 0 && header.CompressedSize != header.UncompressedSize) return false;
        // Bound the inflater to this entry so it can never read bytes from its neighbour.
        using var input = new BoundedInput(file, header.CompressedSize);
        using var inflater = header.CompressionMethod == 8 ? new DeflateStream(input, CompressionMode.Decompress) : null;
        Stream source = (Stream?)inflater ?? input;
        IntPtr owned = IntPtr.Zero;
        try
        {
            if (capacity == 0) owned = Marshal.AllocHGlobal(Math.Max(length, 1));
            IntPtr address = capacity == 0 ? owned : target;
            if (address == IntPtr.Zero) throw new ArgumentNullException(nameof(target));
            source.ReadExactly(new Span<byte>((void*)address, length));
            if (source.ReadByte() != -1) return false;
            if (Crc32(address, header.UncompressedSize) != header.Crc32)
                throw new EZipFileCRCError($"CRC Error in \"{entry.filename.ToSystemText()}\".");
            target = address;
            owned = IntPtr.Zero;
            return true;
        }
        catch (EndOfStreamException) { return false; }
        finally { Marshal.FreeHGlobal(owned); }
    }

    internal static unsafe uint Crc32(IntPtr address, uint length)
    {
        uint crc = uint.MaxValue;
        byte* cursor = (byte*)address;
        for (uint i = 0; i < length; i++)
            crc = (crc >> 8) ^ CrcTable[(byte)(crc ^ *cursor++)];
        return ~crc;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value >> 1) ^ ((value & 1) != 0 ? 0xedb88320u : 0);
            table[i] = value;
        }
        return table;
    }

    private sealed class BoundedInput(Stream input, long remaining) : Stream
    {
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            int read = input.Read(buffer[..(int)Math.Min(remaining, buffer.Length)]);
            remaining -= read;
            return read;
        }
        public override bool CanRead => true;
        public override bool CanWrite => false;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
