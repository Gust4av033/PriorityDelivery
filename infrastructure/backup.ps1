param([string]$OutputDirectory = "$PSScriptRoot/backups")
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
$target = Join-Path $OutputDirectory "priority-$stamp.dump"
# pg_dump escribe en el contenedor; docker cp preserva binarios en todas las versiones de PowerShell.
docker compose --env-file "$PSScriptRoot/../.env" -f "$PSScriptRoot/compose.yaml" exec -T db pg_dump -U priority -d priority_delivery -Fc -f /tmp/priority-backup.dump
if ($LASTEXITCODE -ne 0) { throw 'Falló pg_dump.' }
docker compose --env-file "$PSScriptRoot/../.env" -f "$PSScriptRoot/compose.yaml" cp db:/tmp/priority-backup.dump $target
if ($LASTEXITCODE -ne 0) { throw 'Falló la copia del respaldo.' }
$hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
Set-Content -LiteralPath "$target.sha256" -Value $hash
Write-Output "Respaldo creado: $target"
