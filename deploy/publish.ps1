#Requires -RunAsAdministrator
<#
.SYNOPSIS
  Publishes a new version of Reparo to the local IIS site created by setup-iis.ps1.

.DESCRIPTION
  1. Builds a release (framework-dependent, win-x64) into a new folder and an EF Core migrations bundle.
  2. Backs up the database (if it exists), then applies the migrations as the administrator running this script.
  3. Grants the app pool only what it needs: db_datareader, db_datawriter and EXECUTE on the procedure
     (never db_owner, so a bug in the app cannot change the schema).
  4. Optionally fills an empty database with the made-up demo data (-SeedDemo).
  5. Points the site at the new folder, recycles the pool and checks /health. On failure it points back
     to the previous folder. Keeps the last 3 releases for rollback.
#>
param(
    [int]$Port = 8443,
    [string]$SqlServer = ".\SQLEXPRESS",
    [string]$Database = "Reparo_IIS",
    [switch]$SeedDemo
)

$ErrorActionPreference = "Stop"
$SiteName = "Reparo"
$PoolName = "Reparo"
$PoolIdentity = "IIS APPPOOL\$PoolName"
$Repo = Split-Path $PSScriptRoot -Parent
$Releases = "C:\inetpub\reparo\releases"
$Stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$Release = Join-Path $Releases $Stamp
$Bundle = Join-Path $env:TEMP "reparo-migrations-$Stamp.exe"
$AdminConnection = "Server=$SqlServer;Database=$Database;Integrated Security=true;TrustServerCertificate=true"

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Invoke-Sql([string]$database, [string]$sql, [hashtable]$parameters = @{}) {
    $c = New-Object System.Data.SqlClient.SqlConnection "Server=$SqlServer;Database=$database;Integrated Security=true;TrustServerCertificate=true"
    $c.Open()
    try {
        $cmd = $c.CreateCommand(); $cmd.CommandText = $sql; $cmd.CommandTimeout = 300
        foreach ($k in $parameters.Keys) { [void]$cmd.Parameters.AddWithValue($k, $parameters[$k]) }
        return $cmd.ExecuteScalar()
    } finally { $c.Close() }
}

Import-Module WebAdministration
if (-not (Get-Website -Name $SiteName)) { throw "No existe el sitio $SiteName. Ejecute primero deploy\setup-iis.ps1." }

Step "1. Compilar la versión $Stamp"
Push-Location $Repo
try {
    dotnet publish src/Reparo.Web -c Release -r win-x64 --self-contained false -o $Release --nologo
    if ($LASTEXITCODE) { throw "dotnet publish falló." }
    dotnet tool restore | Out-Null
    dotnet ef migrations bundle -p src/Reparo.Web -r win-x64 --self-contained -o $Bundle --force --configuration Release
    if ($LASTEXITCODE) { throw "No se pudo generar el paquete de migraciones." }
} finally { Pop-Location }

Step "2. Respaldo y migraciones de $Database"
$exists = Invoke-Sql "master" "SELECT DB_ID(@db)" @{ "@db" = $Database }
if ($exists -isnot [DBNull]) {
    $backupDir = Invoke-Sql "master" "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000))"
    $backupFile = Join-Path $backupDir "$Database-$Stamp.bak"
    Invoke-Sql "master" "DECLARE @sql nvarchar(max) = N'BACKUP DATABASE ' + QUOTENAME(@db) + N' TO DISK = @file WITH COPY_ONLY, INIT'; EXEC sp_executesql @sql, N'@file nvarchar(4000)', @file" @{ "@db" = $Database; "@file" = $backupFile } | Out-Null
    Write-Host "Respaldo: $backupFile"
} else { Write-Host "La base no existe todavía; las migraciones la crean." }
& $Bundle --connection $AdminConnection
if ($LASTEXITCODE) { throw "Las migraciones fallaron. El sitio sigue en la versión anterior." }
Remove-Item $Bundle

Step "3. Permisos mínimos para $PoolIdentity"
Invoke-Sql $Database @"
DECLARE @name nvarchar(300) = QUOTENAME(@user), @sql nvarchar(max) = N'';
IF DATABASE_PRINCIPAL_ID(@user) IS NULL SET @sql = N'CREATE USER ' + @name + N' FOR LOGIN ' + @name + N';';
SET @sql += N'ALTER ROLE db_datareader ADD MEMBER ' + @name + N';'
          + N'ALTER ROLE db_datawriter ADD MEMBER ' + @name + N';'
          + N'GRANT EXECUTE ON dbo.AnonymizeInactiveCustomers TO ' + @name + N';';
EXEC sp_executesql @sql;
"@ @{ "@user" = $PoolIdentity } | Out-Null
Write-Host "Lectura, escritura y ejecución del procedimiento; no es db_owner."

if ($SeedDemo) {
    Step "4. Datos de ejemplo"
    if (-not $env:Seed__DemoPassword) {
        $secure = Read-Host "Contraseña para las cuentas de ejemplo (12 caracteres o más)" -AsSecureString
        $env:Seed__DemoPassword = [Runtime.InteropServices.Marshal]::PtrToStringUni([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    }
    Push-Location $Release
    try {
        & .\Reparo.Web.exe --environment Production --Seed:Demo=true --Seed:Exit=true "--ConnectionStrings:Reparo=$AdminConnection"
        if ($LASTEXITCODE) { throw "El sembrador falló." }
    } finally { Pop-Location; Remove-Item Env:\Seed__DemoPassword -ErrorAction SilentlyContinue }
}

Step "5. Cambiar el sitio a la versión nueva"
$previous = (Get-Item "IIS:\Sites\$SiteName").physicalPath
Set-ItemProperty "IIS:\Sites\$SiteName" -Name physicalPath -Value $Release
Restart-WebAppPool -Name $PoolName

$healthy = $false
for ($i = 0; $i -lt 20 -and -not $healthy; $i++) {
    Start-Sleep -Seconds 2
    $code = & curl.exe -k -s -o NUL -w "%{http_code}" "https://localhost:$Port/health"
    $healthy = $code -eq "200"
}
if (-not $healthy) {
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name physicalPath -Value $previous
    Restart-WebAppPool -Name $PoolName
    throw "/health no respondió 200 (último código: $code). El sitio volvió a $previous. Revise el Visor de eventos (Aplicación)."
}
Write-Host "/health respondió 200."

Get-ChildItem $Releases -Directory | Where-Object Name -match '^\d{8}-\d{6}$' | Sort-Object Name -Descending |
    Select-Object -Skip 3 | Remove-Item -Recurse -Force

Write-Host "`nPublicado: https://localhost:$Port (versión $Stamp)" -ForegroundColor Green
