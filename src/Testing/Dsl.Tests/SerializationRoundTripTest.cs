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
               .SelectMany(folder => Directory.GetFiles(folder, "*.efmodel", SearchOption.AllDirectories))
               .Where(path => path.IndexOf(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0
                           && path.IndexOf(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) < 0)
               .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
               .Select(path => new object[] { path.Substring(root.Length + 1) });
      }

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
                                 GeneratedFileLineEndings = LineEndingStyle.LF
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
         for (DirectoryInfo directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); directory != null; directory = directory.Parent)
         {
            if (Directory.Exists(Path.Combine(directory.FullName, "src", "Examples")))
               return directory.FullName;
         }

         throw new DirectoryNotFoundException("Could not find the repository root above the test output folder.");
      }
   }
}
