using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Windows.Media.Imaging;
using GeradorDiplomas.Models;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace GeradorDiplomas.Services;

internal sealed class GdiDiplomaCanvas : IDiplomaCanvas
{
    private const float PtToMm = 25.4f / 72.0f;
    private readonly Graphics _g;
    private readonly StringFormat _fmt;

    public GdiDiplomaCanvas(Graphics g)
    {
        _g = g;
        _g.PageUnit = GraphicsUnit.Millimeter;
        _g.SmoothingMode = SmoothingMode.HighQuality;
        _g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        _fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        _fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
    }

    private static Font CreateFont(string family, float sizePt, bool bold, bool italic)
    {
        var style = System.Drawing.FontStyle.Regular;
        if (bold) style |= System.Drawing.FontStyle.Bold;
        if (italic) style |= System.Drawing.FontStyle.Italic;
        return new Font(family, sizePt, style, GraphicsUnit.Point);
    }

    public float MeasureTextWidthMm(string text, string fontFamily, float fontSizePt, bool bold, bool italic, float scaleX = 1.0f)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        using var font = CreateFont(fontFamily, fontSizePt, bold, italic);
        return _g.MeasureString(text, font, int.MaxValue, _fmt).Width * scaleX;
    }

    public void DrawTextAtBaseline(string text, string fontFamily, float fontSizePt, bool bold, bool italic, float xMm, float baselineYMm, float scaleX = 1.0f)
    {
        if (string.IsNullOrEmpty(text)) return;
        using var font = CreateFont(fontFamily, fontSizePt, bold, italic);
        var style = font.Style;
        float ascentMm = fontSizePt * PtToMm * font.FontFamily.GetCellAscent(style) / font.FontFamily.GetEmHeight(style);
        float topYMm = baselineYMm - ascentMm;

        var state = _g.Save();
        try
        {
            _g.TranslateTransform(xMm, topYMm);
            if (Math.Abs(scaleX - 1.0f) > 0.001f) _g.ScaleTransform(scaleX, 1.0f);
            _g.DrawString(text, font, Brushes.Black, 0f, 0f, _fmt);
        }
        finally { _g.Restore(state); }
    }

    public void DrawLineMm(float x1Mm, float y1Mm, float x2Mm, float y2Mm, float widthPt)
    {
        using var pen = new Pen(Color.Black, widthPt * PtToMm);
        _g.DrawLine(pen, x1Mm, y1Mm, x2Mm, y2Mm);
    }

    public void DrawRectMm(float xMm, float yMm, float wMm, float hMm, float widthPt)
    {
        using var pen = new Pen(Color.Black, widthPt * PtToMm);
        _g.DrawRectangle(pen, xMm, yMm, wMm, hMm);
    }

    public void DrawGuideRectMm(float xMm, float yMm, float wMm, float hMm)
    {
        using var pen = new Pen(Color.FromArgb(90, 59, 130, 246), 0.35f) { DashStyle = DashStyle.Dash };
        _g.DrawRectangle(pen, xMm, yMm, wMm, hMm);
    }
}

internal sealed class PdfDiplomaCanvas : IDiplomaCanvas
{
    private const double MmToPt = 72.0 / 25.4;
    private readonly XGraphics _gfx;

    public PdfDiplomaCanvas(XGraphics gfx) => _gfx = gfx;

    private static XFont CreateFont(string family, float sizePt, bool bold, bool italic)
    {
        var style = (bold, italic) switch
        {
            (true, true) => XFontStyleEx.BoldItalic,
            (true, false) => XFontStyleEx.Bold,
            (false, true) => XFontStyleEx.Italic,
            _ => XFontStyleEx.Regular
        };
        return new XFont(family, sizePt, style);
    }

    public float MeasureTextWidthMm(string text, string fontFamily, float fontSizePt, bool bold, bool italic, float scaleX = 1.0f)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        var font = CreateFont(fontFamily, fontSizePt, bold, italic);
        return (float)(_gfx.MeasureString(text, font).Width / MmToPt) * scaleX;
    }

    public void DrawTextAtBaseline(string text, string fontFamily, float fontSizePt, bool bold, bool italic, float xMm, float baselineYMm, float scaleX = 1.0f)
    {
        if (string.IsNullOrEmpty(text)) return;
        var font = CreateFont(fontFamily, fontSizePt, bold, italic);
        var state = _gfx.Save();
        try
        {
            _gfx.TranslateTransform(xMm * MmToPt, baselineYMm * MmToPt);
            if (Math.Abs(scaleX - 1.0f) > 0.001f) _gfx.ScaleTransform(scaleX, 1.0);
            _gfx.DrawString(text, font, XBrushes.Black, new XPoint(0, 0), XStringFormats.BaseLineLeft);
        }
        finally { _gfx.Restore(state); }
    }

    public void DrawLineMm(float x1Mm, float y1Mm, float x2Mm, float y2Mm, float widthPt) =>
        _gfx.DrawLine(new XPen(XColors.Black, widthPt), x1Mm * MmToPt, y1Mm * MmToPt, x2Mm * MmToPt, y2Mm * MmToPt);

    public void DrawRectMm(float xMm, float yMm, float wMm, float hMm, float widthPt) =>
        _gfx.DrawRectangle(new XPen(XColors.Black, widthPt), xMm * MmToPt, yMm * MmToPt, wMm * MmToPt, hMm * MmToPt);

    public void DrawGuideRectMm(float xMm, float yMm, float wMm, float hMm) { }
}

public class DiplomaOutputService
{
    private static bool _fontResolverInitialized;

    public DiplomaOutputService() => EnsureFontResolver();

    private static void EnsureFontResolver()
    {
        if (_fontResolverInitialized) return;
        GlobalFontSettings.FontResolver = new WindowsSystemFontResolver();
        _fontResolverInitialized = true;
    }

    public List<string> GetInstalledPrinters()
    {
        var list = new List<string>();
        foreach (string p in PrinterSettings.InstalledPrinters) list.Add(p);
        return list;
    }

    public string GetDefaultPrinterName()
    {
        try { return new PrinterSettings().PrinterName ?? ""; }
        catch { return ""; }
    }

    public BitmapSource RenderFrontPreview(DiplomaRecord aluno, AppSettings cfg, int dpi = 140, bool showGuides = true) =>
        RenderPreviewCore(dpi, canvas => DiplomaLayoutPainter.DrawFront(canvas, aluno, cfg, showGuides));

    public BitmapSource RenderVersoPreview(CourseMapping curso, AppSettings cfg, int dpi = 140, bool showGuides = true) =>
        RenderPreviewCore(dpi, canvas => DiplomaLayoutPainter.DrawVerso(canvas, curso, cfg, showGuides));

    private static BitmapSource RenderPreviewCore(int dpi, Action<IDiplomaCanvas> drawAction)
    {
        int widthPx = (int)Math.Round(DiplomaLayoutPainter.PageWidthMm / 25.4 * dpi);
        int heightPx = (int)Math.Round(DiplomaLayoutPainter.PageHeightMm / 25.4 * dpi);

        using var bmp = new Bitmap(widthPx, heightPx, PixelFormat.Format32bppPArgb);
        bmp.SetResolution(dpi, dpi);

        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            drawAction(new GdiDiplomaCanvas(g));
        }

        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Position = 0;

        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    public void ExportFrontBatchPdf(IEnumerable<DiplomaRecord> alunos, AppSettings cfg, string outputPath)
    {
        EnsureFontResolver();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        using var doc = new PdfDocument();
        doc.Info.Title = $"Diplomas - {cfg.AppWindowTitle}";
        doc.Info.Creator = "Gerador de Diplomas";

        foreach (var aluno in alunos)
        {
            var page = CreateDiplomaPdfPage(doc);
            using var gfx = XGraphics.FromPdfPage(page);
            DiplomaLayoutPainter.DrawFront(new PdfDiplomaCanvas(gfx), aluno, cfg, showGuides: false);
        }

        doc.Save(outputPath);
    }

    public List<string> ExportIndividualFrontPdfs(IEnumerable<DiplomaRecord> alunos, AppSettings cfg, string baseFolder)
    {
        EnsureFontResolver();
        var generated = new List<string>();
        Directory.CreateDirectory(baseFolder);

        foreach (var aluno in alunos)
        {
            string courseDir = Path.Combine(baseFolder, BrazilianTextRules.SanitizeFileName(aluno.ChaveGrupoCurso));
            Directory.CreateDirectory(courseDir);

            string baseName = BrazilianTextRules.SanitizeFileName(string.IsNullOrWhiteSpace(aluno.Nome) ? $"Aluno_{aluno.RA}" : aluno.Nome);
            string filePath = Path.Combine(courseDir, $"{baseName}.pdf");
            int suffix = 2;
            while (File.Exists(filePath))
            {
                filePath = Path.Combine(courseDir, $"{baseName}_{suffix}.pdf");
                suffix++;
            }

            ExportFrontBatchPdf([aluno], cfg, filePath);
            generated.Add(filePath);
        }

        return generated;
    }

    public void ExportVersoPdf(CourseMapping curso, AppSettings cfg, string outputPath, int copies = 1)
    {
        EnsureFontResolver();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

        using var doc = new PdfDocument();
        doc.Info.Title = $"Verso Diploma - {curso.VersoCursoTitulo} ({curso.VersoGrauTitulo})";
        doc.Info.Creator = "Gerador de Diplomas";

        int count = Math.Max(1, copies);
        for (int i = 0; i < count; i++)
        {
            var page = CreateDiplomaPdfPage(doc);
            using var gfx = XGraphics.FromPdfPage(page);
            DiplomaLayoutPainter.DrawVerso(new PdfDiplomaCanvas(gfx), curso, cfg, showGuides: false);
        }

        doc.Save(outputPath);
    }

    private static PdfPage CreateDiplomaPdfPage(PdfDocument doc)
    {
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(DiplomaLayoutPainter.PageWidthMm);
        page.Height = XUnit.FromMillimeter(DiplomaLayoutPainter.PageHeightMm);
        return page;
    }

    public void PrintFrontBatch(IReadOnlyList<DiplomaRecord> alunos, AppSettings cfg, string printerName, string jobTitle)
    {
        if (alunos.Count == 0) return;

        using var pd = CreateConfiguredPrintDocument(printerName, jobTitle);
        int currentIndex = 0;

        pd.PrintPage += (_, e) =>
        {
            if (e.Graphics == null) return;
            PreparePrintGraphics(e);
            DiplomaLayoutPainter.DrawFront(new GdiDiplomaCanvas(e.Graphics), alunos[currentIndex], cfg, showGuides: false);
            currentIndex++;
            e.HasMorePages = currentIndex < alunos.Count;
        };

        pd.Print();
    }

    public void PrintVerso(CourseMapping curso, AppSettings cfg, string printerName, int copies)
    {
        int totalPages = Math.Max(1, copies);
        using var pd = CreateConfiguredPrintDocument(printerName, $"Verso Diploma - {curso.VersoCursoTitulo} x{totalPages}");
        int printed = 0;

        pd.PrintPage += (_, e) =>
        {
            if (e.Graphics == null) return;
            PreparePrintGraphics(e);
            DiplomaLayoutPainter.DrawVerso(new GdiDiplomaCanvas(e.Graphics), curso, cfg, showGuides: false);
            printed++;
            e.HasMorePages = printed < totalPages;
        };

        pd.Print();
    }

    private static PrintDocument CreateConfiguredPrintDocument(string printerName, string documentName)
    {
        var pd = new PrintDocument
        {
            DocumentName = documentName,
            OriginAtMargins = false,
            PrintController = new StandardPrintController()
        };

        if (!string.IsNullOrWhiteSpace(printerName))
            pd.PrinterSettings.PrinterName = printerName;

        PaperSize? matchedPaper = null;
        try
        {
            foreach (PaperSize ps in pd.PrinterSettings.PaperSizes)
            {
                bool matchNormal = Math.Abs(ps.Width - 843) <= 15 && Math.Abs(ps.Height - 1260) <= 15;
                bool matchSwapped = Math.Abs(ps.Width - 1260) <= 15 && Math.Abs(ps.Height - 843) <= 15;
                if (matchNormal || matchSwapped) { matchedPaper = ps; break; }
            }
        }
        catch { }

        pd.DefaultPageSettings.PaperSize = matchedPaper ?? new PaperSize("Diploma 32x21.4cm", 843, 1260);
        pd.DefaultPageSettings.Landscape = true;
        pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

        pd.QueryPageSettings += (_, e) =>
        {
            e.PageSettings.PaperSize = pd.DefaultPageSettings.PaperSize;
            e.PageSettings.Landscape = true;
            e.PageSettings.Margins = new Margins(0, 0, 0, 0);
        };

        return pd;
    }

    private static void PreparePrintGraphics(PrintPageEventArgs e)
    {
        if (e.Graphics == null) return;
        e.Graphics.PageUnit = GraphicsUnit.Millimeter;
        float hardXmm = e.PageSettings.HardMarginX * 0.254f;
        float hardYmm = e.PageSettings.HardMarginY * 0.254f;
        e.Graphics.TranslateTransform(-hardXmm, -hardYmm);
    }
}
