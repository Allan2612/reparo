<#
.SYNOPSIS
  Publishes Reparo to MonsterASP.NET (shared IIS hosting) with Web Deploy.

.DESCRIPTION
  Reads the access data from deploy\monsterasp.local.json (ignored by Git; see monsterasp.example.json) and:
  1. Builds the release (framework-dependent, win-x86: the free plan's IIS runs .NET in 32-bit).
  2. Writes a web.config for the host: in-process IIS, production settings, the connection string through
     the LOCAL database server, Data Protection keys in the database, AllowedHosts = the site's host.
     These values live only in the published web.config, never in the repository.
  3. Applies the EF Core migrations through the REMOTE database server (remote access must be enabled).
  4. With -SeedDemo, fills an empty database with the made-up demo data.
  5. Syncs the files with Web Deploy (app_offline while it copies) and checks /health.

  Remote database access is only needed for steps 3 and 4: it can be disabled again afterwards.
#>
param([switch]$SeedDemo, [switch]$SkipMigrations)

$ErrorActionPreference = "Stop"
$Repo = Split-Path $PSScriptRoot -Parent
$ConfigPath = Join-Path $PSScriptRoot "monsterasp.local.json"
$MsDeploy = Join-Path $env:ProgramFiles "IIS\Microsoft Web Deploy V3\msdeploy.exe"
$Out = Join-Path $env:TEMP "reparo-monsterasp"
$Bundle = Join-Path $env:TEMP "reparo-monsterasp-migrations.exe"

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Need($value, $name) { if ([string]::IsNullOrWhiteSpace($value)) { throw "Falta '$name' en deploy\monsterasp.local.json." } }
function Xml($text) { [System.Security.SecurityElement]::Escape($text) }

if (-not (Test-Path $ConfigPath)) { throw "No existe deploy\monsterasp.local.json (copie monsterasp.example.json y complételo)." }
$c = Get-Content $ConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($pair in @(@($c.siteUrl, "siteUrl"), @($c.database.server, "database.server"), @($c.database.remoteServer, "database.remoteServer"),
                    @($c.database.name, "database.name"), @($c.database.user, "database.user"), @($c.database.password, "database.password"),
                    @($c.deploy.host, "deploy.host"), @($c.deploy.siteName, "deploy.siteName"), @($c.deploy.user, "deploy.user"), @($c.deploy.password, "deploy.password"))) {
    Need $pair[0] $pair[1]
}
if (-not (Test-Path $MsDeploy)) { throw "Falta Web Deploy. Instálelo con: winget install Microsoft.WebDeploy" }

$SiteHost = ([Uri]$c.siteUrl).Host
$db = $c.database
$AppConnection = "Server=$($db.server);Database=$($db.name);User Id=$($db.user);Password=$($db.password);Encrypt=False;MultipleActiveResultSets=True"
$AdminConnection = "Server=$($db.remoteServer);Database=$($db.name);User Id=$($db.user);Password=$($db.password);Encrypt=True;TrustServerCertificate=True"

Step "1. Compilar"
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
Push-Location $Repo
try {
    dotnet publish src/Reparo.Web -c Release -r win-x86 --self-contained false -o $Out --nologo
    if ($LASTEXITCODE) { throw "dotnet publish falló." }
} finally { Pop-Location }

Step "2. web.config del hosting (solo en el paquete publicado)"
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <location path="." inheritInChildApplications="false">
    <system.webServer>
      <handlers>
        <add name="aspNetCore" path="*" verb="*" modules="AspNetCoreModuleV2" resourceType="Unspecified" />
      </handlers>
      <aspNetCore processPath=".\Reparo.Web.exe" arguments="" stdoutLogEnabled="false" stdoutLogFile=".\logs\stdout" hostingModel="inprocess">
        <environmentVariables>
          <environmentVariable name="ASPNETCORE_ENVIRONMENT" value="Production" />
          <environmentVariable name="ConnectionStrings__Reparo" value="$(Xml $AppConnection)" />
          <environmentVariable name="DataProtection__Store" value="Database" />
          <environmentVariable name="AllowedHosts" value="$(Xml $SiteHost)" />
        </environmentVariables>
      </aspNetCore>
      <security>
        <requestFiltering removeServerHeader="true" />
      </security>
      <httpProtocol>
        <customHeaders>
          <remove name="X-Powered-By" />
        </customHeaders>
      </httpProtocol>
    </system.webServer>
  </location>
</configuration>
"@ | Set-Content (Join-Path $Out "web.config") -Encoding UTF8
Write-Host "Listo (la cadena de conexión no se imprime)."

if (-not $SkipMigrations) {
    Step "3. Migraciones por el servidor remoto"
    Push-Location $Repo
    try {
        dotnet tool restore | Out-Null
        dotnet ef migrations bundle -p src/Reparo.Web -r win-x64 --self-contained -o $Bundle --force --configuration Release
        if ($LASTEXITCODE) { throw "No se pudo generar el paquete de migraciones." }
    } finally { Pop-Location }
    & $Bundle --connection $AdminConnection
    if ($LASTEXITCODE) { throw "Las migraciones fallaron. ¿Está activo el acceso remoto de la base?" }
    Remove-Item $Bundle
}

if ($SeedDemo) {
    Step "4. Datos de ejemplo"
    Need $c.demoPassword "demoPassword"
    $env:Seed__DemoPassword = $c.demoPassword
    Push-Location $Out
    try {
        & .\Reparo.Web.exe --environment Production --Seed:Demo=true --Seed:Exit=true "--ConnectionStrings:Reparo=$AdminConnection"
        if ($LASTEXITCODE) { throw "El sembrador falló." }
    } finally { Pop-Location; Remove-Item Env:\Seed__DemoPassword -ErrorAction SilentlyContinue }
}

Step "5. Subir con Web Deploy"
$dest = "contentPath=$($c.deploy.siteName),computerName=https://$($c.deploy.host):8172/msdeploy.axd?site=$($c.deploy.siteName),userName=$($c.deploy.user),password=$($c.deploy.password),authType=Basic"
& $MsDeploy -verb:sync "-source:contentPath=$Out" "-dest:$dest" -allowUntrusted -enableRule:AppOffline -enableRule:DoNotDeleteRule -retryAttempts:3
if ($LASTEXITCODE) { throw "Web Deploy falló." }

Step "6. Comprobar"
$code = "000"
for ($i = 0; $i -lt 15 -and $code -ne "200"; $i++) {
    Start-Sleep -Seconds 3
    $code = & curl.exe -s -o NUL -w "%{http_code}" "$($c.siteUrl)/health"
}
if ($code -ne "200") { throw "/health respondió $code. Revise el panel de MonsterASP (registros del sitio)." }
Write-Host "`nPublicado: $($c.siteUrl)" -ForegroundColor Green
