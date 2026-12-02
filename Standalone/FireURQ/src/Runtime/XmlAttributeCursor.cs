namespace FireURQ.Runtime;

// A Delphi attribute record contains a managed Variant. Keep its array alive
// and address the slot by index so the GC can relocate both safely.
public sealed class XmlAttributeCursor
{
    private readonly TXmlAttrData[] entries;
    private readonly int index;

    private XmlAttributeCursor(TXmlAttrData[] entries, int index)
    {
        this.entries = entries;
        this.index = index;
    }

    public static XmlAttributeCursor? At(TXmlAttrData[]? entries, int index) =>
        entries is null || entries.Length == 0 ? null : new XmlAttributeCursor(entries, index);

    public ref TXmlAttrData Current => ref entries[index];

    // A copy must still address the original record after another cursor advances.
    public static XmlAttributeCursor operator ++(XmlAttributeCursor cursor) =>
        new(cursor.entries, checked(cursor.index + 1));
}
