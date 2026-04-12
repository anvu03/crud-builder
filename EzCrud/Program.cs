using EzCrud.Sql;

var model = new Product
{
    Id = 42,
    Name = "Keyboard",
    Price = 99.5m,
    CreatedAtUtc = DateTime.UtcNow,
    LocalOnly = "not persisted"
};

var builder = new SqlServerCrudQueryBuilder();

var insert = builder.BuildInsert(model);
var update = builder.BuildUpdate(
    model,
    updateMask: ["Name", "Price"],
    tableNameOverride: "sales.Products");

Console.WriteLine(insert.Query);
Console.WriteLine(update.Query);
