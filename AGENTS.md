# Repository Guidelines

## Project Structure & Module Organization
`EzCrud/` contains the library code. The SQL Server builder lives under `EzCrud/Sql/` and exposes the public query-building surface for inserts and updates. `EzCrud.Tests/` contains the xUnit test suite for the library. `crud-builder.sln` is the solution entry point. There are no frontend assets or runtime configuration files in this repository.

## Build, Test, and Development Commands
- `dotnet build crud-builder.sln` builds the library and test project.
- `dotnet test crud-builder.sln` runs the full xUnit suite.
- `dotnet test EzCrud.Tests/EzCrud.Tests.csproj --filter SqlServerCrudQueryBuilderTests` runs the main builder tests only.

Run commands from the repository root. The projects target `net10.0`, so use a matching .NET SDK.

## Coding Style & Naming Conventions
Use standard C# style with 4-space indentation and braces on new lines. Keep nullable reference types enabled and prefer explicit guard clauses, as in the existing builder code. Public types and methods use `PascalCase`; private fields use `_camelCase`; local variables and parameters use `camelCase`.

Keep files focused on one main type or concern. Place SQL Server-specific types in `EzCrud/Sql/`. Favor descriptive method names such as `BuildInsert` and `BuildUpdate`, and keep exception messages precise because tests may assert on them.

## Testing Guidelines
Tests use xUnit in `EzCrud.Tests/`. Follow the existing naming pattern: `MethodName_ExpectedBehavior`, for example `BuildUpdate_RejectsKeyInUpdateMask`. Add or update tests for every behavior change, especially around SQL text, parameter metadata, attribute handling, and validation failures.

Prefer small, deterministic model fixtures declared inside the test file when validating generated SQL. Assert both the query string and relevant Dapper parameter metadata when the change affects type mapping.

## Commit & Pull Request Guidelines
Current history uses short, imperative commit subjects such as `Add SQL Server CRUD query builder`. Keep commits focused and readable.

For pull requests, include a concise description of the behavior change, note any public API impact, and list the commands used to verify the change. Link the related issue when available. Screenshots are not needed for this backend-only repository.
