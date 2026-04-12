using Dapper;

namespace EzCrud.Sql;

public sealed record SqlQueryArtifact(string Query, DynamicParameters Parameters);
