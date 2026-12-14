param([switch]$SkipBuild, [int]$Port = 5278)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
if (-not $SkipBuild) {
    Push-Location src/murmure-web
    try {
        if (-not (Test-Path node_modules)) { npm.cmd ci; if ($LASTEXITCODE -ne 0) { throw 'Installation npm impossible.' } }
        npm.cmd run build
        if ($LASTEXITCODE -ne 0) { throw 'Compilation Angular impossible.' }
    }
    finally { Pop-Location }
    New-Item -ItemType Directory -Force src/Murmure.Api/wwwroot | Out-Null
    Copy-Item src/murmure-web/dist/murmure-web/browser/* src/Murmure.Api/wwwroot -Recurse -Force
    dotnet build src/Murmure.Api --configuration Release
    if ($LASTEXITCODE -ne 0) { throw 'Compilation .NET impossible.' }
}
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Write-Host "Murmure : http://localhost:$Port (Ctrl+C pour arrêter). Mode email selon la configuration locale."
dotnet run --project src/Murmure.Api --configuration Release --no-build --no-launch-profile -- --urls "http://localhost:$Port"
