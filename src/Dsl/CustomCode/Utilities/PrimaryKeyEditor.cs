using System.Collections.Generic;
using System.Linq;

using Microsoft.VisualStudio.Modeling;

using Sawczyn.EFDesigner.EFModel.Extensions;

namespace Sawczyn.EFDesigner.EFModel
{
   /// <summary>
   ///    Makes selected attributes the primary key of their classes (the Set as Primary Key command).
   /// </summary>
   public static class PrimaryKeyEditor
   {
      private sealed class KeyChange
      {
         public ModelClass ModelClass;
         public List<ModelAttribute> Selected;
         public List<ModelAttribute> Dropped;
         public List<ModelAttribute> Added;
      }

      private static List<KeyChange> GetChanges(IEnumerable<ModelAttribute> selection)
      {
         return selection.Where(a => (a != null) && !a.IsDeleted && (a.ModelClass != null))
                         .Distinct()
                         .GroupBy(a => a.ModelClass)
                         .Select(g => new KeyChange
                                      {
                                         ModelClass = g.Key,
                                         Selected = g.ToList(),
                                         Dropped = g.Key.Attributes.Where(a => a.IsIdentity && !g.Contains(a)).ToList(),
                                         Added = g.Where(a => !a.IsIdentity).ToList()
                                      })
                         .Where(c => c.Dropped.Any() || c.Added.Any())
                         .ToList();
      }

      /// <summary>
      ///    True if making the selected attributes the primary key would change at least one class.
      /// </summary>
      public static bool CanSetPrimaryKey(IEnumerable<ModelAttribute> selection)
      {
         return GetChanges(selection).Any();
      }

      /// <summary>
      ///    Describes the primary keys that would be replaced, for the user to confirm, or returns null if every current
      ///    identity property stays part of its class's key.
      /// </summary>
      public static string GetReplacementWarning(IEnumerable<ModelAttribute> selection)
      {
         List<string> lines = new List<string>();

         foreach (KeyChange change in GetChanges(selection).Where(c => c.Dropped.Any()))
         {
            ModelClass modelClass = change.ModelClass;
            string inherited = string.Join("", modelClass.AllSuperclasses.SelectMany(c => c.Attributes).Where(a => a.IsIdentity).Select(a => $"{a.Name}, "));
            string current = inherited + string.Join(", ", modelClass.Attributes.Where(a => a.IsIdentity).Select(a => a.Name));
            string proposed = inherited + string.Join(", ", modelClass.Attributes.Where(a => change.Selected.Contains(a)).Select(a => a.Name));
            string line = $"{modelClass.Name}: ({current}) becomes ({proposed}).";

            List<ModelClass> principals = modelClass.AllSubclasses;
            principals.Add(modelClass);

            List<string> associations = modelClass.Store.GetAll<Association>()
                                                  .Where(a => (a.Principal != null) && principals.Contains(a.Principal) && !string.IsNullOrWhiteSpace(a.FKPropertyName))
                                                  .Select(a => a.GetDisplayText())
                                                  .ToList();

            if (associations.Any())
               line += $" These associations set FK Property Name and will need one property per new key part: {string.Join("; ", associations)}.";

            lines.Add(line);
         }

         return lines.Any()
                   ? $"Replace the primary key?\n\n{string.Join("\n", lines)}"
                   : null;
      }

      /// <summary>
      ///    Makes the selected attributes the primary key of their classes in one undoable transaction. Identity properties
      ///    of those classes that aren't selected stop being identity properties. Keys inherited from a base class are kept.
      /// </summary>
      public static void SetPrimaryKey(IEnumerable<ModelAttribute> selection)
      {
         List<KeyChange> changes = GetChanges(selection);

         if (!changes.Any())
            return;

         Store store = changes[0].ModelClass.Store;

         using (Transaction tx = store.TransactionManager.BeginTransaction("Set as Primary Key"))
         {
            foreach (KeyChange change in changes)
            {
               foreach (ModelAttribute attribute in change.Dropped)
                  attribute.IsIdentity = false;

               foreach (ModelAttribute attribute in change.Added)
                  attribute.IsIdentity = true;
            }

            tx.Commit();
         }
      }
   }
}
