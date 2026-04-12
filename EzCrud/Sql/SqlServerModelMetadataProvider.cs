using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Reflection;

namespace EzCrud.Sql;

internal sealed class SqlServerModelMetadataProvider
{
    private readonly ConcurrentDictionary<Type, SqlModelMetadata> _metadataCache = new();

    public SqlModelMetadata GetMetadata(Type modelType)
    {
        return _metadataCache.GetOrAdd(modelType, BuildMetadata);
    }

    private static SqlModelMetadata BuildMetadata(Type modelType)
    {
        var tableAttribute = modelType.GetCustomAttribute<TableAttribute>();
        var tableName = string.IsNullOrWhiteSpace(tableAttribute?.Name)
            ? modelType.Name
            : tableAttribute!.Name.Trim();
        var tableSchema = string.IsNullOrWhiteSpace(tableAttribute?.Schema)
            ? null
            : tableAttribute!.Schema.Trim();

        var properties = modelType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetMethod is not null && !p.GetMethod.IsStatic && p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.MetadataToken)
            .Select(CreatePropertyMetadata)
            .ToList();

        var duplicateColumns = properties
            .Where(p => p.IsMapped)
            .GroupBy(p => p.ColumnName, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        if (duplicateColumns.Count > 0)
        {
            throw new InvalidOperationException(
                $"Model '{modelType.Name}' maps multiple properties to same column(s): " +
                $"{string.Join(", ", duplicateColumns)}.");
        }

        return new SqlModelMetadata(modelType, tableName, tableSchema, properties);
    }

    private static SqlPropertyMetadata CreatePropertyMetadata(PropertyInfo property)
    {
        var columnAttribute = property.GetCustomAttribute<ColumnAttribute>();
        var keyAttribute = property.GetCustomAttribute<KeyAttribute>();
        var notMappedAttribute = property.GetCustomAttribute<NotMappedAttribute>();
        var databaseGeneratedAttribute = property.GetCustomAttribute<DatabaseGeneratedAttribute>();

        var propertyName = property.Name;
        var columnName = string.IsNullOrWhiteSpace(columnAttribute?.Name)
            ? propertyName
            : columnAttribute!.Name.Trim();
        var isSupportedType = IsSupportedType(property.PropertyType);
        var isKey = keyAttribute is not null;
        var isNotMapped = notMappedAttribute is not null;
        var isDatabaseGenerated =
            databaseGeneratedAttribute is not null
            && databaseGeneratedAttribute.DatabaseGeneratedOption != DatabaseGeneratedOption.None;

        if (isKey && isNotMapped)
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{propertyName}' cannot be both [Key] and [NotMapped].");
        }

        if (!isSupportedType && (isKey || columnAttribute is not null))
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{propertyName}' is not a supported scalar type.");
        }

        var parameterMetadata = isSupportedType
            ? SqlServerParameterMetadataResolver.Resolve(property)
            : SqlParameterMetadata.Empty;

        return new SqlPropertyMetadata(
            property,
            propertyName,
            columnName,
            isKey,
            isNotMapped,
            isDatabaseGenerated,
            isSupportedType,
            parameterMetadata.DbType,
            parameterMetadata.Size,
            parameterMetadata.Precision,
            parameterMetadata.Scale);
    }

    private static bool IsSupportedType(Type type)
    {
        if (type == typeof(byte[]))
        {
            return true;
        }

        var candidateType = Nullable.GetUnderlyingType(type) ?? type;

        if (candidateType.IsEnum || candidateType.IsPrimitive)
        {
            return true;
        }

        return candidateType == typeof(string)
            || candidateType == typeof(decimal)
            || candidateType == typeof(DateTime)
            || candidateType == typeof(DateTimeOffset)
            || candidateType == typeof(TimeSpan)
            || candidateType == typeof(Guid)
            || candidateType == typeof(DateOnly)
            || candidateType == typeof(TimeOnly);
    }
}

internal sealed record SqlModelMetadata(
    Type ModelType,
    string TableName,
    string? TableSchema,
    IReadOnlyList<SqlPropertyMetadata> Properties);

internal sealed record SqlPropertyMetadata(
    PropertyInfo Property,
    string PropertyName,
    string ColumnName,
    bool IsKey,
    bool IsNotMapped,
    bool IsDatabaseGenerated,
    bool IsSupportedType,
    DbType? DbType,
    int? Size,
    byte? Precision,
    byte? Scale)
{
    public bool IsMapped => !IsNotMapped && IsSupportedType;

    public object? GetValue<T>(T model) => Property.GetValue(model);
}
