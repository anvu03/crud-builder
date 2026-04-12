namespace EzCrud.Sql;

public interface ISqlServerCrudQueryBuilder
{
    SqlQueryArtifact BuildInsert<T>(T model, string? tableNameOverride = null);

    SqlQueryArtifact BuildUpdate<T>(
        T model,
        string[] updateMask,
        string? tableNameOverride = null);
}
