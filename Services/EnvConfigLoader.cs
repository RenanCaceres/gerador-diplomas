using System.Text;

namespace GeradorDiplomas.Services;

/// <summary>
/// Carregador leve de arquivos .env (sem dependências externas).
/// Procura automaticamente em: pasta do executável, pasta de trabalho atual e %LOCALAPPDATA%\GeradorDiplomas\.env.
/// </summary>
public static class EnvConfigLoader
{
    public static Dictionary<string, string> LoadAll(string appDataFolder)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var candidatePaths = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), ".env"),
            Path.Combine(AppContext.BaseDirectory, ".env"),
            Path.Combine(appDataFolder, ".env")
        };

        foreach (var path in candidatePaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(path)) continue;
            try
            {
                foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    var key = line[..eq].Trim();
                    var val = line[(eq + 1)..].Trim();

                    if (val.Length >= 2 &&
                        ((val.StartsWith('"') && val.EndsWith('"')) ||
                         (val.StartsWith('\'') && val.EndsWith('\''))))
                    {
                        val = val[1..^1];
                    }

                    result[key] = val;
                }
            }
            catch
            {
                // Ignora arquivo .env inacessível
            }
        }

        // Variáveis de ambiente reais do sistema operacional têm prioridade se definidas
        foreach (var key in KnownKeys)
        {
            var envVal = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(envVal))
                result[key] = envVal.Trim();
        }

        return result;
    }

    public static string? Get(Dictionary<string, string> env, string key) =>
        env.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val.Trim() : null;

    private static readonly string[] KnownKeys =
    [
        "JACAD_BASE_URL",
        "JACAD_API_TOKEN",
        "JACAD_UPDATE_ENDPOINT_URL",
        "DATABASE_URL",
        "APP_WINDOW_TITLE",
        "INSTITUTION_LINE1",
        "INSTITUTION_LINE2",
        "DIRECTOR_HEADER_TEXT",
        "EXPEDITION_CITY",
        "SECRETARY_NAME",
        "SECRETARY_ROLE",
        "DIRECTOR_NAME",
        "DIRECTOR_ROLE",
        "VERSO_INSTITUTION_NAME",
        "VERSO_MAINTAINER",
        "VERSO_CNPJ",
        "VERSO_RECRED_LINE1",
        "VERSO_RECRED_LINE2",
        "VERSO_REG_UNIVERSITY",
        "VERSO_REG_SUB1",
        "VERSO_REG_SUB2",
        "VERSO_REG_PROREITORIA",
        "VERSO_REG_RESOLUTION",
        "VERSO_REG_CITY_DATE",
        "VERSO_REG_DIRECTOR_NAME",
        "VERSO_REG_DIRECTOR_ROLE",
        "VERSO_REG_SECTOR",
        "VERSO_REG_ORDINANCE",
        "DIPLOMAS_HISTORY_FOLDER",
        "DIPLOMAS_PDF_OUTPUT_FOLDER"
    ];
}
