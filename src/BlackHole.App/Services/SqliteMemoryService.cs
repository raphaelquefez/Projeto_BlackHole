using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using BlackHole.App.Models;
using Microsoft.Data.Sqlite;

namespace BlackHole.App.Services;

/// <summary>
/// Serviço Singleton de memória SQLite (Data/blackhole_memory.db) com duas tabelas:
/// PERFIL_USUARIO (dossiê fixo sempre injetado) e MEMORIAS (fatos do dia a dia sob demanda).
/// </summary>
public sealed partial class SqliteMemoryService : IDisposable
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "o", "e", "as", "os", "ao", "aos", "da", "de", "do", "das", "dos",
        "em", "no", "na", "nos", "nas", "um", "uma", "uns", "umas", "com", "por",
        "para", "pra", "que", "qual", "quais", "como", "onde", "quem", "quando",
        "isso", "isto", "esse", "essa", "este", "esta", "meu", "minha", "meus",
        "minhas", "seu", "sua", "seus", "suas", "voce", "voces", "sobre", "mais",
        "muito", "muita", "tem", "ter", "ser", "foi", "sao", "estao", "fale",
        "diga", "me", "se", "ou", "mas", "ja", "sim", "nao", "ola", "oi", "tudo",
        "bem", "bom", "dia", "boa", "tarde", "noite", "favor", "pode", "quero",
        "the", "and", "for", "with", "from", "that", "this", "what", "about", "you"
    };

    private static readonly char[] KeywordSeparators = [' ', ',', ';', '|', '/', '\t', '\r', '\n'];

    private readonly SemaphoreSlim _dbLock = new(1, 1);
    private readonly string _connectionString;

    public event Action? OnMemoryChanged;

    public string WorkspaceRoot { get; }
    public string DataDirectory => Path.Combine(WorkspaceRoot, "Data");
    public string DatabaseFilePath => Path.Combine(DataDirectory, "blackhole_memory.db");

    public SqliteMemoryService()
    {
        WorkspaceRoot = ResolveWorkspaceRoot();
        Directory.CreateDirectory(DataDirectory);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabaseFilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        };
        _connectionString = builder.ToString();

        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = """
            PRAGMA foreign_keys = ON;
            PRAGMA journal_mode = WAL;
            PRAGMA busy_timeout = 5000;
            """;
        pragmaCmd.ExecuteNonQuery();

        using var schemaCmd = connection.CreateCommand();
        schemaCmd.CommandText = """
            CREATE TABLE IF NOT EXISTS PERFIL_USUARIO (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                Conteudo TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS MEMORIAS (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Categoria TEXT NOT NULL,
                PalavrasChave TEXT NOT NULL,
                ResumoFato TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );
            """;
        schemaCmd.ExecuteNonQuery();

        using var seedCmd = connection.CreateCommand();
        seedCmd.CommandText = """
            INSERT OR IGNORE INTO PERFIL_USUARIO (Id, Conteudo, UpdatedAt)
            VALUES (1, @conteudo, @updatedAt);
            """;
        seedCmd.Parameters.AddWithValue("@conteudo", string.Empty);
        seedCmd.Parameters.AddWithValue("@updatedAt", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        seedCmd.ExecuteNonQuery();
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = "PRAGMA foreign_keys = ON;";
        await pragmaCmd.ExecuteNonQueryAsync(cancellationToken);

        return connection;
    }

    public async Task<UserProfileRecord> GetPerfilUsuarioAsync(CancellationToken cancellationToken = default)
    {
        await _dbLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            return await ReadPerfilInternalAsync(connection, cancellationToken);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public async Task<UserProfileRecord> SavePerfilUsuarioAsync(
        string conteudo,
        CancellationToken cancellationToken = default)
    {
        var cleanContent = conteudo ?? string.Empty;
        var updatedAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        await _dbLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO PERFIL_USUARIO (Id, Conteudo, UpdatedAt)
                VALUES (1, @conteudo, @updatedAt)
                ON CONFLICT(Id) DO UPDATE SET
                    Conteudo = excluded.Conteudo,
                    UpdatedAt = excluded.UpdatedAt;
                """;
            cmd.Parameters.AddWithValue("@conteudo", cleanContent);
            cmd.Parameters.AddWithValue("@updatedAt", updatedAt);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _dbLock.Release();
        }

        OnMemoryChanged?.Invoke();

        return new UserProfileRecord
        {
            Id = 1,
            Conteudo = cleanContent,
            UpdatedAt = updatedAt
        };
    }

    public async Task<List<MemoryEntryRecord>> GetMemoriasAsync(
        string? searchFilter = null,
        CancellationToken cancellationToken = default)
    {
        await _dbLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);

            var trimmedFilter = searchFilter?.Trim();
            if (!string.IsNullOrEmpty(trimmedFilter) &&
                trimmedFilter.StartsWith('#') &&
                int.TryParse(trimmedFilter[1..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var exactId) &&
                exactId > 0)
            {
                return await QueryMemoriasByIdInternalAsync(connection, exactId, cancellationToken);
            }

            var all = await ReadAllMemoriasInternalAsync(connection, cancellationToken);
            if (string.IsNullOrWhiteSpace(trimmedFilter))
            {
                return all;
            }

            return all.Where(m => MatchesSearchFilter(m, trimmedFilter)).ToList();
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public async Task<MemoryEntryRecord> AddMemoriaAsync(
        string categoria,
        string palavrasChave,
        string resumoFato,
        CancellationToken cancellationToken = default)
    {
        var cleanFact = resumoFato?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanFact))
        {
            throw new ArgumentException("O resumo do fato é obrigatório.", nameof(resumoFato));
        }

        var cleanCategory = string.IsNullOrWhiteSpace(categoria)
            ? "geral"
            : categoria.Trim().ToLowerInvariant();
        var cleanKeywords = (palavrasChave ?? string.Empty).Trim();
        var createdAt = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        int insertedId;

        await _dbLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO MEMORIAS (Categoria, PalavrasChave, ResumoFato, CreatedAt)
                VALUES (@categoria, @palavrasChave, @resumoFato, @createdAt);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("@categoria", cleanCategory);
            cmd.Parameters.AddWithValue("@palavrasChave", cleanKeywords);
            cmd.Parameters.AddWithValue("@resumoFato", cleanFact);
            cmd.Parameters.AddWithValue("@createdAt", createdAt);

            var idObj = await cmd.ExecuteScalarAsync(cancellationToken);
            insertedId = Convert.ToInt32(idObj ?? 0, CultureInfo.InvariantCulture);
        }
        finally
        {
            _dbLock.Release();
        }

        OnMemoryChanged?.Invoke();

        return new MemoryEntryRecord
        {
            Id = insertedId,
            Categoria = cleanCategory,
            PalavrasChave = cleanKeywords,
            ResumoFato = cleanFact,
            CreatedAt = createdAt
        };
    }

    public async Task DeleteMemoriaAsync(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
        {
            return;
        }

        await _dbLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "DELETE FROM MEMORIAS WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@id", id);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            _dbLock.Release();
        }

        OnMemoryChanged?.Invoke();
    }

    public async Task<string> BuildSystemMemoryContextAsync(
        string userPrompt,
        CancellationToken cancellationToken = default)
    {
        UserProfileRecord perfil;
        List<MemoryEntryRecord> allMemorias;

        await _dbLock.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            perfil = await ReadPerfilInternalAsync(connection, cancellationToken);
            allMemorias = await ReadAllMemoriasInternalAsync(connection, cancellationToken);
        }
        finally
        {
            _dbLock.Release();
        }

        var hasProfile = !string.IsNullOrWhiteSpace(perfil.Conteudo);
        var relevantMemories = FindRelevantMemories(allMemorias, userPrompt);

        if (!hasProfile && relevantMemories.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("[MEMÓRIA SQLITE — BLACKHOLE]");
        sb.AppendLine("Use as informações consolidadas abaixo como contexto prioritário ao responder ao usuário:");

        if (hasProfile)
        {
            sb.AppendLine();
            sb.AppendLine("[PERFIL_USUARIO — Dossiê Fixo]");
            sb.AppendLine(perfil.Conteudo.Trim());
        }

        if (relevantMemories.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("[MEMORIAS RELEVANTES]");
            foreach (var mem in relevantMemories)
            {
                sb.Append("- (#").Append(mem.Id)
                  .Append(" | ").Append(mem.Categoria)
                  .Append(") ").Append(mem.ResumoFato.Trim());

                if (!string.IsNullOrWhiteSpace(mem.PalavrasChave))
                {
                    sb.Append(" [chaves: ").Append(mem.PalavrasChave.Trim()).Append(']');
                }

                sb.AppendLine();
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static async Task<UserProfileRecord> ReadPerfilInternalAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Conteudo, UpdatedAt FROM PERFIL_USUARIO WHERE Id = 1;";

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return new UserProfileRecord
            {
                Id = reader.GetInt32(0),
                Conteudo = reader.GetString(1),
                UpdatedAt = reader.GetString(2)
            };
        }

        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        await using var insertCmd = connection.CreateCommand();
        insertCmd.CommandText = """
            INSERT OR IGNORE INTO PERFIL_USUARIO (Id, Conteudo, UpdatedAt)
            VALUES (1, @conteudo, @updatedAt);
            """;
        insertCmd.Parameters.AddWithValue("@conteudo", string.Empty);
        insertCmd.Parameters.AddWithValue("@updatedAt", now);
        await insertCmd.ExecuteNonQueryAsync(cancellationToken);

        return new UserProfileRecord
        {
            Id = 1,
            Conteudo = string.Empty,
            UpdatedAt = now
        };
    }

    private static async Task<List<MemoryEntryRecord>> QueryMemoriasByIdInternalAsync(
        SqliteConnection connection,
        int id,
        CancellationToken cancellationToken)
    {
        var results = new List<MemoryEntryRecord>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Categoria, PalavrasChave, ResumoFato, CreatedAt
            FROM MEMORIAS
            WHERE Id = @id
            ORDER BY Id DESC;
            """;
        cmd.Parameters.AddWithValue("@id", id);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(ReadMemoryRow(reader));
        }

        return results;
    }

    private static async Task<List<MemoryEntryRecord>> ReadAllMemoriasInternalAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var results = new List<MemoryEntryRecord>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Categoria, PalavrasChave, ResumoFato, CreatedAt
            FROM MEMORIAS
            ORDER BY Id DESC;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(ReadMemoryRow(reader));
        }

        return results;
    }

    private static MemoryEntryRecord ReadMemoryRow(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Categoria = reader.GetString(1),
        PalavrasChave = reader.GetString(2),
        ResumoFato = reader.GetString(3),
        CreatedAt = reader.GetString(4)
    };

    private static bool MatchesSearchFilter(MemoryEntryRecord entry, string filter)
    {
        if (int.TryParse(filter, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numericId) &&
            entry.Id == numericId)
        {
            return true;
        }

        var normalizedQuery = NormalizeForMatch(filter);
        var haystack = NormalizeForMatch($"#{entry.Id} {entry.Categoria} {entry.PalavrasChave} {entry.ResumoFato}");

        if (haystack.Contains(normalizedQuery, StringComparison.Ordinal))
        {
            return true;
        }

        var tokens = normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return tokens.Length > 1 && tokens.All(t => haystack.Contains(t, StringComparison.Ordinal));
    }

    private static List<MemoryEntryRecord> FindRelevantMemories(
        List<MemoryEntryRecord> allMemorias,
        string? userPrompt)
    {
        if (allMemorias.Count == 0 || string.IsNullOrWhiteSpace(userPrompt))
        {
            return [];
        }

        var normalizedPrompt = NormalizeForMatch(userPrompt);
        var promptTokens = ExtractMeaningfulTokens(normalizedPrompt);
        if (promptTokens.Count == 0)
        {
            return [];
        }

        var matches = new List<MemoryEntryRecord>();
        foreach (var mem in allMemorias)
        {
            if (IsMemoryRelevant(mem, normalizedPrompt, promptTokens))
            {
                matches.Add(mem);
            }
        }

        return matches;
    }

    private static bool IsMemoryRelevant(
        MemoryEntryRecord mem,
        string normalizedPrompt,
        HashSet<string> promptTokens)
    {
        var normalizedCategory = NormalizeForMatch(mem.Categoria);
        if (!string.IsNullOrEmpty(normalizedCategory) && promptTokens.Contains(normalizedCategory))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(mem.PalavrasChave))
        {
            var keywords = NormalizeForMatch(mem.PalavrasChave)
                .Split(KeywordSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var kw in keywords)
            {
                if (kw.Length < 2)
                {
                    continue;
                }

                if (promptTokens.Contains(kw) ||
                    (kw.Length >= 3 && normalizedPrompt.Contains(kw, StringComparison.Ordinal)))
                {
                    return true;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(mem.ResumoFato))
        {
            var normalizedFact = NormalizeForMatch(mem.ResumoFato);
            var factTokens = ExtractMeaningfulTokens(normalizedFact);

            foreach (var token in promptTokens)
            {
                if (token.Length >= 3 && factTokens.Contains(token))
                {
                    return true;
                }

                if (token.Length >= 4 && normalizedFact.Contains(token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static HashSet<string> ExtractMeaningfulTokens(string normalizedText)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in WordTokenRegex().Matches(normalizedText))
        {
            var token = match.Value;
            if (token.Length >= 2 && !StopWords.Contains(token))
            {
                tokens.Add(token);
            }
        }

        return tokens;
    }

    private static string NormalizeForMatch(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string ResolveWorkspaceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BlackHole.sln")) ||
                (Directory.Exists(Path.Combine(dir.FullName, "Engine")) &&
                 Directory.Exists(Path.Combine(dir.FullName, "Models"))))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        return Directory.GetCurrentDirectory();
    }

    public void Dispose()
    {
        _dbLock.Dispose();
        SqliteConnection.ClearAllPools();
    }

    [GeneratedRegex(@"[\p{L}\p{N}_#+\-]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordTokenRegex();
}
