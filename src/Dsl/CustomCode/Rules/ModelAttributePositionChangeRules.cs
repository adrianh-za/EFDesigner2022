using System.Collections.Generic;
using System.Linq;

using Microsoft.VisualStudio.Modeling;

using Sawczyn.EFDesigner.EFModel.Extensions;

namespace Sawczyn.EFDesigner.EFModel
{
   /// <summary>
   ///    Keeps explicit foreign key lists paired with their key parts when a class's identity properties are reordered,
   ///    for example by dragging a property within the class shape. Key order is property order, and FK Property Name pairs
   ///    with the key by position, so without this a reorder silently swaps which FK property references which key part.
   /// </summary>
   /// <remarks>
   ///    Inline, so each move is handled while the previous order can still be rebuilt from the event's ordinals.
   /// </remarks>
   [RuleOn(typeof(ClassHasAttributes), FireTime = TimeToFire.Inline)]
   internal class ModelAttributePositionChangeRules : RolePlayerPositionChangeRule
   {
      public override void RolePlayerPositionChanged(RolePlayerOrderChangedEventArgs e)
      {
         if (!(e.SourceElement is ModelClass keyOwner) || !(e.CounterpartRolePlayer is ModelAttribute moved))
            return;

         Store store = keyOwner.Store;

         if (store.TransactionManager.CurrentTransaction?.IsSerializing == true || ModelRoot.BatchUpdating)
            return;

         // Moving a property that isn't part of the key can't change the order of the key parts.
         if (!moved.IsIdentity || (e.OldOrdinal == e.NewOrdinal))
            return;

         List<ModelAttribute> newOwnKey = keyOwner.Attributes.Where(a => a.IsIdentity).ToList();
         List<ModelAttribute> oldOwnKey = PreviousOrder(keyOwner.Attributes.ToList(), moved, e.OldOrdinal).Where(a => a.IsIdentity).ToList();

         if (newOwnKey.SequenceEqual(oldOwnKey))
            return;

         ReorderForeignKeysTo(keyOwner, oldOwnKey);
      }

      /// <summary>Rebuilds the property order from before <paramref name="moved" /> left <paramref name="oldOrdinal" />.</summary>
      internal static List<ModelAttribute> PreviousOrder(List<ModelAttribute> current, ModelAttribute moved, int oldOrdinal)
      {
         List<ModelAttribute> previous = current.Where(a => a != moved).ToList();
         previous.Insert(System.Math.Max(0, System.Math.Min(oldOrdinal, previous.Count)), moved);
         return previous;
      }

      /// <summary>
      ///    Reorders FK Property Name on every association whose principal is <paramref name="keyOwner" />, or inherits its key,
      ///    so each FK property stays paired with the key part it referenced before the key parts defined in
      ///    <paramref name="keyOwner" /> were in <paramref name="oldOwnKey" /> order. Lists with the wrong number of names
      ///    can't be paired and are left for the AEFKWrongCount validation.
      /// </summary>
      internal static void ReorderForeignKeysTo(ModelClass keyOwner, List<ModelAttribute> oldOwnKey)
      {
         List<ModelClass> principals = keyOwner.AllSubclasses;
         principals.Add(keyOwner);

         List<Association> associations = keyOwner.Store.GetAll<Association>()
                                                   .Where(a => (a.Principal != null)
                                                            && (a.Dependent != null)
                                                            && principals.Contains(a.Principal)
                                                            && !string.IsNullOrWhiteSpace(a.FKPropertyName))
                                                   .ToList();

         foreach (Association association in associations)
         {
            List<ModelAttribute> newKey = association.Principal.AllIdentityAttributes.ToList();

            // the same key with keyOwner's own parts put back in their old order; inherited or subclass parts keep their slots
            Queue<ModelAttribute> oldParts = new Queue<ModelAttribute>(oldOwnKey);
            List<ModelAttribute> oldKey = newKey.Select(a => a.ModelClass == keyOwner && oldParts.Any() ? oldParts.Dequeue() : a).ToList();

            string[] names = association.GetForeignKeyPropertyNames();

            if ((names.Length != newKey.Count) || (oldKey.Count != newKey.Count) || oldKey.Except(newKey).Any())
               continue;

            string[] reordered = newKey.Select(part => names[oldKey.IndexOf(part)]).ToArray();

            if (!reordered.SequenceEqual(names))
               association.FKPropertyName = string.Join(",", reordered);
         }
      }
   }
}
