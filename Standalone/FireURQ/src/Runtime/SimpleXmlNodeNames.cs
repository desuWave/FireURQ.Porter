using FireURQ.Runtime;

public abstract partial class TXmlNode
{
    internal void SetNameTable(TXmlNameTable destination, TList? map)
    {
        if (ReferenceEquals(FNames, destination)) return;

        if (map != null)
        {
            ApplyNameMap(destination, map);
            return;
        }

        map = TList.Create();
        try
        {
            foreach (string name in FNames.FNames)
                map.Add((IntPtr)destination.GetID(name));
            ApplyNameMap(destination, map);
        }
        finally { map.Free(); }
    }

    private void ApplyNameMap(TXmlNameTable destination, TList map)
    {
        var source = FNames;
        int id = Get_NodeNameID();
        if (id >= 0) SetNodeNameID(map[id].ToInt32());
        for (int i = 0; i < FAttrCount; i++)
        {
            ref int name = ref FAttrs[i].NameID;
            if (name >= 0) name = map[name].ToInt32();
        }
        FNames = destination;
        if (FChilds == null) return;
        for (int i = 0; i < FChilds.FCount; i++)
        {
            var child = FChilds.FItems[i];
            child.SetNameTable(destination, ReferenceEquals(child.FNames, source) ? map : null);
        }
    }
}
