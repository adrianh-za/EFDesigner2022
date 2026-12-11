# EF Core 11 Web API sample

This sample targets .NET 11 and pins the Microsoft SQLite and SQL Server providers and EF design-time tools package to 11.0.1. It contains two public contexts.

- Ex1_ModelPerson.PersonModel uses SQLite and serves the people API. The model and checked-in generated C# come from the existing Person example. The provider is configured in PersonModel.Custom.cs, a partial class outside the generated directory.
- Ex7_WebApi.CatalogContext uses SQL Server and exercises renamed columns, a composite primary key, and a many-to-many join with renamed foreign key columns.

## Run with SQLite

From the repository root, run:

```sh
dotnet run --project src/Examples/EFCore/Ex7_WebApi -- --urls http://localhost:5087
```

POST a JSON body such as `{"firstName":"Ada","lastName":"Lovelace"}` to `/people` and GET the returned location. The default SQLite file is efdesigner-sample.db in the app's working directory. Set EFDESIGNER_SQLITE to use a different file.

## Verify SQL Server mappings and migrations

Set EFDESIGNER_SQLSERVER to a connection string for a disposable SQL Server database. Run these commands from the repository root with dotnet-ef 11.0.1.

```sh
dotnet build src/Examples/EFCore/Ex7_WebApi -c Release
dotnet ef migrations add CatalogSmoke --project src/Examples/EFCore/Ex7_WebApi --context CatalogContext --configuration Release
dotnet ef database update --project src/Examples/EFCore/Ex7_WebApi --context CatalogContext --configuration Release
dotnet run --project src/Examples/EFCore/Ex7_WebApi -c Release -- --sqlserver-smoke
```

The smoke command writes an author and book and reads them back through the AuthorBooks join. Keep the scaffolded migration files local to the disposable database check.

## Verify assembly import and generation

Build the sample in Release and keep its .deps.json and provider dependencies next to Ex7_WebApi.dll. Running the .NET 11 parser without a context name should report both contexts. Select Ex7_WebApi.CatalogContext to check that Author.Id maps to author_id, Author.Name maps to display_name, and AuthorBooks uses author_ref and the ordered pair book_code, book_edition. Select Ex1_ModelPerson.PersonModel to check People and its Id key.

For the Visual Studio release checks, build the extension from a Visual Studio Developer PowerShell:

```powershell
msbuild .\src\EFDesigner2022.sln /restore /t:Rebuild /p:Configuration=Release
```

Use the .NET Framework 4.7.2 targeting pack, Visual Studio SDK and Modeling SDK, and .NET 11 SDK. Inspect the new VSIX for Parsers/EFCore11Parser.exe. Install it in the Visual Studio 2026 18.12+ x64 experimental instance and run these checks:

1. Open, edit, save and reopen a packaged diagram and a legacy plain-XML diagram. Run the existing DSL tests on the Windows toolchain.
2. Open PersonModel.efmodel and run the custom tool on PersonModel.tt with the EF package selection set to 11.0.1. Build and run the sample. Repeat with Latest and verify that PersonModel.Custom.cs survives regeneration.
3. Import Ex7_WebApi.dll into an EF Core model. Select each context by its qualified name. Generate code from the SQL Server import and compare its columns, keys, and join against the source context.
4. Repeat installation, legacy-diagram opening, T4 and EF Core 8 import on Visual Studio 2022 17.14 x64. Run the EF6 import regression and the WinForms SQL Server Compact examples. Verify the VSIX and parser on Windows ARM64 before adding ARM64 installation targets.

The other EntityFilesystem examples use EF Core 8. The SQL Server Compact examples use EF6 and run on Windows.
