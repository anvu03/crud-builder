using System.Linq.Expressions;

namespace EzCrud.Sql;

public interface ISqlServerCrudQueryBuilder
{
    SqlQueryArtifact BuildInsert<T>(T model, string? tableNameOverride = null);

    SqlQueryArtifact BuildUpdate<T>(T model, params Expression<Func<T, object?>>[] updateMask);

    SqlQueryArtifact BuildUpdate<T>(
        T model,
        string? tableNameOverride,
        params Expression<Func<T, object?>>[] updateMask);

    SqlQueryArtifact BuildUpdate<T>(
        T model,
        string[] updateMask,
        string? tableNameOverride = null);
}
