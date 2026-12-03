using System.Runtime.InteropServices;
using System.Text;
using static furqDecodersModule;

static void Check(string name, bool condition)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("[PASS] " + name);
}

#if TEST_QUEST_CODE
QuestCodeChecks.Run();
Md5Checks.Run();
QuestFileChecks.Run();
InventoryFixture.CheckDisplay();
MediaFixture.CheckCommands();
var lexer = TfurqLexer.__New_Create<TfurqLexer>();
lexer.AllowSpacesInIdent = true;
lexer.Source = "ключ от двери and 0xFFFFFFFF else 0X2a";
Check("Multiword quest variable", lexer.Token == TfurqToken.etIdentifier && (string)lexer.TokenValue == "ключ от двери");
lexer.NextToken([]);
Check("First keyword", lexer.Token == TfurqToken.etAnd);
lexer.NextToken([]);
Check("Unsigned hex quantity", lexer.Token == TfurqToken.etNumber && (double)lexer.TokenValue == uint.MaxValue);
lexer.NextToken([]);
Check("Last keyword", lexer.Token == TfurqToken.etElse);
lexer.NextToken([]);
Check("Uppercase hex prefix", lexer.Token == TfurqToken.etNumber && (double)lexer.TokenValue == 42);
lexer.NextToken([]);
Check("Expression end", lexer.Token == TfurqToken.etEOF);
lexer.SetSourceCustom("##+1", ['#']);
Check("Custom character set", lexer.Token == TfurqToken.etCustom && (string)lexer.TokenValue == "##");
#endif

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

const string expected = ":0\r\npln Привет!\0\r\n";
byte[] payload = Convert.FromHexString("3a300d0a706c6e20cff0e8e2e5f221000d0a");
byte[] qs2File = Convert.FromHexString(
    "7374756200" + "515332002a000000120000005b53d58a" +
    "9277bb1dc7291d8a3ae7e587c37559f6c632cb1750f59d3a");
string Load(byte[] file, Func<FireURQ.Runtime.TStream, string> loader)
{
    using var input = new MemoryStream(new byte[] { 0x7f }.Concat(file).ToArray());
    input.Position = 1;
    return loader(new FireURQ.Runtime.TManagedStream(input, false));
}

Check("QST from current offset preserves Cyrillic and embedded NUL",
    Load(payload, furqLoaderModule.FURQLoadQST) == expected);
Check("QS1 decodes binary bytes before interpreting Windows-1251",
    Load(payload.Select(b => b < 32 ? b : unchecked((byte)(31 - b))).ToArray(),
        furqLoaderModule.FURQLoadQS1) == expected);
Check("QS2 stub, header, block padding and CRC",
    Load(qs2File, furqLoaderModule.FURQLoadQS2) == expected);
using (var partial = new ShortReadStream(qs2File.Concat(new byte[] { 123 }).ToArray()))
{
    Check("QS2 accepts partial forward-only reads and leaves trailing bytes",
        furqLoaderModule.FURQLoadQS2(new FireURQ.Runtime.TManagedStream(partial, false)) == expected &&
        partial.ReadByte() == 123);
}
Check("Empty QST, QS1 and QS2",
    Load([], furqLoaderModule.FURQLoadQST) == "" &&
    Load([], furqLoaderModule.FURQLoadQS1) == "" &&
    Load(Convert.FromHexString("0051533200000000000000000000000000"), furqLoaderModule.FURQLoadQS2) == "");

void Reject(string name, byte[] input, string message)
{
    try { Load(input, furqLoaderModule.FURQLoadQS2); }
    catch (EFURQLoadError e) when (e.Message == message) { Check(name, true); return; }
    throw new InvalidOperationException(name);
}

Reject("Unterminated QS2 stub", [65, 66], furqLoaderModule.sUnexpectedEndOfStream);
Reject("Truncated header", qs2File[..20], furqLoaderModule.sUnexpectedEndOfStream);
Reject("Missing final padding byte", qs2File[..^1], furqLoaderModule.sUnexpectedEndOfStream);
var damaged = (byte[])qs2File.Clone();
damaged[8] = 1;
Reject("Nonzero signature terminator", damaged, furqLoaderModule.sCorruptedData);
damaged = (byte[])qs2File.Clone();
damaged[^1] ^= 0x40;
Reject("Corrupt encrypted block", damaged, furqLoaderModule.sCorruptedData);
Array.Fill(damaged, (byte)255, 13, 4);
Reject("Unrepresentable padded length", damaged, furqLoaderModule.sCorruptedData);

ZipChecks.Run();

sealed class ShortReadStream(byte[] content) : MemoryStream(content)
{
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }
    public override int Read(byte[] buffer, int offset, int count) =>
        base.Read(buffer, offset, Math.Min(2, count));
    public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(2, buffer.Length)]);
}
