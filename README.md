# Entity Framework Visual Editor Plus

[![Windows Build](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/actions/workflows/windows-build.yml/badge.svg?branch=master&event=push)](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/actions/workflows/windows-build.yml)
[![Windows Tests](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/actions/workflows/windows-tests.yml/badge.svg?branch=master&event=push)](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/actions/workflows/windows-tests.yml)

Design Entity Framework models visually in Visual Studio 2022 and 2026. Entity Framework Visual Editor Plus is a maintained fork of Michael Sawczyn's EFDesigner. It saves diagrams as `.efmodel` files and uses customizable T4 templates to generate a code-first `DbContext` and C# entity classes for EF6 and EF Core. Add custom code in separate partial class files to keep it across regenerations.

![Entity Framework Visual Editor Plus showing entities and their relationships](https://msawczyn.github.io/EFDesigner/images/Designer.jpg)

## Compatibility

- **Visual Studio** — Visual Studio 2022 and Visual Studio 2026 on Windows x64. CI builds and tests with Visual Studio 2026.
- **Model import** — Import entities from C# source or `DbContext` models from compiled EF6 and EF Core 6 through 11 assemblies. Code generation still supports EF Core 2, 3 and 5.
- **EF6** — EF6 is in maintenance mode. It stays only for backward compatibility with existing models: EF6 code generation and import keep working and get bug fixes, but new features and ongoing development target EF Core only.

## Install from this fork

> [!WARNING]
> Entity Framework Visual Editor Plus installs as a separate extension. Before installing it, uninstall any of these under **Extensions > Manage Extensions**, because they all register the same `.efmodel` designer:
> - Michael Sawczyn's original EFDesigner
> - any earlier build of this fork (4.2.9.x or older, listed as "Entity Framework Visual Editor")

1. Open the [latest release](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/releases/latest) and download `EntityFrameworkVisualEditorPlus-<version>.vsix` under **Assets**. Each release also has a `.sha256` checksum file.
2. Close Visual Studio and run the downloaded VSIX.

Earlier versions and their notes are on the [releases page](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/releases). To try changes merged since the last release, download the `efdesigner-windows-x64-vsix` artifact from the latest successful [Windows Build on `master`](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/actions/workflows/windows-build.yml?query=branch%3Amaster+event%3Apush) (requires a GitHub sign-in).

## Releases

Releases follow the VSIX version. When `master` carries a version that has no `v<version>` tag yet, the [Release workflow](.github/workflows/release.yml) builds the VSIX, runs the Windows tests, and publishes a GitHub release with the VSIX, its checksum, and that version's [changelog](changelog.txt) entry. To publish a new release, bump the version in every place it is stamped ([PR #9](https://github.com/adrianh-za/EntityFrameworkVisualEditorPlus/pull/9) shows the full set), add the changelog entry, and merge to `master`. The workflow stops if the VSIX manifest, `DslDefinition.dsl` and the two designer assembly versions disagree. Changes merged without a version bump ship in the next release.

## Documentation

- [Getting started](docs/Getting-Started.md)
- [Importing existing code](docs/Importing.md)
- [Customizing code generation](docs/Customizing.md)
- [Designer documentation](https://msawczyn.github.io/EFDesigner/)

## Release highlights

**5.0.0.0** renames the extension to Entity Framework Visual Editor Plus, with a new VSIX ID (`adrianh-za.EntityFrameworkVisualEditorPlus`) and a new repository name. Uninstall the 4.2.9.x extension before installing it. Generated files now credit this fork, and existing models open and upgrade as before.

**4.2.9.4** removes the EF Core 5 assembly importer, moves the EF6 and EF Core 6 to 8 importers onto .NET 10, fixes EF6 import of contexts without a configured connection, and clears every known vulnerable package from the importers.

**4.2.9.3** fixes installation-time registration for code generation, updates toolbox compatibility with older installs, and makes the EF version and output directory pickers easier to use.

**4.2.9.2** moves the EF Core 5 to 8 importers onto the shared parser, keeps EF Core's column name for the blank end of a one-sided many-to-many join, escapes string and char defaults, and picks the database provider's UTC timestamp function. **4.2.9.1** adds per-end delete actions for implicit EF Core many-to-many joins and a per-model choice of CRLF or LF for generated C# files. The 4.2.9 series adds EF Core 9, 10 and 11 assembly importers and improves relationship metadata import. See [the changelog](changelog.txt) for detailed release history.

## Acknowledgements

Thanks to Michael Sawczyn for creating EFDesigner and Marin Bonacci for the fork this project builds on. [Original project](https://github.com/msawczyn/EFDesigner2022) · [Bonacci's fork](https://github.com/mbonacci/EFDesigner2022)

Thanks also to JetBrains for providing development tools for the original project. [JetBrains](https://www.jetbrains.com/?from=EFDesigner)
