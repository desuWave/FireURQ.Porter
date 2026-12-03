using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace FireURQ.Runtime;

// Non-owning COM view of the Delphi stream passed to the GDI+ image encoder.
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class TStreamAdapter : IStream
{
    private readonly TStream stream;
    private TStreamAdapter(TStream stream) => this.stream = stream;
    public static TStreamAdapter Create(TStream stream) => new(stream);

    public void Read(byte[] pv, int cb, IntPtr pcbRead)
    {
        int read = stream.Read(pv, cb);
        if (pcbRead != IntPtr.Zero) Marshal.WriteInt32(pcbRead, read);
    }

    public void Write(byte[] pv, int cb, IntPtr pcbWritten)
    {
        int written = stream.Write(pv, cb);
        if (pcbWritten != IntPtr.Zero) Marshal.WriteInt32(pcbWritten, written);
    }

    public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition)
    {
        long position = stream.Seek(dlibMove, dwOrigin);
        if (plibNewPosition != IntPtr.Zero) Marshal.WriteInt64(plibNewPosition, position);
    }

    public void SetSize(long libNewSize) => stream.SetSize(libNewSize);

    public void Stat(out STATSTG stat, int flags) =>
        stat = new STATSTG { type = 2, grfMode = 2, cbSize = stream.Size };

    public void Commit(int flags) { } // Writes reach the in-memory atlas stream immediately.
    public void Revert() => throw new NotSupportedException();
    public void LockRegion(long offset, long length, int lockType) => throw new NotSupportedException();
    public void UnlockRegion(long offset, long length, int lockType) => throw new NotSupportedException();
    public void Clone(out IStream clone) => throw new NotImplementedException();
    public void CopyTo(IStream destination, long count, IntPtr read, IntPtr written) => throw new NotImplementedException();
}
