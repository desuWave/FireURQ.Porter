using System.Buffers.Binary;
using System.Text;
using static furqDecodersModule;
using static furqLoaderModule;

namespace FireURQ.Runtime;

internal static class QuestStreamReader
{
    // The Russian FireURQ release and its QST fixtures use Windows-1251.
    internal static readonly Encoding QuestEncoding = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;

    internal static string FURQLoadQST(TStream stream) =>
        QuestEncoding.GetString(ReadRemaining(stream));

    internal static unsafe string FURQLoadQS1(TStream stream)
    {
        byte[] bytes = ReadRemaining(stream);
        fixed (byte* start = bytes)
            QS1Decode((IntPtr)start, (uint)bytes.Length);
        return QuestEncoding.GetString(bytes);
    }

    internal static unsafe string FURQLoadQS2(TStream stream)
    {
        byte prefix = 0;
        do
        {
            if (stream.Read(ref prefix, 1) != 1)
                throw new EFURQLoadError(sUnexpectedEndOfStream);
        } while (prefix != 0);

        byte[] header = ReadBytes(stream, 16);
        if (!header.AsSpan(0, 4).SequenceEqual("QS2\0"u8))
            throw new EFURQLoadError(sCorruptedData);
        // Version occupies bytes 4..7. The original loader accepts every version.
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
        uint crc = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
        long padded = ((long)length + 7) & ~7L;
        byte[] bytes = ReadBytes(stream, padded);
        fixed (byte* start = bytes)
        {
            // Both routines read each block/byte before writing its output.
            IntPtr data = (IntPtr)start;
            BFDecode(data, (uint)padded, data);
            QS2Decode(data, length, data);
            if (Crc32(data, (int)length) != crc)
                throw new EFURQLoadError(sCorruptedData);
        }
        return QuestEncoding.GetString(bytes, 0, (int)length);
    }

    private static byte[] ReadRemaining(TStream stream) =>
        ReadBytes(stream, stream.Size - stream.Position);

    private static byte[] ReadBytes(TStream stream, long count)
    {
        if (count < 0 || count > Array.MaxLength)
            throw new EFURQLoadError(sCorruptedData);
        try
        {
            if (stream.CanSeek)
            {
                if (count > stream.Size - stream.Position)
                    throw new EFURQLoadError(sUnexpectedEndOfStream);
                byte[] result = new byte[(int)count];
                stream.ReadBuffer(result, result.Length);
                return result;
            }

            // A forward-only QS2 stream can end before its declared length.
            // Grow with received bytes instead of allocating from the header.
            using var output = new MemoryStream();
            byte[] chunk = new byte[(int)Math.Min(count, 8192)];
            while (count > 0)
            {
                int size = (int)Math.Min(chunk.Length, count);
                stream.ReadBuffer(chunk, size);
                output.Write(chunk, 0, size);
                count -= size;
            }
            return output.ToArray();
        }
        catch (EndOfStreamException)
        {
            throw new EFURQLoadError(sUnexpectedEndOfStream);
        }
    }
}
