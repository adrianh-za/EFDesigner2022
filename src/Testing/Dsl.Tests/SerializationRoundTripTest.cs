using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using Microsoft.VisualStudio.Modeling;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Sawczyn.EFDesigner.EFModel.Tests
{
   [TestClass]
   public class SerializationRoundTripTest
   {
      public static IEnumerable<object[]> CommittedModels()
      {
         string root = FindRepositoryRoot();
         return new[] { "src/Examples", "src/Testing" }
               .Select(folder => Path.Combine(root, folder))
               .Where(Directory.Exists)
               .SelectMany(FindModels)
               .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
               .Select(path => new object[] { path.Substring(root.Length + 1) });
      }

      private static IEnumerable<string> FindModels(string folder)
      {
         // Walk by hand: build output folders can hold paths too long for .NET Framework's recursive search.
         var pending = new Stack<string>();
         pending.Push(folder);
         while (pending.Count > 0)
         {
            string current = pending.Pop();
            foreach (string file in Directory.GetFiles(current, "*.efmodel"))
               yield return file;

            foreach (string child in Directory.GetDirectories(current))
            {
               string name = Path.GetFileName(child);
               if (!SkippedFolders.Contains(name))
                  pending.Push(child);
            }
         }
      }

      private static readonly HashSet<string> SkippedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "packages", "node_modules", ".vs" };

      [TestMethod]
      [DynamicData(nameof(CommittedModels))]
      public void CommittedModelsLoadAndSaveStably(string relativePath)
      {
         string path = Path.Combine(FindRepositoryRoot(), relativePath);
         string first = SaveToString(LoadFile(path));
         string copy = Path.GetTempFileName();
         try
         {
            File.WriteAllText(copy, first, Encoding.UTF8);
            Assert.AreEqual(first, SaveToString(LoadFile(copy)), $"{relativePath} changed when it was saved and loaded again.");
         }
         finally
         {
            File.Delete(copy);
         }
      }

      [TestMethod]
      public void NewModelSettingsSurviveSaveAndLoad()
      {
         string modelFile = Path.GetTempFileName();
         try
         {
            using (var store = new Store(typeof(EFModelDomainModel)))
            {
               using (Transaction transaction = store.TransactionManager.BeginTransaction("Create model", true))
               {
                  var model = new ModelRoot(store)
                              {
                                 EntityFrameworkVersion = EFVersion.EFCore,
                                 EntityFrameworkPackageVersion = "11.0.1",
                                 GeneratedFileLineEndings = LineEndingStyle.LF,
                                 GeneratedFileHeader = GeneratedFileHeaderStyle.WithoutVersion,
                                 EnforceRequiredRelationships = true,
                                 EnforceRequiredManyToOneRelationships = true
                              };
                  var book = new ModelClass(store) { Name = "Book" };
                  var tag = new ModelClass(store) { Name = "Tag" };
                  model.Classes.Add(book);
                  model.Classes.Add(tag);
                  foreach (ModelClass entity in new[] { book, tag })
                     entity.Attributes.Add(new ModelAttribute(store) { Name = "Id", Type = "Int32", IsIdentity = true });

                  book.Attributes.Add(new ModelAttribute(store) { Name = "Title", Type = "String", InitialValue = "\"a\\\"b\"", DatabaseDefaultValue = "'x'" });
                  new UnidirectionalAssociation(book, tag)
                  {
                     TargetPropertyName = "Tags",
                     SourceMultiplicity = Multiplicity.ZeroMany,
                     TargetMultiplicity = Multiplicity.ZeroMany,
                     JoinTableName = "BookTags",
                     SourceFKColumnName = "book_ref",
                     TargetFKColumnName = "tag_ref",
                     SourceDeleteAction = DeleteAction.None,
                     TargetDeleteAction = DeleteAction.Cascade
                  };
                  transaction.Commit();
                  File.WriteAllText(modelFile, SaveToString(model), Encoding.UTF8);
               }
            }

            ModelRoot loaded = LoadFile(modelFile);
            Assert.AreEqual(LineEndingStyle.LF, loaded.GeneratedFileLineEndings);
            Assert.AreEqual(GeneratedFileHeaderStyle.WithoutVersion, loaded.GeneratedFileHeader);
            Assert.IsTrue(loaded.EnforceRequiredRelationships);
            Assert.IsTrue(loaded.EnforceRequiredManyToOneRelationships);
            ModelAttribute title = loaded.Classes.Single(c => c.Name == "Book").Attributes.Single(a => a.Name == "Title");
            Assert.AreEqual("\"a\\\"b\"", title.InitialValue);
            Assert.AreEqual("'x'", title.DatabaseDefaultValue);
            Association tags = loaded.Store.ElementDirectory.AllElements.OfType<Association>().Single();
            Assert.AreEqual("BookTags", tags.JoinTableName);
            Assert.AreEqual("book_ref", tags.SourceFKColumnName);
            Assert.AreEqual("tag_ref", tags.TargetFKColumnName);
            Assert.AreEqual(DeleteAction.None, tags.SourceDeleteAction);
            Assert.AreEqual(DeleteAction.Cascade, tags.TargetDeleteAction);
         }
         finally
         {
            File.Delete(modelFile);
         }
      }

      [TestMethod]
      [DynamicData(nameof(CommittedModels))]
      public void ModelsFromEarlierVersionsKeepOptionalRelationships(string relativePath)
      {
         // Committed models predate both settings and keep the mappings they generated before.
         ModelRoot model = LoadFile(Path.Combine(FindRepositoryRoot(), relativePath));
         Assert.IsFalse(model.EnforceRequiredRelationships, relativePath);
         Assert.IsFalse(model.EnforceRequiredManyToOneRelationships, relativePath);
         StringAssert.DoesNotMatch(SaveToString(model), new System.Text.RegularExpressions.Regex(@"enforceRequired(?:ManyToOne)?Relationships"), relativePath);
      }

      [TestMethod]
      [DynamicData(nameof(CommittedModels))]
      public void ModelsFromEarlierVersionsPreserveGeneratedFileHeaders(string relativePath)
      {
         // Models saved before the setting existed keep the headers their generated files already have.
         ModelRoot model = LoadFile(Path.Combine(FindRepositoryRoot(), relativePath));
         Assert.AreEqual(GeneratedFileHeaderStyle.Preserve, model.GeneratedFileHeader, relativePath);
         StringAssert.DoesNotMatch(SaveToString(model), new System.Text.RegularExpressions.Regex("generatedFileHeader"), relativePath);
      }

      [TestMethod]
      public void NewModelsEnforceRequiredRelationships()
      {
         string template = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "src", "DslPackage", "ProjectItemTemplates", "efmodel.efmodel"))
                               .Replace("$safeitemname$", "NewModel")
                               .Replace("$rootnamespace$", "NewNamespace");
         string modelFile = Path.GetTempFileName();
         try
         {
            File.WriteAllText(modelFile, template, Encoding.UTF8);
            ModelRoot model = LoadFile(modelFile);
            Assert.IsTrue(model.EnforceRequiredRelationships);
            Assert.IsTrue(model.EnforceRequiredManyToOneRelationships);
            Assert.AreEqual(GeneratedFileHeaderStyle.WithoutVersion, model.GeneratedFileHeader);
         }
         finally
         {
            File.Delete(modelFile);
         }
      }

      [TestMethod]
      public void ExistingModelWithOneToOneEnforcementKeepsManyToOneEnforcementOff()
      {
         const string previousModel = @"<modelRoot xmlns=""http://schemas.microsoft.com/dsltools/EFModel""
                                                  dslVersion=""5.0.0.0"" enforceRequiredRelationships=""true"" />";
         string modelFile = Path.GetTempFileName();
         try
         {
            File.WriteAllText(modelFile, previousModel, Encoding.UTF8);
            ModelRoot model = LoadFile(modelFile);
            Assert.IsTrue(model.EnforceRequiredRelationships);
            Assert.IsFalse(model.EnforceRequiredManyToOneRelationships);

            string saved = SaveToString(model);
            StringAssert.DoesNotMatch(saved, new System.Text.RegularExpressions.Regex("enforceRequiredManyToOneRelationships"));
            File.WriteAllText(modelFile, saved, Encoding.UTF8);
            ModelRoot reopened = LoadFile(modelFile);
            Assert.IsTrue(reopened.EnforceRequiredRelationships);
            Assert.IsFalse(reopened.EnforceRequiredManyToOneRelationships);
         }
         finally
         {
            File.Delete(modelFile);
         }
      }

      private static ModelRoot LoadFile(string path)
      {
         // The store stays alive with the returned root; tests are short-lived.
         var store = new Store(typeof(EFModelDomainModel));
         using (Transaction transaction = store.TransactionManager.BeginTransaction("Load model", true))
         {
            var result = new SerializationResult();
            ModelRoot model = EFModelSerializationHelper.Instance.LoadModel(result, store, path, null, null, null);
            string errors = string.Join(Environment.NewLine, result.Where(message => message.Kind == SerializationMessageKind.Error).Select(message => message.Message));
            Assert.IsFalse(result.Failed, $"{path} did not load. {errors}");
            Assert.IsNotNull(model);
            transaction.Commit();
            return model;
         }
      }

      private static string SaveToString(ModelRoot model)
      {
         return EFModelSerializationHelper.Instance.GetSerializedModelString(model, Encoding.UTF8);
      }

      private static string FindRepositoryRoot()
      {
         // The test host's base directory can be the runner's folder, so start from this assembly and the working folder.
         foreach (string start in new[] { Path.GetDirectoryName(typeof(SerializationRoundTripTest).Assembly.Location), Environment.CurrentDirectory })
         {
            for (DirectoryInfo directory = new DirectoryInfo(start); directory != null; directory = directory.Parent)
            {
               if (Directory.Exists(Path.Combine(directory.FullName, "src", "Examples")))
                  return directory.FullName;
            }
         }

         throw new DirectoryNotFoundException("Could not find the repository root above the test output folder.");
      }
   }
}
