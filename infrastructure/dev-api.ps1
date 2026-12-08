param([switch]$Initialize)
$ErrorActionPreference = 'Stop'
$repoPath = Split-Path $PSScriptRoot -Parent
Set-Location -LiteralPath $repoPath
$localConfigPath = Join-Path $repoPath '.local/development.json'
if (Test-Path -LiteralPath $localConfigPath) {
    $localConfig = Get-Content -LiteralPath $localConfigPath -Raw | ConvertFrom-Json
    if (!$env:ConnectionStrings__Database) { $env:ConnectionStrings__Database = $localConfig.connectionString }
    if (!$env:Bootstrap__Email) { $env:Bootstrap__Email = $localConfig.email }
    if (!$env:Bootstrap__Password) { $env:Bootstrap__Password = $localConfig.password }
}
if (!$env:ConnectionStrings__Database) { throw 'Configure ConnectionStrings__Database antes de iniciar.' }
$sdk = Join-Path $repoPath '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $sdk) {
    $env:DOTNET_ROOT = Join-Path $repoPath '.tools/dotnet'
    $env:DOTNET_CLI_HOME = Join-Path $repoPath '.tools/dotnet-home'
    $env:NUGET_PACKAGES = Join-Path $repoPath '.tools/nuget'
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
} else { $sdk = (Get-Command dotnet -ErrorAction Stop).Source }
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5080'
$env:DataProtection__KeysPath = Join-Path $repoPath '.local/keys'
if ($Initialize) {
    & $sdk run --project backend/PriorityDelivery.Api -- --migrate --bootstrap
    if ($LASTEXITCODE -ne 0) { throw 'Migración/bootstrap falló.' }
}
& $sdk run --project backend/PriorityDelivery.Api --no-launch-profile
exit $LASTEXITCODE
