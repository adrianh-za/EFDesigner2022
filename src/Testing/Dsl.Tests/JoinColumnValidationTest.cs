using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;

using Microsoft.VisualStudio.Modeling;
using Microsoft.VisualStudio.Modeling.Validation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Sawczyn.EFDesigner.EFModel.Tests
{
   [TestClass]
   public class JoinColumnValidationTest
   {
      [TestMethod]
      [DataRow(" code_ref , edition_ref ", " tag_ref ", false, null)]
      [DataRow(null, "  \t ", false, null)]
      [DataRow("code_ref,edition_ref", "tag_code,tag_edition", true, null)]
      [DataRow("code_ref", "tag_ref", false, "End 1 (Book) requires 2 join column name(s). 1 supplied.")]
      [DataRow("code_ref,edition_ref,extra", "tag_ref", false, "End 1 (Book) requires 2 join column name(s). 3 supplied.")]
      [DataRow(null, "tag_ref", true, "End 2 (Tag) requires 2 join column name(s). 1 supplied.")]
      [DataRow(null, "tag_ref,extra", false, "End 2 (Tag) requires 1 join column name(s). 2 supplied.")]
      [DataRow("code_ref, ,edition_ref", null, false, "End 1 (Book) has an empty join column name.")]
      [DataRow("code_ref, CODE_REF ", null, false, "End 1 (Book) uses the join column name 'code_ref' more than once.")]
      public void ValidatesJoinColumnNames(string sourceColumns, string targetColumns, bool compositeTarget, string expectedError)
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            Association association = CreateAssociation(store, sourceColumns, targetColumns, compositeTarget, bidirectional: true);
            string[] errors = GetJoinColumnErrors(association);

            if (expectedError == null)
               Assert.IsEmpty(errors);
            else
               StringAssert.Contains(errors.Single(), expectedError);
         }
      }

      [TestMethod]
      [DataRow(true)]
      [DataRow(false)]
      public void RejectsAColumnNameUsedByBothEnds(bool bidirectional)
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            Association association = CreateAssociation(store, "code_ref,item_ref", " Item_Ref ", compositeTarget: false, bidirectional: bidirectional);
            string[] errors = GetJoinColumnErrors(association);

            Assert.HasCount(2, errors);
            StringAssert.Contains(errors[0], "End 1 (Book) uses the join column name 'item_ref', which the other end also uses.");
            StringAssert.Contains(errors[1], "End 2 (Tag) uses the join column name 'Item_Ref', which the other end also uses.");
         }
      }

      [TestMethod]
      [DataRow(false, "code_ref,TagsId", null, "End 1 (Book) uses the join column name 'TagsId', which is the name generated for the other end.")]
      [DataRow(false, null, "bookedition", "End 2 (Tag) uses the join column name 'bookedition', which is the name generated for the other end.")]
      [DataRow(true, "code_ref,tag_id", null, "End 1 (Book) uses the join column name 'tag_id', which is the name generated for the other end.")]
      [DataRow(true, null, "Book_Code", "End 2 (Tag) uses the join column name 'Book_Code', which is the name generated for the other end.")]
      public void RejectsAColumnNameGeneratedForTheBlankEnd(bool bidirectional, string sourceColumns, string targetColumns, string expectedError)
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            Association association = CreateAssociation(store, sourceColumns, targetColumns, compositeTarget: false, bidirectional: bidirectional);

            StringAssert.Contains(GetJoinColumnErrors(association).Single(), expectedError);
         }
      }

      [TestMethod]
      [DataRow(false, "BookCode,BookEdition", "TagsId")]
      [DataRow(true, "Book_Code,Book_Edition", "Tag_Id")]
      public void GeneratesTheNamesOfBlankEnds(bool bidirectional, string sourceColumns, string targetColumns)
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            Association association = CreateAssociation(store, null, null, compositeTarget: false, bidirectional: bidirectional);

            Assert.AreEqual(sourceColumns, string.Join(",", association.GetEffectiveJoinColumnNames(sourceEnd: true)));
            Assert.AreEqual(targetColumns, string.Join(",", association.GetEffectiveJoinColumnNames(sourceEnd: false)));

            using (Transaction transaction = store.TransactionManager.BeginTransaction("Name the source end"))
            {
               association.SourceFKColumnName = " code_ref , edition_ref ";
               transaction.Commit();
            }

            Assert.AreEqual("code_ref,edition_ref", string.Join(",", association.GetEffectiveJoinColumnNames(sourceEnd: true)));
            Assert.AreEqual(targetColumns, string.Join(",", association.GetEffectiveJoinColumnNames(sourceEnd: false)));
         }
      }

      [TestMethod]
      [DataRow(true)]
      [DataRow(false)]
      public void ReloadsAndCorrectsMismatchedListsOneEndAtATime(bool bidirectional)
      {
         string modelFile = Path.GetTempFileName();
         try
         {
            using (var store = new Store(typeof(EFModelDomainModel)))
            {
               Association association = CreateAssociation(store, "code_ref", "tag_ref,extra", compositeTarget: false, bidirectional: bidirectional);
               File.WriteAllText(modelFile, EFModelSerializationHelper.Instance.GetSerializedModelString(association.Source.ModelRoot, Encoding.UTF8));
            }

            using (var store = new Store(typeof(EFModelDomainModel)))
            {
               using (Transaction transaction = store.TransactionManager.BeginTransaction("Reload model", true))
               {
                  var result = new SerializationResult();
                  Assert.IsNotNull(EFModelSerializationHelper.Instance.LoadModel(result, store, modelFile, null, null, null));
                  Assert.IsFalse(result.Failed);
                  transaction.Commit();
               }

               Association association = store.ElementDirectory.AllElements.OfType<Association>().Single();
               Assert.HasCount(2, GetJoinColumnErrors(association));

               using (Transaction transaction = store.TransactionManager.BeginTransaction("Correct source columns"))
               {
                  association.SourceFKColumnName = "code_ref, edition_ref";
                  transaction.Commit();
               }
               StringAssert.Contains(GetJoinColumnErrors(association).Single(), "End 2 (Tag)");

               using (Transaction transaction = store.TransactionManager.BeginTransaction("Correct target columns"))
               {
                  association.TargetFKColumnName = "tag_ref";
                  transaction.Commit();
               }
               Assert.IsEmpty(GetJoinColumnErrors(association));

               using (Transaction transaction = store.TransactionManager.BeginTransaction("Enter invalid target columns"))
               {
                  association.TargetFKColumnName = "tag_ref,extra";
                  transaction.Commit();
               }
               Assert.AreEqual("tag_ref", association.TargetFKColumnName);
            }
         }
         finally
         {
            File.Delete(modelFile);
         }
      }

      [TestMethod]
      [DataRow(true, DeleteAction.Cascade, DeleteAction.None)]
      [DataRow(false, DeleteAction.None, DeleteAction.Cascade)]
      [DataRow(true, DeleteAction.Default, DeleteAction.Default)]
      public void RedrawsImplicitJoinUsingSavedDeleteActions(bool bidirectional, DeleteAction sourceAction, DeleteAction targetAction)
      {
         using (var store = new Store(typeof(EFModelDomainModel)))
         {
            Association association = CreateAssociation(store, null, null, compositeTarget: false, bidirectional: bidirectional);
            ModelRoot model = association.Source.ModelRoot;
            AssociationConnector connector;
            using (Transaction transaction = store.TransactionManager.BeginTransaction("Set up connector", true))
            {
               connector = bidirectional
                              ? (AssociationConnector)new BidirectionalConnector(store)
                              : new UnidirectionalConnector(store);
               connector.ModelElement = association;
               model.ShowCascadeDeletes = false;
               association.SourceDeleteAction = sourceAction;
               association.TargetDeleteAction = targetAction;
               transaction.Commit();
            }

            bool configuredCascade = sourceAction == DeleteAction.Cascade || targetAction == DeleteAction.Cascade;
            foreach (bool showCascade in new[] { true, false, true })
            {
               using (Transaction transaction = store.TransactionManager.BeginTransaction("Toggle cascade styling"))
               {
                  model.ShowCascadeDeletes = showCascade;
                  transaction.Commit();
               }

               bool highlighted = showCascade && configuredCascade;
               Assert.AreEqual(highlighted, connector.Color.ToArgb() == Color.Red.ToArgb());
               Assert.AreEqual(highlighted ? DashStyle.Dash : DashStyle.Solid, connector.DashStyle);
            }
         }
      }

      private static Association CreateAssociation(Store store, string sourceColumns, string targetColumns, bool compositeTarget, bool bidirectional)
      {
         using (Transaction transaction = store.TransactionManager.BeginTransaction("Create model", true))
         {
            var model = new ModelRoot(store) { EntityFrameworkVersion = EFVersion.EFCore, EntityFrameworkPackageVersion = "11.0.1" };
            var baseClass = new ModelClass(store) { Name = "Publication" };
            var source = new ModelClass(store) { Name = "Book", Superclass = baseClass };
            var target = new ModelClass(store) { Name = "Tag" };
            model.Classes.Add(baseClass);
            model.Classes.Add(source);
            model.Classes.Add(target);
            AddIdentity(baseClass, "Code");
            AddIdentity(baseClass, "Edition");
            AddIdentity(target, "Id");
            if (compositeTarget)
               AddIdentity(target, "Edition");

            Association association = bidirectional
                                         ? (Association)new BidirectionalAssociation(source, target) { SourcePropertyName = "Books" }
                                         : new UnidirectionalAssociation(source, target);
            association.TargetPropertyName = "Tags";
            association.SourceMultiplicity = Multiplicity.ZeroMany;
            association.TargetMultiplicity = Multiplicity.ZeroMany;
            association.SourceFKColumnName = sourceColumns;
            association.TargetFKColumnName = targetColumns;
            transaction.Commit();
            return association;
         }
      }

      private static void AddIdentity(ModelClass entity, string name)
      {
         entity.Attributes.Add(new ModelAttribute(entity.Store) { Name = name, Type = "Int32", IsIdentity = true });
      }

      private static string[] GetJoinColumnErrors(Association association)
      {
         var validation = new ValidationController();
         validation.Validate(association, ValidationCategories.Open);
         return validation.ErrorMessages.Where(message => message.Code == "AEJoinColumnNames").Select(message => message.Description).ToArray();
      }
   }
}
