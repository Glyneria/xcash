[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$frontend = Join-Path $root 'frontend'
$apiProject = Join-Path $root 'backend\PhilippineWallet.Api\PhilippineWallet.Api.csproj'
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'publish'
$zip = Join-Path $artifacts 'xcash.zip'

if (!(Test-Path -LiteralPath (Join-Path $frontend 'package-lock.json'))) {
    throw 'frontend/package-lock.json is required for a reproducible npm ci build.'
}
if (!(Test-Path -LiteralPath $apiProject)) {
    throw "API project was not found: $apiProject"
}

Push-Location $frontend
try {
    npm.cmd ci
    if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }

    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { throw 'React frontend build failed.' }
} finally {
    Pop-Location
}

if (Test-Path -LiteralPath $publish) {
    Remove-Item -LiteralPath $publish -Recurse -Force
}
New-Item -ItemType Directory -Path $artifacts -Force | Out-Null

dotnet publish $apiProject --configuration Release --output $publish
if ($LASTEXITCODE -ne 0) { throw 'ASP.NET publish failed.' }

$wwwroot = Join-Path $publish 'wwwroot'
if (Test-Path -LiteralPath $wwwroot) {
    Remove-Item -LiteralPath $wwwroot -Recurse -Force
}
New-Item -ItemType Directory -Path $wwwroot -Force | Out-Null
Copy-Item -Path (Join-Path $frontend 'dist\*') -Destination $wwwroot -Recurse -Force

if (Test-Path -LiteralPath $zip) {
    Remove-Item -LiteralPath $zip -Force
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem -LiteralPath $publish -File -Recurse | ForEach-Object {
        $relativePath = $_.FullName.Substring($publish.Length).TrimStart([char[]]@('\', '/')).Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive,
            $_.FullName,
            $relativePath,
            [System.IO.Compression.CompressionLevel]::Optimal
        ) | Out-Null
    }
} finally {
    $archive.Dispose()
}

$check = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    if ($check.Entries.Count -eq 0 -or @($check.Entries | Where-Object { $_.FullName.Contains('\') }).Count -gt 0) {
        throw 'Deployment ZIP is empty or contains Windows-style path separators.'
    }
} finally {
    $check.Dispose()
}

Write-Host "Azure deployment package created: $zip"
