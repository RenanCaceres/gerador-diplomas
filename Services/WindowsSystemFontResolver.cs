using PdfSharp.Fonts;

namespace GeradorDiplomas.Services;

public class WindowsSystemFontResolver : IFontResolver
{
    private static readonly string FontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
    private readonly Dictionary<string, byte[]> _fontBytesCache = new(StringComparer.OrdinalIgnoreCase);

    public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        var fam = familyName.Trim().ToLowerInvariant();

        if (fam.Contains("century"))
        {
            string? path = FindFontFile("CENTURY.TTF", "century.ttf", "CENTSBK.TTF");
            if (path != null)
                return new FontResolverInfo(path, mustSimulateBold: isBold, mustSimulateItalic: isItalic);
        }

        if (fam.Contains("calibri"))
        {
            string? exact = (isBold, isItalic) switch
            {
                (true, true) => FindFontFile("calibriz.ttf"),
                (true, false) => FindFontFile("calibrib.ttf"),
                (false, true) => FindFontFile("calibrii.ttf"),
                _ => FindFontFile("calibri.ttf")
            };
            if (exact != null) return new FontResolverInfo(exact);
            string? fallback = FindFontFile("calibri.ttf");
            if (fallback != null) return new FontResolverInfo(fallback, isBold, isItalic);
        }

        if (fam.Contains("times"))
        {
            string? exact = (isBold, isItalic) switch
            {
                (true, true) => FindFontFile("timesbi.ttf"),
                (true, false) => FindFontFile("timesbd.ttf"),
                (false, true) => FindFontFile("timesi.ttf"),
                _ => FindFontFile("times.ttf")
            };
            if (exact != null) return new FontResolverInfo(exact);
        }

        string? arialExact = (isBold, isItalic) switch
        {
            (true, true) => FindFontFile("arialbi.ttf"),
            (true, false) => FindFontFile("arialbd.ttf"),
            (false, true) => FindFontFile("ariali.ttf"),
            _ => FindFontFile("arial.ttf")
        };
        if (arialExact != null) return new FontResolverInfo(arialExact);

        string? arialReg = FindFontFile("arial.ttf", "segoeui.ttf");
        if (arialReg != null) return new FontResolverInfo(arialReg, isBold, isItalic);

        return PlatformFontResolver.ResolveTypeface(familyName, isBold, isItalic);
    }

    public byte[]? GetFont(string faceName)
    {
        lock (_fontBytesCache)
        {
            if (_fontBytesCache.TryGetValue(faceName, out var cached)) return cached;
            if (File.Exists(faceName))
            {
                var bytes = File.ReadAllBytes(faceName);
                _fontBytesCache[faceName] = bytes;
                return bytes;
            }
            return null;
        }
    }

    private static string? FindFontFile(params string[] names)
    {
        foreach (var n in names)
        {
            var full = Path.Combine(FontsDir, n);
            if (File.Exists(full)) return full;
        }
        return null;
    }
}
