using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GeradorDiplomas.Models;

namespace GeradorDiplomas.Services;

public class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string AppDataFolder { get; }
    public string SettingsPath => Path.Combine(AppDataFolder, "settings.json");
    public string CitiesCachePath => Path.Combine(AppDataFolder, "cidades_cache.json");

    public SettingsService()
    {
        AppDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GeradorDiplomas");
        Directory.CreateDirectory(AppDataFolder);
    }

    public AppSettings Load()
    {
        bool settingsFileExisted = File.Exists(SettingsPath);
        AppSettings settings;

        if (settingsFileExisted)
        {
            try
            {
                var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch
            {
                settings = new AppSettings();
                settingsFileExisted = false;
            }
        }
        else
        {
            settings = new AppSettings();
        }

        if (settings.Cursos == null || settings.Cursos.Count == 0)
            settings.Cursos = AppSettings.CreateDefaultCourses();

        settings.PlainToken = UnprotectSecret(settings.EncryptedApiToken);
        settings.PlainDatabaseUrl = UnprotectSecret(settings.EncryptedDatabaseUrl);

        // Carrega valores do .env (preenche campos ausentes ou na primeira inicialização)
        var env = EnvConfigLoader.LoadAll(AppDataFolder);
        ApplyEnvDefaults(settings, env, isFirstRun: !settingsFileExisted);

        return settings;
    }

    private static void ApplyEnvDefaults(AppSettings s, Dictionary<string, string> env, bool isFirstRun)
    {
        void SetIf(Func<string> getter, Action<string> setter, string envKey)
        {
            var val = EnvConfigLoader.Get(env, envKey);
            if (val == null) return;
            if (isFirstRun || string.IsNullOrWhiteSpace(getter()))
                setter(val);
        }

        SetIf(() => s.JacadBaseUrl, v => s.JacadBaseUrl = v, "JACAD_BASE_URL");
        SetIf(() => s.PlainToken, v => s.PlainToken = v, "JACAD_API_TOKEN");
        SetIf(() => s.JacadUpdateEndpointUrl, v => s.JacadUpdateEndpointUrl = v, "JACAD_UPDATE_ENDPOINT_URL");
        SetIf(() => s.PlainDatabaseUrl, v => s.PlainDatabaseUrl = v, "DATABASE_URL");

        if (isFirstRun)
        {
            SetIf(() => "", v => s.AppWindowTitle = v, "APP_WINDOW_TITLE");
            SetIf(() => "", v => s.InstituicaoLinha1 = v, "INSTITUTION_LINE1");
            SetIf(() => "", v => s.InstituicaoLinha2 = v, "INSTITUTION_LINE2");
            SetIf(() => "", v => s.DiretoriaTexto = v, "DIRECTOR_HEADER_TEXT");
            SetIf(() => "", v => s.CidadeExpedicao = v, "EXPEDITION_CITY");
            SetIf(() => "", v => s.SecretarioNome = v, "SECRETARY_NAME");
            SetIf(() => "", v => s.SecretarioCargo = v, "SECRETARY_ROLE");
            SetIf(() => "", v => s.DiretorNome = v, "DIRECTOR_NAME");
            SetIf(() => "", v => s.DiretorCargo = v, "DIRECTOR_ROLE");

            SetIf(() => "", v => s.VersoInstituicaoNome = v, "VERSO_INSTITUTION_NAME");
            SetIf(() => "", v => s.VersoMantenedora = v, "VERSO_MAINTAINER");
            SetIf(() => "", v => s.VersoCnpj = v, "VERSO_CNPJ");
            SetIf(() => "", v => s.VersoRecredenciamentoLinha1 = v, "VERSO_RECRED_LINE1");
            SetIf(() => "", v => s.VersoRecredenciamentoLinha2 = v, "VERSO_RECRED_LINE2");

            SetIf(() => "", v => s.VersoRegUniversidade = v, "VERSO_REG_UNIVERSITY");
            SetIf(() => "", v => s.VersoRegSub1 = v, "VERSO_REG_SUB1");
            SetIf(() => "", v => s.VersoRegSub2 = v, "VERSO_REG_SUB2");
            SetIf(() => "", v => s.VersoRegProReitoria = v, "VERSO_REG_PROREITORIA");
            SetIf(() => "", v => s.VersoRegResolucao = v, "VERSO_REG_RESOLUTION");
            SetIf(() => "", v => s.VersoRegCidadeData = v, "VERSO_REG_CITY_DATE");
            SetIf(() => "", v => s.VersoRegDiretoraNome = v, "VERSO_REG_DIRECTOR_NAME");
            SetIf(() => "", v => s.VersoRegDiretoraCargo = v, "VERSO_REG_DIRECTOR_ROLE");
            SetIf(() => "", v => s.VersoRegSetor = v, "VERSO_REG_SECTOR");
            SetIf(() => "", v => s.VersoRegPortaria = v, "VERSO_REG_ORDINANCE");

            SetIf(() => "", v => s.PastaHistoricoDiplomas = v, "DIPLOMAS_HISTORY_FOLDER");
            SetIf(() => "", v => s.PastaSaidaPdf = v, "DIPLOMAS_PDF_OUTPUT_FOLDER");
        }
    }

    public void Save(AppSettings settings)
    {
        settings.EncryptedApiToken = ProtectSecret(settings.PlainToken);
        settings.EncryptedDatabaseUrl = ProtectSecret(settings.PlainDatabaseUrl);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsPath, json, Encoding.UTF8);
    }

    public static string ProtectSecret(string plain)
    {
        if (string.IsNullOrWhiteSpace(plain)) return "";
        try
        {
            var bytes = Encoding.UTF8.GetBytes(plain.Trim());
            var enc = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }
        catch
        {
            return "";
        }
    }

    public static string UnprotectSecret(string encryptedBase64)
    {
        if (string.IsNullOrWhiteSpace(encryptedBase64)) return "";
        try
        {
            var enc = Convert.FromBase64String(encryptedBase64);
            var dec = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(dec);
        }
        catch
        {
            return "";
        }
    }

    public CourseMapping? FindCourseMapping(AppSettings settings, int? idCursoJacad, string? cursoNome, string? grau)
    {
        if (idCursoJacad.HasValue)
        {
            var byId = settings.Cursos.FirstOrDefault(c => c.MatchesCourseId(idCursoJacad));
            if (byId != null) return byId;
        }

        var cleanName = BrazilianTextRules.CleanCourseNameForDiploma(cursoNome);
        var normGrau = BrazilianTextRules.NormalizeGrau(grau);
        var byNameGrau = settings.Cursos.FirstOrDefault(c =>
            c.NomeDiploma.Equals(cleanName, StringComparison.OrdinalIgnoreCase) &&
            c.GrauPadrao.Equals(normGrau, StringComparison.OrdinalIgnoreCase));
        if (byNameGrau != null) return byNameGrau;

        return settings.Cursos.FirstOrDefault(c =>
            c.NomeDiploma.Equals(cleanName, StringComparison.OrdinalIgnoreCase));
    }
}
