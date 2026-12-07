using GeradorDiplomas.Models;
using Microsoft.Data.Sqlite;
using Npgsql;

namespace GeradorDiplomas.Services;

/// <summary>
/// Repositório híbrido de histórico:
/// - Quando DATABASE_URL (PostgreSQL) está configurado e acessível, opera diretamente no servidor remoto
///   e mantém cópia espelhada no SQLite local para contingência offline.
/// - Quando sem internet ou sem servidor configurado, opera transparentemente no SQLite local.
/// </summary>
public class HistoryDatabaseService
{
    public string LocalDatabasePath { get; }
    private readonly string _sqliteConnStr;
    private string? _pgConnStr;

    public bool IsRemoteConfigured => !string.IsNullOrWhiteSpace(_pgConnStr);
    public bool IsRemoteActive { get; private set; }
    public string LastRemoteError { get; private set; } = "";
    public string ActiveEngineLabel => IsRemoteActive ? "PostgreSQL Remoto" : "SQLite Local";

    public HistoryDatabaseService(SettingsService settingsService)
    {
        LocalDatabasePath = Path.Combine(settingsService.AppDataFolder, "diplomas_historico.db");
        _sqliteConnStr = $"Data Source={LocalDatabasePath}";
        EnsureSqliteSchema();
    }

    /// <summary>
    /// Converte URI (postgresql://user:pass@host:5432/db?sslmode=prefer) ou string Npgsql para NpgsqlConnectionStringBuilder.
    /// </summary>
    public static string NormalizePostgresConnectionString(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(trimmed);
            var userInfo = uri.UserInfo.Split(':', 2);
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Port = uri.Port > 0 ? uri.Port : 5432,
                Database = uri.AbsolutePath.TrimStart('/'),
                Username = userInfo.Length > 0 ? Uri.UnescapeDataString(userInfo[0]) : "",
                Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
                Timeout = 5,
                CommandTimeout = 15
            };

            // Lê query params (ex: sslmode=require)
            if (!string.IsNullOrWhiteSpace(uri.Query))
            {
                foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = pair.Split('=', 2);
                    if (kv.Length == 2 && kv[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Enum.TryParse<SslMode>(kv[1], ignoreCase: true, out var mode))
                            builder.SslMode = mode;
                    }
                }
            }
            return builder.ConnectionString;
        }

        var cb = new NpgsqlConnectionStringBuilder(trimmed);
        if (cb.Timeout == 15) cb.Timeout = 5;
        return cb.ConnectionString;
    }

    public async Task<(bool Ok, string Message)> ConfigureRemoteAsync(string? databaseUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(databaseUrl))
        {
            _pgConnStr = null;
            IsRemoteActive = false;
            LastRemoteError = "";
            return (false, "Banco remoto não configurado (usando SQLite local).");
        }

        try
        {
            _pgConnStr = NormalizePostgresConnectionString(databaseUrl);
            await EnsurePostgresSchemaAsync(ct);
            IsRemoteActive = true;
            LastRemoteError = "";
            return (true, "Conectado ao PostgreSQL remoto com sucesso!");
        }
        catch (Exception ex)
        {
            IsRemoteActive = false;
            LastRemoteError = ex.Message;
            return (false, $"PostgreSQL remoto indisponível ({ex.Message}). Operando em fallback SQLite local.");
        }
    }

    private void EnsureSqliteSchema()
    {
        using var conn = new SqliteConnection(_sqliteConnStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS diplomas_historico (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                nome TEXT NOT NULL,
                nome_normalizado TEXT NOT NULL,
                ra TEXT DEFAULT '',
                cpf TEXT DEFAULT '',
                id_aluno INTEGER NULL,
                id_perfil INTEGER NULL,
                id_curso_jacad INTEGER NULL,
                curso TEXT NOT NULL DEFAULT '',
                grau TEXT NOT NULL DEFAULT '',
                ptitulo TEXT DEFAULT '',
                pronome TEXT DEFAULT 'o',
                portador TEXT DEFAULT 'portador',
                rg TEXT DEFAULT '',
                naturalidade_cidade TEXT DEFAULT '',
                naturalidade_uf TEXT DEFAULT '',
                estado_extenso TEXT DEFAULT '',
                nascimento_extenso TEXT DEFAULT '',
                conclusao_extenso TEXT DEFAULT '',
                colacao_extenso TEXT DEFAULT '',
                expedicao_extenso TEXT DEFAULT '',
                segunda_via INTEGER NOT NULL DEFAULT 0,
                tipo_registro TEXT NOT NULL DEFAULT 'Remessa',
                remessa_protocolo TEXT NOT NULL DEFAULT '',
                origem_arquivo TEXT DEFAULT '',
                data_registro TEXT NOT NULL,
                observacoes TEXT DEFAULT '',
                campos_alterados_json TEXT DEFAULT '',
                status_jacad TEXT DEFAULT '—',
                parent_id INTEGER NULL
            );
            CREATE INDEX IF NOT EXISTS idx_hist_nome_norm ON diplomas_historico (nome_normalizado);
            CREATE INDEX IF NOT EXISTS idx_hist_remessa ON diplomas_historico (remessa_protocolo);
            CREATE INDEX IF NOT EXISTS idx_hist_tipo ON diplomas_historico (tipo_registro);
            CREATE INDEX IF NOT EXISTS idx_hist_curso ON diplomas_historico (curso);
            """;
        cmd.ExecuteNonQuery();
    }

    private async Task EnsurePostgresSchemaAsync(CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(_pgConnStr!);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS diplomas_historico (
                id BIGSERIAL PRIMARY KEY,
                nome TEXT NOT NULL,
                nome_normalizado TEXT NOT NULL,
                ra TEXT NOT NULL DEFAULT '',
                cpf TEXT NOT NULL DEFAULT '',
                id_aluno INTEGER NULL,
                id_perfil INTEGER NULL,
                id_curso_jacad INTEGER NULL,
                curso TEXT NOT NULL DEFAULT '',
                grau TEXT NOT NULL DEFAULT '',
                ptitulo TEXT NOT NULL DEFAULT '',
                pronome TEXT NOT NULL DEFAULT 'o',
                portador TEXT NOT NULL DEFAULT 'portador',
                rg TEXT NOT NULL DEFAULT '',
                naturalidade_cidade TEXT NOT NULL DEFAULT '',
                naturalidade_uf TEXT NOT NULL DEFAULT '',
                estado_extenso TEXT NOT NULL DEFAULT '',
                nascimento_extenso TEXT NOT NULL DEFAULT '',
                conclusao_extenso TEXT NOT NULL DEFAULT '',
                colacao_extenso TEXT NOT NULL DEFAULT '',
                expedicao_extenso TEXT NOT NULL DEFAULT '',
                segunda_via BOOLEAN NOT NULL DEFAULT FALSE,
                tipo_registro TEXT NOT NULL DEFAULT 'Remessa',
                remessa_protocolo TEXT NOT NULL DEFAULT '',
                origem_arquivo TEXT NOT NULL DEFAULT '',
                data_registro TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                observacoes TEXT NOT NULL DEFAULT '',
                campos_alterados_json TEXT NOT NULL DEFAULT '',
                status_jacad TEXT NOT NULL DEFAULT '—',
                parent_id BIGINT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_hist_nome_norm ON diplomas_historico (nome_normalizado);
            CREATE INDEX IF NOT EXISTS idx_hist_remessa ON diplomas_historico (remessa_protocolo);
            CREATE INDEX IF NOT EXISTS idx_hist_tipo ON diplomas_historico (tipo_registro);
            CREATE INDEX IF NOT EXISTS idx_hist_curso ON diplomas_historico (curso);
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public bool UpsertImportedEntry(HistoryEntry e)
    {
        e.NomeNormalizado = HistoryEntry.NormalizeForSearch(e.Nome);
        bool localInserted = UpsertSqlite(e);

        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                return UpsertPostgres(e);
            }
            catch (Exception ex)
            {
                IsRemoteActive = false;
                LastRemoteError = ex.Message;
            }
        }
        return localInserted;
    }

    public long InsertEntry(HistoryEntry e)
    {
        e.NomeNormalizado = HistoryEntry.NormalizeForSearch(e.Nome);
        long localId = InsertSqlite(e);

        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                return InsertPostgres(e);
            }
            catch (Exception ex)
            {
                IsRemoteActive = false;
                LastRemoteError = ex.Message;
            }
        }
        return localId;
    }

    public void UpdateJacadStatus(long id, string statusJacad, string? obsAppend = null)
    {
        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                using var conn = new NpgsqlConnection(_pgConnStr);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = string.IsNullOrWhiteSpace(obsAppend)
                    ? "UPDATE diplomas_historico SET status_jacad = @st WHERE id = @id;"
                    : "UPDATE diplomas_historico SET status_jacad = @st, observacoes = CASE WHEN trim(observacoes)='' THEN @obs ELSE observacoes || ' | ' || @obs END WHERE id = @id;";
                cmd.Parameters.AddWithValue("@st", statusJacad);
                cmd.Parameters.AddWithValue("@id", id);
                if (!string.IsNullOrWhiteSpace(obsAppend)) cmd.Parameters.AddWithValue("@obs", obsAppend);
                cmd.ExecuteNonQuery();
                return;
            }
            catch (Exception ex)
            {
                IsRemoteActive = false;
                LastRemoteError = ex.Message;
            }
        }

        using var sconn = new SqliteConnection(_sqliteConnStr);
        sconn.Open();
        using var scmd = sconn.CreateCommand();
        scmd.CommandText = string.IsNullOrWhiteSpace(obsAppend)
            ? "UPDATE diplomas_historico SET status_jacad = $st WHERE id = $id;"
            : "UPDATE diplomas_historico SET status_jacad = $st, observacoes = CASE WHEN trim(observacoes)='' THEN $obs ELSE observacoes || ' | ' || $obs END WHERE id = $id;";
        scmd.Parameters.AddWithValue("$st", statusJacad);
        scmd.Parameters.AddWithValue("$id", id);
        if (!string.IsNullOrWhiteSpace(obsAppend)) scmd.Parameters.AddWithValue("$obs", obsAppend);
        scmd.ExecuteNonQuery();
    }

    public void DeleteEntry(long id)
    {
        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                using var conn = new NpgsqlConnection(_pgConnStr);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM diplomas_historico WHERE id = @id;";
                cmd.Parameters.AddWithValue("@id", id);
                cmd.ExecuteNonQuery();
                return;
            }
            catch (Exception ex)
            {
                IsRemoteActive = false;
                LastRemoteError = ex.Message;
            }
        }

        using var sconn = new SqliteConnection(_sqliteConnStr);
        sconn.Open();
        using var scmd = sconn.CreateCommand();
        scmd.CommandText = "DELETE FROM diplomas_historico WHERE id = $id;";
        scmd.Parameters.AddWithValue("$id", id);
        scmd.ExecuteNonQuery();
    }

    public List<HistoryEntry> Query(string? search = null, string? tipo = null, string? remessa = null, string? curso = null)
    {
        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try { return QueryPostgres(search, tipo, remessa, curso); }
            catch (Exception ex) { IsRemoteActive = false; LastRemoteError = ex.Message; }
        }
        return QuerySqlite(search, tipo, remessa, curso);
    }

    public HashSet<string> GetAllIssuedNormalizedNames()
    {
        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using var conn = new NpgsqlConnection(_pgConnStr);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT DISTINCT nome_normalizado FROM diplomas_historico;";
                using var r = cmd.ExecuteReader();
                while (r.Read()) set.Add(r.GetString(0));
                return set;
            }
            catch (Exception ex) { IsRemoteActive = false; LastRemoteError = ex.Message; }
        }

        var local = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var sconn = new SqliteConnection(_sqliteConnStr);
        sconn.Open();
        using var scmd = sconn.CreateCommand();
        scmd.CommandText = "SELECT DISTINCT nome_normalizado FROM diplomas_historico;";
        using var sr = scmd.ExecuteReader();
        while (sr.Read()) local.Add(sr.GetString(0));
        return local;
    }

    public List<string> GetDistinctRemessas() => GetDistinctColumn("remessa_protocolo");
    public List<string> GetDistinctCursos() => GetDistinctColumn("curso");

    private List<string> GetDistinctColumn(string col)
    {
        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                var list = new List<string>();
                using var conn = new NpgsqlConnection(_pgConnStr);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SELECT DISTINCT {col} FROM diplomas_historico WHERE {col} <> '' ORDER BY {col};";
                using var r = cmd.ExecuteReader();
                while (r.Read()) list.Add(r.GetString(0));
                return list;
            }
            catch (Exception ex) { IsRemoteActive = false; LastRemoteError = ex.Message; }
        }

        var local = new List<string>();
        using var sconn = new SqliteConnection(_sqliteConnStr);
        sconn.Open();
        using var scmd = sconn.CreateCommand();
        scmd.CommandText = $"SELECT DISTINCT {col} FROM diplomas_historico WHERE {col} <> '' ORDER BY {col};";
        using var sr = scmd.ExecuteReader();
        while (sr.Read()) local.Add(sr.GetString(0));
        return local;
    }

    public HistoryStats GetStats()
    {
        const string sql = """
            SELECT
                COUNT(*),
                COUNT(DISTINCT nome_normalizado),
                COUNT(DISTINCT CASE WHEN tipo_registro = 'Remessa' THEN remessa_protocolo END),
                COALESCE(SUM(CASE WHEN tipo_registro = 'Diligência' THEN 1 ELSE 0 END), 0),
                COALESCE(SUM(CASE WHEN status_jacad LIKE 'Pendente%' THEN 1 ELSE 0 END), 0)
            FROM diplomas_historico;
            """;

        if (IsRemoteActive && !string.IsNullOrWhiteSpace(_pgConnStr))
        {
            try
            {
                using var conn = new NpgsqlConnection(_pgConnStr);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = sql;
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    return new HistoryStats
                    {
                        TotalRegistros = Convert.ToInt32(r.GetValue(0)),
                        AlunosUnicos = Convert.ToInt32(r.GetValue(1)),
                        TotalRemessas = Convert.ToInt32(r.GetValue(2)),
                        TotalDiligencias = Convert.ToInt32(r.GetValue(3)),
                        PendentesJacad = Convert.ToInt32(r.GetValue(4))
                    };
                }
            }
            catch (Exception ex) { IsRemoteActive = false; LastRemoteError = ex.Message; }
        }

        using var sconn = new SqliteConnection(_sqliteConnStr);
        sconn.Open();
        using var scmd = sconn.CreateCommand();
        scmd.CommandText = sql;
        using var sr = scmd.ExecuteReader();
        if (sr.Read())
        {
            return new HistoryStats
            {
                TotalRegistros = sr.IsDBNull(0) ? 0 : sr.GetInt32(0),
                AlunosUnicos = sr.IsDBNull(1) ? 0 : sr.GetInt32(1),
                TotalRemessas = sr.IsDBNull(2) ? 0 : sr.GetInt32(2),
                TotalDiligencias = sr.IsDBNull(3) ? 0 : sr.GetInt32(3),
                PendentesJacad = sr.IsDBNull(4) ? 0 : sr.GetInt32(4)
            };
        }
        return new HistoryStats();
    }

    /// <summary>
    /// Envia todos os registros do SQLite local para o servidor PostgreSQL remoto (sem duplicar).
    /// </summary>
    public async Task<(int Enviados, int JaExistiam)> SyncLocalToRemoteAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (!IsRemoteActive || string.IsNullOrWhiteSpace(_pgConnStr))
            throw new InvalidOperationException("O servidor PostgreSQL remoto não está conectado.");

        var locals = QuerySqlite();
        int enviados = 0, existentes = 0;

        await Task.Run(() =>
        {
            for (int i = 0; i < locals.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (UpsertPostgres(locals[i])) enviados++;
                else existentes++;
                if ((i + 1) % 25 == 0 || i + 1 == locals.Count)
                    progress?.Report($"Sincronizando com PostgreSQL ({i + 1}/{locals.Count})...");
            }
        }, ct);

        return (enviados, existentes);
    }

    /// <summary>
    /// Baixa todos os registros do servidor PostgreSQL remoto para o SQLite local (cache offline).
    /// </summary>
    public async Task<(int Baixados, int JaExistiam)> PullRemoteToLocalAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (!IsRemoteActive || string.IsNullOrWhiteSpace(_pgConnStr))
            throw new InvalidOperationException("O servidor PostgreSQL remoto não está conectado.");

        var remotes = QueryPostgres();
        int baixados = 0, existentes = 0;

        await Task.Run(() =>
        {
            for (int i = 0; i < remotes.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (UpsertSqlite(remotes[i])) baixados++;
                else existentes++;
                if ((i + 1) % 25 == 0 || i + 1 == remotes.Count)
                    progress?.Report($"Atualizando cache local ({i + 1}/{remotes.Count})...");
            }
        }, ct);

        return (baixados, existentes);
    }

    // ==================== IMPLEMENTAÇÃO SQLITE ====================

    private bool UpsertSqlite(HistoryEntry e)
    {
        using var conn = new SqliteConnection(_sqliteConnStr);
        conn.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT id FROM diplomas_historico
                WHERE nome_normalizado = $nn AND lower(curso) = lower($curso)
                  AND lower(grau) = lower($grau) AND lower(remessa_protocolo) = lower($rem)
                LIMIT 1;
                """;
            check.Parameters.AddWithValue("$nn", e.NomeNormalizado);
            check.Parameters.AddWithValue("$curso", e.Curso);
            check.Parameters.AddWithValue("$grau", e.Grau);
            check.Parameters.AddWithValue("$rem", e.RemessaProtocolo);
            var existing = check.ExecuteScalar();
            if (existing != null && existing != DBNull.Value)
            {
                if (!string.IsNullOrWhiteSpace(e.OrigemArquivo))
                {
                    using var upd = conn.CreateCommand();
                    upd.CommandText = "UPDATE diplomas_historico SET origem_arquivo = $orig WHERE id = $id;";
                    upd.Parameters.AddWithValue("$orig", e.OrigemArquivo);
                    upd.Parameters.AddWithValue("$id", Convert.ToInt64(existing));
                    upd.ExecuteNonQuery();
                }
                return false;
            }
        }
        InsertSqliteInternal(conn, e);
        return true;
    }

    private long InsertSqlite(HistoryEntry e)
    {
        using var conn = new SqliteConnection(_sqliteConnStr);
        conn.Open();
        return InsertSqliteInternal(conn, e);
    }

    private static long InsertSqliteInternal(SqliteConnection conn, HistoryEntry e)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO diplomas_historico (
                nome, nome_normalizado, ra, cpf, id_aluno, id_perfil, id_curso_jacad,
                curso, grau, ptitulo, pronome, portador, rg,
                naturalidade_cidade, naturalidade_uf, estado_extenso,
                nascimento_extenso, conclusao_extenso, colacao_extenso, expedicao_extenso,
                segunda_via, tipo_registro, remessa_protocolo, origem_arquivo,
                data_registro, observacoes, campos_alterados_json, status_jacad, parent_id
            ) VALUES (
                $nome, $nn, $ra, $cpf, $idAluno, $idPerfil, $idCurso,
                $curso, $grau, $ptit, $pron, $port, $rg,
                $natCid, $natUf, $est,
                $nasc, $conc, $col, $exp,
                $segVia, $tipo, $rem, $orig,
                $dt, $obs, $diff, $stJacad, $parentId
            );
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$nome", e.Nome);
        cmd.Parameters.AddWithValue("$nn", e.NomeNormalizado);
        cmd.Parameters.AddWithValue("$ra", e.RA ?? "");
        cmd.Parameters.AddWithValue("$cpf", e.CPF ?? "");
        cmd.Parameters.AddWithValue("$idAluno", (object?)e.IdAluno ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$idPerfil", (object?)e.IdPerfil ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$idCurso", (object?)e.IdCursoJacad ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$curso", e.Curso ?? "");
        cmd.Parameters.AddWithValue("$grau", e.Grau ?? "");
        cmd.Parameters.AddWithValue("$ptit", e.PTitulo ?? "");
        cmd.Parameters.AddWithValue("$pron", e.Pronome ?? "o");
        cmd.Parameters.AddWithValue("$port", e.Portador ?? "portador");
        cmd.Parameters.AddWithValue("$rg", e.RG ?? "");
        cmd.Parameters.AddWithValue("$natCid", e.NaturalidadeCidade ?? "");
        cmd.Parameters.AddWithValue("$natUf", e.NaturalidadeUF ?? "");
        cmd.Parameters.AddWithValue("$est", e.EstadoExtenso ?? "");
        cmd.Parameters.AddWithValue("$nasc", e.NascimentoExtenso ?? "");
        cmd.Parameters.AddWithValue("$conc", e.ConclusaoExtenso ?? "");
        cmd.Parameters.AddWithValue("$col", e.ColacaoExtenso ?? "");
        cmd.Parameters.AddWithValue("$exp", e.ExpedicaoExtenso ?? "");
        cmd.Parameters.AddWithValue("$segVia", e.SegundaVia ? 1 : 0);
        cmd.Parameters.AddWithValue("$tipo", e.TipoRegistro ?? "Remessa");
        cmd.Parameters.AddWithValue("$rem", e.RemessaProtocolo ?? "");
        cmd.Parameters.AddWithValue("$orig", e.OrigemArquivo ?? "");
        cmd.Parameters.AddWithValue("$dt", e.DataRegistro.ToString("O"));
        cmd.Parameters.AddWithValue("$obs", e.Observacoes ?? "");
        cmd.Parameters.AddWithValue("$diff", e.CamposAlteradosJson ?? "");
        cmd.Parameters.AddWithValue("$stJacad", e.StatusJacad ?? "—");
        cmd.Parameters.AddWithValue("$parentId", (object?)e.ParentId ?? DBNull.Value);

        var id = Convert.ToInt64(cmd.ExecuteScalar());
        e.Id = id;
        return id;
    }

    private List<HistoryEntry> QuerySqlite(string? search = null, string? tipo = null, string? remessa = null, string? curso = null)
    {
        using var conn = new SqliteConnection(_sqliteConnStr);
        conn.Open();
        var clauses = new List<string>();
        using var cmd = conn.CreateCommand();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var norm = HistoryEntry.NormalizeForSearch(search);
            clauses.Add("(nome_normalizado LIKE $q OR lower(rg) LIKE $qRaw OR lower(ra) LIKE $qRaw OR lower(cpf) LIKE $qRaw OR lower(remessa_protocolo) LIKE $qRaw)");
            cmd.Parameters.AddWithValue("$q", $"%{norm}%");
            cmd.Parameters.AddWithValue("$qRaw", $"%{search.Trim().ToLowerInvariant()}%");
        }
        if (!string.IsNullOrWhiteSpace(tipo) && !tipo.Equals("TODOS", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("lower(tipo_registro) = lower($tipo)");
            cmd.Parameters.AddWithValue("$tipo", tipo);
        }
        if (!string.IsNullOrWhiteSpace(remessa) && !remessa.Equals("TODAS", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("remessa_protocolo = $rem");
            cmd.Parameters.AddWithValue("$rem", remessa);
        }
        if (!string.IsNullOrWhiteSpace(curso) && !curso.Equals("TODOS", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("curso = $curso");
            cmd.Parameters.AddWithValue("$curso", curso);
        }

        string where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"""
            SELECT id, nome, nome_normalizado, ra, cpf, id_aluno, id_perfil, id_curso_jacad,
                   curso, grau, ptitulo, pronome, portador, rg,
                   naturalidade_cidade, naturalidade_uf, estado_extenso,
                   nascimento_extenso, conclusao_extenso, colacao_extenso, expedicao_extenso,
                   segunda_via, tipo_registro, remessa_protocolo, origem_arquivo,
                   data_registro, observacoes, campos_alterados_json, status_jacad, parent_id
            FROM diplomas_historico {where}
            ORDER BY remessa_protocolo DESC, curso ASC, nome ASC;
            """;

        var list = new List<HistoryEntry>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new HistoryEntry
            {
                Id = r.GetInt64(0),
                Nome = r.GetString(1),
                NomeNormalizado = r.GetString(2),
                RA = r.IsDBNull(3) ? "" : r.GetString(3),
                CPF = r.IsDBNull(4) ? "" : r.GetString(4),
                IdAluno = r.IsDBNull(5) ? null : r.GetInt32(5),
                IdPerfil = r.IsDBNull(6) ? null : r.GetInt32(6),
                IdCursoJacad = r.IsDBNull(7) ? null : r.GetInt32(7),
                Curso = r.IsDBNull(8) ? "" : r.GetString(8),
                Grau = r.IsDBNull(9) ? "" : r.GetString(9),
                PTitulo = r.IsDBNull(10) ? "" : r.GetString(10),
                Pronome = r.IsDBNull(11) ? "o" : r.GetString(11),
                Portador = r.IsDBNull(12) ? "portador" : r.GetString(12),
                RG = r.IsDBNull(13) ? "" : r.GetString(13),
                NaturalidadeCidade = r.IsDBNull(14) ? "" : r.GetString(14),
                NaturalidadeUF = r.IsDBNull(15) ? "" : r.GetString(15),
                EstadoExtenso = r.IsDBNull(16) ? "" : r.GetString(16),
                NascimentoExtenso = r.IsDBNull(17) ? "" : r.GetString(17),
                ConclusaoExtenso = r.IsDBNull(18) ? "" : r.GetString(18),
                ColacaoExtenso = r.IsDBNull(19) ? "" : r.GetString(19),
                ExpedicaoExtenso = r.IsDBNull(20) ? "" : r.GetString(20),
                SegundaVia = !r.IsDBNull(21) && r.GetInt32(21) == 1,
                TipoRegistro = r.IsDBNull(22) ? "" : r.GetString(22),
                RemessaProtocolo = r.IsDBNull(23) ? "" : r.GetString(23),
                OrigemArquivo = r.IsDBNull(24) ? "" : r.GetString(24),
                DataRegistro = DateTime.TryParse(r.IsDBNull(25) ? "" : r.GetString(25), out var dt) ? dt : DateTime.Now,
                Observacoes = r.IsDBNull(26) ? "" : r.GetString(26),
                CamposAlteradosJson = r.IsDBNull(27) ? "" : r.GetString(27),
                StatusJacad = r.IsDBNull(28) ? "—" : r.GetString(28),
                ParentId = r.IsDBNull(29) ? null : r.GetInt64(29)
            });
        }
        return list;
    }

    // ==================== IMPLEMENTAÇÃO POSTGRESQL REMOTO ====================

    private bool UpsertPostgres(HistoryEntry e)
    {
        using var conn = new NpgsqlConnection(_pgConnStr!);
        conn.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = """
                SELECT id FROM diplomas_historico
                WHERE nome_normalizado = @nn AND lower(curso) = lower(@curso)
                  AND lower(grau) = lower(@grau) AND lower(remessa_protocolo) = lower(@rem)
                LIMIT 1;
                """;
            check.Parameters.AddWithValue("@nn", e.NomeNormalizado);
            check.Parameters.AddWithValue("@curso", e.Curso);
            check.Parameters.AddWithValue("@grau", e.Grau);
            check.Parameters.AddWithValue("@rem", e.RemessaProtocolo);
            var existing = check.ExecuteScalar();
            if (existing != null && existing != DBNull.Value)
            {
                if (!string.IsNullOrWhiteSpace(e.OrigemArquivo))
                {
                    using var upd = conn.CreateCommand();
                    upd.CommandText = "UPDATE diplomas_historico SET origem_arquivo = @orig WHERE id = @id;";
                    upd.Parameters.AddWithValue("@orig", e.OrigemArquivo);
                    upd.Parameters.AddWithValue("@id", Convert.ToInt64(existing));
                    upd.ExecuteNonQuery();
                }
                return false;
            }
        }
        InsertPostgresInternal(conn, e);
        return true;
    }

    private long InsertPostgres(HistoryEntry e)
    {
        using var conn = new NpgsqlConnection(_pgConnStr!);
        conn.Open();
        return InsertPostgresInternal(conn, e);
    }

    private static long InsertPostgresInternal(NpgsqlConnection conn, HistoryEntry e)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO diplomas_historico (
                nome, nome_normalizado, ra, cpf, id_aluno, id_perfil, id_curso_jacad,
                curso, grau, ptitulo, pronome, portador, rg,
                naturalidade_cidade, naturalidade_uf, estado_extenso,
                nascimento_extenso, conclusao_extenso, colacao_extenso, expedicao_extenso,
                segunda_via, tipo_registro, remessa_protocolo, origem_arquivo,
                data_registro, observacoes, campos_alterados_json, status_jacad, parent_id
            ) VALUES (
                @nome, @nn, @ra, @cpf, @idAluno, @idPerfil, @idCurso,
                @curso, @grau, @ptit, @pron, @port, @rg,
                @natCid, @natUf, @est,
                @nasc, @conc, @col, @exp,
                @segVia, @tipo, @rem, @orig,
                @dt, @obs, @diff, @stJacad, @parentId
            ) RETURNING id;
            """;
        cmd.Parameters.AddWithValue("@nome", e.Nome);
        cmd.Parameters.AddWithValue("@nn", e.NomeNormalizado);
        cmd.Parameters.AddWithValue("@ra", e.RA ?? "");
        cmd.Parameters.AddWithValue("@cpf", e.CPF ?? "");
        cmd.Parameters.AddWithValue("@idAluno", (object?)e.IdAluno ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@idPerfil", (object?)e.IdPerfil ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@idCurso", (object?)e.IdCursoJacad ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@curso", e.Curso ?? "");
        cmd.Parameters.AddWithValue("@grau", e.Grau ?? "");
        cmd.Parameters.AddWithValue("@ptit", e.PTitulo ?? "");
        cmd.Parameters.AddWithValue("@pron", e.Pronome ?? "o");
        cmd.Parameters.AddWithValue("@port", e.Portador ?? "portador");
        cmd.Parameters.AddWithValue("@rg", e.RG ?? "");
        cmd.Parameters.AddWithValue("@natCid", e.NaturalidadeCidade ?? "");
        cmd.Parameters.AddWithValue("@natUf", e.NaturalidadeUF ?? "");
        cmd.Parameters.AddWithValue("@est", e.EstadoExtenso ?? "");
        cmd.Parameters.AddWithValue("@nasc", e.NascimentoExtenso ?? "");
        cmd.Parameters.AddWithValue("@conc", e.ConclusaoExtenso ?? "");
        cmd.Parameters.AddWithValue("@col", e.ColacaoExtenso ?? "");
        cmd.Parameters.AddWithValue("@exp", e.ExpedicaoExtenso ?? "");
        cmd.Parameters.AddWithValue("@segVia", e.SegundaVia);
        cmd.Parameters.AddWithValue("@tipo", e.TipoRegistro ?? "Remessa");
        cmd.Parameters.AddWithValue("@rem", e.RemessaProtocolo ?? "");
        cmd.Parameters.AddWithValue("@orig", e.OrigemArquivo ?? "");
        cmd.Parameters.AddWithValue("@dt", e.DataRegistro.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(e.DataRegistro, DateTimeKind.Local).ToUniversalTime()
            : e.DataRegistro.ToUniversalTime());
        cmd.Parameters.AddWithValue("@obs", e.Observacoes ?? "");
        cmd.Parameters.AddWithValue("@diff", e.CamposAlteradosJson ?? "");
        cmd.Parameters.AddWithValue("@stJacad", e.StatusJacad ?? "—");
        cmd.Parameters.AddWithValue("@parentId", (object?)e.ParentId ?? DBNull.Value);

        var id = Convert.ToInt64(cmd.ExecuteScalar());
        e.Id = id;
        return id;
    }

    private List<HistoryEntry> QueryPostgres(string? search = null, string? tipo = null, string? remessa = null, string? curso = null)
    {
        using var conn = new NpgsqlConnection(_pgConnStr!);
        conn.Open();
        var clauses = new List<string>();
        using var cmd = conn.CreateCommand();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var norm = HistoryEntry.NormalizeForSearch(search);
            clauses.Add("(nome_normalizado ILIKE @q OR rg ILIKE @qRaw OR ra ILIKE @qRaw OR cpf ILIKE @qRaw OR remessa_protocolo ILIKE @qRaw)");
            cmd.Parameters.AddWithValue("@q", $"%{norm}%");
            cmd.Parameters.AddWithValue("@qRaw", $"%{search.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(tipo) && !tipo.Equals("TODOS", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("lower(tipo_registro) = lower(@tipo)");
            cmd.Parameters.AddWithValue("@tipo", tipo);
        }
        if (!string.IsNullOrWhiteSpace(remessa) && !remessa.Equals("TODAS", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("remessa_protocolo = @rem");
            cmd.Parameters.AddWithValue("@rem", remessa);
        }
        if (!string.IsNullOrWhiteSpace(curso) && !curso.Equals("TODOS", StringComparison.OrdinalIgnoreCase))
        {
            clauses.Add("curso = @curso");
            cmd.Parameters.AddWithValue("@curso", curso);
        }

        string where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"""
            SELECT id, nome, nome_normalizado, ra, cpf, id_aluno, id_perfil, id_curso_jacad,
                   curso, grau, ptitulo, pronome, portador, rg,
                   naturalidade_cidade, naturalidade_uf, estado_extenso,
                   nascimento_extenso, conclusao_extenso, colacao_extenso, expedicao_extenso,
                   segunda_via, tipo_registro, remessa_protocolo, origem_arquivo,
                   data_registro, observacoes, campos_alterados_json, status_jacad, parent_id
            FROM diplomas_historico {where}
            ORDER BY remessa_protocolo DESC, curso ASC, nome ASC;
            """;

        var list = new List<HistoryEntry>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new HistoryEntry
            {
                Id = r.GetInt64(0),
                Nome = r.GetString(1),
                NomeNormalizado = r.GetString(2),
                RA = r.IsDBNull(3) ? "" : r.GetString(3),
                CPF = r.IsDBNull(4) ? "" : r.GetString(4),
                IdAluno = r.IsDBNull(5) ? null : r.GetInt32(5),
                IdPerfil = r.IsDBNull(6) ? null : r.GetInt32(6),
                IdCursoJacad = r.IsDBNull(7) ? null : r.GetInt32(7),
                Curso = r.IsDBNull(8) ? "" : r.GetString(8),
                Grau = r.IsDBNull(9) ? "" : r.GetString(9),
                PTitulo = r.IsDBNull(10) ? "" : r.GetString(10),
                Pronome = r.IsDBNull(11) ? "o" : r.GetString(11),
                Portador = r.IsDBNull(12) ? "portador" : r.GetString(12),
                RG = r.IsDBNull(13) ? "" : r.GetString(13),
                NaturalidadeCidade = r.IsDBNull(14) ? "" : r.GetString(14),
                NaturalidadeUF = r.IsDBNull(15) ? "" : r.GetString(15),
                EstadoExtenso = r.IsDBNull(16) ? "" : r.GetString(16),
                NascimentoExtenso = r.IsDBNull(17) ? "" : r.GetString(17),
                ConclusaoExtenso = r.IsDBNull(18) ? "" : r.GetString(18),
                ColacaoExtenso = r.IsDBNull(19) ? "" : r.GetString(19),
                ExpedicaoExtenso = r.IsDBNull(20) ? "" : r.GetString(20),
                SegundaVia = !r.IsDBNull(21) && r.GetBoolean(21),
                TipoRegistro = r.IsDBNull(22) ? "" : r.GetString(22),
                RemessaProtocolo = r.IsDBNull(23) ? "" : r.GetString(23),
                OrigemArquivo = r.IsDBNull(24) ? "" : r.GetString(24),
                DataRegistro = r.IsDBNull(25) ? DateTime.Now : r.GetDateTime(25).ToLocalTime(),
                Observacoes = r.IsDBNull(26) ? "" : r.GetString(26),
                CamposAlteradosJson = r.IsDBNull(27) ? "" : r.GetString(27),
                StatusJacad = r.IsDBNull(28) ? "—" : r.GetString(28),
                ParentId = r.IsDBNull(29) ? null : r.GetInt64(29)
            });
        }
        return list;
    }
}
