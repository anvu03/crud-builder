# EzCrud

EzCrud builds SQL Server `INSERT` and `UPDATE` statements from annotated POCO models.

Output:

- SQL text with bracket-quoted identifiers
- read-only parameter descriptors with `DbType`, `Size`, `Precision`, and `Scale`

## Features

- `INSERT` generation from mapped model properties
- `UPDATE` generation from typed property expressions or string masks
- SQL Server table/column quoting
- `DataAnnotations` support for table, column, key, generated, and ignored properties
- parameter metadata for common scalar CLR types

## Requirements

- .NET SDK 10.0
- SQL Server-oriented models

## Public API

- `ISqlServerCrudQueryBuilder`
- `SqlServerCrudQueryBuilder`
- `SqlQueryArtifact`
- `SqlParameterArtifact`

`SqlQueryArtifact` contains:

- `Query`: generated SQL string
- `Parameters`: `IReadOnlyList<SqlParameterArtifact>`

`SqlParameterArtifact` contains:

- `Name`
- `Value`
- `DbType`
- `Size`
- `Precision`
- `Scale`

## Usage

### Insert

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using EzCrud.Sql;

[Table("Products", Schema = "dbo")]
public sealed class Product
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int Id { get; set; }

    [Column("product_name", TypeName = "nvarchar(64)")]
    [StringLength(64)]
    public string Name { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal? Price { get; set; }
}

var builder = new SqlServerCrudQueryBuilder();

var artifact = builder.BuildInsert(new Product
{
    Id = 42,
    Name = "Keyboard",
    Price = 99.99m
});

Console.WriteLine(artifact.Query);
// INSERT INTO [dbo].[Products] ([product_name], [Price]) VALUES (@Name, @Price);

foreach (var parameter in artifact.Parameters)
{
    Console.WriteLine($"{parameter.Name}: {parameter.Value} ({parameter.DbType})");
}
```

### Update With Typed Mask

```csharp
var artifact = builder.BuildUpdate(
    new Product
    {
        Id = 42,
        Name = "Keyboard",
        Price = 79.99m
    },
    x => x.Name,
    x => x.Price);

Console.WriteLine(artifact.Query);
// UPDATE [dbo].[Products] SET [product_name] = @Name, [Price] = @Price WHERE [Id] = @Id;
```

### Update With Table Override

```csharp
var artifact = builder.BuildUpdate(
    new Product
    {
        Id = 42,
        Name = "Keyboard",
        Price = 79.99m
    },
    "sales.Products",
    x => x.Name,
    x => x.Price);

Console.WriteLine(artifact.Query);
// UPDATE [sales].[Products] SET [product_name] = @Name, [Price] = @Price WHERE [Id] = @Id;
```

### Update With Dynamic Mask

```csharp
var artifact = builder.BuildUpdate(
    product,
    updateMask: ["Name", "Price"]);
```

## Model Rules

- `BuildInsert` includes mapped properties that are not database-generated
- `BuildUpdate` includes only properties selected by mask
- `[Key]` properties are required for `UPDATE` and used in `WHERE`
- `[Key]` properties cannot appear in update mask
- `[DatabaseGenerated(...)]` properties are excluded from `INSERT`
- generated/computed properties cannot appear in update mask
- `[NotMapped]` properties are ignored
- table and column names are bracket-quoted
- null property values become `DBNull.Value` in parameter descriptors

## Supported Scalar Types

- primitives and enums
- `string`
- `decimal`
- `DateTime`
- `DateTimeOffset`
- `TimeSpan`
- `Guid`
- `DateOnly`
- `TimeOnly`
- `byte[]`

## Validation Behavior

`BuildUpdate` rejects:

- empty masks
- blank property names in string masks
- unknown properties
- non-mapped or unsupported properties
- `[Key]` properties in mask
- generated/computed properties in mask
- invalid typed expressions such as method calls, nested property access, fields, static properties, or indexers

## Build And Test

Run from repo root:

```bash
dotnet build crud-builder.sln
dotnet test crud-builder.sln
dotnet test EzCrud.Tests/EzCrud.Tests.csproj --filter SqlServerCrudQueryBuilderTests
```

## Project Structure

- `EzCrud/Sql/` contains library code
- `EzCrud.Tests/` contains xUnit tests
- `crud-builder.sln` is solution entry point
