using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

using Microsoft.EntityFrameworkCore;

using ParsingModels;

namespace EFCoreParser
{
   internal static class Program
   {
      private static int Main(string[] args)
      {
         if (args.Length < 2 || args.Length > 3)
         {
            Console.Error.WriteLine($"Usage: {typeof(Program).Assembly.GetName().Name} InputAssembly OutputJson [FullyQualifiedContextName]");
            return 1;
         }

         string outputPath = Path.GetFullPath(args[1]);
         using Logger log = Logger.GetLogger(Path.ChangeExtension(outputPath, ".log"));

         Assembly assembly;
         try
         {
            string inputPath = Path.GetFullPath(args[0]);
            if (Path.GetExtension(inputPath).Equals(".exe", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.ChangeExtension(inputPath, ".dll")))
               inputPath = Path.ChangeExtension(inputPath, ".dll");

            log.Info($"Loading {inputPath}");
            if (!File.Exists(inputPath))
               throw new FileNotFoundException("Can't find input assembly.", inputPath);

            // Default load context shares the parser's EF assemblies with the imported DbContext.
            // The application's dependency graph supplies its provider and other dependencies: from its build
            // output, or, for a class library that doesn't copy its packages there, from the NuGet packages folders.
            AssemblyDependencyResolver resolver = new AssemblyDependencyResolver(inputPath);
            PackageAssetResolver packages = PackageAssetResolver.Load(inputPath, log);
            string inputDirectory = Path.GetDirectoryName(inputPath);
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
               string path = resolver.ResolveAssemblyToPath(name)
                             ?? Path.Combine(inputDirectory, $"{name.Name}.dll");
               if (!File.Exists(path))
                  path = packages.ResolveAssembly(name.Name);
               if (path == null)
                  return null;

               log.Debug($"Resolved {name.Name} to {path}");
               return context.LoadFromAssemblyPath(path);
            };
            AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) =>
            {
               string path = resolver.ResolveUnmanagedDllToPath(name) ?? packages.ResolveNativeLibrary(name);
               return path == null ? IntPtr.Zero : NativeLoad(path, log);
            };

            Environment.CurrentDirectory = inputDirectory;
            assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(inputPath);
            ValidateEfVersion(assembly);
         }
         catch (Exception ex)
         {
            return Fail(log, 2, ex);
         }

         string json;
         try
         {
            using Parser parser = new Parser(assembly, log, args.ElementAtOrDefault(2));
            json = parser.Process();
         }
         catch (AmbiguousMatchException ex)
         {
            return Fail(log, 6, ex);
         }
         catch (MissingMethodException ex)
         {
            return Fail(log, 5, ex);
         }
         catch (Exception ex)
         {
            return Fail(log, 4, ex);
         }

         try
         {
            File.WriteAllText(outputPath, json);
            log.Info("Success");
            return 0;
         }
         catch (Exception ex)
         {
            return Fail(log, 3, ex);
         }
      }

      private static void ValidateEfVersion(Assembly assembly)
      {
         AssemblyName supported = typeof(DbContext).Assembly.GetName();
         AssemblyName reference = assembly.GetReferencedAssemblies().FirstOrDefault(name => name.Name == supported.Name);
         if (reference != null && (reference.Version.Major != supported.Version.Major || reference.Version > supported.Version))
            throw new NotSupportedException($"The target references {reference.Name} {reference.Version}, but this parser has {supported.Version}.");
      }

      private static IntPtr NativeLoad(string path, Logger log)
      {
         log.Debug($"Resolved native library to {path}");
         return System.Runtime.InteropServices.NativeLibrary.Load(path);
      }

      private static int Fail(Logger log, int code, Exception ex)
      {
         Console.Error.WriteLine(ex.Message);
         log.Error(ex.ToString());
         log.Fatal($"Exiting with return code {code}");
         return code;
      }
   }
}
