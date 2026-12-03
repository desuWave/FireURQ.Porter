#if TEST_FONT_ATLAS
using FireURQ.Runtime;

internal static class FontAtlasChecks
{
    internal static unsafe void Run(string path)
    {
        var font = TfgFont.__New_Create<TfgFont>();
        byte[] bytes = File.ReadAllBytes(path);
        try
        {
            Console.WriteLine($"Rasterizing {Path.GetFileName(path)} from file ({bytes.Length} bytes).");
            font.Build(path, 24, IntPtr.Zero, 0, 0.6, 0.4);
            Console.WriteLine($"Packing {font.f_Letters.Size} glyphs from {font.Name}.");
            string first = Inspect(font);
            fixed (byte* pointer = bytes)
                font.Build("", 24, (IntPtr)pointer, (uint)bytes.Length, 0.6, 0.4);
            if (Inspect(font) != first)
                throw new InvalidDataException("File and memory input produced different PNG atlases.");
            fixed (byte* pointer = bytes)
                font.Build("", 24, (IntPtr)pointer, (uint)bytes.Length, 1.2, -0.2);
            if (Inspect(font) == first)
                throw new InvalidDataException("Changed gamma and weight produced the same atlas.");
        }
        finally { font.Free(); }
        Console.WriteLine("TrueType file and memory inputs produced identical atlases and responded to weight and gamma.");
    }

    private static unsafe string Inspect(TfgFont font)
    {
        var document = font.GetXML();
        Console.WriteLine($"Inspecting {font.f_TexWidth}x{font.f_TexHeight} atlas.");
        var root = document.DocumentElement;
        var properties = root.NeedChild("properties");
        if (properties.GetIntAttr("size") != 24 || properties.GetIntAttr("space") < 1 ||
            properties.GetIntAttr("lineheight") < 1 || !font.Name.Contains("Georgia", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid private-font metrics or family.");
        var letter = root.NeedChild("letters").FindElement("letter", "code", 65);
        int width = letter.GetIntAttr("w"), height = letter.GetIntAttr("h");
        var rect = GdiPlusFontBitmaps.MakeRect(letter.GetIntAttr("tx"), letter.GetIntAttr("ty"), width, height);
        GdiPlusFontBitmaps.Check(font.Texture.LockBits(rect, GdiPlusFontBitmaps.ImageLockModeRead,
            GdiPlusFontBitmaps.PixelFormat32bppARGB, out var pixels));
        try
        {
            bool ink = false, transparent = false, edge = false;
            for (int y = 0; y < height; y++)
            {
                byte* row = (byte*)pixels.Scan0 + y * pixels.Stride;
                for (int x = 0; x < width; x++)
                {
                    byte alpha = row[x * 4 + 3];
                    ink |= alpha > 128;
                    transparent |= alpha == 0;
                    edge |= alpha is > 0 and < 255;
                }
            }
            if (!(ink && transparent && edge)) throw new InvalidDataException("Invalid glyph coverage.");
        }
        finally { GdiPlusFontBitmaps.Check(font.Texture.UnlockBits(ref pixels)); }
        string png = root.GetChildText("png");
        if (!Convert.FromBase64String(png).AsSpan().StartsWith(Convert.FromHexString("89504E470D0A1A0A")))
            throw new InvalidDataException("Missing PNG in font XML.");
        return png;
    }
}
#endif
