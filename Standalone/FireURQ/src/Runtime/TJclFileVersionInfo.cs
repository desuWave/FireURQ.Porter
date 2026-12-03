using System.Diagnostics;

namespace FireURQ.Runtime;

public sealed class TJclFileVersionInfo : TObject
{
    private TJclFileVersionInfo(string fileName) =>
        ProductVersion = FileVersionInfo.GetVersionInfo(fileName).ProductVersion ?? string.Empty;

    public static TJclFileVersionInfo Create(string fileName) => new(fileName);
    public string ProductVersion { get; }
}
