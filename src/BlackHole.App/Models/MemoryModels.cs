namespace BlackHole.App.Models;

/// <summary>
/// Registro único da tabela SQLite PERFIL_USUARIO (Dossiê fixo do usuário).
/// </summary>
public sealed class UserProfileRecord
{
    public int Id { get; set; } = 1;
    public string Conteudo { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}

/// <summary>
/// Registro da tabela SQLite MEMORIAS (Memórias do dia a dia).
/// </summary>
public sealed class MemoryEntryRecord
{
    public static readonly string[] DefaultCategories =
    [
        "geral",
        "pessoal",
        "hardware",
        "projeto",
        "estudo",
        "preferencia"
    ];

    public int Id { get; set; }
    public string Categoria { get; set; } = "geral";
    public string PalavrasChave { get; set; } = string.Empty;
    public string ResumoFato { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}
