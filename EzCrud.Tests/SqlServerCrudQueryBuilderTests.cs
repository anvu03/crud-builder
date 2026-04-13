using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq.Expressions;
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
        var parameters = artifact.Parameters;

        Assert.IsAssignableFrom<IReadOnlyList<SqlParameterArtifact>>(artifact.Parameters);

        Assert.Equal(
            "INSERT INTO [dbo].[Products] ([product_name], [Price]) VALUES (@Name, @Price);",
            artifact.Query);

        Assert.Collection(
            parameters,
            name =>
            {
                Assert.Equal("Name", name.Name);
                Assert.Equal("Keyboard", name.Value);
                Assert.Equal(DbType.String, name.DbType);
                Assert.Equal(64, name.Size);
                Assert.Null(name.Precision);
                Assert.Null(name.Scale);
            },
            price =>
            {
                Assert.Equal("Price", price.Name);
                Assert.Same(DBNull.Value, price.Value);
                Assert.Equal(DbType.Decimal, price.DbType);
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
        var parameters = artifact.Parameters;

        Assert.Equal(
            "UPDATE [sales].[Products] SET [product_name] = @Name, [Price] = @Price WHERE [Id] = @Id;",
            artifact.Query);

        Assert.Collection(
            parameters,
            name => Assert.Equal(("Name", "Keyboard", DbType.String, 64, null, null), ToTuple(name)),
            price => Assert.Equal(("Price", DBNull.Value, DbType.Decimal, (int?)null, (byte?)18, (byte?)2), ToTuple(price)),
            id => Assert.Equal(("Id", 42, DbType.Int32, (int?)null, (byte?)null, (byte?)null), ToTuple(id)));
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

    [Fact]
    public void BuildUpdate_WithTypedMask_BuildsSameSqlAndParameters()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard",
            Price = 79.99m,
            CreatedAtUtc = DateTime.UtcNow
        };

        var stringArtifact = _builder.BuildUpdate(model, ["Name", "Price"]);
        var typedArtifact = _builder.BuildUpdate(model, x => x.Name, x => x.Price);

        Assert.Equal(stringArtifact.Query, typedArtifact.Query);
        Assert.Equal(
            stringArtifact.Parameters.Select(ToTuple),
            typedArtifact.Parameters.Select(ToTuple));
    }

    [Fact]
    public void BuildUpdate_WithTypedMaskAndTableOverride_UsesExpectedSql()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard",
            Price = 79.99m
        };

        var artifact = _builder.BuildUpdate(model, "sales.Products", x => x.Name, x => x.Price);

        Assert.Equal(
            "UPDATE [sales].[Products] SET [product_name] = @Name, [Price] = @Price WHERE [Id] = @Id;",
            artifact.Query);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_SupportsBoxedValueTypeProperty()
    {
        var model = new TypedMaskValueTypeModel
        {
            Id = 7,
            Quantity = 12
        };

        var artifact = _builder.BuildUpdate(model, x => x.Quantity);
        var parameters = artifact.Parameters;

        Assert.Equal(
            "UPDATE [dbo].[Inventory] SET [Quantity] = @Quantity WHERE [Id] = @Id;",
            artifact.Query);
        Assert.Collection(
            parameters,
            quantity => Assert.Equal(("Quantity", 12, DbType.Int32, (int?)null, (byte?)null, (byte?)null), ToTuple(quantity)),
            id => Assert.Equal(("Id", 7, DbType.Int32, (int?)null, (byte?)null, (byte?)null), ToTuple(id)));
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsNestedPropertyExpression()
    {
        var model = new TypedMaskNestedModel
        {
            Id = 1,
            Child = new TypedMaskChildModel
            {
                Name = "Nested"
            }
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, x => x.Child.Name));

        Assert.Equal(
            "Update mask expression 'x => x.Child.Name' must reference top-level model property.",
            exception.Message);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsMethodCallExpression()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, x => x.Name.ToUpper()));

        Assert.Equal(
            "Update mask expression 'x => x.Name.ToUpper()' must be direct property access.",
            exception.Message);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsKeyProperty()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, x => x.Id));

        Assert.Equal("Update mask cannot include [Key] properties: Id.", exception.Message);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsGeneratedProperty()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard",
            CreatedAtUtc = DateTime.UtcNow
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, x => x.CreatedAtUtc));

        Assert.Equal(
            "Update mask cannot include generated/computed properties: CreatedAtUtc.",
            exception.Message);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsEmptyExpressionList()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, Array.Empty<Expression<Func<TestProduct, object?>>>())); 

        Assert.Equal("Update mask cannot be empty.", exception.Message);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsNullExpressionEntry()
    {
        var model = new TestProduct
        {
            Id = 42,
            Name = "Keyboard"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, new Expression<Func<TestProduct, object?>>[] { null! }));

        Assert.Equal("Update mask cannot contain null property expressions.", exception.Message);
    }

    [Fact]
    public void BuildUpdate_WithTypedMask_RejectsStaticPropertyExpression()
    {
        var model = new TypedMaskStaticModel
        {
            Id = 3,
            Name = "Keyboard"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => _builder.BuildUpdate(model, x => TypedMaskStaticModel.GlobalName));

        Assert.Equal(
            "Update mask expression 'x => TypedMaskStaticModel.GlobalName' cannot reference static property 'GlobalName'.",
            exception.Message);
    }

    private static (string Name, object? Value, DbType DbType, int? Size, byte? Precision, byte? Scale) ToTuple(
        SqlParameterArtifact parameter)
    {
        return (
            parameter.Name,
            parameter.Value,
            parameter.DbType,
            parameter.Size,
            parameter.Precision,
            parameter.Scale);
    }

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

    [Table("Inventory", Schema = "dbo")]
    private sealed class TypedMaskValueTypeModel
    {
        [Key]
        public int Id { get; set; }

        public int Quantity { get; set; }
    }

    private sealed class TypedMaskNestedModel
    {
        [Key]
        public int Id { get; set; }

        public TypedMaskChildModel Child { get; set; } = new();
    }

    private sealed class TypedMaskChildModel
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TypedMaskStaticModel
    {
        [Key]
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public static string GlobalName { get; set; } = string.Empty;
    }
}
