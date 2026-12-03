using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FireURQ.Runtime;

internal static unsafe class QuestMd5
{
    internal static void Init(ref TMD5Context context)
    {
        context = default;
        context.state[0] = 0x67452301;
        context.state[1] = 0xefcdab89;
        context.state[2] = 0x98badcfe;
        context.state[3] = 0x10325476;
    }

    internal static void DecodeBlock(uint[] words, IntPtr input)
    {
        fixed (uint* target = words)
            md5Module.MD5Decode((IntPtr)target, input, 64);
    }

    internal static void Update(ref TMD5Context context, IntPtr input, uint length)
    {
        if (length == 0) return;
        if (input == IntPtr.Zero) throw new ArgumentNullException(nameof(input));
        ulong bits = ((ulong)context.count[1] << 32) | context.count[0];
        int used = (int)((bits >> 3) & 63);
        bits = unchecked(bits + ((ulong)length << 3));
        context.count[0] = unchecked((uint)bits);
        context.count[1] = (uint)(bits >> 32);
        byte* source = (byte*)input;
        fixed (byte* buffer = context.buffer)
        fixed (uint* state = context.state)
        {
            if (used != 0)
            {
                int take = (int)Math.Min(length, 64u - (uint)used);
                new ReadOnlySpan<byte>(source, take).CopyTo(new Span<byte>(buffer + used, take));
                if (used + take < 64) return;
                md5Module.MD5Transform((IntPtr)state, (IntPtr)buffer);
                source += take;
                length -= (uint)take;
            }
            while (length >= 64)
            {
                md5Module.MD5Transform((IntPtr)state, (IntPtr)source);
                source += 64;
                length -= 64;
            }
            new ReadOnlySpan<byte>(source, (int)length).CopyTo(new Span<byte>(buffer, 64));
        }
    }

    internal static void Finish(ref TMD5Digest digest, ref TMD5Context context)
    {
        ulong bits = ((ulong)context.count[1] << 32) | context.count[0];
        int used = (int)((bits >> 3) & 63);
        Span<byte> tail = stackalloc byte[(used < 56 ? 64 : 128) - used];
        tail.Clear();
        tail[0] = 0x80;
        BinaryPrimitives.WriteUInt64LittleEndian(tail[^8..], bits);
        fixed (byte* data = tail)
            Update(ref context, (IntPtr)data, (uint)tail.Length);
        fixed (byte* output = digest.v)
        fixed (uint* state = context.state)
            md5Module.MD5Encode((IntPtr)output, (IntPtr)state, 16);
        context = default;
    }

    internal static TMD5Digest FromString(string text) =>
        Hash(QuestStreamReader.QuestEncoding.GetBytes(text));

    internal static TMD5Digest FromValue<T>(in T value, int size) where T : unmanaged =>
        Hash(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1))[..size]);

    internal static TMD5Digest FromArray<T>(T[] values, int size) where T : unmanaged =>
        Hash(MemoryMarshal.AsBytes(values.AsSpan())[..size]);

    internal static TMD5Digest FromBuffer(object buffer, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        if (size == 0) return Hash([]);
        return buffer switch
        {
            byte[] bytes => Hash(bytes.AsSpan(0, size)),
            AnsiString text => Hash(text.ToBytes().AsSpan(0, size)),
            IntPtr pointer when pointer != IntPtr.Zero => Hash(new ReadOnlySpan<byte>((void*)pointer, size)),
            Array primitive => HashPrimitiveArray(primitive, size),
            _ => throw new ArgumentException("Expected byte storage or a native address.", nameof(buffer))
        };
    }

    private static TMD5Digest HashPrimitiveArray(Array array, int size)
    {
        if (size > Buffer.ByteLength(array)) throw new ArgumentOutOfRangeException(nameof(size));
        var pin = GCHandle.Alloc(array, GCHandleType.Pinned);
        try { return Hash(new ReadOnlySpan<byte>((void*)pin.AddrOfPinnedObject(), size)); }
        finally { pin.Free(); }
    }

    private static TMD5Digest Hash(ReadOnlySpan<byte> data) =>
        MemoryMarshal.Read<TMD5Digest>(MD5.HashData(data));

    internal static TMD5Digest FromStream(TStream stream)
    {
        long saved = stream.Position;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var buffer = new byte[4096];
        try
        {
            stream.Position = 0;
            int read;
            while ((read = stream.Read(buffer, buffer.Length)) != 0)
                hash.AppendData(buffer, 0, read);
            return MemoryMarshal.Read<TMD5Digest>(hash.GetHashAndReset());
        }
        finally { stream.Position = saved; }
    }
}
