using System;
using System.IO;
using FireURQ.Runtime;

foreach (var (type, payload, wire) in new (ushort, string, string)[]
{
    (3, "EB32A4F8", "03EB32A4F8"),
    (5, "0000000000002940", "050000000000002940"),
    (11, "FFFF", "0BFFFF"),
    (256, "46697265555251", "81000746697265555251"),
    (8, "1604", "08011604"),
    (0x2011, "0080FF", "A011030080FF")
})
{
    CheckWire(type, Convert.FromHexString(payload), Convert.FromHexString(wire));
}

// The long form keeps the data readable by the original reader at the FF boundary.
var boundaryPayload = new byte[0x7F00];
var boundaryWire = new byte[boundaryPayload.Length + 7];
Convert.FromHexString("A011FF007F0000").CopyTo(boundaryWire, 0);
CheckWire(0x2011, boundaryPayload, boundaryWire);

using var adjacent = new MemoryStream(Convert.FromHexString("0BFFFF08011604"));
if (SimpleXmlVariantBinary.Read(adjacent.ReadExactly).TypeCode != 11 ||
    adjacent.Position != 3 ||
    SimpleXmlVariantBinary.Read(adjacent.ReadExactly).TypeCode != 8 ||
    adjacent.Position != adjacent.Length)
    throw new InvalidDataException("Reading a value consumed bytes of its neighbor.");

#if TEST_MANAGED_VARIANT
var cp1251 = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1251)!;
string[] names = Array.Empty<string>();
int[][] buckets = new int[17][];
int Name(string text) => SimpleXmlNames.GetID(text, ref names, buckets, cp1251);
if (Name("") != -1 || Name("А") != 0 || Name("С") != 1 || Name("А") != 0 ||
    Name("а") != 2 || names.Length != 3 || !buckets[192 % 17].AsSpan().SequenceEqual(new[] { 0, 1 }))
    throw new InvalidDataException("A collision, case difference or repeated name changed a SimpleXML ID.");

var writer = TStrXmlWriter.Create(1, 64);
writer.WriteLongint(names.Length);
foreach (string name in names) writer.WriteXmlString(name);
writer.WriteLongint(buckets.Length);
writer.WriteLongint(Array.FindAll(buckets, bucket => bucket != null).Length);
for (int i = 0; i < buckets.Length; i++)
{
    if (buckets[i] == null) continue;
    writer.WriteLongint(i);
    writer.WriteLongint(buckets[i].Length);
    writer.WriteNameIndexes(buckets[i]);
}
var reader = TStrXmlReader.Create(writer.FData);
names = new string[reader.ReadLongint()];
for (int i = 0; i < names.Length; i++) names[i] = reader.ReadXmlString();
buckets = new int[reader.ReadLongint()][];
int occupied = reader.ReadLongint();
for (int i = 0; i < occupied; i++)
{
    int slot = reader.ReadLongint();
    buckets[slot] = new int[reader.ReadLongint()];
    reader.ReadNameIndexes(buckets[slot]);
}
if (Name("С") != 1 || Name("Б") != 3 || Name("Б") != 3)
    throw new InvalidDataException("Restoring name indexes changed subsequent lookup or insertion.");
Console.WriteLine("SimpleXML name collision, case and restored bucket checks passed.");

var ansi = System.Text.Encoding.Latin1;
foreach (var (type, text) in new (ushort, string)[] { (256, "810001E9"), (8, "08011604"), (11, "0B0100") })
{
    byte[] wire = Convert.FromHexString(text);
    using var input = new MemoryStream(wire);
    Variant value = SimpleXmlVariantValue.Read(input.ReadExactly, ansi);
    if (value.TypeCode != type || input.Position != input.Length)
        throw new InvalidDataException($"Unexpected managed type for {text}.");
    if ((type == 256 && (!value.TryGetString(out string decoded) || decoded != "\u00E9")) ||
        (type == 8 && (string)value != "\u0416") ||
        (type == 11 && (!value.TryGetBoolean(out bool boolean) || !boolean)))
        throw new InvalidDataException($"Unexpected managed value for {text}.");

    using var output = new MemoryStream();
    SimpleXmlVariantValue.Write(output.Write, value, ansi);
    if (!output.ToArray().AsSpan().SequenceEqual(wire))
        throw new InvalidDataException($"Rewriting the managed value changed {text}.");
}

using var fresh = new MemoryStream();
SimpleXmlVariantValue.Write(fresh.Write, (Variant)"\u00E9", ansi);
if (!fresh.ToArray().AsSpan().SequenceEqual(Convert.FromHexString("810001E9")))
    throw new InvalidDataException("A new ANSI value used the wrong encoding.");

{
    var xmlWriter = TStrXmlWriter.Create(1, 65536);
    xmlWriter.WriteXmlString("\u0416");
    xmlWriter.WriteVariant((Variant)(-123456789));
    xmlWriter.WriteVariant((Variant)true);
    var xmlReader = TStrXmlReader.Create(xmlWriter.FData);
    if (xmlReader.ReadXmlString() != "\u0416")
        throw new InvalidDataException("SimpleXML did not read the wide string after the header.");
    Variant field = Variant.Null;
    xmlReader.ReadVariant(ref field);
    if (!field.TryGetInteger(out int integer) || integer != -123456789)
        throw new InvalidDataException("SimpleXML did not update the destination Variant.");
    xmlReader.ReadVariant(ref field);
    if (!field.TryGetBoolean(out bool flag) || !flag)
        throw new InvalidDataException("SimpleXML did not update the adjacent Variant.");

    Console.WriteLine("SimpleXML reader/writer Variant checks passed.");
}
Console.WriteLine("SimpleXML managed Variant checks passed.");
#endif

#if TEST_XML_SOURCE
#if TEST_FONT_ATLAS
try { FontAtlasChecks.Run(args[0]); }
catch (Exception ex) { Console.Error.WriteLine(ex); throw; }
#endif
Base64Checks.Run();
XmlSubtreeChecks.Run();
if (SimpleXMLModule.GetIndentStr() != "") throw new InvalidDataException("Indented the root level.");
SimpleXMLModule.FGetXMLIntend = 3;
if (SimpleXMLModule.GetIndentStr() != "\t\t\t") throw new InvalidDataException("Lost default XML indentation.");
SimpleXMLModule.DefaultIndentText = " .";
if (SimpleXMLModule.GetIndentStr() != " . . .") throw new InvalidDataException("Lost custom XML indentation.");
var attrs = new TXmlElement();
attrs.RemoveAttr(99);
string firstValue = SimpleXmlBinaryEncoding.Ansi.GetString(new byte[] { 0xCF, 0xF0, 0xE8 });
attrs.SetVarAttr(5, firstValue);
attrs.SetVarAttr(7, false);
attrs.SetVarAttr(9, -123);
attrs.SetVarAttr(11, true);
attrs.SetVarAttr(9, 42);
attrs.RemoveAttr(7);
attrs.RemoveAttr(7);
if (attrs.FAttrCount != 3 || attrs.FAttrs[1].NameID != 9 || attrs.GetIntAttr(9) != 42 ||
    !attrs.GetBoolAttr(11) || attrs.GetIntAttr(7, -7) != -7)
    throw new InvalidDataException("Updating or shifting attributes changed IDs or values.");
var attributesWriter = TStrXmlWriter.Create(0, 128);
attrs.SaveBinXml(attributesWriter);
var loadedAttrs = new TXmlElement();
loadedAttrs.LoadBinXml(TStrXmlReader.Create(attributesWriter.FData));
if (loadedAttrs.FAttrCount != 3 || loadedAttrs.GetIntAttr(9) != 42 || !loadedAttrs.GetBoolAttr(11) ||
    (string)loadedAttrs.GetVarAttr(5, Variant.Null) != firstValue)
    throw new InvalidDataException("Binary attributes changed during round trip.");
loadedAttrs.RemoveAllAttrs();
if (loadedAttrs.FindAttrData(9) != null) throw new InvalidDataException("Removed attribute still visible.");
Console.WriteLine("Generated attribute update, removal, order, typed lookup and binary round trip passed.");
var sampleChar = SimpleXmlBinaryEncoding.Ansi.GetString(new byte[] { 0xDF })[0];
var prefix = new string(sampleChar, 192) + "\0";
foreach (string delimiter in new[] { "?>", "-->", "]]>", "ababac" })
{
    string body = prefix + delimiter[..^1] + "X" + delimiter[..^1];
    string input = body + delimiter + "tail";
    int stop = input.IndexOf(delimiter, StringComparison.Ordinal);
    foreach (bool useStream in new[] { false, true })
    {
        // Start after an unrelated byte and split long tokens across refills.
        var memory = new FireURQ.Runtime.TMemoryStream();
        var bytes = SimpleXmlBinaryEncoding.Ansi.GetBytes("!" + input);
        memory.Write(bytes, bytes.Length);
        memory.Position = 1;
        TXmlSource source = useStream ? TXmlStmSource.Create(memory, 32) : TXmlStrSource.Create(input);
        source.NewToken();
        source.AppendTokenChar('z');
        if (source.ParseTo(delimiter) != input[..stop] || source.AcceptToken() != "z")
            throw new Exception("Lost text, delimiter overlap, or outer token.");
        source.ExpectText(input[(stop + delimiter.Length)..]);
        if (!source.EOF() || source.Next()) throw new Exception("Incorrect final cursor.");
        source.Destroy();
        memory.Position = 0;
        memory.Free();
    }
}
foreach (bool streamInput in new[] { false, true })
{
    string input = "00065;04Af;2147483647;FFFFFFFF;2147483648;100000000;!";
    var stream = new TMemoryStream();
    byte[] bytes = System.Text.Encoding.ASCII.GetBytes(input);
    stream.Write(bytes, bytes.Length);
    stream.Position = 0;
    TXmlSource source = streamInput ? TXmlStmSource.Create(stream, 32) : TXmlStrSource.Create(input);
    source.NewToken();
    source.AppendTokenChar('z');
    foreach (var (hex, expected) in new[] { (false, 65), (true, 0x04AF), (false, int.MaxValue), (true, -1) })
    {
        int actual = hex ? source.ExpectHexInteger() : source.ExpectDecimalInteger();
        if (actual != expected) throw new InvalidDataException("XML numeric token changed value.");
        source.ExpectText(";");
    }
    foreach (bool hex in new[] { false, true, false })
    {
        try
        {
            if (hex) source.ExpectHexInteger(); else source.ExpectDecimalInteger();
            throw new InvalidDataException("Accepted an overflowing or empty XML integer.");
        }
        catch (FormatException) { }
        if (source.CurChar == ';') source.ExpectText(";");
    }
    source.ExpectText("!");
    if (!source.EOF() || source.AcceptToken() != "z")
        throw new InvalidDataException("XML integer parser lost the delimiter or parent token.");
    source.Destroy();
    stream.Free();
}
Console.WriteLine("SimpleXML decimal and hexadecimal tokens passed for both input sources.");
var truncated = TXmlStrSource.Create("незакрытый --");
truncated.NewToken();
truncated.AppendTokenChar('x');
try { truncated.ParseTo("-->"); throw new InvalidOperationException("Accepted missing delimiter"); }
catch (Exception error) when (error.Message == DelphiText.Format(SimpleXMLModule.SimpleXmlError22, new object[] { "-->" })) { }
if (truncated.AcceptToken() != "x") throw new Exception("Failed parse lost its parent token.");
truncated.NewToken();
unsafe
{
    byte[] left = { 65, 0, 255 };
    byte[] right = { 65, 0, 7 };
    fixed (byte* a = left, b = right)
    {
        truncated.AppendTokenText((IntPtr)a, 3);
        if (DelphiText.StrLComp((IntPtr)a, (IntPtr)b, 3) != 0 ||
            DelphiText.StrLComp((IntPtr)(a + 2), (IntPtr)(b + 2), 1) <= 0 ||
            DelphiText.StrLComp(IntPtr.Zero, IntPtr.Zero, 0) != 0)
            throw new Exception("Incorrect ANSI prefix comparison.");
    }
    if (truncated.AcceptToken() != SimpleXmlBinaryEncoding.Ansi.GetString(left))
        throw new Exception("Counted token append stopped at NUL.");
}
truncated.Free();
Console.WriteLine("SimpleXML string and stream token stack, delimiter overlap and EOF checks passed.");
#endif
Console.WriteLine("SimpleXML variant wire checks passed.");

static void CheckWire(ushort type, byte[] payload, byte[] wire)
{
    using var input = new MemoryStream(wire);
    var decoded = SimpleXmlVariantBinary.Read(input.ReadExactly);
    if (decoded.TypeCode != type || !decoded.Payload.AsSpan().SequenceEqual(payload) ||
        input.Position != input.Length)
        throw new InvalidDataException($"Unexpected decoded value for type {type}.");

    using var output = new MemoryStream();
    SimpleXmlVariantBinary.Write(output.Write, type, payload);
    if (!output.ToArray().AsSpan().SequenceEqual(wire))
        throw new InvalidDataException($"Unexpected written bytes for type {type}.");
}
