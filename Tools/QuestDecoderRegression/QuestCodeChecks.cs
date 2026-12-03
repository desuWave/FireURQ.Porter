#if TEST_QUEST_CODE
using System.Runtime.InteropServices;
using FireURQ.Runtime;

internal static class QuestCodeChecks
{
    internal static void Run()
    {
        var code = TFURQCode.__New_Create<TFURQCode>();
        string main = Path.GetFullPath("source-fixture/main.qst");
        string included = Path.Combine(Path.GetDirectoryName(main)!, "extra.qst");
        int reads = 0;
        string Load(in string file)
        {
            reads++;
            if (file == main) return "  :Start\r\n%include extra.qst\r\n\tЖ/*x*/ук;ignored\r\n/*open\r\nhidden\r\n*/Tail\u0001X";
            if (file == included) return "%include main.qst\r\n:Use_key\r\nprint ok";
            throw new InvalidDataException("Unexpected include " + file);
        }
        try
        {
            code.Load(main, Load);
            string[] expected = [":Start", "", "Жук", "", "_", "_Tail X", "end", "", ":Use_key", "print ok", "end"];
            if (reads != 2 || code.Source.Count != expected.Length ||
                expected.Where((line, i) => code.Source[i] != line).Any())
                throw new InvalidDataException("Source normalization or cyclic include handling changed.");
            int label = code.Labels.IndexOf("use_key");
            if ((double)code.Labels.Variants[label] != 8 ||
                (double)code.ActionList.Variants[code.ActionList.IndexOf("key")] != label ||
                code.GetSourcePointStr(8) != "extra.qst строка 2")
                throw new InvalidDataException("Included source location or action index changed.");

            var hash = code.SourceHash;
            var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref hash, 1));
            if (Convert.ToHexString(bytes) != "6378D4087C75D4821DFF5DF72C1B3466")
                throw new InvalidDataException("Quest source digest changed: " + Convert.ToHexString(bytes));
            Console.WriteLine("Generated quest loader passed include, comments, source positions, action labels and save digest checks.");
        }
        finally { code.Free(); }
    }
}
#endif
