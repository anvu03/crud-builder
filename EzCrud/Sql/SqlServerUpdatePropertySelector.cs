namespace EzCrud.Sql;

internal static class SqlServerUpdatePropertySelector
{
    public static SqlUpdateSelection Select(SqlModelMetadata metadata, string[] updateMask)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(updateMask);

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

        var normalizedMask = NormalizeMask(updateMask);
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

        return new SqlUpdateSelection(selectedProperties, keyProperties);
    }

    private static HashSet<string> NormalizeMask(string[] updateMask)
    {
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

        return normalizedMask;
    }
}

internal sealed record SqlUpdateSelection(
    IReadOnlyList<SqlPropertyMetadata> UpdateProperties,
    IReadOnlyList<SqlPropertyMetadata> KeyProperties);
