using GeradorDiplomas.Models;

namespace GeradorDiplomas.Services;

public interface IDiplomaCanvas
{
    void DrawTextAtBaseline(string text, string fontFamily, float fontSizePt, bool bold, bool italic, float xMm, float baselineYMm, float scaleX = 1.0f);
    float MeasureTextWidthMm(string text, string fontFamily, float fontSizePt, bool bold, bool italic, float scaleX = 1.0f);
    void DrawLineMm(float x1Mm, float y1Mm, float x2Mm, float y2Mm, float widthPt);
    void DrawRectMm(float xMm, float yMm, float wMm, float hMm, float widthPt);
    void DrawGuideRectMm(float xMm, float yMm, float wMm, float hMm);
}

/// <summary>
/// Motor de layout vetorial unificado em milímetros exatos (320,00 × 214,00 mm — Paisagem).
/// Compartilhado entre pré-visualização GDI+, impressão nativa Windows e exportação PDF vetorial.
/// </summary>
public static class DiplomaLayoutPainter
{
    public const float PageWidthMm = 320.0f;
    public const float PageHeightMm = 214.0f;
    private const float FrontCenterXMm = 157.0f;
    private const float FrontMaxTextWidthMm = 222.0f;

    public static void DrawFront(IDiplomaCanvas canvas, DiplomaRecord aluno, AppSettings cfg, bool showGuides = false)
    {
        float ox = (float)cfg.FrenteOffsetXMm;
        float oy = (float)cfg.FrenteOffsetYMm;

        if (showGuides)
            canvas.DrawGuideRectMm(43.5f + ox, 43f + oy, 226f, 124f);

        float cx = FrontCenterXMm + ox;

        DrawCenteredAutoFit(canvas, cfg.InstituicaoLinha1, "Arial", 18f, false, false, cx, 53.40f + oy, 1.00f, FrontMaxTextWidthMm);
        DrawCenteredAutoFit(canvas, cfg.InstituicaoLinha2, "Arial", 18f, false, false, cx, 60.50f + oy, 1.00f, FrontMaxTextWidthMm);

        // Marcação opcional de 2ª VIA (Arial 8pt Negrito) posicionada no espaço livre entre o título e o brasão/logo superior direito
        if (aluno.SegundaVia)
            DrawCenteredAutoFit(canvas, "2ª VIA", "Arial", 8f, true, false, 220.5f + ox, 60.50f + oy, 1.00f, 24f);

        DrawCenteredAutoFit(canvas, cfg.DiretoriaTexto, "Arial", 14f, false, false, cx, 68.30f + oy, 0.89f, FrontMaxTextWidthMm);
        DrawCenteredAutoFit(canvas, "no uso de suas atribuições e tendo em vista a conclusão do Curso de Graduação em", "Arial", 14f, false, false, cx, 73.70f + oy, 0.89f, FrontMaxTextWidthMm);

        string linhaCursoDatas = $"{aluno.Curso} em {aluno.ConclusaoExtenso} e a colação de grau em {aluno.ColacaoExtenso},";
        DrawCenteredAutoFit(canvas, linhaCursoDatas, "Arial", 14f, false, false, cx, 79.10f + oy, 0.89f, FrontMaxTextWidthMm);

        DrawCenteredAutoFit(canvas, "confere o título de", "Arial", 14f, false, false, cx, 84.70f + oy, 0.89f, FrontMaxTextWidthMm);

        string linhaTitulo = $"{aluno.PTitulo} em {aluno.Curso}";
        DrawCenteredAutoFit(canvas, linhaTitulo, "Arial", 18f, false, false, cx, 92.50f + oy, 0.90f, FrontMaxTextWidthMm);
        DrawCenteredAutoFit(canvas, "a", "Arial", 18f, false, false, cx, 99.20f + oy, 1.00f, FrontMaxTextWidthMm);

        DrawCenteredAutoFit(canvas, aluno.Nome, "Arial", 28f, false, false, cx, 109.10f + oy, 1.00f, FrontMaxTextWidthMm);

        string pron = string.IsNullOrWhiteSpace(aluno.Pronome) ? "o" : aluno.Pronome.Trim().ToLowerInvariant();
        string portador = string.IsNullOrWhiteSpace(aluno.Portador) ? BrazilianTextRules.DerivePortador(pron) : aluno.Portador.Trim();
        string linhaQualif1 = $"brasileir{pron}, natural do estado {aluno.EstadoExtenso} e nascid{pron} no dia {aluno.NascimentoExtenso}, {portador} da";
        string linhaQualif2 = $"carteira de identidade nº {aluno.RG}, e outorga-lhe o presente diploma,";
        const string linhaQualif3 = "a fim de que possa gozar de todos os direitos e prerrogativas legais.";

        DrawCenteredAutoFit(canvas, linhaQualif1, "Arial", 14f, false, false, cx, 117.80f + oy, 0.89f, FrontMaxTextWidthMm);
        DrawCenteredAutoFit(canvas, linhaQualif2, "Arial", 14f, false, false, cx, 123.20f + oy, 0.89f, FrontMaxTextWidthMm);
        DrawCenteredAutoFit(canvas, linhaQualif3, "Arial", 14f, false, false, cx, 128.60f + oy, 0.89f, FrontMaxTextWidthMm);

        string cidade = string.IsNullOrWhiteSpace(cfg.CidadeExpedicao) ? "Cidade" : cfg.CidadeExpedicao.Trim();
        DrawCenteredAutoFit(canvas, $"{cidade}, {aluno.ExpedicaoExtenso}", "Arial", 12f, false, false, cx, 136.20f + oy, 1.00f, FrontMaxTextWidthMm);

        // Assinaturas configuráveis (alinhadas simetricamente ao eixo central da moldura e acima do ornamento inferior)
        float leftSigCenterX = 91.0f + ox;
        float sigLineY = 144.80f + oy;
        canvas.DrawLineMm(leftSigCenterX - 33.0f, sigLineY, leftSigCenterX + 33.0f, sigLineY, 0.65f);
        DrawCenteredAutoFit(canvas, cfg.SecretarioNome, "Arial", 10f, false, false, leftSigCenterX, 148.80f + oy, 1.0f, 88f);
        DrawCenteredAutoFit(canvas, cfg.SecretarioCargo, "Arial", 10f, false, false, leftSigCenterX, 152.70f + oy, 1.0f, 88f);

        float rightSigCenterX = 223.0f + ox;
        canvas.DrawLineMm(rightSigCenterX - 31.0f, sigLineY, rightSigCenterX + 31.0f, sigLineY, 0.65f);
        DrawCenteredAutoFit(canvas, cfg.DiretorNome, "Arial", 10f, false, false, rightSigCenterX, 148.80f + oy, 1.0f, 88f);
        DrawCenteredAutoFit(canvas, cfg.DiretorCargo, "Arial", 10f, false, false, rightSigCenterX, 152.70f + oy, 1.0f, 88f);

        float dipCenterX = 157.0f + ox;
        float dipLineY = 156.60f + oy;
        canvas.DrawLineMm(dipCenterX - 33.0f, dipLineY, dipCenterX + 33.0f, dipLineY, 0.65f);
        DrawCenteredAutoFit(canvas, $"Diplomad{pron}", "Arial", 10f, false, false, dipCenterX, 160.60f + oy, 1.0f, 70f);
    }

    public static void DrawVerso(IDiplomaCanvas canvas, CourseMapping curso, AppSettings cfg, bool showGuides = false)
    {
        float ox = (float)cfg.VersoOffsetXMm;
        float oy = (float)cfg.VersoOffsetYMm;

        if (showGuides)
            canvas.DrawGuideRectMm(30f + ox, 30f + oy, PageWidthMm - 60f, PageHeightMm - 60f);

        // Caixa 1: Instituição / Mantenedora
        float b1x = 44.68f + ox, b1y = 14.94f + oy, b1w = 114.56f, b1h = 32.47f;
        float b1cx = b1x + b1w / 2f;
        canvas.DrawRectMm(b1x, b1y, b1w, b1h, 0.75f);

        DrawCenteredAutoFit(canvas, cfg.VersoInstituicaoNome, "Century", 10f, true, false, b1cx, b1y + 4.9f, 1.0f, b1w - 4f);

        var mantLines = WrapTextToLines(canvas, cfg.VersoMantenedora, "Century", 10f, false, false, b1w - 6f);
        float curY = b1y + 13.35f;
        foreach (var ml in mantLines.Take(2))
        {
            DrawCenteredAutoFit(canvas, ml, "Century", 10f, false, false, b1cx, curY, 1.0f, b1w - 4f);
            curY += 4.25f;
        }
        if (mantLines.Count == 1) curY += 4.25f;

        DrawCenteredAutoFit(canvas, cfg.VersoCnpj, "Century", 10f, false, false, b1cx, curY, 1.0f, b1w - 4f);
        curY += 4.24f;
        DrawCenteredAutoFit(canvas, cfg.VersoRecredenciamentoLinha1, "Century", 10f, false, false, b1cx, curY, 1.0f, b1w - 4f);
        curY += 4.24f;
        DrawCenteredAutoFit(canvas, cfg.VersoRecredenciamentoLinha2, "Century", 10f, false, false, b1cx, curY, 1.0f, b1w - 4f);

        // Caixa 2: Curso / Grau / Portarias
        float b2x = 53.76f + ox, b2y = 49.11f + oy, b2w = 97.30f, b2h = 40.85f;
        float b2cx = b2x + b2w / 2f;
        var portariasLines = WrapTextToLines(canvas, curso.VersoPortarias ?? "", "Century", 9.5f, false, false, b2w - 5.2f);
        float minBox2H = 22.0f + portariasLines.Count * 4.05f + 2.5f;
        if (minBox2H > b2h) b2h = minBox2H;

        canvas.DrawRectMm(b2x, b2y, b2w, b2h, 0.75f);

        string tituloCurso = string.IsNullOrWhiteSpace(curso.VersoCursoTitulo) ? curso.NomeDiploma : curso.VersoCursoTitulo;
        string tituloGrau = string.IsNullOrWhiteSpace(curso.VersoGrauTitulo) ? curso.GrauPadrao : curso.VersoGrauTitulo;

        DrawCenteredAutoFit(canvas, "Curso de Graduação em", "Calibri", 10f, false, false, b2cx, b2y + 4.65f, 1.0f, b2w - 4f);
        DrawCenteredAutoFit(canvas, tituloCurso, "Calibri", 10f, false, false, b2cx, b2y + 8.95f, 1.0f, b2w - 4f);
        DrawCenteredAutoFit(canvas, tituloGrau, "Calibri", 10f, false, false, b2cx, b2y + 13.25f, 1.0f, b2w - 4f);

        DrawJustifiedLines(canvas, portariasLines, "Century", 9.5f, b2x + 2.6f, b2y + 21.55f, b2w - 5.2f, 4.05f);

        // Caixa 3: Registro Acadêmico (Instituição Registradora)
        float b3x = 50.25f + ox;
        float b3y = Math.Max(91.35f + oy, b2y + b2h + 1.5f);
        float b3w = 105.07f;
        float b3cx = b3x + b3w / 2f;
        float b3Left = b3x + 2.55f;
        float b3InnerW = b3w - 5.10f;

        DrawCenteredAutoFit(canvas, cfg.VersoRegUniversidade, "Century", 10f, false, false, b3cx, b3y + 3.5f, 1.0f, b3w);
        DrawCenteredAutoFit(canvas, cfg.VersoRegSub1, "Century", 9f, false, false, b3cx, b3y + 7.4f, 1.0f, b3w);
        DrawCenteredAutoFit(canvas, cfg.VersoRegSub2, "Century", 9f, false, false, b3cx, b3y + 11.2f, 1.0f, b3w);
        DrawCenteredAutoFit(canvas, cfg.VersoRegProReitoria, "Century", 10f, true, false, b3cx, b3y + 15.4f, 1.0f, b3w);

        float regY = b3y + 23.05f;
        float regStep = 6.38f;
        canvas.DrawTextAtBaseline("Diploma registrado sob n.º_________________________, no", "Century", 10f, false, false, b3Left, regY);
        canvas.DrawTextAtBaseline("livro n.º________, folha n.º_________, em conformidade com", "Century", 10f, false, false, b3Left, regY + regStep);

        DrawLineWithItalicToken(canvas, "o  art. 48, ", "caput", ",  da  Lei  n.º  9.394,  de  20/12/1996  e", "Century", 10f, b3Left, regY + regStep * 2);

        canvas.DrawTextAtBaseline(cfg.VersoRegResolucao, "Century", 10f, false, false, b3Left, regY + regStep * 3);

        float cidWidth = canvas.MeasureTextWidthMm(cfg.VersoRegCidadeData, "Century", 10f, false, false);
        float cidX = b3Left + Math.Max(0, b3InnerW - cidWidth - 3.0f);
        canvas.DrawTextAtBaseline(cfg.VersoRegCidadeData, "Century", 10f, false, false, cidX, regY + regStep * 4);

        float dirY = b3y + 72.97f;
        DrawCenteredAutoFit(canvas, cfg.VersoRegDiretoraNome, "Century", 10f, false, false, b3cx, dirY, 1.0f, b3w);
        DrawCenteredAutoFit(canvas, cfg.VersoRegDiretoraCargo, "Century", 10f, false, false, b3cx, dirY + 4.24f, 1.0f, b3w);
        DrawCenteredAutoFit(canvas, cfg.VersoRegSetor, "Century", 10f, false, false, b3cx, dirY + 8.48f, 1.0f, b3w);
        DrawCenteredAutoFit(canvas, cfg.VersoRegPortaria, "Century", 10f, false, false, b3cx, dirY + 12.72f, 1.0f, b3w);
    }

    private static void DrawCenteredAutoFit(IDiplomaCanvas canvas, string text, string fontFamily, float fontSizePt, bool bold, bool italic, float centerXMm, float baselineYMm, float scaleX, float maxWidthMm)
    {
        if (string.IsNullOrEmpty(text)) return;
        float effSize = fontSizePt;
        float w = canvas.MeasureTextWidthMm(text, fontFamily, effSize, bold, italic, scaleX);
        if (maxWidthMm > 0 && w > maxWidthMm)
        {
            effSize = Math.Max(7.5f, fontSizePt * (maxWidthMm / w));
            w = canvas.MeasureTextWidthMm(text, fontFamily, effSize, bold, italic, scaleX);
        }
        canvas.DrawTextAtBaseline(text, fontFamily, effSize, bold, italic, centerXMm - (w / 2f), baselineYMm, scaleX);
    }

    private static void DrawLineWithItalicToken(IDiplomaCanvas canvas, string before, string italicToken, string after, string fontFamily, float fontSizePt, float xMm, float baselineYMm)
    {
        float curX = xMm;
        canvas.DrawTextAtBaseline(before, fontFamily, fontSizePt, false, false, curX, baselineYMm);
        curX += canvas.MeasureTextWidthMm(before, fontFamily, fontSizePt, false, false);
        canvas.DrawTextAtBaseline(italicToken, fontFamily, fontSizePt, false, true, curX, baselineYMm);
        curX += canvas.MeasureTextWidthMm(italicToken, fontFamily, fontSizePt, false, true);
        canvas.DrawTextAtBaseline(after, fontFamily, fontSizePt, false, false, curX, baselineYMm);
    }

    private static List<string> WrapTextToLines(IDiplomaCanvas canvas, string text, string fontFamily, float fontSizePt, bool bold, bool italic, float maxWidthMm)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return lines;
        var words = text.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var current = "";
        foreach (var word in words)
        {
            var candidate = string.IsNullOrEmpty(current) ? word : $"{current} {word}";
            if (canvas.MeasureTextWidthMm(candidate, fontFamily, fontSizePt, bold, italic) <= maxWidthMm || string.IsNullOrEmpty(current))
                current = candidate;
            else
            {
                lines.Add(current);
                current = word;
            }
        }
        if (!string.IsNullOrEmpty(current)) lines.Add(current);
        return lines;
    }

    private static void DrawJustifiedLines(IDiplomaCanvas canvas, List<string> lines, string fontFamily, float fontSizePt, float xMm, float firstBaselineYMm, float widthMm, float lineHeightMm)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            float y = firstBaselineYMm + i * lineHeightMm;
            string line = lines[i];
            if (i == lines.Count - 1)
            {
                canvas.DrawTextAtBaseline(line, fontFamily, fontSizePt, false, false, xMm, y);
                continue;
            }

            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length <= 1)
            {
                canvas.DrawTextAtBaseline(line, fontFamily, fontSizePt, false, false, xMm, y);
                continue;
            }

            float totalW = 0f;
            var widths = new float[words.Length];
            for (int w = 0; w < words.Length; w++)
            {
                widths[w] = canvas.MeasureTextWidthMm(words[w], fontFamily, fontSizePt, false, false);
                totalW += widths[w];
            }

            float gap = Math.Max(0f, widthMm - totalW) / (words.Length - 1);
            float spaceW = canvas.MeasureTextWidthMm(" ", fontFamily, fontSizePt, false, false);
            if (gap > spaceW * 3.5f) gap = spaceW;

            float curX = xMm;
            for (int w = 0; w < words.Length; w++)
            {
                canvas.DrawTextAtBaseline(words[w], fontFamily, fontSizePt, false, false, curX, y);
                curX += widths[w] + gap;
            }
        }
    }
}
