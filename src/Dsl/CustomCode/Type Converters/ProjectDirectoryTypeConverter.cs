using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;

using EnvDTE;

using Microsoft.VisualStudio.Modeling;
using Microsoft.VisualStudio.Shell;

using Sawczyn.EFDesigner.EFModel.Extensions;

namespace Sawczyn.EFDesigner.EFModel
{
   /// <summary>
   ///    Converts a string path to a ProjectDirectory object and vice versa.
   /// </summary>
   public class ProjectDirectoryTypeConverter : TypeConverterBase
   {
      private const string DefaultLabel = "Default";
      private const string DefaultLabelPrefix = DefaultLabel + " (";
      private const string ExplicitFolderPrefix = @".\";

      private List<string> GetProjectDirectories(ProjectItems projectItems, string root)
      {
         ThreadHelper.ThrowIfNotOnUIThread();
         List<string> result = new List<string>();

         if (projectItems != null)
         {
            for (int index = 1; index <= projectItems.Count; index++)
            {
               ProjectItem item = projectItems.Item(index);
               System.Diagnostics.Debug.WriteLine(item.Name);

               if (string.Equals(item.Kind, Constants.vsProjectItemKindPhysicalFolder, StringComparison.OrdinalIgnoreCase))
               {
                  string path = root.Length > 0
                                   ? $"{root}\\{item.Name}"
                                   : item.Name;

                  System.Diagnostics.Debug.WriteLine($"Add path: {path}");
                  result.Add(path);
                  result.AddRange(GetProjectDirectories(item.ProjectItems, path));
               }
            }
         }

         return result;
      }

      /// <inheritdoc />
      public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
      {
         return sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
      }

      /// <inheritdoc />
      public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
      {
         if (!(value is string directory))
            return base.ConvertFrom(context, culture, value);

         if (IsDefaultLabel(directory))
            return string.Empty;

         if (directory.StartsWith(ExplicitFolderPrefix, StringComparison.Ordinal))
         {
            string folder = directory.Substring(ExplicitFolderPrefix.Length);
            if (IsDefaultLabel(folder))
               return folder;
         }

         return directory;
      }

      /// <inheritdoc />
      public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
      {
         if (destinationType != typeof(string) || !(value is string directory))
            return base.ConvertTo(context, culture, value, destinationType);

         if (directory.Length == 0)
            return GetDefaultLabel(context);

         // Keep a real folder with the same name distinguishable in the property grid.
         return IsDefaultLabel(directory) ? ExplicitFolderPrefix + directory : directory;
      }

      private static bool IsDefaultLabel(string value)
      {
         return string.Equals(value, DefaultLabel, StringComparison.OrdinalIgnoreCase)
                || (value.StartsWith(DefaultLabelPrefix, StringComparison.OrdinalIgnoreCase)
                    && value.EndsWith(")", StringComparison.Ordinal));
      }

      private static string GetDefaultLabel(ITypeDescriptorContext context)
      {
         string directory = null;
         switch (context?.Instance)
         {
            case ModelClass modelClass:
               directory = modelClass.DefaultOutputDirectory;
               break;
            case ModelEnum modelEnum:
               directory = modelEnum.DefaultOutputDirectory;
               break;
            case OutputLocations locations when context.PropertyDescriptor?.Name != nameof(OutputLocations.DbContext):
               directory = locations.DbContext;
               break;
         }

         return string.IsNullOrWhiteSpace(directory) ? DefaultLabel : $"{DefaultLabelPrefix}{directory})";
      }

      /// <summary>Returns a collection of standard values for the data type this type converter is designed for when provided with a format context.</summary>
      /// <param name="context">
      ///    An <see cref="T:System.ComponentModel.ITypeDescriptorContext" /> that provides a format context that can be used to extract additional information about the environment from which this converter is invoked. This parameter or properties of this parameter can be
      ///    <see langword="null" />.
      /// </param>
      /// <returns>
      ///    A <see cref="T:System.ComponentModel.TypeConverter.StandardValuesCollection" /> that holds a standard set of valid values, or
      ///    <see langword="null" /> if the data type does not support a standard set of values.
      /// </returns>
      public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
      {
         ThreadHelper.ThrowIfNotOnUIThread();
         Store store = GetStore(context?.Instance);
         DTE dte = store?.GetService(typeof( DTE )) as DTE;
         string modelFileName = store?.ModelRoot()?.GetFileName();
         Project project = string.IsNullOrWhiteSpace(modelFileName)
                              ? null
                              : dte?.Solution?.FindProjectItem(modelFileName)?.ContainingProject;

         List<string> result = new List<string> { string.Empty };
         if (project != null)
            result.AddRange(GetProjectDirectories(project.ProjectItems, ""));

         return new StandardValuesCollection(result);
      }

      /// <summary>
      ///    Returns whether the collection of standard values returned from
      ///    <see cref="M:System.ComponentModel.TypeConverter.GetStandardValues" /> is an exclusive list of possible values, using the specified context.
      /// </summary>
      /// <param name="context">An <see cref="T:System.ComponentModel.ITypeDescriptorContext" /> that provides a format context. </param>
      /// <returns>
      ///    <see langword="true" /> if the <see cref="T:System.ComponentModel.TypeConverter.StandardValuesCollection" />
      ///    returned from <see cref="M:System.ComponentModel.TypeConverter.GetStandardValues" /> is an exhaustive list of possible values;
      ///    <see langword="false" /> if other values are possible.
      /// </returns>
      public override bool GetStandardValuesExclusive(ITypeDescriptorContext context)
      {
         return true;
      }

      /// <summary>Returns whether this object supports a standard set of values that can be picked from a list, using the specified context.</summary>
      /// <param name="context">An <see cref="T:System.ComponentModel.ITypeDescriptorContext" /> that provides a format context. </param>
      /// <returns>
      ///    <see langword="true" /> if <see cref="M:System.ComponentModel.TypeConverter.GetStandardValues" /> should be called to find a common set of values the object supports; otherwise,
      ///    <see langword="false" />.
      /// </returns>
      public override bool GetStandardValuesSupported(ITypeDescriptorContext context)
      {
         return true;
      }
   }
}
