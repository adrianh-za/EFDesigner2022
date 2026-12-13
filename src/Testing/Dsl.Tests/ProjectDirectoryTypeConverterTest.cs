using System;
using System.ComponentModel;

using Microsoft.VisualStudio.Modeling;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Sawczyn.EFDesigner.EFModel.Tests
{
   [TestClass]
   public class ProjectDirectoryTypeConverterTest
   {
      [TestMethod]
      public void SelectingDefaultRestoresTheModelDirectoryForEachType()
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            ModelRoot model;
            ModelClass entity;
            ModelClass ownedType;
            ModelEnum enumeration;
            using (Transaction transaction = store.TransactionManager.BeginTransaction("Create model", true))
            {
               model = new ModelRoot(store)
               {
                  EntityFrameworkVersion = EFVersion.EFCore,
                  EntityFrameworkPackageVersion = "11.0.1",
                  EntityOutputDirectory = "Entities",
                  StructOutputDirectory = "Owned",
                  EnumOutputDirectory = "Enums"
               };
               entity = new ModelClass(store) { Name = "Book" };
               ownedType = new ModelClass(store) { Name = "Address", IsDependentType = true };
               enumeration = new ModelEnum(store) { Name = "BookStatus" };
               model.Classes.Add(entity);
               model.Classes.Add(ownedType);
               model.Enums.Add(enumeration);
               entity.OutputDirectory = "Default (Entities)";
               ownedType.OutputDirectory = "CustomOwned";
               enumeration.OutputDirectory = "CustomEnums";
               transaction.Commit();
            }

            using (Transaction transaction = store.TransactionManager.BeginTransaction("Select default directories"))
            {
               entity.OutputDirectory = SelectDefault(entity, "Default (Entities)");
               ownedType.OutputDirectory = SelectDefault(ownedType, "Default (Owned)");
               enumeration.OutputDirectory = SelectDefault(enumeration, "Default (Enums)");
               transaction.Commit();
            }

            Assert.AreEqual("Entities", entity.EffectiveOutputDirectory);
            Assert.AreEqual("Owned", ownedType.EffectiveOutputDirectory);
            Assert.AreEqual("Enums", enumeration.EffectiveOutputDirectory);
            Assert.IsTrue(entity.IsOutputDirectoryTracking);
            Assert.IsTrue(ownedType.IsOutputDirectoryTracking);
            Assert.IsTrue(enumeration.IsOutputDirectoryTracking);
         }
      }

      [TestMethod]
      [DataRow("Default")]
      [DataRow("Default (Entities)")]
      public void KeepsAnExplicitFolderWithTheSameNameAsTheDefaultLabel(string label)
      {
         var converter = new ProjectDirectoryTypeConverter();
         string explicitFolder = converter.ConvertToString(label);
         Assert.AreEqual(@".\" + label, explicitFolder);
         Assert.AreEqual(label, converter.ConvertFromString(explicitFolder));
         Assert.AreEqual("Other", converter.ConvertFromString("Other"));
         Assert.AreEqual(string.Empty, converter.ConvertFromString(label));
      }

      private static string SelectDefault(object instance, string expectedLabel)
      {
         var converter = new ProjectDirectoryTypeConverter();
         var context = new PropertyContext(instance);
         string label = converter.ConvertToString(context, string.Empty);
         Assert.AreEqual(expectedLabel, label);
         Assert.IsTrue(converter.CanConvertFrom(context, typeof(string)));
         Assert.AreEqual(string.Empty, converter.ConvertFromString(context, "Default"));

         // The property grid commits the displayed text when an item is selected.
         return (string)converter.ConvertFromString(context, label);
      }

      private sealed class PropertyContext : ITypeDescriptorContext
      {
         public PropertyContext(object instance) { Instance = instance; }
         public object Instance { get; }
         public IContainer Container => null;
         public PropertyDescriptor PropertyDescriptor => null;
         public object GetService(Type serviceType) => null;
         public bool OnComponentChanging() => true;
         public void OnComponentChanged() { }
      }
   }
}
