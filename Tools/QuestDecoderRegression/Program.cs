using System.Runtime.InteropServices;
using System.Text;
using static furqDecodersModule;

static void Check(string name, bool condition)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("[PASS] " + name);
}

IntPtr source = Marshal.AllocHGlobal(258);
IntPtr target = IntPtr.Zero;
try
{
    target = Marshal.AllocHGlobal(258);
    byte[] allBytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
    Marshal.Copy(allBytes, 0, source + 1, allBytes.Length);
    Marshal.WriteByte(source, 0, 81);
    Marshal.WriteByte(source, 257, 93);
    QS1Decode(source + 1, 256);
    Check("QS1 transforms all byte values", allBytes.All(i =>
        Marshal.ReadByte(source, i + 1) == (i < 32 ? i : unchecked((byte)(31 - i)))));
    Check("QS1 preserves adjacent bytes", Marshal.ReadByte(source) == 81 && Marshal.ReadByte(source, 257) == 93);

    // Bytes 0..112 encoded with the original 56-byte Pascal literal and a bias starting at 9.
    byte[] qs2 = Convert.FromHexString(
        "393e2b96bbeefebdbfb43396bdc0f9c6f93a57928681938f935463929254999d67564b94a1a29f6a6061a8a6a664a9ad68afadad9ca2aeb3" +
        "727764cff42737f6f8ed6ccff6f932ff327390cbbfbaccc8cc8d9ccbcb8dd2d6a08f84cddadbd8a3999ae1dfdf9de2e6a1e8e6e6d5dbe7ecab");
    Marshal.Copy(qs2, 0, source, qs2.Length);
    QS2Decode(source, (uint)qs2.Length, target);
    Check("QS2 decodes two key cycles and the next byte",
        Enumerable.Range(0, qs2.Length).All(i => Marshal.ReadByte(target, i) == i));

    byte[] cipher = Convert.FromHexString("493c9f7b35d8c70e65fe4e03b5a59831");
    byte[] plain = Convert.FromHexString("00112233445566778899aabbccddeeff");
    Marshal.Copy(cipher, 0, source + 1, cipher.Length);
    Marshal.WriteByte(target, 17, 0x7f);
    BFDecode(source + 1, 17, target + 1);
    Check("BFDecode reads unaligned words, advances both cursors and ignores a partial block",
        plain.Select((b, i) => Marshal.ReadByte(target, i + 1) == b).All(match => match) &&
        Marshal.ReadByte(target, 17) == 0x7f);

    byte[] text = Encoding.ASCII.GetBytes("123456789");
    Marshal.Copy(text, 0, source, text.Length);
    Check("CRC32 standard vector", Crc32(source, text.Length) == 0xCBF43926u);
    QS1Decode(IntPtr.Zero, 0);
    QS2Decode(IntPtr.Zero, 0, IntPtr.Zero);
    BFDecode(IntPtr.Zero, 0, IntPtr.Zero);
    Check("Empty input", Crc32(IntPtr.Zero, 0) == 0);
}
finally
{
    Marshal.FreeHGlobal(target);
    Marshal.FreeHGlobal(source);
}
