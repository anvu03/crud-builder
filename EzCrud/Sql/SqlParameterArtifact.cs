using System.Data;

namespace EzCrud.Sql;

public sealed record SqlParameterArtifact(
    string Name,
    object? Value,
    DbType DbType,
    int? Size,
    byte? Precision,
    byte? Scale);
