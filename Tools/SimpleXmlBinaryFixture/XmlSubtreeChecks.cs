#if TEST_XML_SOURCE
using FireURQ.Runtime;

internal static class XmlSubtreeChecks
{
    internal static void Run()
    {
        var source = TXmlNameTable.__New_Create<TXmlNameTable>(17);
        var destination = TXmlNameTable.__New_Create<TXmlNameTable>(17);
        destination.GetID("unrelated");
        var oldDoc = TXmlDocument.__New_Create<TXmlDocument>(source);
        var newDoc = TXmlDocument.__New_Create<TXmlDocument>(destination);
        var root = oldDoc.CreateElement("root");
        var first = oldDoc.CreateElement("item");
        var second = oldDoc.CreateElement("item");
        var text = oldDoc.CreateText("payload");
        first.SetVarAttr("key", "not numeric");
        second.SetVarAttr("key", 42);
        second.SetVarAttr("city", "Київ");
        root.AppendChild(first);
        root.AppendChild(second);
        second.AppendChild(text);
        newDoc.AppendChild(root);
        if (source.GetID("root") == destination.GetID("root") ||
            root.NodeName != "root" || second.NodeName != "item" || text.NodeName != "#text" ||
            !ReferenceEquals(text.NameTable, destination) ||
            !ReferenceEquals(root.ParentNode, newDoc) ||
            !ReferenceEquals(root.FindElement("item", "key", 42.0), second) ||
            !ReferenceEquals(root.FindElement("item", "city", "Київ"), second) ||
            root.FindElement("item", "city", "київ") != null)
            throw new InvalidDataException("Subtree names, parent or attribute lookup changed after transfer.");
        Console.WriteLine("SimpleXML cross-document subtree and Variant attribute lookup passed.");
    }
}
#endif
