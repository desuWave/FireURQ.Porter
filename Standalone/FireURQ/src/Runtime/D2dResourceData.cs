using System.Runtime.InteropServices;

namespace FireURQ.Runtime;

internal static class D2dResourceData
{
    internal static void WriteText(TStream stream, string text)
    {
        byte[] bytes = QuestStreamReader.QuestEncoding.GetBytes(text);
        stream.WriteBuffer((uint)bytes.Length, sizeof(uint));
        stream.WriteBuffer(bytes, bytes.Length);
    }

    internal static string ReadText(TStream stream)
    {
        uint length = 0;
        stream.ReadBuffer(ref length, sizeof(uint));
        var bytes = new byte[checked((int)length)];
        stream.ReadBuffer(bytes, bytes.Length);
        return QuestStreamReader.QuestEncoding.GetString(bytes);
    }

    internal static unsafe string DecodeText(IntPtr address, uint length) =>
        QuestStreamReader.QuestEncoding.GetString(new ReadOnlySpan<byte>((void*)address, checked((int)length)));

    internal static IntPtr CopyMemory(TMemoryStream stream, IntPtr sizeAddress)
    {
        int length = checked((int)stream.Size);
        var copy = DelphiSystem.GetMemory(length);
        try
        {
            if (length != 0) DelphiSystem.MoveNative(stream.Memory, copy, length);
            if (sizeAddress != IntPtr.Zero) Marshal.WriteInt32(sizeAddress, length);
            return copy;
        }
        catch
        {
            DelphiSystem.FreeMem(copy);
            throw;
        }
    }
}
