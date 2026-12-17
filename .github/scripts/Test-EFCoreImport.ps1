param([switch]$LegacyManyToOneOnly)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

$root = Join-Path $PSScriptRoot '../..'
$scratch = [IO.Directory]::CreateTempSubdirectory('efdesigner-efcore-import-').FullName
$personContext = 'Ex1_ModelPerson.PersonModel'
$catalogContext = 'Ex7_WebApi.CatalogContext'
$previousSqlite = $env:EFDESIGNER_SQLITE
$previousSqlServer = $env:EFDESIGNER_SQLSERVER

function Get-Parser([int]$version, [string]$framework) {
    $name = "EFCore${version}Parser"
    (Get-Item -LiteralPath (Join-Path $root "src/Utilities/$name/bin/Release/$framework/win-x64/publish/$name.exe")).FullName
}

function Read-ImportedModel([string]$parser, [string]$inputAssembly, [string]$contextName) {
    $json = Join-Path $scratch "$contextName.json"
    & $parser $inputAssembly $json $contextName
    if ($LASTEXITCODE -ne 0) {
        throw "$([IO.Path]::GetFileName($parser)) exited with code $LASTEXITCODE for $inputAssembly ($contextName)."
    }
    Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
}

function Test-GeneratedModel([string]$fixtureName, [string]$json, [string]$framework = 'net11.0', [string]$efVersion = '11.0.1',
                             [string]$BuildDirectory, [string]$Variant, [switch]$GenerateOnly,
                             [string]$FixtureProject = 'src/Testing/EFCoreImport/EFCoreImport.csproj') {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    $installation = & $vswhere -latest -version '[18.12,19.0)' -property installationPath
    $transform = Join-Path $installation 'Common7/IDE/TextTransform.exe'
    $dsl = Join-Path $root 'src/Dsl/bin/Release'
    $target = if ($GenerateOnly) { $efVersion } else { $framework }
    $testDirectory = Join-Path $scratch (@($fixtureName, $Variant, $target) -ne '' -join '-')
    $templates = Join-Path $testDirectory 'templates'
    [void][IO.Directory]::CreateDirectory($templates)
    # Use the shipped include files byte for byte.
    Get-ChildItem -LiteralPath (Join-Path $root 'src/DslPackage/TextTemplates') -Filter '*.ttinclude' -File |
        Copy-Item -Destination $templates

    $references = foreach ($assembly in 'Sawczyn.EFDesigner.EFModel.Dsl.dll', 'Microsoft.VisualStudio.Modeling.Sdk.dll',
        'Microsoft.VisualStudio.TextTemplating.Interfaces.10.0.dll', 'Microsoft.VisualStudio.TextTemplating.Interfaces.11.0.dll',
        'EnvDTE.dll', 'Microsoft.VisualStudio.Interop.dll') {
        '-r'
        Join-Path $dsl $assembly
    }
    $design = Get-ChildItem "$env:WINDIR/Microsoft.NET/assembly/GAC_MSIL/System.Data.Entity.Design" -Recurse -Filter 'System.Data.Entity.Design.dll' |
        Select-Object -First 1 -ExpandProperty FullName
    $template = Join-Path $root "src/Testing/EFCoreImport/$fixtureName.tt"
    $parameters = @('-a', "!!OutputDirectory!$testDirectory", '-a', "!!EFPackageVersion!$efVersion")
    if ($json) { $parameters += @('-a', "!!ModelJson!$json") }
    if ($Variant) { $parameters += @('-a', "!!Variant!$Variant") }
    & $transform -I $templates -P $dsl -r $design @references @parameters -out (Join-Path $testDirectory 'Program.cs') $template | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Could not generate the $fixtureName fixture." }
    if ($GenerateOnly) { return $testDirectory }

    # The fixture project's matching target framework supplies the EF version under test.
    $fixtureProject = [Security.SecurityElement]::Escape((Join-Path $root $FixtureProject))
    $projectDirectory = if ($BuildDirectory) { Join-Path $testDirectory $BuildDirectory } else { $testDirectory }
    $outputType = if ($BuildDirectory) { 'Library' } else { 'Exe' }
    $testProject = Join-Path $projectDirectory "$fixtureName.csproj"
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$framework</TargetFramework>
    <OutputType>$outputType</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include="$fixtureProject" /></ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $testProject
    if ($BuildDirectory) {
        & dotnet build $testProject --configuration Release
        if ($LASTEXITCODE -ne 0) { throw "The generated $fixtureName code did not compile for $framework." }
        return
    }

    # Only the .NET 11 runtime is guaranteed on the runner; older target frameworks run on it.
    $previousRollForward = $env:DOTNET_ROLL_FORWARD
    $env:DOTNET_ROLL_FORWARD = 'Major'
    try {
        & dotnet run --project $testProject --configuration Release
    } finally {
        $env:DOTNET_ROLL_FORWARD = $previousRollForward
    }
    if ($LASTEXITCODE -ne 0) { throw "The generated $fixtureName fixture did not build and verify successfully on $framework." }
    Write-Host "Verified $fixtureName$(if ($Variant) { " ($Variant)" }) on $framework with EF Core $efVersion."
}

function Assert-GeneratedManyToOne([string]$context, [string]$dependent, [string]$principal, [string]$navigation,
                                   [string]$collection, [string]$label, [bool]$required, [string]$deleteBehavior) {
    $pattern = "(?s)modelBuilder\.Entity<[^>]*\b$dependent>\(\)\s+\.HasOne<[^>]*\b$principal>\(p => p\.$navigation\)\s+\.WithMany\(p => p\.$collection\)(?<configuration>[^;]*);"
    $mapping = [regex]::Match($context, $pattern)
    if (!$mapping.Success) { throw "$label did not generate the many-to-one mapping for $dependent.$navigation." }

    $actual = [regex]::Matches($mapping.Groups['configuration'].Value, '\.(?:IsRequired|OnDelete)\([^)]*\)') |
        ForEach-Object Value
    $expected = @(
        if ($required) { '.IsRequired()' }
        if ($deleteBehavior) { ".OnDelete(DeleteBehavior.$deleteBehavior)" }
    )
    if ((($actual | Sort-Object) -join ', ') -cne (($expected | Sort-Object) -join ', ')) {
        throw "$label generated [$($actual -join ', ')] for $dependent.$navigation. Expected [$($expected -join ', ')]."
    }
}

function Test-LegacyManyToOneGeneration {
    # Exercise the older generators using T4 alone. The runtime fixture uses modern EF Core packages.
    foreach ($version in @(@('2.2.6', 'Restrict'), @('3.1.32', 'NoAction'))) {
        $efVersion, $nonCascade = $version
        foreach ($variant in 'Enforced', 'Existing', 'Legacy') {
            $enforced = $variant -eq 'Enforced'
            $label = "EF Core $efVersion ($variant)"
            $directory = Test-GeneratedModel 'GeneratedOneToOne' -efVersion $efVersion -Variant $variant -GenerateOnly
            $context = Get-Content -LiteralPath (Join-Path $directory 'OneToOneContext.generated.cs') -Raw
            $defaultBehavior = if ($enforced) { $nonCascade } else { '' }

            Assert-GeneratedManyToOne $context 'CatalogReview' 'Catalog' 'Catalog' 'Reviews' $label $enforced $defaultBehavior
            Assert-GeneratedManyToOne $context 'CatalogDraft' 'Catalog' 'Catalog' 'Drafts' $label $false ''
            Assert-GeneratedManyToOne $context 'ArticleComment' 'Article' 'ParentArticle' 'Comments' $label $enforced 'Cascade'
            Assert-GeneratedManyToOne $context 'ArticleAttachment' 'Article' 'Article' 'Attachments' $label $enforced $nonCascade
            Assert-GeneratedManyToOne $context 'OptionalArticleComment' 'Article' 'Article' 'OptionalComments' $label $false 'Cascade'
            Assert-GeneratedManyToOne $context 'OptionalArticleAttachment' 'Article' 'Article' 'OptionalAttachments' $label $false $nonCascade
            Write-Host "Verified generated many-to-one mappings on $label."
        }
    }
}

function Get-EF6Parser {
    (Get-Item -LiteralPath (Join-Path $root 'src/Utilities/EF6Parser/bin/Release/net10.0/win-x64/publish/EF6Parser.exe')).FullName
}

function Assert-ImportFixture([string]$parser, [string]$framework, [string]$fixtureProject = 'EFCoreImport', [switch]$TwoSidedManyToMany) {
    $fixture = (Get-Item -LiteralPath (Join-Path $root "src/Testing/$fixtureProject/bin/Release/$framework/EFCoreImport.dll")).FullName
    $fixtureModel = Read-ImportedModel $parser $fixture 'EFCoreImport.ImportContext'
    $project = $fixtureModel.Classes | Where-Object Name -EQ 'Project'
    $tag = $fixtureModel.Classes | Where-Object Name -EQ 'Tag'
    $owner = $fixtureModel.Classes | Where-Object Name -EQ 'Owner'
    $many = 0
    $one = 1
    $optional = 2

    if ($TwoSidedManyToMany) {
        # EF Core 6 can't map a one-sided many-to-many, so its fixture build gives Tag a Projects navigation.
        $tags = $project.BidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Tags'
        if ($tags.JoinTableName -ne 'ProjectTags' -or $tags.End1ColumnName -ne 'project_ref,project_edition' -or $tags.End2ColumnName -ne 'tag_ref' -or
            $tags.SourcePropertyName -ne 'Projects' -or $tags.SourceMultiplicity -ne $many -or $tags.TargetMultiplicity -ne $many -or
            ($project.UnidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Tags')) {
            $associations = @($project, $tag) | ForEach-Object {
                [pscustomobject]@{ Class = $_.Name; Unidirectional = $_.UnidirectionalAssociations; Bidirectional = $_.BidirectionalAssociations }
            } | ConvertTo-Json -Depth 4
            throw "$([IO.Path]::GetFileName($parser)) on ${framework}: the two-sided many-to-many mapping did not import as a bidirectional association with its join columns. $associations"
        }
    }
    else {
        $tags = $project.UnidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Tags'
        if ($tags.JoinTableName -ne 'ProjectTags' -or $tags.End1ColumnName -ne 'project_ref,project_edition' -or $tags.End2ColumnName -ne 'tag_ref' -or
            $tags.SourceMultiplicity -ne $many -or $tags.TargetMultiplicity -ne $many -or
            $project.BidirectionalAssociations.Count -ne 0 -or $tag.UnidirectionalAssociations.Count -ne 0 -or
            $tag.BidirectionalAssociations.Count -ne 0) {
            $associations = @($project, $tag) | ForEach-Object {
                [pscustomobject]@{ Class = $_.Name; Unidirectional = $_.UnidirectionalAssociations; Bidirectional = $_.BidirectionalAssociations }
            } | ConvertTo-Json -Depth 4
            throw "$([IO.Path]::GetFileName($parser)) on ${framework}: the one-sided many-to-many mapping did not import as a single unidirectional association. $associations"
        }
    }

    $ownerLink = $project.UnidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Owner'
    $profileLink = $owner.BidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Profile'
    if ($ownerLink.SourceMultiplicity -ne $many -or $ownerLink.TargetMultiplicity -ne $one -or
        $ownerLink.ForeignKey -ne 'OwnerId' -or $ownerLink.ForeignKeyColumnName -ne 'owner_ref' -or
        $profileLink.SourceMultiplicity -ne $one -or $profileLink.TargetMultiplicity -ne $optional) {
        throw 'The imported many-to-one or one-to-one multiplicities do not match their foreign key metadata.'
    }

    $status = $project.Properties | Where-Object Name -EQ 'Status'
    $statusEnum = $fixtureModel.Enumerations | Where-Object Name -EQ 'ProjectStatus'
    if ($status.Required -ne $false -or $status.TypeName -ne 'EFCoreImport.ProjectStatus' -or
        ($statusEnum.Values.Name -join ',') -ne 'Planned,Active') {
        throw 'The imported nullable enum property lost its nullability or enum definition.'
    }
    Write-Host "Verified $([IO.Path]::GetFileNameWithoutExtension($parser)) importing $framework relationships and nullable enums."
}

# An EF6 DbContext built for .NET Framework and for .NET, imported without a database or a configured connection string.
# ImportContext's parameterless constructor names an unconfigured connection; StringOnlyContext has only the string one.
function Assert-EF6Import([string]$framework, [string]$contextName) {
    $parser = Get-EF6Parser
    $fixture = (Get-Item -LiteralPath (Join-Path $root "src/Testing/EF6Import/bin/Release/$framework/EF6Import.dll")).FullName
    $model = Read-ImportedModel $parser $fixture "EF6Import.$contextName"
    $many = 0
    $one = 1
    $classes = @{}
    $model.Classes | ForEach-Object { $classes[$_.Name] = $_ }

    foreach ($name in 'Customer', 'Order', 'Product') {
        if ($classes[$name].TableName -ne "${name}s") {
            throw "EF6Parser on $framework ${contextName}: $name did not import with table ${name}s."
        }
    }

    $orders = $classes['Customer'].BidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Orders'
    if ($orders.TargetClassName -ne 'Order' -or $orders.SourceMultiplicity -ne $one -or $orders.TargetMultiplicity -ne $many -or
        $orders.SourcePropertyName -ne 'Customer') {
        throw "EF6Parser on $framework ${contextName}: the Customer-Order one-to-many did not import. $($classes['Customer'].BidirectionalAssociations | ConvertTo-Json -Depth 3)"
    }

    $products = $classes['Order'].BidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Products'
    if ($products.TargetClassName -ne 'Product' -or $products.SourceMultiplicity -ne $many -or $products.TargetMultiplicity -ne $many -or
        $products.SourcePropertyName -ne 'Orders') {
        throw "EF6Parser on $framework ${contextName}: the Order-Product many-to-many did not import. $($classes['Order'].BidirectionalAssociations | ConvertTo-Json -Depth 3)"
    }

    $status = $classes['Order'].Properties | Where-Object Name -EQ 'Status'
    $statusEnum = $model.Enumerations | Where-Object Name -EQ 'OrderStatus'
    if ($status.Required -ne $false -or $status.TypeName -ne 'EF6Import.OrderStatus' -or ($statusEnum.Values.Name -join ',') -ne 'Placed,Shipped') {
        throw "EF6Parser on $framework ${contextName}: the nullable enum property lost its nullability or enum definition."
    }
    Write-Host "Verified EF6Parser importing the $framework $contextName tables, relationships and nullable enums."
}

# A SQL Server class library built with default copy settings has its provider in its .deps.json but not in its
# build output. The EF Core 6 and 8 parsers carry the provider; the EF Core 10 parser finds it in the NuGet packages.
function Assert-SqlServerImport([string]$parser, [string]$framework) {
    $fixture = Join-Path $root "src/Testing/EFCoreImport.SqlServer/bin/Release/$framework"
    if (Test-Path -LiteralPath (Join-Path $fixture 'Microsoft.EntityFrameworkCore.SqlServer.dll')) {
        throw "The $framework SQL Server fixture copied its provider to the build output, so it no longer tests the default layout."
    }
    $model = Read-ImportedModel $parser (Get-Item -LiteralPath (Join-Path $fixture 'SqlServerImport.dll')).FullName 'SqlServerImport.SqlServerContext'
    $row = $model.Classes | Where-Object Name -EQ 'Row'
    if ($row.TableName -ne 'Rows') {
        throw "$([IO.Path]::GetFileName($parser)) did not import the $framework SQL Server class library's Row entity."
    }
    Write-Host "Verified $([IO.Path]::GetFileNameWithoutExtension($parser)) importing a $framework SQL Server class library with default copy settings."
}

try {
    Test-LegacyManyToOneGeneration
    if ($LegacyManyToOneOnly) { return }

    $sample = Get-Item -LiteralPath (Join-Path $root 'src/Examples/EFCore/Ex7_WebApi/bin/Release/net11.0/Ex7_WebApi.dll')
    $parser11 = Get-Parser 11 'net11.0'
    foreach ($framework in 'net472', 'net10.0') {
        Assert-EF6Import $framework 'ImportContext'
        Assert-EF6Import $framework 'StringOnlyContext'
    }
    $parser6 = Get-Parser 6 'net10.0'
    $parser7 = Get-Parser 7 'net10.0'
    $parser8 = Get-Parser 8 'net10.0'
    Assert-ImportFixture $parser6 'net6.0' 'EFCoreImport.Legacy' -TwoSidedManyToMany
    Assert-ImportFixture $parser7 'net7.0' 'EFCoreImport.Legacy'
    Assert-ImportFixture $parser8 'net8.0' 'EFCoreImport.Legacy'
    $parser9 = Get-Parser 9 'net10.0'
    $parser10 = Get-Parser 10 'net10.0'
    Assert-ImportFixture $parser9 'net8.0'
    Assert-ImportFixture $parser9 'net9.0'
    Assert-ImportFixture $parser10 'net10.0'
    Assert-ImportFixture $parser11 'net11.0'
    Assert-SqlServerImport $parser6 'net6.0'
    Assert-SqlServerImport $parser8 'net8.0'
    Assert-SqlServerImport $parser10 'net10.0'
    $importJson = Join-Path $scratch 'EFCoreImport.ImportContext.json'
    foreach ($target in @(@('net9.0', '9.0.23'), @('net10.0', '10.0.16'), @('net11.0', '11.0.1'))) {
        Test-GeneratedModel 'RegeneratedRelationships' $importJson $target[0] $target[1]
        Test-GeneratedModel 'GeneratedDefaultValues' $null $target[0] $target[1]
        Test-GeneratedModel 'GeneratedOneToOne' $null $target[0] $target[1]
        Test-GeneratedModel 'GeneratedOneToOne' $null $target[0] $target[1] -Variant 'Legacy'
        Test-GeneratedModel 'GeneratedOneToOne' $null $target[0] $target[1] -Variant 'Existing'
        Test-GeneratedModel 'GeneratedJoinColumns' $null $target[0] $target[1]
        Test-GeneratedModel 'GeneratedCompositeKeys' $null $target[0] $target[1]
    }
    Test-GeneratedModel 'GeneratedCompositeKeys' -Variant 'Underscore'
    # EF6 is maintenance-only; one .NET target is enough to compile its output and check the model it builds.
    Test-GeneratedModel 'GeneratedCompositeKeysEF6' -framework 'net10.0' -efVersion '6.5.2' -FixtureProject 'src/Testing/EF6Import/EF6Import.csproj'
    Test-GeneratedModel 'GeneratedLineEndings' -BuildDirectory 'EFCore'
    Test-GeneratedModel 'GeneratedDescriptions'
    Test-GeneratedModel 'GeneratedDescriptions' -framework 'net10.0' -efVersion '6.5.2' -Variant 'EF6' -FixtureProject 'src/Testing/EF6Import/EF6Import.csproj'
    Test-GeneratedModel 'GeneratedFileHeader' -GenerateOnly | Out-Null

    $wrongVersion = Join-Path $root 'src/Testing/EFCoreImport/bin/Release/net10.0/EFCoreImport.dll'
    $diagnostic = & $parser9 $wrongVersion (Join-Path $scratch 'wrong-version.json') 2>&1 | Out-String
    if ($LASTEXITCODE -ne 2 -or $diagnostic -notmatch 'references Microsoft\.EntityFrameworkCore 10\..*parser has 9\.') {
        throw "Expected an EF Core 9 parser version mismatch for an EF Core 10 assembly. $diagnostic"
    }

    $env:EFDESIGNER_SQLITE = Join-Path $scratch 'sample.db'
    # The importer only reads SQL Server model metadata.
    $env:EFDESIGNER_SQLSERVER = 'Server=localhost;Database=EFDesignerMetadata;Integrated Security=true;TrustServerCertificate=true'

    $diagnostic = & $parser11 $sample.FullName (Join-Path $scratch 'ambiguous.json') 2>&1 | Out-String
    if ($LASTEXITCODE -ne 6 -or -not $diagnostic.Contains($personContext) -or -not $diagnostic.Contains($catalogContext)) {
        throw "Expected both contexts in the ambiguity diagnostic. $diagnostic"
    }

    $personModel = Read-ImportedModel $parser11 $sample.FullName $personContext
    $person = $personModel.Classes | Where-Object Name -EQ 'Person'
    $personKey = $person.Properties | Where-Object IsIdentity
    if ($person.TableName -ne 'People' -or $personKey.Name -ne 'Id') {
        throw 'The Person context did not preserve its table and identity.'
    }

    $catalogModel = Read-ImportedModel $parser11 $sample.FullName $catalogContext
    $author = $catalogModel.Classes | Where-Object Name -EQ 'Author'
    $book = $catalogModel.Classes | Where-Object Name -EQ 'Book'
    $authorId = $author.Properties | Where-Object Name -EQ 'Id'
    $authorName = $author.Properties | Where-Object Name -EQ 'Name'
    $bookKey = @($book.Properties | Where-Object IsIdentity)
    $join = $author.BidirectionalAssociations | Where-Object JoinTableName -EQ 'AuthorBooks'
    if ($authorId.ColumnName -ne 'author_id' -or $authorName.ColumnName -ne 'display_name' -or
        ($bookKey.Name -join ',') -ne 'Code,Edition' -or $join.End1ColumnName -ne 'author_ref' -or
        $join.End2ColumnName -ne 'book_code,book_edition') {
        throw 'The Catalog context did not preserve its renamed columns or ordered composite join.'
    }
    Write-Host 'Imported both EF Core 11 contexts and verified their keys and join mappings.'

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $listener.Start()
        $port = $listener.LocalEndpoint.Port
    } finally {
        $listener.Stop()
    }
    $url = "http://127.0.0.1:$port"
    $stdout = Join-Path $scratch 'sample-out.log'
    $stderr = Join-Path $scratch 'sample-err.log'
    $server = Start-Process dotnet -ArgumentList @('"' + $sample.FullName + '"', '--urls', $url) `
        -WorkingDirectory $sample.DirectoryName -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr

    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        $ready = $false
        while (-not $server.HasExited -and [DateTime]::UtcNow -lt $deadline) {
            try {
                Invoke-RestMethod "$url/people" -TimeoutSec 2 | Out-Null
                $ready = $true
                break
            } catch {
                Start-Sleep -Milliseconds 500
            }
        }
        if (-not $ready) {
            throw 'The SQLite sample did not start in time.'
        }

        $created = Invoke-RestMethod "$url/people" -Method Post -ContentType 'application/json' `
            -Body '{"firstName":"Ada","lastName":"Lovelace"}' -TimeoutSec 10
        $saved = Invoke-RestMethod "$url/people/$($created.id)" -TimeoutSec 10
        if ($created.id -le 0 -or $saved.id -ne $created.id -or
            $saved.firstName -ne 'Ada' -or $saved.lastName -ne 'Lovelace') {
            throw 'The SQLite sample write and read did not return the expected person.'
        }
        Write-Host 'The SQLite sample wrote and read the same person.'
    } catch {
        Get-Content -LiteralPath $stdout, $stderr -ErrorAction SilentlyContinue
        throw
    } finally {
        if (-not $server.HasExited) {
            $server.Kill($true)
            $server.WaitForExit()
        }
        $server.Dispose()
    }
} finally {
    $env:EFDESIGNER_SQLITE = $previousSqlite
    $env:EFDESIGNER_SQLSERVER = $previousSqlServer
}
