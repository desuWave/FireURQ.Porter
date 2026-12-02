using System;
using System.Text;

internal static class SimpleXmlNames
{
    internal static int GetID(string name, ref string[] names, int[][] buckets, Encoding encoding)
    {
        if (string.IsNullOrEmpty(name))
            return -1;

        // Delphi hashes the bytes of its ANSI string, including 32-bit wraparound.
        uint hash = 0;
        foreach (byte value in encoding.GetBytes(name))
            hash = unchecked(hash * 33 + value);

        ref int[] bucket = ref buckets[hash % (uint)buckets.Length];
        foreach (int candidate in bucket.AsSpan())
            if (string.Equals(names[candidate], name, StringComparison.Ordinal))
                return candidate;

        int id = names?.Length ?? 0;
        int previousLength = bucket?.Length ?? 0;
        Array.Resize(ref names, checked(id + 1));
        Array.Resize(ref bucket, checked(previousLength + 1));
        names[id] = name;
        bucket[previousLength] = id;
        return id;
    }
}
