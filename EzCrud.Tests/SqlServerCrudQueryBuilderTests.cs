using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using Dapper;
using EzCrud.Sql;

namespace EzCrud.Tests;

public sealed class SqlServerCrudQueryBuilderTests
{
    private readonly SqlServerCrudQueryBuilder _builder = new();

    [Fact]
    public void BuildInsert_UsesAnnotationDrivenParameterMetadata()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard",
            Price = null,
            CreatedAtUtc = DateTime.UtcNow
        };

        var artifact = _builder.BuildInsert(model);
        var parameters = DescribeParameters(artifact.Parameters);

        Assert.Equal(
            "INSERT INTO [dbo].[Products] ([product_name], [Price]) VALUES (@Name, @Price);",
            artifact.Query);

        Assert.Collection(
            parameters,
            name =>
            {
                Assert.Equal("Name", name.Name);
                Assert.Equal("Keyboard", name.Value);
                Assert.Equal("String", name.DbType);
                Assert.Equal(64, name.Size);
                Assert.Null(name.Precision);
                Assert.Null(name.Scale);
            },
            price =>
            {
                Assert.Equal("Price", price.Name);
                Assert.Equal("DBNull", price.Value);
                Assert.Equal("Decimal", price.DbType);
                Assert.Null(price.Size);
                Assert.Equal((byte)18, price.Precision);
                Assert.Equal((byte)2, price.Scale);
            });
    }

    [Fact]
    public void BuildUpdate_UsesUpdateMaskAndTypedKeyParameter()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard",
            Price = null,
            CreatedAtUtc = DateTime.UtcNow
        };

        var artifact = _builder.BuildUpdate(
            model,
            updateMask: ["Name", "Price"],
            tableNameOverride: "sales.Products");
        var parameters = DescribeParameters(artifact.Parameters);

        Assert.Equal(
            "UPDATE [sales].[Products] SET [product_name] = @Name, [Price] = @Price WHERE [Id] = @Id;",
            artifact.Query);

        Assert.Collection(
            parameters,
            name => Assert.Equal(("Name", "Keyboard", "String", 64, null, null), ToTuple(name)),
            price => Assert.Equal(("Price", "DBNull", "Decimal", (int?)null, (byte?)18, (byte?)2), ToTuple(price)),
            id => Assert.Equal(("Id", "42", "Int32", (int?)null, (byte?)null, (byte?)null), ToTuple(id)));
    }

    [Fact]
    public void BuildUpdate_RejectsKeyInUpdateMask()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, updateMask: ["Id"]));

        Assert.Equal("Update mask cannot include [Key] properties: Id.", exception.Message);
    }

    private static (string Name, string Value, string? DbType, int? Size, byte? Precision, byte? Scale) ToTuple(
        ParameterDescription description)
    {
        return (
            description.Name,
            description.Value,
            description.DbType,
            description.Size,
            description.Precision,
            description.Scale);
    }

    private static IReadOnlyList<ParameterDescription> DescribeParameters(DynamicParameters parameters)
    {
        var field = typeof(DynamicParameters).GetField("parameters", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Unable to inspect DynamicParameters.");
        var parameterMap = field.GetValue(parameters) as IDictionary
            ?? throw new InvalidOperationException("Unable to inspect DynamicParameters.");

        var results = new List<ParameterDescription>();
        foreach (DictionaryEntry entry in parameterMap)
        {
            var parameter = entry.Value ?? throw new InvalidOperationException("Parameter metadata is missing.");
            var parameterType = parameter.GetType();

            results.Add(new ParameterDescription(
                (string)entry.Key,
                FormatValue(parameterType.GetProperty("Value")?.GetValue(parameter)),
                parameterType.GetProperty("DbType")?.GetValue(parameter)?.ToString(),
                parameterType.GetProperty("Size")?.GetValue(parameter) as int?,
                parameterType.GetProperty("Precision")?.GetValue(parameter) as byte?,
                parameterType.GetProperty("Scale")?.GetValue(parameter) as byte?));
        }

        return results;
    }

    private static string FormatValue(object? value)
    {
        if (value is null)
        {
            return "null";
        }

        if (ReferenceEquals(value, DBNull.Value))
        {
            return "DBNull";
        }

        return value.ToString() ?? "null";
    }

    private sealed record ParameterDescription(
        string Name,
        string Value,
        string? DbType,
        int? Size,
        byte? Precision,
        byte? Scale);

    [Table("Products", Schema = "dbo")]
    private sealed class TestProduct
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Column("product_name", TypeName = "nvarchar(64)")]
        [StringLength(64)]
        public string Name { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal? Price { get; set; }

        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        public DateTime CreatedAtUtc { get; set; }

        [NotMapped]
        public string? LocalOnly { get; set; }
    }
}
