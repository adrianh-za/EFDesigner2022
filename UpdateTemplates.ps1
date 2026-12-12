$search = '(?s)^.*#region Template[\r\n]+(.+)#endregion Template.*$'

$replace = '<#@ include file="EF6ModelGenerator.ttinclude" once="true"
#><#@ include file="EFCore2ModelGenerator.ttinclude" once="true"
#><#@ include file="EFCore3ModelGenerator.ttinclude" once="true"
#><#@ include file="EFCore5ModelGenerator.ttinclude" once="true"
#><#@ include file="EFCoreModelGenerator.ttinclude" once="true"
#><#@ include file="EFModelFileManager.ttinclude" once="true"
#><#@ include file="EFModelGenerator.ttinclude" once="true"
#><#@ include file="VSIntegration.ttinclude" once="true"
#><#@ assembly name="System.Core"
#><#@ assembly name="System.Data.Linq"
#><#@ assembly name="System.Xml"
#><#@ assembly name="System.Xml.Linq"
#><#@ import namespace="System"
#><#@ import namespace="System.IO"
#><#@ import namespace="System.Globalization"
#><#@ import namespace="System.Linq"
#><#@ import namespace="System.Security"
#><#@ import namespace="System.Text"
#><#@ import namespace="System.Collections.Generic"
#><#@ import namespace="System.Diagnostics.CodeAnalysis"
#><#@ import namespace="EnvDTE"
#><#@ import namespace="System.Data.Entity.Design.PluralizationServices"
#><#@ import namespace="Microsoft.VisualStudio.TextTemplating"
#><#+
$1
#>'

$files = 
   'EF6Designer',
   'EF6ModelGenerator',
   'EFCore2ModelGenerator',
   'EFCore3ModelGenerator',
   'EFCore5ModelGenerator',
   'EFCoreDesigner',
   'EFCoreModelGenerator',
   'EFDesigner',
   'EFModelFileManager',
   'EFModelGenerator',
   'MultipleOutputHelper',
   'VSIntegration'

foreach ($f in $files) {
   try {
      "Processing $f"
      $source = Join-Path $PSScriptRoot "src\DslPackage\TextTemplates\EditingOnly\$f.cs"
      $target = Join-Path $PSScriptRoot "src\DslPackage\TextTemplates\$f.ttinclude"
      # No trailing newline: the standalone T4 host treats text after the last class feature block as output.
      $include = [regex]::Replace([IO.File]::ReadAllText($source), $search, $replace).TrimEnd("`r", "`n")
      [IO.File]::WriteAllText($target, $include)
   } catch {
      "** Did not process $f"
   }
}

"Done"


