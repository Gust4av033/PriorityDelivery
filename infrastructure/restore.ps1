param([Parameter(Mandatory=$true)][string]$BackupFile, [Parameter(Mandatory=$true)][string]$NewDatabase)
$ErrorActionPreference = 'Stop'
if ($NewDatabase -notmatch '^priority_restore_[a-z0-9_]+$') { throw 'Restaure únicamente a una base nueva priority_restore_<nombre>.' }
$source = (Resolve-Path -LiteralPath $BackupFile).Path
if (!(Test-Path -LiteralPath "$source.sha256")) { throw 'Falta el archivo SHA256 del respaldo.' }
if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne (Get-Content -LiteralPath "$source.sha256").Trim()) { throw 'El checksum no coincide.' }
$compose = @('compose','--env-file',"$PSScriptRoot/../.env",'-f',"$PSScriptRoot/compose.yaml")
& docker @compose exec -T db createdb -U priority $NewDatabase
if ($LASTEXITCODE -ne 0) { throw 'No se creó la base nueva. Nunca se sobrescribe una existente.' }
& docker @compose cp $source db:/tmp/priority-restore.dump
if ($LASTEXITCODE -ne 0) { throw 'Falló la copia del respaldo.' }
& docker @compose exec -T db pg_restore -U priority --exit-on-error --no-owner -d $NewDatabase /tmp/priority-restore.dump
if ($LASTEXITCODE -ne 0) { throw 'Restauración fallida; inspeccione la base nueva antes de cualquier cambio.' }
Write-Output "Restaurado en $NewDatabase. Verifique conteos, PostGIS y cotizaciones antes de cambiar la conexión."
