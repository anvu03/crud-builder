using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using Dapper;

namespace EzCrud.Sql;

public sealed class SqlServerCrudQueryBuilder : ISqlServerCrudQueryBuilder
{
    private readonly ConcurrentDictionary<Type, ModelMetadata> _metadataCache = new();

    public SqlQueryArtifact BuildInsert<T>(T model, string? tableNameOverride = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        var metadata = GetMetadata(model.GetType());
        var tableName = ResolveTableName(metadata, tableNameOverride);

        var insertProperties = metadata.Properties
            .Where(p => p.IsMapped && !p.IsDatabaseGenerated)
            .ToList();

        if (insertProperties.Count == 0)
        {
            throw new InvalidOperationException(
                $"Model '{metadata.ModelType.Name}' has no writable mapped properties for INSERT.");
        }

        var parameters = new DynamicParameters();
        foreach (var property in insertProperties)
        {
            parameters.Add(property.PropertyName, property.GetValue(model));
        }

        var columnSql = string.Join(", ", insertProperties.Select(p => QuoteIdentifier(p.ColumnName)));
        var valueSql = string.Join(", ", insertProperties.Select(p => $"@{p.PropertyName}"));
        var query = $"INSERT INTO {tableName} ({columnSql}) VALUES ({valueSql});";

        return new SqlQueryArtifact(query, parameters);
    }

    public SqlQueryArtifact BuildUpdate<T>(
        T model,
        string[] updateMask,
        string? tableNameOverride = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(updateMask);

        var metadata = GetMetadata(model.GetType());
        var tableName = ResolveTableName(metadata, tableNameOverride);
        var keyProperties = metadata.Properties.Where(p => p.IsKey).ToList();

        if (keyProperties.Count == 0)
        {
            throw new InvalidOperationException(
                $"Model '{metadata.ModelType.Name}' must define at least one [Key] property for UPDATE.");
        }

        var invalidKeys = keyProperties.Where(p => !p.IsMapped).Select(p => p.PropertyName).ToList();
        if (invalidKeys.Count > 0)
        {
            throw new InvalidOperationException(
                $"[Key] properties must be scalar mapped fields. Invalid keys: {string.Join(", ", invalidKeys)}.");
        }

        var normalizedMask = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in updateMask)
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                throw new InvalidOperationException("Update mask cannot contain blank property names.");
            }

            normalizedMask.Add(entry.Trim());
        }

        if (normalizedMask.Count == 0)
        {
            throw new InvalidOperationException("Update mask cannot be empty.");
        }

        var propertyByName = metadata.Properties.ToDictionary(
            p => p.PropertyName,
            StringComparer.OrdinalIgnoreCase);

        var unknownProperties = normalizedMask
            .Where(maskName => !propertyByName.ContainsKey(maskName))
            .ToList();
        if (unknownProperties.Count > 0)
        {
            throw new InvalidOperationException(
                $"Update mask contains unknown properties: {string.Join(", ", unknownProperties)}.");
        }

        var selectedProperties = metadata.Properties
            .Where(p => normalizedMask.Contains(p.PropertyName))
            .ToList();

        var nonMappedProperties = selectedProperties
            .Where(p => !p.IsMapped)
            .Select(p => p.PropertyName)
            .ToList();
        if (nonMappedProperties.Count > 0)
        {
            throw new InvalidOperationException(
                $"Update mask contains non-mapped or unsupported properties: {string.Join(", ", nonMappedProperties)}.");
        }

        var selectedKeyProperties = selectedProperties
            .Where(p => p.IsKey)
            .Select(p => p.PropertyName)
            .ToList();
        if (selectedKeyProperties.Count > 0)
        {
            throw new InvalidOperationException(
                $"Update mask cannot include [Key] properties: {string.Join(", ", selectedKeyProperties)}.");
        }

        var generatedProperties = selectedProperties
            .Where(p => p.IsDatabaseGenerated)
            .Select(p => p.PropertyName)
            .ToList();
        if (generatedProperties.Count > 0)
        {
            throw new InvalidOperationException(
                "Update mask cannot include generated/computed properties: " +
                $"{string.Join(", ", generatedProperties)}.");
        }

        if (selectedProperties.Count == 0)
        {
            throw new InvalidOperationException("Update mask resolved to zero updatable properties.");
        }

        var parameters = new DynamicParameters();
        foreach (var property in selectedProperties)
        {
            parameters.Add(property.PropertyName, property.GetValue(model));
        }

        foreach (var keyProperty in keyProperties)
        {
            parameters.Add(keyProperty.PropertyName, keyProperty.GetValue(model));
        }

        var setSql = string.Join(
            ", ",
            selectedProperties.Select(p => $"{QuoteIdentifier(p.ColumnName)} = @{p.PropertyName}"));
        var whereSql = string.Join(
            " AND ",
            keyProperties.Select(p => $"{QuoteIdentifier(p.ColumnName)} = @{p.PropertyName}"));
        var query = $"UPDATE {tableName} SET {setSql} WHERE {whereSql};";

        return new SqlQueryArtifact(query, parameters);
    }

    private ModelMetadata GetMetadata(Type modelType)
    {
        return _metadataCache.GetOrAdd(modelType, BuildMetadata);
    }

    private static ModelMetadata BuildMetadata(Type modelType)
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

        return new ModelMetadata(modelType, tableName, tableSchema, properties);
    }

    private static PropertyMetadata CreatePropertyMetadata(PropertyInfo property)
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

        return new PropertyMetadata(
            property,
            propertyName,
            columnName,
            isKey,
            isNotMapped,
            isDatabaseGenerated,
            isSupportedType);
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

    private static string ResolveTableName(ModelMetadata metadata, string? tableNameOverride)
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

    private sealed record ModelMetadata(
        Type ModelType,
        string TableName,
        string? TableSchema,
        IReadOnlyList<PropertyMetadata> Properties);

    private sealed record PropertyMetadata(
        PropertyInfo Property,
        string PropertyName,
        string ColumnName,
        bool IsKey,
        bool IsNotMapped,
        bool IsDatabaseGenerated,
        bool IsSupportedType)
    {
        public bool IsMapped => !IsNotMapped && IsSupportedType;

        public object? GetValue<T>(T model) => Property.GetValue(model);
    }
}
