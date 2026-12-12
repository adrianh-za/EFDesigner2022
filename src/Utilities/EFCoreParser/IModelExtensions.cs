using System;
using System.Collections.Generic;

using Microsoft.EntityFrameworkCore.Metadata;

namespace EFCoreParser
{
   /// <summary>
   ///    Metadata helpers that compile against every EF Core version the shared parser supports (5 through 11).
   /// </summary>
   public static class IModelExtensions
   {
      public static IEntityType GetSourceType(this INavigation navigation)
      {
         return navigation.DeclaringEntityType;
      }

      public static Type Unwrap(this Type type)
      {
         if (type.IsGenericType
          && ((type.GetGenericTypeDefinition() == typeof(Nullable<>)) || (type.GetGenericTypeDefinition() == typeof(IEnumerable<>)) || (type.GetGenericTypeDefinition() == typeof(ICollection<>))))
            type = type.GetGenericArguments()[0];

         return type;
      }
   }
}
