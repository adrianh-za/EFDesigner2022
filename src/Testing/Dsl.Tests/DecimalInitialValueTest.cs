using System.Globalization;
using System.Threading;

using Microsoft.VisualStudio.Modeling;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Sawczyn.EFDesigner.EFModel.Tests
{
   /// <summary>
   /// The designer accepts exactly the decimal initial values the generator can write as C#, whatever the culture.
   /// </summary>
   [TestClass]
   public class DecimalInitialValueTest
   {
      private static readonly string[] Cultures = { "en-US", "en-GB", "de-DE", "fr-FR" };

      [TestMethod]
      [DataRow("12.5m", true)]
      [DataRow("12.5M", true)]
      [DataRow("12.5", true)]
      [DataRow(" -0.25 ", true)]
      [DataRow(".5", true)]
      [DataRow("1_000.25m", true)]
      [DataRow("1e3", true)]
      [DataRow("12.1234567890123456789", true)]
      [DataRow("decimal.One", true)]
      [DataRow("decimal.Zero", true)]
      [DataRow("Decimal.MaxValue", true)]
      [DataRow("System.Decimal.MinusOne", true)]
      [DataRow("global::System.Decimal.MinValue", true)]
      [DataRow("1,234", false)]
      [DataRow("12,5", false)]
      [DataRow("1 234", false)]
      [DataRow("1_", false)]
      [DataRow("1._5", false)]
      [DataRow("1e30", false)]
      [DataRow("decimal.Two", false)]
      [DataRow("System.decimal.One", false)]
      [DataRow("abc", false)]
      public void AcceptsTheSameDecimalsInEveryCulture(string initialValue, bool valid)
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            ModelAttribute attribute = CreateDecimalAttribute(store);

            foreach (string culture in Cultures)
            {
               RunInCulture(culture, () => Assert.AreEqual(valid, attribute.IsValidInitialValue("Decimal", initialValue), $"{initialValue} in {culture}"));
            }
         }
      }

      [TestMethod]
      public void EditValidationKeepsValidDecimalsAndRejectsCultureSeparators()
      {
         foreach (string culture in Cultures)
         {
            RunInCulture(culture, () =>
            {
               using (var store = new Store(typeof(EFModelDomainModel)))
               {
                  ModelAttribute attribute = CreateDecimalAttribute(store);

                  SetInitialValue(attribute, "12.5m");
                  Assert.AreEqual("12.5m", attribute.InitialValue, culture);

                  SetInitialValue(attribute, "decimal.One");
                  Assert.AreEqual("decimal.One", attribute.InitialValue, culture);

                  // Written into C# as is, 1,234 doesn't compile, so the edit is refused.
                  SetInitialValue(attribute, "1,234");
                  Assert.AreEqual("decimal.One", attribute.InitialValue, culture);
               }
            });
         }
      }

      private static ModelAttribute CreateDecimalAttribute(Store store)
      {
         using (Transaction transaction = store.TransactionManager.BeginTransaction("Create model", true))
         {
            var model = new ModelRoot(store) { EntityFrameworkVersion = EFVersion.EFCore, EntityFrameworkPackageVersion = "11.0.1" };
            var entity = new ModelClass(store) { Name = "Row" };
            model.Classes.Add(entity);
            var attribute = new ModelAttribute(store) { Name = "Amount", Type = "Decimal" };
            entity.Attributes.Add(attribute);
            transaction.Commit();
            return attribute;
         }
      }

      private static void SetInitialValue(ModelAttribute attribute, string value)
      {
         using (Transaction transaction = attribute.Store.TransactionManager.BeginTransaction("Set initial value"))
         {
            attribute.InitialValue = value;
            transaction.Commit();
         }
      }

      private static void RunInCulture(string name, System.Action action)
      {
         CultureInfo previous = Thread.CurrentThread.CurrentCulture;
         try
         {
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(name);
            action();
         }
         finally
         {
            Thread.CurrentThread.CurrentCulture = previous;
         }
      }
   }
}
