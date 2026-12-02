#if TEST_XML_SOURCE
using System.Text;
using FireURQ.Runtime;

internal static class Base64Checks
{
    internal static unsafe void Run()
    {
        foreach (var (plain, encoded) in new[] { ("", ""), ("f", "Zg=="), ("fo", "Zm8="), ("foo", "Zm9v") })
        {
            if (SimpleXMLModule.BinToBase64(plain, plain.Length, 0) != encoded ||
                SimpleXMLModule.Base64ToBin(encoded) != plain)
                throw new InvalidDataException("Base64 vector failed: " + encoded);
            if (plain.Length == 0) continue;
            byte[] input = Encoding.ASCII.GetBytes(plain);
            byte[] quartet = new byte[5];
            byte[] output = { 0xFF, 0xFF, 0xFF, 0xFF };
            fixed (byte* i = input, q = quartet, o = output)
            {
                SimpleXMLModule.OctetToChars((IntPtr)i, input.Length, (IntPtr)q);
                SimpleXMLModule.CharsToOctet((IntPtr)q, (IntPtr)o);
            }
            if (Encoding.ASCII.GetString(quartet, 0, 4) != encoded || quartet[4] != 0 ||
                !output.AsSpan(0, input.Length).SequenceEqual(input) || output[input.Length] != 0xFF)
                throw new InvalidDataException("Base64 group changed neighboring bytes.");
        }

        byte[] bytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        string wire = Convert.ToBase64String(bytes);
        string binary = SimpleXMLModule.Base64ToBin(wire.Insert(8, "\0\t\r\n "));
        if (Encoding.Latin1.GetString(bytes) != binary ||
            SimpleXMLModule.BinToBase64(bytes, bytes.Length, 0) != wire ||
            SimpleXmlBase64.WithBinaryBytes(binary, (ptr, size) =>
                SimpleXMLModule.BinToBase64(ptr, checked((int)size), 0)) != wire ||
            SimpleXMLModule.BinToBase64("Man", 3, 4) != "TWF\r\nu" ||
            SimpleXMLModule.BinToBase64("Man", 3, 1) != "\r\nT\r\nW\r\nF\r\nu")
            throw new InvalidDataException("Binary font buffer or Delphi line wrapping changed.");

        foreach (string invalid in new[] { "Zm9vZ", "Zg==Zm9v", "Zg=A" })
        {
            try { SimpleXMLModule.Base64ToBin(invalid); }
            catch (FormatException) { continue; }
            throw new InvalidDataException("Accepted malformed Base64: " + invalid);
        }
        Console.WriteLine("SimpleXML Base64 byte, native buffer and wrapping checks passed.");
    }
}
#endif
