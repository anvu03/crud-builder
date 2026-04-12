# EzCrud

EzCrud is a small .NET library for building SQL Server `INSERT` and `UPDATE` statements from annotated POCOs.

It uses `System.ComponentModel.DataAnnotations` attributes plus Dapper `DynamicParameters` to produce:

- a SQL string with bracket-quoted identifiers
- typed parameter metadata for Dapper

## Features

- `INSERT` generation from model properties
- `UPDATE` generation from a property mask plus key fields
- SQL Server-specific identifier quoting
- `DataAnnotations` support for tables, columns, keys, and generated fields
- Dapper parameter metadata for common scalar CLR types

## Requirements

- .NET SDK 10.0
- SQL Server-oriented models
- Dapper at runtime

## Project Structure

- `EzCrud/Sql/` contains the SQL Server builder and its support types
- `EzCrud.Tests/` contains the xUnit test suite
- `crud-builder.sln` is the solution entry point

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
```

### Update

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

`BuildUpdate` uses:

- typed property expressions to choose which properties are written in the `SET` clause
- `[Key]` properties for the `WHERE` clause

For dynamic scenarios, the existing string-mask overload remains available:

```csharp
var artifact = builder.BuildUpdate(
    product,
    updateMask: ["Name", "Price"]);
```

## Model Conventions

- `BuildInsert` writes all mapped, non-generated properties
- `BuildUpdate` writes only properties named in `updateMask`
- `[NotMapped]` properties are ignored
- `[DatabaseGenerated(...)]` properties are excluded from `INSERT` and cannot be included in `updateMask`
- `[Key]` properties are required for `UPDATE`
- table and column names are quoted with `[...]`

Supported scalar property types include:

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

## Public API

- `ISqlServerCrudQueryBuilder`
- `SqlServerCrudQueryBuilder`
- `SqlQueryArtifact`

`SqlQueryArtifact` contains the generated query and the Dapper `DynamicParameters` instance.
`BuildUpdate` supports both typed property expressions and string masks.

## Build and Test

Run from the repository root:

```bash
dotnet build crud-builder.sln
dotnet test crud-builder.sln
dotnet test EzCrud.Tests/EzCrud.Tests.csproj --filter SqlServerCrudQueryBuilderTests
```

## Notes

- The library targets `net10.0`
- This repository currently focuses on SQL Server CRUD generation only
