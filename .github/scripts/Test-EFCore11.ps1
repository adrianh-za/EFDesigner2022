$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

$root = Join-Path $PSScriptRoot '../..'
$parser = (Get-Item -LiteralPath (Join-Path $root 'src/Utilities/EFCore11Parser/bin/Release/net11.0/EFCore11Parser.dll')).FullName
$sample = Get-Item -LiteralPath (Join-Path $root 'src/Examples/EFCore/Ex7_WebApi/bin/Release/net11.0/Ex7_WebApi.dll')
$fixture = Get-Item -LiteralPath (Join-Path $root 'src/Testing/EFCore11Import/bin/Release/net11.0/EFCore11Import.dll')
$scratch = [IO.Directory]::CreateTempSubdirectory('efdesigner-efcore11-').FullName
$personContext = 'Ex1_ModelPerson.PersonModel'
$catalogContext = 'Ex7_WebApi.CatalogContext'
$previousSqlite = $env:EFDESIGNER_SQLITE
$previousSqlServer = $env:EFDESIGNER_SQLSERVER

function Read-ImportedModel([string]$contextName, [string]$inputAssembly = $sample.FullName) {
    $json = Join-Path $scratch "$contextName.json"
    & dotnet $parser $inputAssembly $json $contextName
    if ($LASTEXITCODE -ne 0) {
        throw "Parser exited with code $LASTEXITCODE for $contextName."
    }
    Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
}

try {
    $env:EFDESIGNER_SQLITE = Join-Path $scratch 'sample.db'
    # The importer only reads SQL Server model metadata.
    $env:EFDESIGNER_SQLSERVER = 'Server=localhost;Database=EFDesignerMetadata;Integrated Security=true;TrustServerCertificate=true'

    $diagnostic = & dotnet $parser $sample.FullName (Join-Path $scratch 'ambiguous.json') 2>&1 | Out-String
    if ($LASTEXITCODE -ne 6 -or -not $diagnostic.Contains($personContext) -or -not $diagnostic.Contains($catalogContext)) {
        throw "Expected both contexts in the ambiguity diagnostic. $diagnostic"
    }

    $personModel = Read-ImportedModel $personContext
    $person = $personModel.Classes | Where-Object Name -EQ 'Person'
    $personKey = $person.Properties | Where-Object IsIdentity
    if ($person.TableName -ne 'People' -or $personKey.Name -ne 'Id') {
        throw 'The Person context did not preserve its table and identity.'
    }

    $catalogModel = Read-ImportedModel $catalogContext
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

    $fixtureModel = Read-ImportedModel 'EFCore11Import.ImportContext' $fixture.FullName
    $project = $fixtureModel.Classes | Where-Object Name -EQ 'Project'
    $tag = $fixtureModel.Classes | Where-Object Name -EQ 'Tag'
    $owner = $fixtureModel.Classes | Where-Object Name -EQ 'Owner'
    $many = 0
    $one = 1
    $optional = 2

    $tags = $project.UnidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Tags'
    if ($tags.JoinTableName -ne 'ProjectTags' -or $tags.SourceMultiplicity -ne $many -or $tags.TargetMultiplicity -ne $many -or
        $project.BidirectionalAssociations.Count -ne 0 -or $tag.UnidirectionalAssociations.Count -ne 0 -or
        $tag.BidirectionalAssociations.Count -ne 0) {
        throw 'The one-sided many-to-many mapping did not import as a single unidirectional association.'
    }

    $ownerLink = $project.UnidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Owner'
    $profileLink = $owner.BidirectionalAssociations | Where-Object TargetPropertyName -EQ 'Profile'
    if ($ownerLink.SourceMultiplicity -ne $many -or $ownerLink.TargetMultiplicity -ne $one -or
        $profileLink.SourceMultiplicity -ne $one -or $profileLink.TargetMultiplicity -ne $optional) {
        throw 'The imported many-to-one or one-to-one multiplicities do not match their foreign key metadata.'
    }

    $status = $project.Properties | Where-Object Name -EQ 'Status'
    $statusEnum = $fixtureModel.Enumerations | Where-Object Name -EQ 'ProjectStatus'
    if ($status.Required -ne $false -or $status.TypeName -ne 'EFCore11Import.ProjectStatus' -or
        ($statusEnum.Values.Name -join ',') -ne 'Planned,Active') {
        throw 'The imported nullable enum property lost its nullability or enum definition.'
    }
    Write-Host 'Verified shadow skip navigations, relationship multiplicities and nullable enums.'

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
