using System.Globalization;
using System.Text;

namespace GeradorDiplomas.Services;

public static class BrazilianTextRules
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private static readonly HashSet<string> LowercasePrepositions = new(StringComparer.OrdinalIgnoreCase)
    {
        "da", "de", "di", "do", "du", "dos", "das", "e", "em", "na", "no", "nas", "nos", "del", "della"
    };

    public static readonly Dictionary<string, (string Nome, string Tratamento)> EstadosBrasil =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["AC"] = ("Acre", "do"),
            ["AL"] = ("Alagoas", "de"),
            ["AP"] = ("Amapá", "do"),
            ["AM"] = ("Amazonas", "do"),
            ["BA"] = ("Bahia", "da"),
            ["CE"] = ("Ceará", "do"),
            ["DF"] = ("Distrito Federal", "do"),
            ["ES"] = ("Espírito Santo", "do"),
            ["GO"] = ("Goiás", "de"),
            ["MA"] = ("Maranhão", "do"),
            ["MT"] = ("Mato Grosso", "de"),
            ["MS"] = ("Mato Grosso do Sul", "de"),
            ["MG"] = ("Minas Gerais", "de"),
            ["PA"] = ("Pará", "do"),
            ["PB"] = ("Paraíba", "da"),
            ["PR"] = ("Paraná", "do"),
            ["PE"] = ("Pernambuco", "de"),
            ["PI"] = ("Piauí", "do"),
            ["RJ"] = ("Rio de Janeiro", "do"),
            ["RN"] = ("Rio Grande do Norte", "do"),
            ["RS"] = ("Rio Grande do Sul", "do"),
            ["RO"] = ("Rondônia", "de"),
            ["RR"] = ("Roraima", "de"),
            ["SC"] = ("Santa Catarina", "de"),
            ["SP"] = ("São Paulo", "de"),
            ["SE"] = ("Sergipe", "de"),
            ["TO"] = ("Tocantins", "do")
        };

    public static string ToTitleCasePtBr(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var trimmed = string.Join(" ", raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var words = trimmed.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            var lower = words[i].ToLower(PtBr);
            if (i > 0 && LowercasePrepositions.Contains(lower))
                words[i] = lower;
            else if (lower.Length > 0)
                words[i] = CapitalizeToken(lower);
        }
        return string.Join(" ", words);
    }

    private static string CapitalizeToken(string lower)
    {
        var sb = new StringBuilder(lower.Length);
        bool capNext = true;
        foreach (char c in lower)
        {
            if (capNext && char.IsLetter(c))
            {
                sb.Append(char.ToUpper(c, PtBr));
                capNext = false;
            }
            else
            {
                sb.Append(c);
                capNext = c == '-' || c == '\'';
            }
        }
        return sb.ToString();
    }

    public static string FormatLongDatePtBr(DateTime? dt)
    {
        if (!dt.HasValue) return string.Empty;
        string month = dt.Value.ToString("MMMM", PtBr).ToLower(PtBr);
        return $"{dt.Value:dd} de {month} de {dt.Value:yyyy}";
    }

    public static DateTime? ParseJacadDate(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return null;
        if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
            return dto.Date;
        if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.Date;
        if (DateTime.TryParse(iso, PtBr, DateTimeStyles.None, out var dtBr))
            return dtBr.Date;
        return null;
    }

    public static string EstadoPorExtenso(string? uf, string? jacadTratamento = null, string? jacadNome = null)
    {
        if (!string.IsNullOrWhiteSpace(jacadTratamento) && !string.IsNullOrWhiteSpace(jacadNome))
            return $"{jacadTratamento.Trim().ToLower(PtBr)} {jacadNome.Trim()}";

        if (!string.IsNullOrWhiteSpace(uf))
        {
            var key = uf.Trim().ToUpperInvariant();
            if (EstadosBrasil.TryGetValue(key, out var info))
                return $"{info.Tratamento} {info.Nome}";
        }
        return string.Empty;
    }

    public static string NormalizeGrau(string? rawGrau)
    {
        if (string.IsNullOrWhiteSpace(rawGrau)) return "Bacharelado";
        var u = rawGrau.Trim().ToUpperInvariant();
        if (u.Contains("SEGUNDA") && u.Contains("LICENC")) return "Segunda Licenciatura";
        if (u.Contains("LICENC")) return "Licenciatura";
        if (u.Contains("TECNOL")) return "Tecnólogo";
        if (u.Contains("BACHAR")) return "Bacharelado";
        return ToTitleCasePtBr(rawGrau);
    }

    public static string DerivePronome(string? sexo)
    {
        if (string.IsNullOrWhiteSpace(sexo)) return "o";
        var s = sexo.Trim().ToUpperInvariant();
        return (s.StartsWith("F") || s == "A") ? "a" : "o";
    }

    public static string DerivePortador(string pronome) =>
        pronome.Trim().Equals("a", StringComparison.OrdinalIgnoreCase) ? "portadora" : "portador";

    public static string DerivePTitulo(string grau, string pronome, string? jacadMasc = null, string? jacadFem = null)
    {
        bool fem = pronome.Trim().Equals("a", StringComparison.OrdinalIgnoreCase);

        if (fem && !string.IsNullOrWhiteSpace(jacadFem)) return jacadFem.Trim();
        if (!fem && !string.IsNullOrWhiteSpace(jacadMasc)) return jacadMasc.Trim();

        var g = NormalizeGrau(grau);
        return g switch
        {
            "Licenciatura" or "Segunda Licenciatura" => fem ? "Licenciada" : "Licenciado",
            "Tecnólogo" => fem ? "Tecnóloga" : "Tecnólogo",
            _ => fem ? "Bacharela" : "Bacharel"
        };
    }

    public static string CleanCourseNameForDiploma(string? rawCourse)
    {
        if (string.IsNullOrWhiteSpace(rawCourse)) return string.Empty;
        var clean = rawCourse.Trim();
        int dashIdx = clean.IndexOf(" - ", StringComparison.Ordinal);
        if (dashIdx > 0) clean = clean[..dashIdx].Trim();
        clean = clean.Replace("Fisica", "Física", StringComparison.OrdinalIgnoreCase);
        clean = clean.Replace("Biologicas", "Biológicas", StringComparison.OrdinalIgnoreCase);
        return clean;
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name.Trim())
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        var res = string.Join(" ", sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return res.Length > 100 ? res[..100] : res;
    }
}
