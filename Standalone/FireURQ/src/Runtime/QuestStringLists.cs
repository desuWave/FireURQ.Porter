global using static FireURQ.Runtime.QuestStringLists;

namespace FireURQ.Runtime;

internal static class QuestStringLists
{
    public static void StrTokenToStrings(string source, string separator, TStrings list)
    {
        char delimiter = char.Parse(separator);
        list.Clear();
        for (int start = 0; start < source.Length;)
        {
            int end = source.IndexOf(delimiter, start);
            if (end < 0) end = source.Length;
            list.Add(source[start..end]);
            start = end + 1;
        }
    }

    public static void TrimStrings(TStrings list, bool deleteIfEmpty)
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            string item = DelphiText.Trim(list[i]);
            if (deleteIfEmpty && item.Length == 0) list.Delete(i);
            else list[i] = item;
        }
    }

    public static bool StrIsDigit(string text) =>
        text.Length > 0 && text.All(char.IsAsciiDigit);
}
