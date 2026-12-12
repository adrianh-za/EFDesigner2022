using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

using ParsingModels;

namespace EFCoreParser
{
   /// <summary>
   /// Finds the package assets an application's .deps.json lists but its build output doesn't contain.
   /// </summary>
   /// <remarks>
   /// A default SDK class library build lists its package dependencies, such as its database provider, in its
   /// .deps.json without copying them next to the assembly. The NuGet packages folders that restored the project
   /// still hold them, so the importer can load them from there.
   /// </remarks>
   internal sealed class PackageAssetResolver
   {
      private readonly Dictionary<string, (string Path, int Rank)> assemblies = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
      private readonly Dictionary<string, (string Path, int Rank)> nativeLibraries = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);

      private PackageAssetResolver() { }

      /// <summary>
      /// Reads the .deps.json next to the input assembly. An unreadable or missing file resolves nothing.
      /// </summary>
      public static PackageAssetResolver Load(string inputPath, Logger log)
      {
         PackageAssetResolver resolver = new PackageAssetResolver();
         string depsPath = Path.ChangeExtension(inputPath, ".deps.json");
         if (!File.Exists(depsPath))
            return resolver;

         try
         {
            string[] packageFolders = GetPackageFolders(inputPath).ToArray();
            log.Debug($"NuGet package folders: {string.Join("; ", packageFolders)}");
            resolver.Read(depsPath, packageFolders);
         }
         catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException
                                 || ex is InvalidOperationException || ex is KeyNotFoundException)
         {
            log.Warn($"Couldn't read the package dependencies in {depsPath}: {ex.Message}");
         }

         return resolver;
      }

      /// <summary>The path of a package assembly, or null if no packages folder holds it.</summary>
      public string ResolveAssembly(string name) => name != null && assemblies.TryGetValue(name, out (string Path, int) asset) ? asset.Path : null;

      /// <summary>The path of a package native library, or null if no packages folder holds it.</summary>
      public string ResolveNativeLibrary(string name)
      {
         if (string.IsNullOrEmpty(name))
            return null;

         string fileName = Path.GetFileName(name);
         foreach (string candidate in new[] { fileName, Path.GetFileNameWithoutExtension(fileName) })
         {
            if (nativeLibraries.TryGetValue(candidate, out (string Path, int) asset))
               return asset.Path;
         }

         return null;
      }

      private void Read(string depsPath, string[] packageFolders)
      {
         using JsonDocument document = JsonDocument.Parse(File.ReadAllText(depsPath));
         JsonElement root = document.RootElement;
         string targetName = root.GetProperty("runtimeTarget").GetProperty("name").GetString();
         JsonElement libraries = root.GetProperty("libraries");

         foreach (JsonProperty library in root.GetProperty("targets").GetProperty(targetName).EnumerateObject())
         {
            if (!libraries.TryGetProperty(library.Name, out JsonElement info)
             || !info.TryGetProperty("type", out JsonElement type)
             || type.GetString() != "package")
               continue;

            string packagePath = info.TryGetProperty("path", out JsonElement path) ? path.GetString() : library.Name.ToLowerInvariant();
            string packageDirectory = packageFolders.Select(folder => Path.Combine(folder, packagePath)).FirstOrDefault(Directory.Exists);
            if (packageDirectory == null)
               continue;

            if (library.Value.TryGetProperty("runtime", out JsonElement runtime))
            {
               foreach (JsonProperty asset in runtime.EnumerateObject())
                  Add(assemblies, packageDirectory, asset.Name, 1);
            }

            if (library.Value.TryGetProperty("native", out JsonElement native))
            {
               foreach (JsonProperty asset in native.EnumerateObject())
                  Add(nativeLibraries, packageDirectory, asset.Name, 1);
            }

            // Assets for a Windows runtime identifier replace the portable ones; Microsoft.Data.SqlClient's
            // portable assembly only throws PlatformNotSupportedException.
            if (library.Value.TryGetProperty("runtimeTargets", out JsonElement runtimeTargets))
            {
               foreach (JsonProperty asset in runtimeTargets.EnumerateObject())
               {
                  int rank = RankRuntimeIdentifier(asset.Value.TryGetProperty("rid", out JsonElement rid) ? rid.GetString() : null);
                  if (rank == 0)
                     continue;

                  string assetType = asset.Value.TryGetProperty("assetType", out JsonElement kind) ? kind.GetString() : null;
                  if (assetType == "runtime")
                     Add(assemblies, packageDirectory, asset.Name, rank);
                  else if (assetType == "native")
                     Add(nativeLibraries, packageDirectory, asset.Name, rank);
               }
            }
         }
      }

      private static void Add(Dictionary<string, (string Path, int Rank)> assets, string packageDirectory, string relativePath, int rank)
      {
         string fullPath = Path.Combine(packageDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
         string name = Path.GetFileNameWithoutExtension(fullPath);
         if (name == "_" || !File.Exists(fullPath))
            return;

         foreach (string key in new[] { name, Path.GetFileName(fullPath) })
         {
            if (!assets.TryGetValue(key, out (string Path, int Rank) existing) || existing.Rank < rank)
               assets[key] = (fullPath, rank);
         }
      }

      // The parsers run as win-x64.
      private static int RankRuntimeIdentifier(string rid)
      {
         if (string.IsNullOrEmpty(rid))
            return 0;
         if (rid.Equals("win-x64", StringComparison.OrdinalIgnoreCase))
            return 4;
         if (Regex.IsMatch(rid, @"^win\d*-x64$", RegexOptions.IgnoreCase))
            return 3;
         if (Regex.IsMatch(rid, @"^win\d*$", RegexOptions.IgnoreCase))
            return 2;

         return 0;
      }

      private static IEnumerable<string> GetPackageFolders(string inputPath)
      {
         HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

         // The folders that restored the project, from obj\project.assets.json above bin\<configuration>\<framework>.
         DirectoryInfo directory = new FileInfo(inputPath).Directory;
         for (int level = 0; level < 5 && directory != null; level++, directory = directory.Parent)
         {
            string assetsPath = Path.Combine(directory.FullName, "obj", "project.assets.json");
            if (!File.Exists(assetsPath))
               continue;

            using JsonDocument assets = JsonDocument.Parse(File.ReadAllText(assetsPath));
            if (assets.RootElement.TryGetProperty("packageFolders", out JsonElement folders))
            {
               foreach (JsonProperty folder in folders.EnumerateObject())
               {
                  if (seen.Add(folder.Name) && Directory.Exists(folder.Name))
                     yield return folder.Name;
               }
            }

            break;
         }

         string configured = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
         string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
         foreach (string folder in new[] { configured, string.IsNullOrEmpty(userProfile) ? null : Path.Combine(userProfile, ".nuget", "packages") })
         {
            if (!string.IsNullOrEmpty(folder) && seen.Add(folder) && Directory.Exists(folder))
               yield return folder;
         }
      }
   }
}
