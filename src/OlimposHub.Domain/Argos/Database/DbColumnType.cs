namespace OlimposHub.Domain.Argos.Database;

/// <summary>Tipos de campo do Argos Database (salvos como texto no Mongo).</summary>
public enum DbColumnType
{
    Text,
    Number,
    Boolean,
    Date,
    Email,
}

/// <summary>Permissão de uma conexão (chave de API do banco).</summary>
public enum DbAccess
{
    ReadWrite,
    ReadOnly,
}
