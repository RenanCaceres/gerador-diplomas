using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Xml;

namespace GeradorDiplomas.Services;

/// <summary>
/// Motor de impressão nativo Win32 GDI que preserva 100% do DEVMODE completo da impressora
/// (incluindo o bloco privado dmDriverExtra — Tipo de Papel, Qualidade Alta, Papel Grosso/Matte,
/// Pré-ajustes do fabricante) sem passar pelo ResetDC/CopyToHdevmode do System.Drawing.
/// </summary>
public static class NativeWindowsPrinterService
{
    private const int DM_OUT_BUFFER = 2;
    private const int DM_IN_PROMPT = 4;
    private const int DM_IN_BUFFER = 8;

    private const int DM_ORIENTATION = 0x00000001;
    private const int DM_COPIES = 0x00000100;
    private const short DMORIENT_LANDSCAPE = 2;

    private const int LOGPIXELSX = 88;
    private const int LOGPIXELSY = 90;
    private const int PHYSICALOFFSETX = 112;
    private const int PHYSICALOFFSETY = 113;

    private const int IDOK = 1;
    private const int ERROR_CANCELLED = 1223;
    private const int ERROR_PRINT_CANCELLED = 63;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DOCINFO
    {
        public int cbSize;
        public string? lpszDocName;
        public string? lpszOutput;
        public string? lpszDatatype;
        public uint fwType;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DllImport("winspool.drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int DocumentProperties(
        IntPtr hwnd, IntPtr hPrinter, string pDeviceName,
        IntPtr pDevModeOutput, IntPtr pDevModeInput, int fMode);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string? lpszOutput, IntPtr lpInitData);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int StartDoc(IntPtr hdc, ref DOCINFO lpdi);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int EndDoc(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int AbortDoc(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int StartPage(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int EndPage(IntPtr hdc);

    [DllImport("prntvpt.dll", CharSet = CharSet.Unicode)]
    private static extern int PTOpenProvider(string pszPrinterName, int dwVersion, out IntPtr phProvider);

    [DllImport("prntvpt.dll")]
    private static extern int PTCloseProvider(IntPtr hProvider);

    [DllImport("prntvpt.dll")]
    private static extern int PTConvertDevModeToPrintTicket(
        IntPtr hProvider, int cbDevmode, IntPtr pDevmode, int scope, IStream pPrintTicket);

    [DllImport("ole32.dll")]
    private static extern int CreateStreamOnHGlobal(IntPtr hGlobal, bool fDeleteOnRelease, out IStream ppstm);

    [DllImport("ole32.dll")]
    private static extern int GetHGlobalFromStream(IStream pstm, out IntPtr phglobal);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalSize(IntPtr hMem);

    /// <summary>
    /// Abre a janela nativa de Preferências de Impressão do driver da impressora no Windows
    /// (ex.: Epson, HP, Canon) e devolve o DEVMODE binário completo caso o usuário clique em OK.
    /// </summary>
    public static byte[]? ShowPrinterPreferencesDialog(IntPtr ownerHwnd, string printerName, byte[]? currentOverride = null)
    {
        if (string.IsNullOrWhiteSpace(printerName))
            throw new InvalidOperationException("Selecione uma impressora válida.");

        if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Não foi possível abrir a impressora '{printerName}'.");

        try
        {
            int dmSize = DocumentProperties(ownerHwnd, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (dmSize <= 0)
                throw new InvalidOperationException($"Não foi possível consultar as propriedades do driver '{printerName}'.");

            IntPtr pIn = Marshal.AllocHGlobal(dmSize);
            IntPtr pOut = Marshal.AllocHGlobal(dmSize);
            try
            {
                if (currentOverride != null && currentOverride.Length == dmSize)
                {
                    Marshal.Copy(currentOverride, 0, pIn, dmSize);
                }
                else
                {
                    int rcRead = DocumentProperties(ownerHwnd, hPrinter, printerName, pIn, IntPtr.Zero, DM_OUT_BUFFER);
                    if (rcRead < 0)
                        throw new InvalidOperationException($"Falha ao ler as preferências atuais de '{printerName}'.");
                }

                int rc = DocumentProperties(ownerHwnd, hPrinter, printerName, pOut, pIn, DM_IN_PROMPT | DM_IN_BUFFER | DM_OUT_BUFFER);
                if (rc != IDOK)
                    return null;

                var result = new byte[dmSize];
                Marshal.Copy(pOut, result, 0, dmSize);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(pIn);
                Marshal.FreeHGlobal(pOut);
            }
        }
        finally
        {
            ClosePrinter(hPrinter);
        }
    }

    /// <summary>
    /// Lê um resumo legível em português das preferências ativas (Tipo de Papel, Qualidade, Tamanho e Cor)
    /// diretamente do DEVMODE real do driver (incluindo o bloco privado dmDriverExtra via PrintTicket).
    /// </summary>
    public static string DescribeActivePreferences(string printerName, byte[]? sessionOverride = null)
    {
        if (string.IsNullOrWhiteSpace(printerName))
            return "Nenhuma impressora selecionada";

        try
        {
            if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero))
                return "Preferências do Windows";

            try
            {
                int dmSize = DocumentProperties(IntPtr.Zero, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
                if (dmSize <= 0)
                    return "Preferências do Windows";

                IntPtr pDm = Marshal.AllocHGlobal(dmSize);
                try
                {
                    if (sessionOverride != null && sessionOverride.Length == dmSize)
                    {
                        Marshal.Copy(sessionOverride, 0, pDm, dmSize);
                    }
                    else
                    {
                        if (DocumentProperties(IntPtr.Zero, hPrinter, printerName, pDm, IntPtr.Zero, DM_OUT_BUFFER) < 0)
                            return "Preferências do Windows";
                    }

                    string origem = (sessionOverride != null && sessionOverride.Length == dmSize)
                        ? "Sessão atual"
                        : "Windows";

                    string? ticketSummary = TryDescribeViaPrintTicket(printerName, pDm, dmSize);
                    if (!string.IsNullOrWhiteSpace(ticketSummary))
                        return $"[{origem}] {ticketSummary}";

                    // Fallback básico lendo campos públicos do DEVMODE
                    short paper = Marshal.ReadInt16(pDm, 78);
                    short qual = Marshal.ReadInt16(pDm, 96);
                    string paperLabel = paper == 9 ? "A4" : paper == 1 ? "Carta" : paper == 5 ? "Ofício" : $"Papel #{paper}";
                    string qualLabel = qual > 0 ? $"{qual} DPI" : qual == -4 ? "Alta" : qual == -3 ? "Média" : qual == -2 ? "Baixa" : qual == -1 ? "Rascunho" : "Padrão";
                    return $"[{origem}] Tamanho: {paperLabel} • Qualidade: {qualLabel}";
                }
                finally
                {
                    Marshal.FreeHGlobal(pDm);
                }
            }
            finally
            {
                ClosePrinter(hPrinter);
            }
        }
        catch
        {
            return "Preferências do Windows";
        }
    }

    private static string? TryDescribeViaPrintTicket(string printerName, IntPtr pDm, int dmSize)
    {
        IntPtr hProv = IntPtr.Zero;
        try
        {
            if (PTOpenProvider(printerName, 1, out hProv) != 0 || hProv == IntPtr.Zero)
                return null;

            if (CreateStreamOnHGlobal(IntPtr.Zero, true, out var stm) != 0)
                return null;

            if (PTConvertDevModeToPrintTicket(hProv, dmSize, pDm, 2 /*kPTJobScope*/, stm) != 0)
                return null;

            if (GetHGlobalFromStream(stm, out IntPtr hg) != 0 || hg == IntPtr.Zero)
                return null;

            int len = (int)GlobalSize(hg);
            if (len <= 0) return null;

            IntPtr ptr = GlobalLock(hg);
            byte[] data;
            try
            {
                data = new byte[len];
                Marshal.Copy(ptr, data, 0, len);
            }
            finally
            {
                GlobalUnlock(hg);
            }

            string xml = Encoding.UTF8.GetString(data).Trim('\0', '\uFEFF');
            var doc = new XmlDocument();
            doc.LoadXml(xml);
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("psf", "http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework");

            string? GetOpt(string feature) =>
                doc.SelectSingleNode($"//psf:Feature[@name='{feature}']/psf:Option", ns)?.Attributes?["name"]?.Value;

            var parts = new List<string>();
            string? media = TranslateMediaType(GetOpt("psk:PageMediaType"));
            if (!string.IsNullOrEmpty(media)) parts.Add($"Papel: {media}");

            string? quality = TranslateQuality(GetOpt("psk:PageOutputQuality"), GetOpt("psk:PageResolution"));
            if (!string.IsNullOrEmpty(quality)) parts.Add($"Qualidade: {quality}");

            string? size = TranslateMediaSize(GetOpt("psk:PageMediaSize"));
            if (!string.IsNullOrEmpty(size)) parts.Add($"Tamanho: {size}");

            string? color = TranslateColor(GetOpt("psk:PageOutputColor"));
            if (!string.IsNullOrEmpty(color)) parts.Add(color);

            return parts.Count > 0 ? string.Join("  •  ", parts) : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hProv != IntPtr.Zero)
                PTCloseProvider(hProv);
        }
    }

    private static string? TranslateMediaType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string name = StripNs(raw);
        return name switch
        {
            "Plain" => "Comum",
            "PhotographicMatte" => "Matte / Fosco (Grosso)",
            "PhotographicHighGloss" => "Fotográfico Alto Brilho",
            "PhotographicSemiGloss" => "Fotográfico Semibrilho",
            "PhotographicGlossy" or "EpsonPhotoPaperGlossy" => "Fotográfico Brilhante",
            "HighResolution" => "Alta Resolução / Especial",
            "EnvelopePlain" => "Envelope",
            "CardStock" or "CardStockHeavy" => "Cartão / Papel Grosso",
            "Bond" => "Timbrado / Bond",
            "Heavy" or "Thick" => "Papel Grosso",
            _ => name
        };
    }

    private static string? TranslateQuality(string? qualityRaw, string? resRaw)
    {
        string q = StripNs(qualityRaw);
        string r = StripNs(resRaw);
        if (!string.IsNullOrEmpty(q))
        {
            return q switch
            {
                "HighQuality" or "High" or "Photographic" => "Alta",
                "Standard" or "Normal" or "NormalVivid" or "StandardVivid" => "Padrão",
                "Draft" or "DraftVivid" or "Fast" => "Rascunho",
                "AdvancedSetting" => string.IsNullOrEmpty(r) ? "Personalizada" : $"Personalizada ({r})",
                _ => q
            };
        }
        if (!string.IsNullOrEmpty(r))
        {
            return r switch
            {
                "FineDetail" or "Quality" => "Alta",
                "NormalDetail" or "NormalVividDetail" => "Padrão",
                "FastEconomy" or "DraftVivid2nd" => "Rascunho",
                _ => r
            };
        }
        return null;
    }

    private static string? TranslateMediaSize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string name = StripNs(raw);
        return name switch
        {
            "ISOA4" => "A4",
            "NorthAmericaLetter" => "Carta",
            "NorthAmericaLegal" => "Ofício",
            "ISOA3" => "A3",
            "CustomMediaSize" => "Personalizado",
            _ => name
        };
    }

    private static string? TranslateColor(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string name = StripNs(raw);
        return name switch
        {
            "Color" => "Cor",
            "Monochrome" or "Grayscale" => "Preto / Tons de Cinza",
            _ => null
        };
    }

    private static string StripNs(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        int idx = raw.IndexOf(':');
        return idx >= 0 ? raw[(idx + 1)..] : raw;
    }

    /// <summary>
    /// Executa a impressão diretamente via Win32 CreateDC + StartDoc + StartPage usando o DEVMODE
    /// completo da impressora (preservando 100% do dmDriverExtra: qualidade, tipo de papel, tamanho).
    /// Retorna false se o usuário cancelar (ex.: diálogo de salvar do Microsoft Print to PDF).
    /// </summary>
    public static bool PrintPagesNative(
        string printerName,
        string documentName,
        int pageCount,
        byte[]? sessionOverride,
        Action<Graphics, int> drawPage)
    {
        if (pageCount <= 0) return true;
        if (string.IsNullOrWhiteSpace(printerName))
            throw new InvalidOperationException("Selecione uma impressora.");

        if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Não foi possível abrir a impressora '{printerName}'.");

        try
        {
            int dmSize = DocumentProperties(IntPtr.Zero, hPrinter, printerName, IntPtr.Zero, IntPtr.Zero, 0);
            if (dmSize <= 0)
                throw new InvalidOperationException($"Falha ao obter o tamanho do DEVMODE de '{printerName}'.");

            IntPtr pBase = Marshal.AllocHGlobal(dmSize);
            IntPtr pFinal = Marshal.AllocHGlobal(dmSize);
            try
            {
                if (sessionOverride != null && sessionOverride.Length == dmSize)
                {
                    Marshal.Copy(sessionOverride, 0, pBase, dmSize);
                }
                else
                {
                    // Lê SEMPRE as preferências atuais do usuário no Windows (incluindo dmDriverExtra)
                    int rcRead = DocumentProperties(IntPtr.Zero, hPrinter, printerName, pBase, IntPtr.Zero, DM_OUT_BUFFER);
                    if (rcRead < 0)
                        throw new InvalidOperationException($"Não foi possível ler as preferências de impressão de '{printerName}'.");
                }

                // Altera SOMENTE orientação para Paisagem e Cópias=1 (o loop abaixo controla a contagem exata de páginas).
                // NÃO toca em dmPaperSize, dmPaperWidth, dmPaperLength, dmPrintQuality, dmMediaType nem dmDriverExtra!
                int dmFields = Marshal.ReadInt32(pBase, 72);
                Marshal.WriteInt16(pBase, 76, DMORIENT_LANDSCAPE);
                Marshal.WriteInt16(pBase, 86, 1);
                Marshal.WriteInt32(pBase, 72, dmFields | DM_ORIENTATION | DM_COPIES);

                int rcVal = DocumentProperties(IntPtr.Zero, hPrinter, printerName, pFinal, pBase, DM_IN_BUFFER | DM_OUT_BUFFER);
                IntPtr pActiveDm = rcVal >= 0 ? pFinal : pBase;

                // Cria o DC já configurado com o DEVMODE final antes de StartDoc (ZERO ResetDC!)
                IntPtr hdc = CreateDC("WINSPOOL", printerName, null, pActiveDm);
                if (hdc == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Não foi possível criar contexto de impressão para '{printerName}'.");

                bool docStarted = false;
                try
                {
                    var di = new DOCINFO
                    {
                        cbSize = Marshal.SizeOf<DOCINFO>(),
                        lpszDocName = documentName,
                        lpszOutput = null,
                        lpszDatatype = null,
                        fwType = 0
                    };

                    int jobId = StartDoc(hdc, ref di);
                    if (jobId <= 0)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err == ERROR_CANCELLED || err == ERROR_PRINT_CANCELLED)
                            return false;
                        throw new Win32Exception(err, $"Falha ao iniciar trabalho de impressão em '{printerName}'.");
                    }
                    docStarted = true;

                    int dpiX = Math.Max(72, GetDeviceCaps(hdc, LOGPIXELSX));
                    int dpiY = Math.Max(72, GetDeviceCaps(hdc, LOGPIXELSY));
                    float hardXmm = GetDeviceCaps(hdc, PHYSICALOFFSETX) * 25.4f / dpiX;
                    float hardYmm = GetDeviceCaps(hdc, PHYSICALOFFSETY) * 25.4f / dpiY;

                    for (int i = 0; i < pageCount; i++)
                    {
                        if (StartPage(hdc) <= 0)
                            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao iniciar página {i + 1} na impressora '{printerName}'.");

                        using (var g = Graphics.FromHdc(hdc))
                        {
                            g.PageUnit = GraphicsUnit.Millimeter;
                            g.TranslateTransform(-hardXmm, -hardYmm);
                            drawPage(g, i);
                        }

                        if (EndPage(hdc) <= 0)
                            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao finalizar página {i + 1} na impressora '{printerName}'.");
                    }

                    EndDoc(hdc);
                    docStarted = false;
                    return true;
                }
                catch
                {
                    if (docStarted)
                        try { AbortDoc(hdc); } catch { }
                    throw;
                }
                finally
                {
                    DeleteDC(hdc);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pBase);
                Marshal.FreeHGlobal(pFinal);
            }
        }
        finally
        {
            ClosePrinter(hPrinter);
        }
    }
}
