using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Reflection;

namespace EzCrud.Sql;

internal static class SqlServerParameterMetadataResolver
{
    public static SqlParameterMetadata Resolve(PropertyInfo property)
    {
        var columnAttribute = property.GetCustomAttribute<ColumnAttribute>();
        var maxLengthAttribute = property.GetCustomAttribute<MaxLengthAttribute>();
        var stringLengthAttribute = property.GetCustomAttribute<StringLengthAttribute>();

        var sqlTypeMetadata = ResolveSqlTypeMetadata(property, columnAttribute?.TypeName);
        var inferredDbType = InferDbType(property.PropertyType);
        var dbType = sqlTypeMetadata.DbType ?? inferredDbType;

        if (dbType is null)
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{property.Name}' does not map to a supported DbType.");
        }

        var size = sqlTypeMetadata.Size;
        if (size is null && SupportsSize(property.PropertyType))
        {
            size = ResolveSizeFromAnnotations(maxLengthAttribute, stringLengthAttribute);
        }

        return new SqlParameterMetadata(dbType, size, sqlTypeMetadata.Precision, sqlTypeMetadata.Scale);
    }

    private static SqlParameterMetadata ResolveSqlTypeMetadata(PropertyInfo property, string? sqlTypeName)
    {
        if (string.IsNullOrWhiteSpace(sqlTypeName))
        {
            return SqlParameterMetadata.Empty;
        }

        var trimmed = sqlTypeName.Trim();
        var openParenIndex = trimmed.IndexOf('(');
        var closeParenIndex = trimmed.LastIndexOf(')');

        string baseTypeName;
        string? argumentList = null;

        if (openParenIndex >= 0)
        {
            if (closeParenIndex <= openParenIndex || closeParenIndex != trimmed.Length - 1)
            {
                throw new InvalidOperationException(
                    $"Property '{property.DeclaringType?.Name}.{property.Name}' has invalid SQL type name '{trimmed}'.");
            }

            baseTypeName = trimmed[..openParenIndex].Trim();
            argumentList = trimmed[(openParenIndex + 1)..closeParenIndex].Trim();
        }
        else
        {
            baseTypeName = trimmed;
        }

        if (string.IsNullOrWhiteSpace(baseTypeName))
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{property.Name}' has invalid SQL type name '{trimmed}'.");
        }

        var normalizedTypeName = baseTypeName.ToLowerInvariant();

        return normalizedTypeName switch
        {
            "bit" => CreateSqlTypeMetadata(property, trimmed, DbType.Boolean, argumentList),
            "tinyint" => CreateSqlTypeMetadata(property, trimmed, DbType.Byte, argumentList),
            "smallint" => CreateSqlTypeMetadata(property, trimmed, DbType.Int16, argumentList),
            "int" => CreateSqlTypeMetadata(property, trimmed, DbType.Int32, argumentList),
            "bigint" => CreateSqlTypeMetadata(property, trimmed, DbType.Int64, argumentList),
            "real" => CreateSqlTypeMetadata(property, trimmed, DbType.Single, argumentList),
            "float" => CreateSqlTypeMetadata(property, trimmed, DbType.Double, argumentList),
            "decimal" or "numeric" => CreateDecimalMetadata(property, trimmed, argumentList),
            "money" or "smallmoney" => CreateSqlTypeMetadata(property, trimmed, DbType.Currency, argumentList),
            "char" => CreateSizedMetadata(property, trimmed, DbType.AnsiStringFixedLength, argumentList),
            "varchar" => CreateSizedMetadata(property, trimmed, DbType.AnsiString, argumentList),
            "text" => CreateSqlTypeMetadata(property, trimmed, DbType.AnsiString, argumentList),
            "nchar" => CreateSizedMetadata(property, trimmed, DbType.StringFixedLength, argumentList),
            "nvarchar" => CreateSizedMetadata(property, trimmed, DbType.String, argumentList),
            "ntext" => CreateSqlTypeMetadata(property, trimmed, DbType.String, argumentList),
            "binary" => CreateSizedMetadata(property, trimmed, DbType.Binary, argumentList),
            "varbinary" => CreateSizedMetadata(property, trimmed, DbType.Binary, argumentList),
            "image" => CreateSqlTypeMetadata(property, trimmed, DbType.Binary, argumentList),
            "rowversion" or "timestamp" => CreateFixedSizeMetadata(property, trimmed, DbType.Binary, argumentList, 8),
            "uniqueidentifier" => CreateSqlTypeMetadata(property, trimmed, DbType.Guid, argumentList),
            "date" => CreateSqlTypeMetadata(property, trimmed, DbType.Date, argumentList),
            "datetime" or "smalldatetime" => CreateSqlTypeMetadata(property, trimmed, DbType.DateTime, argumentList),
            "datetime2" => CreateTemporalMetadata(property, trimmed, DbType.DateTime2, argumentList),
            "datetimeoffset" => CreateTemporalMetadata(property, trimmed, DbType.DateTimeOffset, argumentList),
            "time" => CreateTemporalMetadata(property, trimmed, DbType.Time, argumentList),
            "xml" => CreateSqlTypeMetadata(property, trimmed, DbType.Xml, argumentList),
            _ => throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{property.Name}' uses unsupported SQL type name '{trimmed}'.")
        };
    }

    private static SqlParameterMetadata CreateSqlTypeMetadata(
        PropertyInfo property,
        string sqlTypeName,
        DbType dbType,
        string? argumentList)
    {
        if (!string.IsNullOrWhiteSpace(argumentList))
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{property.Name}' SQL type '{sqlTypeName}' does not accept arguments.");
        }

        return new SqlParameterMetadata(dbType, null, null, null);
    }

    private static SqlParameterMetadata CreateSizedMetadata(
        PropertyInfo property,
        string sqlTypeName,
        DbType dbType,
        string? argumentList)
    {
        if (string.IsNullOrWhiteSpace(argumentList))
        {
            return new SqlParameterMetadata(dbType, null, null, null);
        }

        return new SqlParameterMetadata(
            dbType,
            ParseLengthArgument(property, sqlTypeName, argumentList),
            null,
            null);
    }

    private static SqlParameterMetadata CreateFixedSizeMetadata(
        PropertyInfo property,
        string sqlTypeName,
        DbType dbType,
        string? argumentList,
        int size)
    {
        if (!string.IsNullOrWhiteSpace(argumentList))
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{property.Name}' SQL type '{sqlTypeName}' does not accept arguments.");
        }

        return new SqlParameterMetadata(dbType, size, null, null);
    }

    private static SqlParameterMetadata CreateDecimalMetadata(
        PropertyInfo property,
        string sqlTypeName,
        string? argumentList)
    {
        if (string.IsNullOrWhiteSpace(argumentList))
        {
            return new SqlParameterMetadata(DbType.Decimal, null, null, null);
        }

        var parts = SplitArguments(property, sqlTypeName, argumentList, expectedCount: 2);
        return new SqlParameterMetadata(
            DbType.Decimal,
            null,
            ParseByteArgument(property, sqlTypeName, parts[0], "precision"),
            ParseByteArgument(property, sqlTypeName, parts[1], "scale"));
    }

    private static SqlParameterMetadata CreateTemporalMetadata(
        PropertyInfo property,
        string sqlTypeName,
        DbType dbType,
        string? argumentList)
    {
        if (string.IsNullOrWhiteSpace(argumentList))
        {
            return new SqlParameterMetadata(dbType, null, null, null);
        }

        var parts = SplitArguments(property, sqlTypeName, argumentList, expectedCount: 1);
        return new SqlParameterMetadata(
            dbType,
            null,
            null,
            ParseByteArgument(property, sqlTypeName, parts[0], "scale"));
    }

    private static string[] SplitArguments(
        PropertyInfo property,
        string sqlTypeName,
        string argumentList,
        int expectedCount)
    {
        var parts = argumentList
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != expectedCount)
        {
            throw new InvalidOperationException(
                $"Property '{property.DeclaringType?.Name}.{property.Name}' SQL type '{sqlTypeName}' has invalid arguments.");
        }

        return parts;
    }

    private static int ParseLengthArgument(PropertyInfo property, string sqlTypeName, string argument)
    {
        if (argument.Equals("max", StringComparison.OrdinalIgnoreCase))
        {
            return -1;
        }

        if (int.TryParse(argument, out var length) && length > 0)
        {
            return length;
        }

        throw new InvalidOperationException(
            $"Property '{property.DeclaringType?.Name}.{property.Name}' SQL type '{sqlTypeName}' has invalid length '{argument}'.");
    }

    private static byte ParseByteArgument(
        PropertyInfo property,
        string sqlTypeName,
        string argument,
        string label)
    {
        if (byte.TryParse(argument, out var value))
        {
            return value;
        }

        throw new InvalidOperationException(
            $"Property '{property.DeclaringType?.Name}.{property.Name}' SQL type '{sqlTypeName}' has invalid {label} '{argument}'.");
    }

    private static int? ResolveSizeFromAnnotations(
        MaxLengthAttribute? maxLengthAttribute,
        StringLengthAttribute? stringLengthAttribute)
    {
        if (maxLengthAttribute is not null && maxLengthAttribute.Length > 0)
        {
            return maxLengthAttribute.Length;
        }

        if (stringLengthAttribute is not null && stringLengthAttribute.MaximumLength > 0)
        {
            return stringLengthAttribute.MaximumLength;
        }

        return null;
    }

    private static bool SupportsSize(Type propertyType)
    {
        var candidateType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        return candidateType == typeof(string) || candidateType == typeof(byte[]);
    }

    private static DbType? InferDbType(Type propertyType)
    {
        var candidateType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;

        if (candidateType.IsEnum)
        {
            candidateType = Enum.GetUnderlyingType(candidateType);
        }

        if (candidateType == typeof(string))
        {
            return DbType.String;
        }

        if (candidateType == typeof(byte[]))
        {
            return DbType.Binary;
        }

        if (candidateType == typeof(bool))
        {
            return DbType.Boolean;
        }

        if (candidateType == typeof(byte))
        {
            return DbType.Byte;
        }

        if (candidateType == typeof(sbyte))
        {
            return DbType.SByte;
        }

        if (candidateType == typeof(short))
        {
            return DbType.Int16;
        }

        if (candidateType == typeof(ushort))
        {
            return DbType.UInt16;
        }

        if (candidateType == typeof(int))
        {
            return DbType.Int32;
        }

        if (candidateType == typeof(uint))
        {
            return DbType.UInt32;
        }

        if (candidateType == typeof(long))
        {
            return DbType.Int64;
        }

        if (candidateType == typeof(ulong))
        {
            return DbType.UInt64;
        }

        if (candidateType == typeof(float))
        {
            return DbType.Single;
        }

        if (candidateType == typeof(double))
        {
            return DbType.Double;
        }

        if (candidateType == typeof(decimal))
        {
            return DbType.Decimal;
        }

        if (candidateType == typeof(Guid))
        {
            return DbType.Guid;
        }

        if (candidateType == typeof(DateTime))
        {
            return DbType.DateTime;
        }

        if (candidateType == typeof(DateTimeOffset))
        {
            return DbType.DateTimeOffset;
        }

        if (candidateType == typeof(TimeSpan))
        {
            return DbType.Time;
        }

        if (candidateType == typeof(DateOnly))
        {
            return DbType.Date;
        }

        if (candidateType == typeof(TimeOnly))
        {
            return DbType.Time;
        }

        if (candidateType == typeof(char))
        {
            return DbType.StringFixedLength;
        }

        return null;
    }
}

internal sealed record SqlParameterMetadata(
    DbType? DbType,
    int? Size,
    byte? Precision,
    byte? Scale)
{
    public static SqlParameterMetadata Empty { get; } = new(null, null, null, null);
}
