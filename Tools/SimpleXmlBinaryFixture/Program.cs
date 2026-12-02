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
    Check(type, Convert.FromHexString(payload), Convert.FromHexString(wire));
}

// The long form keeps the data readable by the original reader at the FF boundary.
var boundaryPayload = new byte[0x7F00];
var boundaryWire = new byte[boundaryPayload.Length + 7];
Convert.FromHexString("A011FF007F0000").CopyTo(boundaryWire, 0);
Check(0x2011, boundaryPayload, boundaryWire);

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

Console.WriteLine("SimpleXML variant wire checks passed.");

static void Check(ushort type, byte[] payload, byte[] wire)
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
