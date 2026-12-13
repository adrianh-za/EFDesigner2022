using System;
using System.Reflection;
using System.Resources;
using System.Runtime.ConstrainedExecution;
using System.Runtime.InteropServices;

using Microsoft.VisualStudio.Shell;

using Sawczyn.EFDesigner.EFModel;

[assembly : AssemblyTitle("Entity Framework Visual Designer")]
[assembly : AssemblyDescription("Entity Framework visual design surface and code-first code generation for EF6, EFCore and beyond")]
#if DEBUG
[assembly : AssemblyConfiguration("Debug")]
#else
[assembly : AssemblyConfiguration("Release")]
#endif
[assembly : AssemblyCompany("Michael Sawczyn")]
[assembly : AssemblyProduct("EFDesigner")]
[assembly : AssemblyCopyright("Copyright © Michael Sawczyn 2017-2023")]
[assembly : AssemblyTrademark("")]
[assembly : AssemblyCulture("")]
[assembly : NeutralResourcesLanguage("en")]

[assembly : AssemblyVersion("4.2.9.4")]
[assembly : AssemblyFileVersion("4.2.9.4")]
[assembly : ComVisible(false)]
[assembly : CLSCompliant(false)]
[assembly : ReliabilityContract(Consistency.MayCorruptProcess, Cer.None)]

// Toolbox items serialized by earlier releases retain the original DSL assembly version.
[assembly : ProvideBindingRedirection(
   AssemblyName = "Sawczyn.EFDesigner.EFModel.Dsl",
   PublicKeyToken = "65f6575a661235db",
   OldVersionLowerBound = "4.2.8.1",
   OldVersionUpperBound = ModelRoot.DSLVersion,
   NewVersion = ModelRoot.DSLVersion)]