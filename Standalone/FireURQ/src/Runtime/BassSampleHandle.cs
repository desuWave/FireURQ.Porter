namespace FireURQ.Runtime;

// D2D keeps a 32-bit HSAMPLE in the Objects slot of its sample-name list.
internal sealed class BassSampleHandle : TObject
{
    private readonly uint value;

    private BassSampleHandle(uint value) => this.value = value;

    public static TObject? Store(uint value) => value == 0 ? null : new BassSampleHandle(value);

    public static uint Read(TObject? slot) => slot is null ? 0u : ((BassSampleHandle)slot).value;
}
