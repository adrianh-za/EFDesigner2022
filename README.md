# Entity Framework Visual Editor Plus

[![Build](https://img.shields.io/github/actions/workflow/status/adrianh-za/EFDesignerPlus/windows-build.yml?branch=master&event=push&label=Build&logo=github)](https://github.com/adrianh-za/EFDesignerPlus/actions/workflows/windows-build.yml)
[![Test](https://img.shields.io/github/actions/workflow/status/adrianh-za/EFDesignerPlus/windows-tests.yml?branch=master&event=push&label=Test&logo=github)](https://github.com/adrianh-za/EFDesignerPlus/actions/workflows/windows-tests.yml)
[![Release](https://img.shields.io/github/actions/workflow/status/adrianh-za/EFDesignerPlus/release.yml?branch=master&label=Release&logo=github)](https://github.com/adrianh-za/EFDesignerPlus/actions/workflows/release.yml)
[![release](https://img.shields.io/github/v/release/adrianh-za/EFDesignerPlus?color=orange)](https://github.com/adrianh-za/EFDesignerPlus/releases/latest)
[![license](https://img.shields.io/github/license/adrianh-za/EFDesignerPlus?color=blue)](https://github.com/adrianh-za/EFDesignerPlus/blob/master/LICENSE)

Design Entity Framework models visually in Visual Studio 2022 and 2026. Entity Framework Visual Editor Plus is a maintained fork of Michael Sawczyn's EFDesigner. It saves diagrams as `.efmodel` files and uses customizable T4 templates to generate a code-first `DbContext` and C# entity classes for EF6 and EF Core. Add custom code in separate partial class files to keep it across regenerations.

![Entity Framework Visual Editor Plus showing entities and their relationships](https://msawczyn.github.io/EFDesigner/images/Designer.jpg)

## Compatibility

| | Supported |
|---|---|
| Visual Studio | 2022 and 2026 (Windows x64) |
| Code generation | EF Core 2 and later<br>EF6 |
| Import from compiled assemblies | EF Core 6 to 11<br>EF6 |
| Import from C# source | Any |

**EF6 is maintenance-only.** Existing EF6 models keep working and get bug fixes. New features target EF Core.

## Install from this fork

> [!WARNING]
> Entity Framework Visual Editor Plus installs as a separate extension. Before installing it, uninstall any of these under **Extensions > Manage Extensions**, because they all register the same `.efmodel` designer:
> - Michael Sawczyn's original EFDesigner
> - any earlier build of this fork (4.2.9.x or older, listed as "Entity Framework Visual Editor")

1. Open the [latest release](https://github.com/adrianh-za/EFDesignerPlus/releases/latest) and download `EFDesignerPlus-<version>.vsix` under **Assets**. Each release also has a `.sha256` checksum file.
2. Close Visual Studio and run the downloaded VSIX.

Earlier versions and their notes are on the [releases page](https://github.com/adrianh-za/EFDesignerPlus/releases). To try changes merged since the last release, download the `efdesigner-windows-x64-vsix` artifact from the latest successful [Windows Build on `master`](https://github.com/adrianh-za/EFDesignerPlus/actions/workflows/windows-build.yml?query=branch%3Amaster+event%3Apush) (requires a GitHub sign-in).

## Releases

Each version is published on the [releases page](https://github.com/adrianh-za/EFDesignerPlus/releases) with its VSIX, a SHA-256 checksum and the changes from the [changelog](changelog.txt).

To prepare a release, run `./UpdateVersion.ps1 -Next` from the repository root (PowerShell 7 or Windows PowerShell 5.1). It adds one to the revision in every file that carries the version: `DslDefinition.dsl`, the VSIX manifest, the assembly attributes, the checked-in designer code and the template headers. Use `-Version 5.1.0.0` to set a specific version, or run it with no arguments to copy the version from `DslDefinition.dsl` after editing it in the DSL designer. Then add the version's entry to the top of [changelog.txt](changelog.txt). `./UpdateVersion.ps1 -Check` lists the stamps and fails if any disagree or the version has no changelog entry; Windows Build runs it on every pull request, and the release workflow publishes a GitHub Release when `master` carries a version that has none.

## Documentation

- [Getting started](docs/Getting-Started.md)
- [Importing existing code](docs/Importing.md)
- [Customizing code generation](docs/Customizing.md)
- [Designer documentation](https://msawczyn.github.io/EFDesigner/)

## Build from source

Install Visual Studio 2026 with the Visual Studio SDK, the Modeling SDK (DSL Tools), and the .NET Framework 4.7.2 targeting pack. Install the .NET 11 SDK for the assembly importers.

Open **Developer PowerShell for VS 2026** at the repository root and run the same build as Windows CI:

```powershell
msbuild src/EFDesignerPlus.sln /restore /p:RestorePackagesConfig=true /p:Configuration=Release '/p:Platform=Any CPU' /p:TransformOnBuild=false /p:DeployExtension=false /p:PostBuildEvent=
```

The installer is `src\DslPackage\bin\Release\Sawczyn.EFDesigner.EFModel.DslPackage.vsix`.

### Regenerate T4 templates

- **Designer model and serialization.** After changing `DslDefinition.dsl` or a designer `.tt` template, open `src/EFDesignerPlus.sln` in Visual Studio 2026, select **Build → Transform All T4 Templates**, then rebuild in **Release | Any CPU**. Review the generated diff before committing. The CI build above uses the checked-in designer code.
- **Templates that generate EF model code.** Edit the sources under `src/DslPackage/TextTemplates/EditingOnly` and run `.\UpdateTemplates.ps1` from the repository root. Commit the source edits and their matching `.ttinclude` files together.

## Release highlights

**5.0.0.1** adds **Enforce Required Many-to-One Relationships** for bidirectional associations drawn from the many end. New models enable it. Existing models keep their mappings unless you enable it, which may require a database migration.

**5.0.0.0** renames the extension to Entity Framework Visual Editor Plus, with a new VSIX ID (`adrianh-za.EFDesignerPlus`) and a new repository name. Uninstall the 4.2.9.x extension before installing it. Generated files now credit this fork, and existing models open and upgrade as before.

**4.2.9.4** removes the EF Core 5 assembly importer, moves the EF6 and EF Core 6 to 8 importers onto .NET 10, fixes EF6 import of contexts without a configured connection, and clears every known vulnerable package from the importers.

**4.2.9.3** fixes installation-time registration for code generation, updates toolbox compatibility with older installs, and makes the EF version and output directory pickers easier to use.

**4.2.9.2** moves the EF Core 5 to 8 importers onto the shared parser, keeps EF Core's column name for the blank end of a one-sided many-to-many join, escapes string and char defaults, and picks the database provider's UTC timestamp function. **4.2.9.1** adds per-end delete actions for implicit EF Core many-to-many joins and a per-model choice of CRLF or LF for generated C# files. The 4.2.9 series adds EF Core 9, 10 and 11 assembly importers and improves relationship metadata import. See [the changelog](changelog.txt) for detailed release history.

## Acknowledgements

Thanks to Michael Sawczyn for creating EFDesigner and Marin Bonacci for the fork this project builds on. [Original project](https://github.com/msawczyn/EFDesigner2022) · [Bonacci's fork](https://github.com/mbonacci/EFDesigner2022)
