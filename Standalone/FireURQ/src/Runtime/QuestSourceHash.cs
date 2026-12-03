using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FireURQ.Runtime;

public partial class TFURQCode
{
    internal void CalcSourceHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        for (int i = 0; i < f_Source.Count; i++)
        {
            string line = f_Source[i];
            if (line.Length != 0)
                hash.AppendData(QuestStreamReader.QuestEncoding.GetBytes(line));
        }

        f_SourceHash = MemoryMarshal.Read<TMD5Digest>(hash.GetHashAndReset());
    }
}
