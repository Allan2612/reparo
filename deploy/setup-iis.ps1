#Requires -RunAsAdministrator
<#
.SYNOPSIS
  One-time setup of IIS for Reparo on this machine. Safe to run again: every step checks first.

.DESCRIPTION
  1. Turns on IIS and the features the app needs.
  2. Installs the ASP.NET Core Hosting Bundle (after IIS, or the module is not registered), checked by SHA-512.
  3. Creates the "Reparo" application pool: No Managed Code, ApplicationPoolIdentity, user profile loaded
     (the Data Protection keys live there, protected with DPAPI), one worker process.
  4. Creates the folders, readable only by IIS APPPOOL\Reparo (and administrators).
  5. Creates the "Reparo" site with an HTTPS binding and a self-signed certificate for localhost.
  6. Creates the SQL Server login for IIS APPPOOL\Reparo (Windows authentication, no password).
     Database permissions are granted by publish.ps1, after the migrations create the database.

.PARAMETER Port
  HTTPS port of the site. Default 8443.

.PARAMETER TrustCertificate
  Also trust the self-signed certificate on this machine (adds it to Trusted Root). Off by default.
#>
param(
    [int]$Port = 8443,
    [string]$SqlServer = ".\SQLEXPRESS",
    [switch]$TrustCertificate
)

$ErrorActionPreference = "Stop"
$SiteName = "Reparo"
$PoolName = "Reparo"
$Root = "C:\inetpub\reparo"
$PoolIdentity = "IIS APPPOOL\$PoolName"
$BundleVersion = "10.0.15"
$BundleUrl = "https://builds.dotnet.microsoft.com/dotnet/aspnetcore/Runtime/$BundleVersion/dotnet-hosting-$BundleVersion-win.exe"
$BundleSha512 = "48dd82516cae1296fe8e6e6c0fbeb4a00033951966373bc1e8309ecd1e02f9f344db701dadb2344568d7ae86ef968439a4708fef5df3cf742d207cf585b5bf5e"

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }

Step "1. IIS"
$features = "IIS-WebServerRole", "IIS-WebServer", "IIS-CommonHttpFeatures", "IIS-StaticContent", "IIS-DefaultDocument",
            "IIS-HttpErrors", "IIS-HealthAndDiagnostics", "IIS-HttpLogging", "IIS-Security", "IIS-RequestFiltering",
            "IIS-Performance", "IIS-HttpCompressionStatic", "IIS-WebServerManagementTools", "IIS-ManagementConsole"
# Some editions lack a feature (for example the management console); those are skipped.
$missing = $features | Where-Object {
    $f = Get-WindowsOptionalFeature -Online -FeatureName $_ -ErrorAction SilentlyContinue
    $f -and $f.State -ne "Enabled"
}
if ($missing) {
    Enable-WindowsOptionalFeature -Online -FeatureName $missing -All -NoRestart | Out-Null
    Write-Host "Activadas: $($missing -join ', ')"
} else { Write-Host "IIS ya estaba activo." }

Step "2. ASP.NET Core Hosting Bundle $BundleVersion"
$module = Join-Path $env:ProgramFiles "IIS\Asp.Net Core Module\V2\aspnetcorev2.dll"
$runtime = Join-Path $env:ProgramFiles "dotnet\shared\Microsoft.AspNetCore.App\$BundleVersion"
if ((Test-Path $module) -and (Test-Path $runtime)) {
    Write-Host "Ya instalado."
} else {
    $installer = Join-Path $env:TEMP "dotnet-hosting-$BundleVersion-win.exe"
    Invoke-WebRequest $BundleUrl -OutFile $installer -UseBasicParsing
    $hash = (Get-FileHash $installer -Algorithm SHA512).Hash.ToLowerInvariant()
    if ($hash -ne $BundleSha512) { Remove-Item $installer; throw "El instalador no coincide con el hash publicado por Microsoft." }
    $p = Start-Process $installer -ArgumentList "/install", "/quiet", "/norestart" -Wait -PassThru
    if ($p.ExitCode -notin 0, 3010) { throw "El Hosting Bundle terminó con código $($p.ExitCode)." }
    Remove-Item $installer
    # Restart IIS so it loads the new module.
    net stop was /y | Out-Null
    net start w3svc | Out-Null
    Write-Host "Instalado."
}

Import-Module WebAdministration

Step "3. Grupo de aplicaciones $PoolName"
if (-not (Test-Path "IIS:\AppPools\$PoolName")) { New-WebAppPool -Name $PoolName | Out-Null }
$pool = "IIS:\AppPools\$PoolName"
Set-ItemProperty $pool -Name managedRuntimeVersion -Value ""            # No Managed Code
Set-ItemProperty $pool -Name processModel.identityType -Value 4          # ApplicationPoolIdentity
Set-ItemProperty $pool -Name processModel.loadUserProfile -Value $true   # Data Protection keys in the profile (DPAPI)
Set-ItemProperty $pool -Name processModel.setProfileEnvironment -Value $true
Set-ItemProperty $pool -Name processModel.maxProcesses -Value 1          # the rate limiter lives in memory
Set-ItemProperty $pool -Name startMode -Value "AlwaysRunning"
if ((Get-WebAppPoolState -Name $PoolName).Value -ne "Started") { Start-WebAppPool -Name $PoolName }
# The pool's virtual account SID is S-1-5-82 + the SHA-1 of its lower-case name. Using the SID works even
# before Windows can resolve the name "IIS APPPOOL\Reparo" (right after IIS is installed it often cannot).
$nameBytes = [System.Text.Encoding]::Unicode.GetBytes($PoolName.ToLowerInvariant())
$sha1 = [System.Security.Cryptography.SHA1]::Create().ComputeHash($nameBytes)
$PoolSid = New-Object System.Security.Principal.SecurityIdentifier ("S-1-5-82-" + ((0..4 | ForEach-Object { [BitConverter]::ToUInt32($sha1, $_ * 4) }) -join "-"))
Write-Host "Listo (SID $PoolSid)."

Step "4. Carpetas"
$releases = Join-Path $Root "releases"
$placeholder = Join-Path $releases "inicial"
New-Item -ItemType Directory -Force $placeholder | Out-Null
if (-not (Test-Path (Join-Path $placeholder "index.html"))) {
    Set-Content (Join-Path $placeholder "index.html") "<p>Reparo: todavía no hay una versión publicada.</p>" -Encoding UTF8
}
# Only administrators, SYSTEM and the app pool (read and execute) can see the releases.
$acl = New-Object System.Security.AccessControl.DirectorySecurity
$acl.SetAccessRuleProtection($true, $false)
$inherit = [System.Security.AccessControl.InheritanceFlags]"ContainerInherit, ObjectInherit"
# Well-known SIDs (Administrators, SYSTEM): their names change with the Windows language.
foreach ($sid in "S-1-5-32-544", "S-1-5-18") {
    $who = New-Object System.Security.Principal.SecurityIdentifier $sid
    $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($who, "FullControl", $inherit, "None", "Allow")))
}
$acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($PoolSid, "ReadAndExecute", $inherit, "None", "Allow")))
Set-Acl $Root $acl
Get-ChildItem $Root -Recurse | ForEach-Object { $_.SetAccessControl($_.GetAccessControl()) } # re-apply inheritance
Write-Host "$Root (lectura para $PoolIdentity)."

Step "5. Sitio $SiteName en https://localhost:$Port"
$cert = Get-ChildItem Cert:\LocalMachine\My | Where-Object { $_.FriendlyName -eq "Reparo localhost" -and $_.NotAfter -gt (Get-Date).AddDays(30) } | Select-Object -First 1
if (-not $cert) {
    $cert = New-SelfSignedCertificate -DnsName "localhost" -CertStoreLocation Cert:\LocalMachine\My -FriendlyName "Reparo localhost" -NotAfter (Get-Date).AddYears(2)
}
if ($TrustCertificate -and -not (Get-ChildItem Cert:\LocalMachine\Root | Where-Object Thumbprint -eq $cert.Thumbprint)) {
    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store("Root", "LocalMachine")
    $store.Open("ReadWrite"); $store.Add($cert); $store.Close()
    Write-Host "Certificado agregado a las raíces de confianza de este equipo."
}
if (-not (Get-Website -Name $SiteName)) {
    New-Website -Name $SiteName -PhysicalPath $placeholder -ApplicationPool $PoolName -Port $Port -Ssl -HostHeader "localhost" | Out-Null
}
$binding = Get-WebBinding -Name $SiteName -Protocol https
$binding.AddSslCertificate($cert.Thumbprint, "My")
Start-Website -Name $SiteName -ErrorAction SilentlyContinue
Write-Host "Sitio listo (certificado $($cert.Thumbprint))."

Step "6. Inicio de sesión de SQL Server para $PoolIdentity"
$connection = New-Object System.Data.SqlClient.SqlConnection "Server=$SqlServer;Database=master;Integrated Security=true;TrustServerCertificate=true"
$connection.Open()
$command = $connection.CreateCommand()
$command.CommandText = "IF SUSER_ID(@login) IS NULL BEGIN DECLARE @sql nvarchar(max) = N'CREATE LOGIN ' + QUOTENAME(@login) + N' FROM WINDOWS'; EXEC sp_executesql @sql; END"
[void]$command.Parameters.AddWithValue("@login", $PoolIdentity)
[void]$command.ExecuteNonQuery()
$connection.Close()
Write-Host "Listo (sin contraseña: autenticación de Windows)."

Write-Host "`nIIS preparado. Siguiente paso: .\deploy\publish.ps1" -ForegroundColor Green
