using System;
using System.IO;
using System.Xml.Linq;
using System.Runtime.InteropServices;
using FireURQ.Runtime;
using static FireURQ.Runtime.GdiPlusFontBitmaps;

const int ink = unchecked((int)0xFF123456);
var source = TGPBitmap.Create(4, 4, PixelFormat32bppARGB);
try
{
    Check(source.LockBits(MakeRect(0, 0, 4, 4), ImageLockModeWrite,
        PixelFormat32bppARGB, out var sourceData));
    try
    {
        Marshal.WriteInt32(IntPtr.Add(sourceData.Scan0, sourceData.Stride + 4), ink);
    }
    finally { Check(source.UnlockBits(ref sourceData)); }

    var glyph = source.Clone(1, 1, 1, 1, PixelFormat32bppARGB);
    try
    {
        if (glyph.GetWidth() != 1 || glyph.GetHeight() != 1)
            throw new InvalidDataException("Glyph crop has the wrong dimensions.");

        var atlas = TGPBitmap.Create(4, 4, PixelFormat32bppARGB);
        try
        {
            var graphics = TGPGraphics.Create(atlas);
            try { Check(graphics.DrawImage(glyph, 2, 2)); }
            finally { graphics.Free(); }

            Check(atlas.LockBits(MakeRect(0, 0, 4, 4), ImageLockModeRead,
                PixelFormat32bppARGB, out var atlasData));
            try
            {
                if (Marshal.ReadInt32(IntPtr.Add(atlasData.Scan0, 2 * atlasData.Stride + 8)) != ink)
                    throw new InvalidDataException("Copied glyph pixel does not match the source.");
            }
            finally { Check(atlas.UnlockBits(ref atlasData)); }

            string png = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            try
            {
                if (GetEncoderClsid("image/png", out Guid encoder) < 0)
                    throw new InvalidDataException("PNG encoder lookup failed.");
                Check(atlas.Save(png, encoder));
                if (!File.ReadAllBytes(png).AsSpan().StartsWith(Convert.FromHexString("89504E470D0A1A0A")))
                    throw new InvalidDataException("GDI+ did not write a PNG atlas.");

                var memory = TMemoryStream.Create();
                try
                {
                    Check(atlas.Save(TStreamAdapter.Create(memory), encoder));
                    string encoded = SimpleXmlBase64.Encode(memory.Memory, checked((int)memory.Size), 0);
                    var xml = new XElement("bitmapfont", new XElement("png", encoded));
                    byte[] restored = Convert.FromBase64String(XElement.Parse(xml.ToString()).Element("png")!.Value);
                    File.WriteAllBytes(png, restored);
                }
                finally { memory.Free(); }

                Check(GdipLoadImageFromFile(png, out IntPtr decoded));
                try
                {
                    Check(GdipBitmapGetPixel(decoded, 2, 2, out int glyphPixel));
                    Check(GdipBitmapGetPixel(decoded, 0, 0, out int background));
                    if (glyphPixel != ink || (background >>> 24) != 0)
                        throw new InvalidDataException("XML PNG changed the glyph color or background alpha.");
                }
                finally { GdiPlusFontBitmaps.GdipDisposeImage(decoded); }
            }
            finally { File.Delete(png); }
        }
        finally { atlas.Free(); }
    }
    finally { glyph.Free(); }
}
finally { source.Free(); }

Console.WriteLine("FireURQ font bitmap lock, crop, draw and PNG checks passed.");

[DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
static extern int GdipLoadImageFromFile(string path, out IntPtr image);
[DllImport("gdiplus.dll", ExactSpelling = true)]
static extern int GdipBitmapGetPixel(IntPtr image, int x, int y, out int color);
