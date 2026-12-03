#if TEST_QUEST_CODE
using FireURQ.Runtime;
using static FireURQ.Runtime.DelphiJclStringLists;

internal partial class InventoryFixture
{
    private IJclStringList f_Inventory = JclStringList;
    private string f_NumFormatString = "0.##";
    private readonly Dictionary<string, Variant> variables = new();
    private bool IsVariableExists(string name) => variables.ContainsKey(name);
    private Variant pm_GetVariables(string name) => variables[name];
    private static string EnsureString(Variant value) => (string)value;

    internal static void CheckDisplay()
    {
        var context = new InventoryFixture();
        int slot = context.f_Inventory.Add("ключ");
        void Check(Variant count, string expected)
        {
            context.f_Inventory.Variants[slot] = count;
            string actual = context.GetInventoryString(slot);
            if (actual != expected) throw new InvalidDataException($"Expected {expected}, got {actual}");
        }
        Check(1, "ключ");
        context.variables[furqContextModule.c_sIdispPrefix + "ключ"] = "Ключ от двери";
        Check(1, "Ключ от двери");
        Check(-2.126, "Ключ от двери (-2.13)");
        context.variables[furqContextModule.c_sIdispPrefix + "ключ"] = "";
        Check(0, "ключ (0)");
        Check(1.5, "ключ (1.5)");
        Check(10000000000.0, "ключ (10000000000)");
        Check(123000000000.0, "ключ (12E10)");
        Check(-999000000000.0, "ключ (-10E11)");
        context.f_NumFormatString = "0.####################";
        Extended value = Extended.FromInt64(1) + Extended.FromDouble(Math.ScaleB(1, -60));
        if (context.FormatNumber(value) != "1.00000000000000000087")
            throw new InvalidDataException("Lost Extended precision during decimal formatting.");
        if (((Variant)"9007199254740993").ToInt64() != 9007199254740993L ||
            ((Variant)true).ToInt64() != -1 || ((Variant)2.5).ToInt64() != 2)
            throw new InvalidDataException("Variant-to-Int64 conversion changed.");
        Console.WriteLine("Generated quest inventory display and numeric conversions passed.");
    }
}
#endif
