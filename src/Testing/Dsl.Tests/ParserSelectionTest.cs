using System.IO;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Sawczyn.EFDesigner.EFModel.Tests
{
   [TestClass]
   public class ParserSelectionTest
   {
      [TestMethod]
      [DataRow("EF Core 5")]
      [DataRow("EF Core 8")]
      [DataRow("EF Core 11")]
      [DataRow("EF 6")]
      public void TriesTheDetectedParserFirst(string detected)
      {
         string[] order = AssemblyProcessor.OrderParsers(detected).Select(parser => parser.Key).ToArray();

         Assert.AreEqual(detected, order[0]);
         Assert.HasCount(8, order);
         Assert.AreEqual(order.Length, order.Distinct().Count());
      }

      [TestMethod]
      [DataRow(null)]
      [DataRow("EF Core 99")]
      public void FallsBackToNewestFirst(string detected)
      {
         string[] order = AssemblyProcessor.OrderParsers(detected).Select(parser => parser.Key).ToArray();

         CollectionAssert.AreEqual(new[] { "EF Core 11", "EF Core 10", "EF Core 9", "EF Core 8", "EF Core 7", "EF Core 6", "EF Core 5", "EF 6" }, order);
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
