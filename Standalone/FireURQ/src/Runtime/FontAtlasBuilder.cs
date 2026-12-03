using System.Runtime.InteropServices;
using System.Text;
using FireURQ.Runtime;
using static FontOutlineNative;
using static FireURQ.Runtime.GdiPlusFontBitmaps;

public partial class TfgFont
{
    public unsafe void Build(in string aTTF_FName, int aSize, IntPtr aFontMem, uint aFontMemSize,
        double aGamma, double aWeight, uint aBGColor = 0x808080)
    {
        if (aFontMem == IntPtr.Zero && !File.Exists(aTTF_FName)) return;
        if (aSize <= 0 || !double.IsFinite(aGamma) || aGamma <= 0 || !double.IsFinite(aWeight))
            throw new ArgumentOutOfRangeException(nameof(aSize), "Invalid font size, gamma or weight.");

        byte[] file = aFontMem == IntPtr.Zero ? File.ReadAllBytes(aTTF_FName) : Array.Empty<byte>();
        fixed (byte* start = file)
        {
            IntPtr data = aFontMem == IntPtr.Zero ? (IntPtr)start : aFontMem;
            int length = aFontMem == IntPtr.Zero ? file.Length : checked((int)aFontMemSize);
            // This bitmap keeps GDI+ initialized throughout the lifetime of the private family.
            var canvas = TGPBitmap.Create(1, 1, PixelFormat32bppARGB);
            try
            {
                using var scope = new NativeScope();
                Check(GdipNewPrivateFontCollection(out var collection));
                scope.Add(() => GdipDeletePrivateFontCollection(ref collection));
                Check(GdipPrivateAddMemoryFont(collection, data, length));
                var families = new IntPtr[1];
                Check(GdipGetFontCollectionFamilyList(collection, 1, families, out int found));
                if (found != 1) throw new InvalidDataException("Font has no usable family.");
                IntPtr family = families[0];
                scope.Add(() => GdipDeleteFontFamily(family));
                int style = 0;
                for (; style <= 3; style++)
                {
                    Check(GdipIsStyleAvailable(family, style, out int available));
                    if (available != 0) break;
                }
                if (style > 3) throw new InvalidDataException("Font has no outline style.");
                var name = new StringBuilder(32);
                Check(GdipGetFamilyName(family, name, 0));
                Check(GdipCreateFont(family, aSize, style, 2, out var font));
                scope.Add(() => GdipDeleteFont(font));
                Check(GdipStringFormatGetGenericTypographic(out var format));
                scope.Add(() => GdipDeleteStringFormat(format));
                Check(GdipGetStringFormatFlags(format, out int flags));
                Check(GdipSetStringFormatFlags(format, flags | 0x400 | 0x800)); // NoFontFallback, MeasureTrailingSpaces
                Check(GdipGetImageGraphicsContext(canvas.Handle, out var graphics));
                scope.Add(() => GdipDeleteGraphics(graphics));
                Check(GdipSetPageUnit(graphics, 2)); // pixel
                Check(GdipGetCellAscent(family, style, out ushort ascent));
                Check(GdipGetEmHeight(family, style, out ushort em));
                float baseline = aSize * ((float)ascent / em);
                var next = TJclIntfArrayList.Create();
                int height = 0;
                try
                {
                    for (int code = 33; code <= 255; code++)
                    {
                        string text = ((char)SimpleXmlBinaryEncoding.DecodeAnsiByte((byte)code)).ToString();
                        var letter = Rasterize(text, family, style, aSize, baseline, format, aWeight, aGamma, aBGColor);
                        if (letter == null) continue;
                        try
                        {
                            letter.CharCode = (byte)code;
                            letter.Advance = Measure(text, graphics, font, format);
                            height = Math.Max(height, letter.ShiftY + letter.Bitmap.GetHeight());
                            ((IJclIntfCollection)next).Add(letter);
                        }
                        catch { letter.Free(); throw; }
                    }
                    int space = Measure(" ", graphics, font, format);
                    if (next.IsEmpty) throw new InvalidDataException("Font produced no visible glyphs.");
                    f_Letters.Clear();
                    f_Letters = next;
                    f_Size = aSize;
                    f_LineHeight = height;
                    f_SpaceAdvance = space;
                    f_Name = name + " " + new[] { "Regular", "Bold", "Italic", "Bold Italic" }[style];
                }
                catch { next.Clear(); throw; }
            }
            finally { canvas.Free(); }
        }
    }

    private static int Measure(string text, IntPtr graphics, IntPtr font, IntPtr format)
    {
        FloatRect origin = default;
        Check(GdipMeasureString(graphics, text, text.Length, font, in origin, format,
            out var bounds, out _, out _));
        return checked((int)Math.Round(bounds.W, MidpointRounding.AwayFromZero));
    }

    private static unsafe TfgLetter? Rasterize(string text, IntPtr family, int style, int size,
        float baseline, IntPtr format, double weight, double gamma, uint background)
    {
        using var scope = new NativeScope();
        Check(GdipCreatePath(1, out var path));
        scope.Add(() => GdipDeletePath(path));
        FloatRect origin = default;
        Check(GdipAddPathString(path, text, text.Length, family, style, size, in origin, format));
        Check(GdipGetPointCount(path, out int count));
        if (count == 0) return null;
        float stroke = Math.Abs(weight) > 0.01 ? checked((float)(Math.Abs(weight) * size * 0.1)) : 0;
        IntPtr pen = IntPtr.Zero;
        if (stroke > 0)
        {
            Check(GdipCreatePen1(weight > 0 ? 0xffffffffu : 0xff000000u, stroke, 2, out pen));
            scope.Add(() => GdipDeletePen(pen));
        }
        Check(GdipGetPathWorldBounds(path, out var box, IntPtr.Zero, weight > 0 ? pen : IntPtr.Zero));
        int left = checked((int)Math.Floor(box.X) - 1), top = checked((int)Math.Floor(box.Y) - 1);
        int width = checked((int)Math.Ceiling(box.X + box.W) - left + 1);
        int height = checked((int)Math.Ceiling(box.Y + box.H) - top + 1);
        var bitmap = TGPBitmap.Create(width, height, PixelFormat32bppARGB);
        try
        {
            Check(GdipGetImageGraphicsContext(bitmap.Handle, out var g));
            try
            {
                Check(GdipGraphicsClear(g, 0xff000000));
                Check(GdipSetSmoothingMode(g, 4));
                Check(GdipTranslateWorldTransform(g, -left, -top, 0));
                Check(GdipCreateSolidFill(0xffffffff, out var brush));
                try { Check(GdipFillPath(g, brush, path)); }
                finally { GdipDeleteBrush(brush); }
                if (pen != IntPtr.Zero) Check(GdipDrawPath(g, pen, path));
            }
            finally { GdipDeleteGraphics(g); }

            Check(bitmap.LockBits(MakeRect(0, 0, width, height), ImageLockModeRead | ImageLockModeWrite,
                PixelFormat32bppARGB, out var pixels));
            try
            {
                for (int y = 0; y < height; y++)
                {
                    uint* row = (uint*)((byte*)pixels.Scan0 + y * pixels.Stride);
                    for (int x = 0; x < width; x++)
                    {
                        uint alpha = (uint)Math.Round(255 * Math.Pow((row[x] & 255) / 255.0, gamma));
                        row[x] = alpha == 0 ? background & 0xffffff : (alpha << 24) | 0xffffff;
                    }
                }
            }
            finally { Check(bitmap.UnlockBits(ref pixels)); }
            return new TfgLetter { Bitmap = bitmap, ShiftX = left, ShiftY = size + top - (int)Math.Round(baseline) };
        }
        catch { bitmap.Free(); throw; }
    }
}

internal static class FontOutlineNative
{
    internal sealed class NativeScope : IDisposable
    {
        private readonly Stack<Action> release = new();
        internal void Add(Action action) => release.Push(action);
        public void Dispose() { while (release.TryPop(out var action)) action(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FloatRect { public float X, Y, W, H; }
    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipNewPrivateFontCollection(out IntPtr collection);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeletePrivateFontCollection(ref IntPtr collection);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipPrivateAddMemoryFont(IntPtr collection, IntPtr data, int length);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetFontCollectionFamilyList(IntPtr collection, int capacity, [Out] IntPtr[] families, out int count);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeleteFontFamily(IntPtr family);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipIsStyleAvailable(IntPtr family, int style, out int available);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetFamilyName(IntPtr family, [Out] StringBuilder name, ushort language);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, out IntPtr font);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeleteFont(IntPtr font);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipStringFormatGetGenericTypographic(out IntPtr format);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeleteStringFormat(IntPtr format);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetStringFormatFlags(IntPtr format, out int flags);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipSetStringFormatFlags(IntPtr format, int flags);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipSetPageUnit(IntPtr graphics, int unit);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetCellAscent(IntPtr family, int style, out ushort ascent);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetEmHeight(IntPtr family, int style, out ushort em);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipMeasureString(IntPtr graphics, string text, int length, IntPtr font, in FloatRect origin, IntPtr format, out FloatRect bounds, out int characters, out int lines);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipCreatePath(int fillMode, out IntPtr path);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeletePath(IntPtr path);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipAddPathString(IntPtr path, string text, int length, IntPtr family, int style, float size, in FloatRect origin, IntPtr format);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetPointCount(IntPtr path, out int count);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipCreatePen1(uint color, float width, int unit, out IntPtr pen);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeletePen(IntPtr pen);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGetPathWorldBounds(IntPtr path, out FloatRect bounds, IntPtr matrix, IntPtr pen);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipGraphicsClear(IntPtr graphics, uint color);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipSetSmoothingMode(IntPtr graphics, int mode);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipTranslateWorldTransform(IntPtr graphics, float x, float y, int order);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipCreateSolidFill(uint color, out IntPtr brush);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDeleteBrush(IntPtr brush);

    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    internal static extern int GdipDrawPath(IntPtr graphics, IntPtr pen, IntPtr path);
}
