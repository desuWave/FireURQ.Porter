#if TEST_QUEST_CODE
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FireURQ.Runtime;
using static md5Module;

internal static class Md5Checks
{
    private static string Hex(TMD5Digest digest) =>
        Convert.ToHexString(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref digest, 1)));

    internal static unsafe void Run()
    {
        byte[] data = Enumerable.Range(0, 8261).Select(i => (byte)i).ToArray();
        foreach (int length in new[] { 0, 1, 55, 56, 63, 64, 65, 119, 120, 128, data.Length })
        {
            string expected = Convert.ToHexString(MD5.HashData(data.AsSpan(0, length)));
            TMD5Context context = default;
            MD5Init(ref context);
            fixed (byte* pointer = data)
            {
                MD5Update(ref context, IntPtr.Zero, 0);
                for (int offset = 0; offset < length;)
                {
                    int size = Math.Min(offset == 0 ? 3 : 133, length - offset);
                    MD5Update(ref context, (IntPtr)(pointer + offset), (uint)size);
                    offset += size;
                }
            }
            var copy = context;
            TMD5Digest digest = default, copiedDigest = default;
            MD5Final(ref digest, ref context);
            MD5Final(ref copiedDigest, ref copy);
            if (sizeof(TMD5Context) != 88 || context.state[0] != 0 || !MD5DigestCompare(digest, copiedDigest) ||
                Hex(digest) != expected || Hex(MD5Buffer(data, length)) != expected)
                throw new InvalidDataException($"MD5 mismatch for {length} bytes.");
        }
        int word = 0x04030201;
        if (!MD5DigestCompare(MD5Buffer(in word, 3), MD5Buffer(new byte[] { 1, 2, 3 }, 3)))
            throw new InvalidDataException("Untyped Delphi buffer changed byte order.");
        var abc = MD5String("abc");
        if (Hex(abc) != "900150983CD24FB0D6963F7D28E17F72" ||
            MD5DigestToStr(abc) != "98500190B04FD23C7D3F96D6727FE128" ||
            !MD5DigestCompare(MD5String("Я\0"), MD5Buffer(new byte[] { 0xDF, 0 }, 2)))
            throw new InvalidDataException("Delphi string or digest encoding changed.");
        var stream = TMemoryStream.Create();
        var file = Path.GetTempFileName();
        try
        {
            stream.WriteBuffer(data, data.Length);
            stream.Position = 99;
            File.WriteAllBytes(file, data);
            if (!MD5DigestCompare(MD5Stream(stream), MD5File(file)) || stream.Position != 99 ||
                !MD5DigestCompare(MD5Stream(stream), MD5Buffer(data, data.Length)))
                throw new InvalidDataException("MD5 file or stream position mismatch.");
        }
        finally { stream.Free(); File.Delete(file); }
        Console.WriteLine("Generated MD5 passed incremental, block boundaries, Delphi text, buffer, stream and file checks.");
    }
}
#endif
