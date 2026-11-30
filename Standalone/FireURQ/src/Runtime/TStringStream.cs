namespace FireURQ.Runtime;

// Delphi 7 string streams store ANSI bytes. Position and Size count bytes.
internal sealed class TStringStream : TStream
{
    private TStringStream(string value) : base(new MemoryStream(), true)
    {
        byte[] bytes = AnsiString.FromSystemText(value).ToBytes();
        WriteBuffer(bytes, bytes.Length);
        Position = 0;
    }

    public static TStringStream Create(string value) => new(value);

    public string DataString =>
        AnsiString.FromBytes(((MemoryStream)Native).ToArray()).ToSystemText();

    protected override void PrepareWrite(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Native.SetLength(checked(Position + count));
    }
}
