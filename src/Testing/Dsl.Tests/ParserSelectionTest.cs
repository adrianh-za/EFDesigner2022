using System.IO;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Sawczyn.EFDesigner.EFModel.Tests
{
   [TestClass]
   public class ParserSelectionTest
   {
      [TestMethod]
      [DataRow("EF Core 6")]
      [DataRow("EF Core 8")]
      [DataRow("EF Core 11")]
      [DataRow("EF 6")]
      public void TriesTheDetectedParserFirst(string detected)
      {
         string[] order = AssemblyProcessor.OrderParsers(detected).Select(parser => parser.Key).ToArray();

         Assert.AreEqual(detected, order[0]);
         Assert.HasCount(7, order);
         Assert.AreEqual(order.Length, order.Distinct().Count());
      }

      [TestMethod]
      [DataRow(null)]
      [DataRow("EF Core 99")]
      public void FallsBackToNewestFirst(string detected)
      {
         string[] order = AssemblyProcessor.OrderParsers(detected).Select(parser => parser.Key).ToArray();

         CollectionAssert.AreEqual(new[] { "EF Core 11", "EF Core 10", "EF Core 9", "EF Core 8", "EF Core 7", "EF Core 6", "EF 6" }, order);
      }

      [TestMethod]
      public void HasNoParserForEFCore5OrOlder()
      {
         string[] keys = AssemblyProcessor.OrderParsers(null).Select(parser => parser.Key).ToArray();

         for (int major = 1; major < AssemblyProcessor.OldestImportableEFCoreVersion; major++)
            CollectionAssert.DoesNotContain(keys, $"EF Core {major}");
      }

      [TestMethod]
      [DataRow("EF Core 1")]
      [DataRow("EF Core 3")]
      [DataRow("EF Core 5")]
      public void RejectsEFCoreOlderThan6(string detected)
      {
         string message = AssemblyProcessor.GetUnsupportedVersionMessage(detected);

         Assert.IsNotNull(message);
         StringAssert.Contains(message, "EF Core 6 or later");
         StringAssert.Contains(message, detected);
      }

      [TestMethod]
      [DataRow(null)]
      [DataRow("EF 6")]
      [DataRow("EF Core 6")]
      [DataRow("EF Core 11")]
      [DataRow("EF Core 99")]
      [DataRow("EF Core x")]
      public void AcceptsImportableOrUnknownVersions(string detected)
      {
         Assert.IsNull(AssemblyProcessor.GetUnsupportedVersionMessage(detected));
      }

      [TestMethod]
      public void DetectsNothingWithoutAnEntityFrameworkAssembly()
      {
         string directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
         Directory.CreateDirectory(directory);
         try
         {
            Assert.IsNull(AssemblyProcessor.DetectEFVersion(Path.Combine(directory, "App.dll")));
         }
         finally
         {
            Directory.Delete(directory, true);
         }
      }
   }
}
