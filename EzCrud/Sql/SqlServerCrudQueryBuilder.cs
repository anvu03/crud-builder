using System.Data;
using System.Linq.Expressions;
using System.Reflection;

namespace EzCrud.Sql;

public sealed class SqlServerCrudQueryBuilder : ISqlServerCrudQueryBuilder
{
    private readonly SqlServerModelMetadataProvider _metadataProvider = new();

    public SqlQueryArtifact BuildInsert<T>(T model, string? tableNameOverride = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        var metadata = _metadataProvider.GetMetadata(model.GetType());
        var tableName = ResolveTableName(metadata, tableNameOverride);

        var insertProperties = metadata.Properties
            .Where(p => p.IsMapped && !p.IsDatabaseGenerated)
            .ToList();

        if (insertProperties.Count == 0)
        {
            throw new InvalidOperationException(
                $"Model '{metadata.ModelType.Name}' has no writable mapped properties for INSERT.");
        }

        var parameters = insertProperties
            .Select(property => CreateParameter(property, model))
            .ToList();

        var columnSql = string.Join(", ", insertProperties.Select(p => QuoteIdentifier(p.ColumnName)));
        var valueSql = string.Join(", ", insertProperties.Select(p => $"@{p.PropertyName}"));
        var query = $"INSERT INTO {tableName} ({columnSql}) VALUES ({valueSql});";

        return new SqlQueryArtifact(query, parameters.AsReadOnly());
    }

    public SqlQueryArtifact BuildUpdate<T>(
        T model,
        params Expression<Func<T, object?>>[] updateMask)
    {
        return BuildUpdate(model, tableNameOverride: null, updateMask);
    }

    public SqlQueryArtifact BuildUpdate<T>(
        T model,
        string? tableNameOverride,
        params Expression<Func<T, object?>>[] updateMask)
    {
        ArgumentNullException.ThrowIfNull(updateMask);

        var propertyNames = updateMask.Select(GetPropertyName).ToArray();
        return BuildUpdate(model, propertyNames, tableNameOverride);
    }

    public SqlQueryArtifact BuildUpdate<T>(
        T model,
        string[] updateMask,
        string? tableNameOverride = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(updateMask);

        var metadata = _metadataProvider.GetMetadata(model.GetType());
        var tableName = ResolveTableName(metadata, tableNameOverride);
        var selection = SqlServerUpdatePropertySelector.Select(metadata, updateMask);
        var selectedProperties = selection.UpdateProperties;
        var keyProperties = selection.KeyProperties;

        var parameters = selectedProperties
            .Select(property => CreateParameter(property, model))
            .Concat(keyProperties.Select(keyProperty => CreateParameter(keyProperty, model)))
            .ToList();

        var setSql = string.Join(
            ", ",
            selectedProperties.Select(p => $"{QuoteIdentifier(p.ColumnName)} = @{p.PropertyName}"));
        var whereSql = string.Join(
            " AND ",
            keyProperties.Select(p => $"{QuoteIdentifier(p.ColumnName)} = @{p.PropertyName}"));
        var query = $"UPDATE {tableName} SET {setSql} WHERE {whereSql};";

        return new SqlQueryArtifact(query, parameters.AsReadOnly());
    }

    private static string GetPropertyName<T>(Expression<Func<T, object?>> expression)
    {
        if (expression is null)
        {
            throw new InvalidOperationException("Update mask cannot contain null property expressions.");
        }

        var body = expression.Body;
        if (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unaryExpression)
        {
            body = unaryExpression.Operand;
        }

        if (body is MethodCallExpression)
        {
            throw new InvalidOperationException(
                $"Update mask expression '{expression}' must be direct property access.");
        }

        if (body is not MemberExpression memberExpression)
        {
            throw new InvalidOperationException(
                $"Update mask expression '{expression}' must be direct property access.");
        }

        if (memberExpression.Member is not PropertyInfo propertyInfo)
        {
            throw new InvalidOperationException(
                $"Update mask expression '{expression}' must reference property, not field.");
        }

        if (propertyInfo.GetMethod?.IsStatic == true)
        {
            throw new InvalidOperationException(
                $"Update mask expression '{expression}' cannot reference static property '{propertyInfo.Name}'.");
        }

        if (propertyInfo.GetIndexParameters().Length > 0)
        {
            throw new InvalidOperationException(
                $"Update mask expression '{expression}' cannot reference indexer property '{propertyInfo.Name}'.");
        }

        if (memberExpression.Expression is not ParameterExpression)
        {
            throw new InvalidOperationException(
                $"Update mask expression '{expression}' must reference top-level model property.");
        }

        return propertyInfo.Name;
    }

    private static SqlParameterArtifact CreateParameter<T>(SqlPropertyMetadata property, T model)
    {
        var value = property.GetValue(model) ?? DBNull.Value;
        var dbType = property.DbType
            ?? throw new InvalidOperationException(
                $"Property '{property.Property.DeclaringType?.Name}.{property.PropertyName}' does not map to a supported DbType.");

        return new SqlParameterArtifact(
            property.PropertyName,
            value,
            dbType,
            property.Size,
            property.Precision,
            property.Scale);
    }

    private static string ResolveTableName(SqlModelMetadata metadata, string? tableNameOverride)
    {
        if (!string.IsNullOrWhiteSpace(tableNameOverride))
        {
            return QuoteMultipartIdentifier(tableNameOverride.Trim());
        }

        if (!string.IsNullOrWhiteSpace(metadata.TableSchema))
        {
            return $"{QuoteIdentifier(metadata.TableSchema)}.{QuoteIdentifier(metadata.TableName)}";
        }

        return QuoteIdentifier(metadata.TableName);
    }

    private static string QuoteMultipartIdentifier(string identifier)
    {
        var parts = identifier.Split('.', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException($"Invalid table name '{identifier}'.");
        }

        return string.Join(".", parts.Select(QuoteIdentifier));
    }

    private static string QuoteIdentifier(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            throw new InvalidOperationException("SQL identifier cannot be empty.");
        }

        var trimmed = identifier.Trim();
        if (trimmed.Length > 1 && trimmed[0] == '[' && trimmed[^1] == ']')
        {
            trimmed = trimmed[1..^1];
        }

        return $"[{trimmed.Replace("]", "]]")}]";
    }
}
