namespace EzCrud.Sql;

public sealed record SqlQueryArtifact(string Query, IReadOnlyList<SqlParameterArtifact> Parameters);
