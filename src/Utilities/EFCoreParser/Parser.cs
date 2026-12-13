using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

using Newtonsoft.Json;

using ParsingModels;

#pragma warning disable IDE0017 // Simplify object initialization

namespace EFCoreParser
{
   internal sealed class Parser : ParserBase, IDisposable
   {
      private readonly DbContext dbContext;

      public Parser(Assembly assembly, Logger logger, string dbContextTypeName) : base(logger)
      {
         Type[] contexts = assembly.GetExportedTypes()
                                   .Where(t => !t.IsAbstract && !t.ContainsGenericParameters && typeof(DbContext).IsAssignableFrom(t))
                                   .OrderBy(t => t.FullName, StringComparer.Ordinal)
                                   .ToArray();

         Type[] matches = contexts;
         if (dbContextTypeName != null)
         {
            Type fullMatch = contexts.FirstOrDefault(t => t.FullName == dbContextTypeName);
            matches = fullMatch != null
                         ? new[] { fullMatch }
                         : contexts.Where(t => t.Name == dbContextTypeName).ToArray();
         }

         if (matches.Length == 0)
            throw new ArgumentException(dbContextTypeName == null
               ? "Couldn't find a public, concrete DbContext in the assembly."
               : $"Couldn't find DbContext '{dbContextTypeName}'. Available contexts: {string.Join(", ", contexts.Select(t => t.FullName))}");

         if (matches.Length > 1)
            throw new AmbiguousMatchException($"Found more than one class derived from DbContext: {string.Join(", ", matches.Select(t => t.FullName))}");

         Type contextType = matches[0];
         log.Info($"Using contextType = {contextType.FullName}");
         dbContext = CreateFromDesignTimeFactory(contextType) ?? CreateContext(contextType);
      }

      /// <summary>
      /// Uses the application's IDesignTimeDbContextFactory, as the EF Core tools do, so the import sees the real provider.
      /// </summary>
      private DbContext CreateFromDesignTimeFactory(Type contextType)
      {
         Type factoryInterface = typeof(IDesignTimeDbContextFactory<>).MakeGenericType(contextType);
         // EF's design-time tools also find internal factories, so search every loadable type.
         Type[] types;
         try
         {
            types = contextType.Assembly.GetTypes();
         }
         catch (ReflectionTypeLoadException ex)
         {
            types = ex.Types.Where(t => t != null).ToArray();
         }

         Type factoryType = types.FirstOrDefault(t => !t.IsAbstract && factoryInterface.IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null);
         if (factoryType == null)
            return null;

         try
         {
            log.Info($"Using design-time factory {factoryType.FullName}");
            object factory = Activator.CreateInstance(factoryType);
            return (DbContext)factoryInterface.GetMethod(nameof(IDesignTimeDbContextFactory<DbContext>.CreateDbContext))
                                              .Invoke(factory, new object[] { Array.Empty<string>() });
         }
         catch (Exception ex)
         {
            log.Warn($"Design-time factory {factoryType.FullName} failed, so the context is created directly: {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}");
            return null;
         }
      }

      private DbContext CreateContext(Type contextType)
      {
         Type optionsType = typeof(DbContextOptions<>).MakeGenericType(contextType);
         ConstructorInfo constructor = contextType.GetConstructor(new[] { optionsType });
         if (constructor == null)
         {
            ConstructorInfo defaultConstructor = contextType.GetConstructor(Type.EmptyTypes);
            if (defaultConstructor == null)
               throw new MissingMethodException($"Can't find a public parameterless or DbContextOptions<{contextType.Name}> constructor.");

            return (DbContext)defaultConstructor.Invoke(null);
         }

         Type builderType = typeof(DbContextOptionsBuilder<>).MakeGenericType(contextType);
         var builder = (DbContextOptionsBuilder)Activator.CreateInstance(builderType);
         var context = (DbContext)constructor.Invoke(new object[] { builder.Options });
         try
         {
            // Give OnConfiguring a chance to select the application's actual provider.
            if (context.Database.ProviderName != null)
               return context;
         }
         catch (InvalidOperationException ex) when (ex.Message == CoreStrings.NoProviderConfigured)
         {
            // EF throws while initializing services if OnConfiguring left the provider unset.
         }
         catch
         {
            context.Dispose();
            throw;
         }

         context.Dispose();
         log.Warn($"{contextType.Name} has no database provider configured, so it is imported with the InMemory provider. "
                + "Relational details such as table names, column names and default SQL may be missing. "
                + "Configure a provider in OnConfiguring or add an IDesignTimeDbContextFactory to import them.");
         return (DbContext)constructor.Invoke(new object[] { builder.UseInMemoryDatabase("EFDesignerImport").Options });
      }

      public void Dispose() => dbContext.Dispose();

      public string Process()
      {
         IModel model = dbContext.Model;

         ModelRoot modelRoot = ProcessRoot();

         List<ModelClass> modelClasses = model.GetEntityTypes()
                                              .Where(x => !x.ClrType.IsGenericType)
                                              .Select(type => ProcessEntity(type, modelRoot))
                                              .Where(x => x != null)
                                              .ToList();

         modelRoot.Classes.AddRange(modelClasses);

         return JsonConvert.SerializeObject(modelRoot);
      }

      private ModelClass ProcessEntity(IEntityType entityType, ModelRoot modelRoot)
      {
         ModelClass result = new ModelClass();
         Type type = entityType.ClrType;

         result.Name = type.Name;
         result.Namespace = type.Namespace;
         result.IsAbstract = type.IsAbstract;

         result.BaseClass = GetTypeFullName(type.BaseType);

         result.ViewName = entityType.GetViewName();
         result.TableName = result.ViewName == null
                               ? entityType.GetTableName()
                               : null;

         result.IsDependentType = entityType.IsOwned();
         result.CustomAttributes = GetCustomAttributes(type.CustomAttributes);

         result.CustomInterfaces = type.GetInterfaces().Any()
                                      ? string.Join(",", type.GetInterfaces().Select(GetTypeFullName).Where(s => s != null))
                                      : null;

         // for a generic base class, hoist the properties up to the derived class
         IEnumerable<IProperty> properties = ((type.BaseType?.IsGenericType == true) ? entityType.GetProperties() : entityType.GetDeclaredProperties() );

         result.Properties = properties
                            .Where(p => !p.IsShadowProperty())
                            .Select(p => ProcessProperty(p, entityType, modelRoot))
                            .Where(x => x != null)
                            .ToList();



         result.UnidirectionalAssociations = GetUnidirectionalAssociations(entityType);
         GetDirectBidirectionalAssociations(entityType, result.BidirectionalAssociations);
         GetSkipAssociations(entityType, result);

         return result;
      }

      private void ProcessEnum(Type enumType, ModelRoot modelRoot)
      {
         string customAttributes = GetCustomAttributes(enumType);

         ModelEnum result = new ModelEnum();
         result.Name = enumType.Name;
         result.Namespace = enumType.Namespace;

         if (modelRoot.Enumerations.All(e => e.FullName != result.FullName))
         {
            Type underlyingType = Enum.GetUnderlyingType(enumType);
            result.IsFlags = enumType.GetTypeInfo().GetCustomAttribute(typeof(FlagsAttribute)) is FlagsAttribute;
            result.ValueType = underlyingType.Name;

            result.CustomAttributes = customAttributes.Length > 2
                                         ? customAttributes
                                         : null;

            result.Values = Enum.GetNames(enumType)
                                .Select(name => new ModelEnumValue { Name = name, Value = Convert.ChangeType(Enum.Parse(enumType, name), underlyingType).ToString() })
                                .ToList();

            modelRoot.Enumerations.Add(result);
         }
      }

      private ModelProperty ProcessProperty(IProperty propertyData, IEntityType entityType, ModelRoot modelRoot)
      {
         Type type = Nullable.GetUnderlyingType(propertyData.ClrType) ?? propertyData.ClrType;

         List<CustomAttributeData> attributes = propertyData.PropertyInfo?.CustomAttributes.ToList() ?? new List<CustomAttributeData>();

         ModelProperty result = new ModelProperty();

         if (type.IsEnum)
            ProcessEnum(type, modelRoot);

         result.TypeName = type.IsEnum
                              ? type.FullName
                              : type.Name;

         result.Name = propertyData.Name;
         result.ColumnName = GetColumnName(propertyData, entityType);
         result.IsIdentity = propertyData.IsPrimaryKey();
         result.IsIdentityGenerated = result.IsIdentity && (propertyData.ValueGenerated == ValueGenerated.OnAdd);

         CustomAttributeData requiredAttribute = attributes.FirstOrDefault(a => a.AttributeType.Name == "RequiredAttribute");
         result.Required = (bool)(requiredAttribute?.ConstructorArguments.FirstOrDefault().Value ?? !propertyData.IsNullable);
         attributes.RemoveAll(a => a.AttributeType.Name == "RequiredAttribute");

         IIndex index = propertyData.GetContainingIndexes().FirstOrDefault(i => i.Properties.Count == 1);
         result.Indexed = index != null;
         result.IndexedUnique = index?.IsUnique ?? false;
         result.IndexName = index?.GetDatabaseName();
         result.MaxStringLength = type == typeof(string) ? (propertyData.GetMaxLength() ?? 0) : 0;

         if (result.MaxStringLength == 0)
            result.MaxStringLength = ParseVarcharColumnTypeAttribute(attributes);

         attributes.RemoveAll(a => (a.AttributeType.Name == "MaxLengthAttribute")
                                || (a.AttributeType.Name == "StringLengthAttribute"));

         CustomAttributeData minLengthAttribute = attributes.FirstOrDefault(a => a.AttributeType.Name == "MinLengthAttribute");
         result.MinStringLength = (int?)minLengthAttribute?.ConstructorArguments.FirstOrDefault().Value ?? 0;
         attributes.RemoveAll(a => a.AttributeType.Name == "MinLengthAttribute");

         string customAttributes = GetCustomAttributes(attributes);

         result.CustomAttributes = customAttributes.Length > 2
                                      ? customAttributes
                                      : null;

         return result;
      }

      private ModelRoot ProcessRoot()
      {
         ModelRoot result = new ModelRoot();
         Type contextType = dbContext.GetType();

         result.EntityContainerName = contextType.Name;
         result.Namespace = contextType.Namespace;

         return result;
      }

      #region Associations

      private List<ModelUnidirectionalAssociation> GetUnidirectionalAssociations(IEntityType entityType)
      {
         List<ModelUnidirectionalAssociation> result = new List<ModelUnidirectionalAssociation>();

         foreach (INavigation navigationProperty in entityType.GetDeclaredNavigations().Where(n => n.Inverse == null))
         {
            ModelUnidirectionalAssociation association = new ModelUnidirectionalAssociation();

            association.SourceClassName = navigationProperty.DeclaringType.ClrType.Name;
            association.SourceClassNamespace = navigationProperty.DeclaringType.ClrType.Namespace;

            Type targetType = navigationProperty.TargetEntityType.ClrType.Unwrap();
            association.TargetClassName = targetType.Name;
            association.TargetClassNamespace = targetType.Namespace;

            // the property in the source class (referencing the target class)
            association.TargetPropertyTypeName = navigationProperty.ClrType.Unwrap().Name;
            association.TargetPropertyName = navigationProperty.Name;
            association.TargetMultiplicity = GetMultiplicity(navigationProperty.ForeignKey, navigationProperty.IsOnDependent);

            // the property in the target class (referencing the source class)
            association.SourceMultiplicity = GetMultiplicity(navigationProperty.ForeignKey, !navigationProperty.IsOnDependent);

            MapForeignKey(association, navigationProperty.ForeignKey);
            association.SourceRole = navigationProperty.IsOnDependent ? AssociationRole.Dependent : AssociationRole.Principal;
            association.TargetRole = navigationProperty.IsOnDependent ? AssociationRole.Principal : AssociationRole.Dependent;

            result.Add(association);
         }

         return result;
      }

      private static Multiplicity GetMultiplicity(IForeignKey foreignKey, bool pointsToPrincipal)
      {
         if (pointsToPrincipal)
            return foreignKey.IsRequired ? Multiplicity.One : Multiplicity.ZeroOne;

         if (!foreignKey.IsUnique)
            return Multiplicity.ZeroMany;

         return foreignKey.IsRequiredDependent ? Multiplicity.One : Multiplicity.ZeroOne;
      }

      private static void GetSkipAssociations(IEntityType entityType, ModelClass modelClass)
      {
         foreach (ISkipNavigation navigationProperty in entityType.GetDeclaredSkipNavigations().Where(n => !n.IsShadowProperty()))
         {
            ISkipNavigation inverse = navigationProperty.Inverse;
            ModelUnidirectionalAssociation association;

            if (inverse == null || inverse.IsShadowProperty())
            {
               association = new ModelUnidirectionalAssociation();
               modelClass.UnidirectionalAssociations.Add(association);
            }
            else
            {
               var bidirectional = new ModelBidirectionalAssociation
               {
                  SourcePropertyTypeName = inverse.ClrType.Unwrap().Name,
                  SourcePropertyName = inverse.Name
               };
               association = bidirectional;
               modelClass.BidirectionalAssociations.Add(bidirectional);
            }

            Type sourceType = entityType.ClrType.Unwrap();
            association.SourceClassName = sourceType.Name;
            association.SourceClassNamespace = sourceType.Namespace;
            association.SourceMultiplicity = Multiplicity.ZeroMany;
            association.SourceRole = AssociationRole.NotApplicable;

            Type targetType = navigationProperty.TargetEntityType.ClrType.Unwrap();
            association.TargetClassName = targetType.Name;
            association.TargetClassNamespace = targetType.Namespace;
            association.TargetPropertyTypeName = navigationProperty.ClrType.Unwrap().Name;
            association.TargetPropertyName = navigationProperty.Name;
            association.TargetMultiplicity = Multiplicity.ZeroMany;
            association.TargetRole = AssociationRole.NotApplicable;

            association.JoinTableName = navigationProperty.JoinEntityType.GetTableName();
            association.End1ColumnName = GetForeignKeyColumns(navigationProperty.ForeignKey);
            if (inverse != null)
               association.End2ColumnName = GetForeignKeyColumns(inverse.ForeignKey);
         }
      }

      private static void GetDirectBidirectionalAssociations(IEntityType entityType, List<ModelBidirectionalAssociation> result)
      {
         foreach (INavigation navigationProperty in entityType.GetDeclaredNavigations().Where(n => n.Inverse != null))
         {
            ModelBidirectionalAssociation association = new ModelBidirectionalAssociation();

            Type sourceType = navigationProperty.GetSourceType().ClrType.Unwrap();
            association.SourceClassName = sourceType.Name;
            association.SourceClassNamespace = sourceType.Namespace;

            Type targetType = navigationProperty.TargetEntityType.ClrType.Unwrap();
            association.TargetClassName = targetType.Name;
            association.TargetClassNamespace = targetType.Namespace;

            INavigation inverse = navigationProperty.Inverse;

            // the property in the source class (referencing the target class)
            association.TargetPropertyTypeName = navigationProperty.ClrType.Unwrap().Name;
            association.TargetPropertyName = navigationProperty.Name;
            association.TargetMultiplicity = GetMultiplicity(navigationProperty.ForeignKey, navigationProperty.IsOnDependent);


            // the property in the target class (referencing the source class)
            association.SourcePropertyTypeName = inverse.ClrType.Unwrap().Name;
            association.SourcePropertyName = inverse.Name;
            association.SourceMultiplicity = GetMultiplicity(navigationProperty.ForeignKey, !navigationProperty.IsOnDependent);


            MapForeignKey(association, navigationProperty.ForeignKey);

            association.SourceRole = navigationProperty.IsOnDependent ? AssociationRole.Dependent : AssociationRole.Principal;
            association.TargetRole = navigationProperty.IsOnDependent ? AssociationRole.Principal : AssociationRole.Dependent;

            result.Add(association);
         }
      }

      private static void MapForeignKey(ModelUnidirectionalAssociation association, IForeignKey foreignKey)
      {
         if (foreignKey.Properties.All(p => !p.IsShadowProperty()))
            association.ForeignKey = string.Join(",", foreignKey.Properties.Select(p => p.Name));

         association.ForeignKeyColumnName = GetForeignKeyColumns(foreignKey);
      }

      private static string GetForeignKeyColumns(IForeignKey foreignKey)
      {
         string[] columns = foreignKey.Properties.Select(p => GetColumnName(p, foreignKey.DeclaringEntityType)).ToArray();
         return columns.All(c => !string.IsNullOrEmpty(c)) ? string.Join(",", columns) : null;
      }

      private static string GetColumnName(IProperty property, IEntityType entityType)
      {
         StoreObjectIdentifier? storeObject = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table)
                                              ?? StoreObjectIdentifier.Create(entityType, StoreObjectType.View);
         return storeObject.HasValue ? property.GetColumnName(storeObject.Value) : null;
      }

      #endregion
   }
}