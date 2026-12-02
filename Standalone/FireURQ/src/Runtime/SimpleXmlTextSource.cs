using System.Globalization;
using System.Text;
using FireURQ.Runtime;
using static SimpleXMLModule;

public sealed class TXmlToken : TObject
{
    private readonly StringBuilder text = new(32);

    public static new TXmlToken Create() => new();
    public void Clear() => text.Clear();
    public void AppendChar(char value) => text.Append(value);
    public void AppendText(ReadOnlySpan<char> value) => text.Append(value);
    public unsafe void AppendText(IntPtr address, int count)
    {
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return;
        if (address == IntPtr.Zero) throw new ArgumentNullException(nameof(address));
        text.Append(SimpleXmlBinaryEncoding.Ansi.GetString(new ReadOnlySpan<byte>((void*)address, count)));
    }
    public override string ToString() => text.ToString();
}

public partial class TXmlSource
{
    public string AcceptToken()
    {
        string value = FToken.ToString();
        DropToken();
        return value;
    }

    public int ExpectDecimalInteger() => ReadInteger(false);
    public int ExpectHexInteger() => ReadInteger(true);

    private int ReadInteger(bool hex)
    {
        NewToken();
        try
        {
            while (hex ? char.IsAsciiHexDigit(CurChar) : char.IsAsciiDigit(CurChar))
            {
                AppendTokenChar(CurChar);
                Next();
            }

            var style = hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None;
            if (int.TryParse(FToken.ToString(), style, CultureInfo.InvariantCulture, out int value))
                return value;
            throw new FormatException(hex ? SSimpleXmlError13 : SSimpleXmlError12);
        }
        finally { DropToken(); }
    }

    public void ExpectText(string text)
    {
        foreach (char expected in text)
        {
            if (EOF() || CurChar != expected)
                throw new Exception(DelphiText.Format(SSimpleXmlError17, new object[] { text }));
            Next();
        }
    }

    public string ParseTo(string delimiter)
    {
        ArgumentException.ThrowIfNullOrEmpty(delimiter);
        // Keep only the matching prefix pending. Flush the part that cannot
        // start another match, including when the delimiter overlaps itself.
        var fallback = new int[delimiter.Length];
        for (int i = 1, prefix = 0; i < delimiter.Length; i++)
        {
            while (prefix > 0 && delimiter[i] != delimiter[prefix])
                prefix = fallback[prefix - 1];
            if (delimiter[i] == delimiter[prefix]) prefix++;
            fallback[i] = prefix;
        }

        NewToken();
        try
        {
            int matched = 0;
            while (!EOF())
            {
                char current = CurChar;
                Next();
                while (matched > 0 && current != delimiter[matched])
                {
                    int keep = fallback[matched - 1];
                    FToken.AppendText(delimiter.AsSpan(0, matched - keep));
                    matched = keep;
                }
                if (current == delimiter[matched])
                {
                    if (++matched == delimiter.Length)
                        return FToken.ToString();
                }
                else
                    FToken.AppendChar(current);
            }
            throw new Exception(DelphiText.Format(SimpleXmlError22, new object[] { delimiter }));
        }
        finally { DropToken(); }
    }
}

public sealed class TXmlStrSource : TXmlSource
{
    private readonly string text;
    private int index;

    private TXmlStrSource(string text)
    {
        base.Create();
        this.text = text;
        CurChar = text.Length == 0 ? '\0' : text[0];
    }

    public static TXmlStrSource Create(string text) => new(text);
    public override bool EOF() => index == text.Length;
    public override bool Next()
    {
        if (index < text.Length) index++;
        CurChar = EOF() ? '\0' : text[index];
        return !EOF();
    }
}

public sealed class TXmlStmSource : TXmlSource
{
    private readonly StreamReader reader;
    private bool ended;

    private TXmlStmSource(TStream stream, int bufferSize)
    {
        base.Create();
        reader = stream.OpenTextReader(SimpleXmlBinaryEncoding.Ansi, bufferSize);
        Next();
    }

    public static TXmlStmSource Create(TStream stream, int bufferSize) => new(stream, bufferSize);
    public override bool EOF() => ended;
    public override bool Next()
    {
        int value = reader.Read();
        ended = value < 0;
        CurChar = ended ? '\0' : (char)value;
        return !ended;
    }

    public override void Destroy()
    {
        using var scope = __FireUrqEnterDestructor();
        try { reader.Dispose(); }
        finally { base.Destroy(); }
    }
}
