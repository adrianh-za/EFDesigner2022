# Entity Framework Designer for Visual Studio

[![Windows Build](https://github.com/adrianh-za/EFDesigner2022/actions/workflows/windows-build.yml/badge.svg?branch=master&event=push)](https://github.com/adrianh-za/EFDesigner2022/actions/workflows/windows-build.yml)
[![Windows Tests](https://github.com/adrianh-za/EFDesigner2022/actions/workflows/windows-tests.yml/badge.svg?branch=master&event=push)](https://github.com/adrianh-za/EFDesigner2022/actions/workflows/windows-tests.yml)

Design Entity Framework models visually in Visual Studio. EFDesigner saves diagrams as `.efmodel` files and uses customizable T4 templates to generate a code-first `DbContext` and C# entity classes for EF6 and EF Core. Add custom code in separate partial class files to keep it across regenerations.

![Entity Framework Designer showing entities and their relationships](https://msawczyn.github.io/EFDesigner/images/Designer.jpg)

## Compatibility

- **Visual Studio** — Visual Studio 2022 and Visual Studio 2026 on Windows x64. CI builds and tests with Visual Studio 2026.
- **Model import** — Import entities from C# source or `DbContext` models from compiled EF6 and EF Core 5 through 11 assemblies.

## Install from this fork

1. Sign in to GitHub and open the latest successful [Windows Build for `master`](https://github.com/adrianh-za/EFDesigner2022/actions/workflows/windows-build.yml?query=branch%3Amaster+event%3Apush).
2. Download and extract the `efdesigner-windows-x64-vsix` artifact.
3. Close Visual Studio and run `Sawczyn.EFDesigner.EFModel.DslPackage.vsix`.

## Documentation

- [Getting started](docs/Getting-Started.md)
- [Importing existing code](docs/Importing.md)
- [Customizing code generation](docs/Customizing.md)
- [Designer documentation](https://msawczyn.github.io/EFDesigner/)

## Release highlights

**4.2.9.1** adds per-end delete actions for implicit EF Core many-to-many joins. The 4.2.9 series adds EF Core 9, 10 and 11 assembly importers and improves relationship metadata import. See [the changelog](changelog.txt) for detailed release history.

## Acknowledgements

Thanks to Michael Sawczyn for creating EFDesigner and Marin Bonacci for the fork this project builds on. [Original project](https://github.com/msawczyn/EFDesigner2022) · [Bonacci's fork](https://github.com/mbonacci/EFDesigner2022)

Thanks also to JetBrains for providing development tools for the original project. [JetBrains](https://www.jetbrains.com/?from=EFDesigner)
