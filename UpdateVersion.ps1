<#
.SYNOPSIS
   Sets the designer version in every file that carries it, or checks that they all agree.

.DESCRIPTION
   The version appears in DslDefinition.dsl, the VSIX manifest, the assembly attributes, the checked-in
   designer code (DomainClasses.cs, SerializationHelper.cs, Constants.cs) and the "// EFDesigner v" header of
   every EditingOnly source and packaged .ttinclude. The release workflow refuses to publish when the VSIX,
   DSL and assembly versions disagree, and Windows Build runs this script with -Check on every pull request.

   Only the version text changes. Each file keeps its encoding, byte order mark and line endings, and a file
   whose version is already current is not rewritten.

.PARAMETER Version
   The version to set, as major.minor.build.revision.

.PARAMETER Next
   Adds one to the revision of the current version. All stamps must agree first.

.PARAMETER Check
   Changes nothing. Lists every stamp and exits with code 1 if any differs from the VSIX manifest version, or if
   changelog.txt has no non-empty entry for that version (the release workflow refuses to publish without one).

.EXAMPLE
   ./UpdateVersion.ps1 -Next
   Bumps 5.0.0.7 to 5.0.0.8 everywhere.

.EXAMPLE
   ./UpdateVersion.ps1 -Version 5.1.0.0

.EXAMPLE
   ./UpdateVersion.ps1
   Copies the version in DslDefinition.dsl (for example after editing it in the DSL designer) to every other file.

.EXAMPLE
   ./UpdateVersion.ps1 -Check
#>
[CmdletBinding(DefaultParameterSetName = 'FromDsl')]
param(
   [Parameter(ParameterSetName = 'Set', Mandatory)]
   [ValidatePattern('^\d+\.\d+\.\d+\.\d+$')]
   [string] $Version,

   [Parameter(ParameterSetName = 'Next', Mandatory)]
   [switch] $Next,

   [Parameter(ParameterSetName = 'Check', Mandatory)]
   [switch] $Check
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$ver = '\d+\.\d+\.\d+\.\d+'

# Each rule finds the version text itself (lookarounds keep the surrounding text out of the match).
# Count is the number of matches the file must have. Part 0-3 marks a rule that holds one component of the version.
$rules = @(
   @{ Path = 'src/Dsl/DslDefinition.dsl'; Pattern = '(?<=<Dsl\b[^>]*\sMajorVersion=")\d+(?=")'; Part = 0 }
   @{ Path = 'src/Dsl/DslDefinition.dsl'; Pattern = '(?<=<Dsl\b[^>]*\sMinorVersion=")\d+(?=")'; Part = 1 }
   @{ Path = 'src/Dsl/DslDefinition.dsl'; Pattern = '(?<=<Dsl\b[^>]*\sBuild=")\d+(?=")'; Part = 2 }
   @{ Path = 'src/Dsl/DslDefinition.dsl'; Pattern = '(?<=<Dsl\b[^>]*\sRevision=")\d+(?=")'; Part = 3 }
   @{ Path = 'src/DslPackage/source.extension.vsixmanifest'; Pattern = "(?<=<Identity\b[^>]*\sVersion="")$ver(?="")" }
   @{ Path = 'src/Dsl/GeneratedCode/DomainClasses.cs'; Pattern = "(?<=\bconst string DSLVersion = "")$ver(?="")" }
   @{ Path = 'src/Dsl/GeneratedCode/SerializationHelper.cs'; Pattern = "(?<=rootElementSettings\.Version = new global::System\.Version\("")$ver(?=""\))" }
   @{ Path = 'src/Dsl/GeneratedCode/SerializationHelper.cs'; Pattern = "(?<=expectedVersion = new global::System\.Version\("")$ver(?=""\))" }
   @{ Path = 'src/DslPackage/GeneratedCode/Constants.cs'; Pattern = "(?<=\bconst string ProductVersion = "")$ver(?="")" }
)

# The assembly attributes, written as [assembly: ...] or [assembly : ...].
foreach ($file in 'src/Dsl/Properties/AssemblyInfo.cs',
                  'src/DslPackage/Properties/AssemblyInfo.cs',
                  'src/Utilities/ParsingModels/AssemblyInfo.cs',
                  'src/Utilities/EF6Parser/Properties/AssemblyInfo.cs') {
   foreach ($attribute in 'AssemblyVersion', 'AssemblyFileVersion') {
      $rules += @{ Path = $file; Pattern = "(?<=\[assembly\s*:\s*$attribute\s*\(\s*"")$ver(?=""\s*\)\s*\])" }
   }
}

# The "// EFDesigner v..." header of the template sources and the packaged .ttinclude files UpdateTemplates.ps1 makes from them.
$headerPattern = "(?<=// EFDesigner v)$ver\b"
$templates = Get-ChildItem -File -Path (Join-Path $root 'src/DslPackage/TextTemplates/EditingOnly') -Filter *.cs
$templates += Get-ChildItem -File -Path (Join-Path $root 'src/DslPackage/TextTemplates') -Filter *.ttinclude
$headerFiles = 0
foreach ($template in $templates | Sort-Object FullName) {
   $count = [regex]::Matches([IO.File]::ReadAllText($template.FullName), $headerPattern).Count
   if ($count) {
      $rules += @{ Path = $template.FullName.Substring($root.Length + 1).Replace('\', '/'); Pattern = $headerPattern; Count = $count }
      $headerFiles++
   }
}
if (-not $headerFiles) { throw 'No template has an "// EFDesigner v" header. The header pattern needs updating.' }

$utf8Bom = [byte[]](0xEF, 0xBB, 0xBF)
$files = @{}

function Read-SourceFile([string] $path) {
   if (-not $files.ContainsKey($path)) {
      $full = Join-Path $root $path
      if (-not (Test-Path -LiteralPath $full)) { throw "$path was not found." }
      $bytes = [IO.File]::ReadAllBytes($full)
      $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
      $offset = if ($hasBom) { 3 } else { 0 }
      # A file that isn't valid UTF-8 (some still hold Windows-1252 text) is read as Latin-1, which round-trips every byte.
      $encoding = [Text.UTF8Encoding]::new($false, $true)
      try { $text = $encoding.GetString($bytes, $offset, $bytes.Length - $offset) }
      catch [Text.DecoderFallbackException] { $encoding = [Text.Encoding]::GetEncoding(28591); $text = $encoding.GetString($bytes) }
      $files[$path] = @{ Full = $full; Bom = $hasBom; Encoding = $encoding; Text = $text; Original = $text }
   }
   $files[$path]
}

# Reads every stamp and fails if a rule doesn't match the expected number of times.
$stamps = foreach ($rule in $rules) {
   $file = Read-SourceFile $rule.Path
   $found = [regex]::Matches($file.Text, $rule.Pattern)
   $expected = if ($rule.ContainsKey('Count')) { $rule.Count } else { 1 }
   if ($found.Count -ne $expected) {
      throw "$($rule.Path): expected $expected match(es) of $($rule.Pattern), found $($found.Count)."
   }
   foreach ($m in $found) {
      [pscustomobject]@{ Path = $rule.Path; Part = $rule['Part']; Value = $m.Value }
   }
}

# DslDefinition.dsl holds the version as four attributes.
$dslParts = $stamps | Where-Object { $null -ne $_.Part } | Sort-Object Part | ForEach-Object Value
$dslVersion = $dslParts -join '.'
$report = @([pscustomobject]@{ Path = 'src/Dsl/DslDefinition.dsl'; Value = $dslVersion }) +
          @($stamps | Where-Object { $null -eq $_.Part } | Select-Object Path, Value)
$manifestVersion = ($report | Where-Object Path -eq 'src/DslPackage/source.extension.vsixmanifest').Value

# Returns why the release workflow would reject changelog.txt for $v, or nothing. Mirrors its checks in release.yml:
# a heading line equal to the version (or without a trailing ".0") followed by at least one non-blank indented line.
function Get-ChangelogProblem([string] $v) {
   $headings = @($v, ($v -replace '\.0$', '')) | Select-Object -Unique
   $lines = [IO.File]::ReadAllLines((Join-Path $root 'changelog.txt'))
   $start = -1
   for ($i = 0; $i -lt $lines.Count; $i++) {
      if ($headings -contains $lines[$i].Trim()) { $start = $i; break }
   }
   if ($start -lt 0) { return "changelog.txt has no entry for $v. The release workflow needs one." }
   for ($i = $start + 1; $i -lt $lines.Count; $i++) {
      if ($lines[$i] -match '^\S') { break }
      if ($lines[$i].Trim()) { return }
   }
   "The changelog.txt entry for $v is empty. The release workflow needs at least one line."
}

if ($Check) {
   $report | Group-Object Value | ForEach-Object {
      "{0}  {1} stamp(s)" -f $_.Name, $_.Count
   }
   $mismatches = @($report | Where-Object Value -ne $manifestVersion)
   if ($mismatches) {
      foreach ($m in $mismatches) {
         $message = "Version $($m.Value) does not match the VSIX version $manifestVersion."
         if ($env:GITHUB_ACTIONS) { Write-Host "::error file=$($m.Path)::$message" } else { Write-Host "$($m.Path): $message" }
      }
      exit 1
   }
   "All $($report.Count) stamps are $manifestVersion."
   # The release workflow refuses to publish without a changelog entry, so a missing one fails the check before merge.
   $problem = Get-ChangelogProblem $manifestVersion
   if ($problem) {
      if ($env:GITHUB_ACTIONS) { Write-Host "::error file=changelog.txt::$problem" } else { Write-Host $problem }
      exit 1
   }
   "changelog.txt has an entry for $manifestVersion."
   exit 0
}

switch ($PSCmdlet.ParameterSetName) {
   'Set' { $target = $Version }
   'FromDsl' { $target = $dslVersion }
   'Next' {
      $distinct = @($report.Value | Select-Object -Unique)
      if ($distinct.Count -ne 1) {
         throw "The stamps disagree ($($distinct -join ', ')). Set one with -Version, or run -Check to see where."
      }
      $p = $distinct[0].Split('.')
      $target = '{0}.{1}.{2}.{3}' -f $p[0], $p[1], $p[2], ([int]$p[3] + 1)
   }
}

# Normalizes each component (5.01 is written as 5.1) and rejects values the VSIX and assembly versions can't hold.
$targetParts = $target.Split('.') | ForEach-Object {
   $n = [int]$_
   if ($n -gt 65534) { throw "Version component $n is larger than 65534." }
   $n
}
$target = $targetParts -join '.'

foreach ($rule in $rules) {
   $file = $files[$rule.Path]
   $replacement = if ($null -ne $rule['Part']) { [string]$targetParts[$rule.Part] } else { $target }
   $file.Text = [regex]::Replace($file.Text, $rule.Pattern, { param($m) $replacement })
}

$changed = 0
foreach ($path in $files.Keys | Sort-Object) {
   $file = $files[$path]
   if ($file.Text -cne $file.Original) {
      $body = $file.Encoding.GetBytes($file.Text)
      $bytes = if ($file.Bom -and $file.Encoding -is [Text.UTF8Encoding]) { $utf8Bom + $body } else { $body }
      [IO.File]::WriteAllBytes($file.Full, [byte[]]$bytes)
      "Updated $path"
      $changed++
   }
}

"Version $target`: $changed of $($files.Count) files changed, $($report.Count) stamps."
$problem = Get-ChangelogProblem $target
if ($problem) { Write-Warning "$problem Add it before running -Check." }
