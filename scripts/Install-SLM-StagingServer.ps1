#requires -Version 5.1
#requires -RunAsAdministrator
<#
.SYNOPSIS
  Prepare un site IIS Staging sur un serveur autonome neuf.
.DESCRIPTION
  Les composants IIS, SQL Server, le Hosting Bundle et les outils de publication
  doivent etre installes au prealable. Le script ne telecharge aucun logiciel,
  ne touche pas a WMSvc et ne supprime ni n'ecrase de ressources existantes.
  Consultez documentation\Preproduction.md avant de l'executer.
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
param(
	[Parameter(Mandatory = $true)]
	[ValidateNotNullOrEmpty()]
	[string] $HostName,

	[Parameter(Mandatory = $true)]
	[ValidatePattern('^[0-9A-Fa-f]{40}$')]
	[string] $CertificateThumbprint,

	[Parameter(Mandatory = $true)]
	[ValidateNotNullOrEmpty()]
	[string] $PublishedPath,

	[Parameter(Mandatory = $true)]
	[ValidateNotNullOrEmpty()]
	[string] $AllowedRemoteAddress,

	[ValidatePattern('^[A-Za-z0-9_]{1,16}$')]
	[string] $SqlInstanceName = 'SQLEXPRESS',

	[ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,127}$')]
	[string] $DatabaseName = 'ServerLifecycleManager_Staging',

	[ValidatePattern('^[A-Za-z0-9_-]{1,64}$')]
	[string] $SiteName = 'ServerLifecycleManager-Staging',

	[ValidatePattern('^[A-Za-z0-9_-]{1,64}$')]
	[string] $AppPoolName = 'ServerLifecycleManager-Staging',

	[ValidateRange(1, 65535)]
	[int] $HttpsPort = 443
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

function Invoke-LocalSql {
	param([string] $Query)
	$connection = New-Object System.Data.SqlClient.SqlConnection
	$connection.ConnectionString = "Server=$sqlServer;Database=master;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connection Timeout=30"
	try {
		$connection.Open()
		$command = $connection.CreateCommand()
		$command.CommandTimeout = 120
		$command.CommandText = $Query
		[void] $command.ExecuteNonQuery()
	}
	finally {
		$connection.Dispose()
	}
}

if ((Get-CimInstance Win32_OperatingSystem).ProductType -eq 1) {
	throw 'Ce script est reserve a Windows Server ; il ne modifie pas un poste client.'
}
if ((Get-CimInstance Win32_ComputerSystem).PartOfDomain) {
	throw 'Ce script est reserve a un serveur autonome en groupe de travail.'
}
if ($HostName -ne $HostName.Trim() -or [Uri]::CheckHostName($HostName) -ne [UriHostNameType]::Dns) {
	throw 'HostName doit etre un nom DNS valide, sans port ni adresse IP.'
}
foreach ($entry in $AllowedRemoteAddress.Split(',')) {
	$parts = $entry.Trim().Split('/')
	$address = $null
	$prefix = 0
	if ($parts.Count -gt 2 -or -not [Net.IPAddress]::TryParse($parts[0], [ref]$address)) {
		throw 'AllowedRemoteAddress accepte uniquement des adresses IP ou sous-reseaux CIDR explicites, separes par des virgules.'
	}
	if ($parts.Count -eq 2) {
		$maxPrefix = if ($address.AddressFamily -eq [Net.Sockets.AddressFamily]::InterNetwork) { 32 } else { 128 }
		if (-not [int]::TryParse($parts[1], [ref]$prefix) -or $prefix -lt 1 -or $prefix -gt $maxPrefix) {
			throw 'Le prefixe CIDR doit etre valide et ne peut pas couvrir toutes les adresses.'
		}
	}
}
$publishedDirectory = (Resolve-Path -LiteralPath $PublishedPath -ErrorAction Stop).Path
if (-not (Test-Path -LiteralPath $publishedDirectory -PathType Container)) {
	throw 'PublishedPath doit designer le dossier publie du site.'
}
$webConfigPath = Join-Path $publishedDirectory 'web.config'
$dllPath = Join-Path $publishedDirectory 'ServerLifecycleManager.Web.dll'
if (-not (Test-Path -LiteralPath $webConfigPath -PathType Leaf) -or -not (Test-Path -LiteralPath $dllPath -PathType Leaf)) {
	throw "Publiez prealablement l'application dans PublishedPath ; web.config et ServerLifecycleManager.Web.dll sont requis."
}
[xml] $webConfig = Get-Content -LiteralPath $webConfigPath -Raw
$variables = @($webConfig.SelectNodes('//aspNetCore/environmentVariables/environmentVariable[@name="ASPNETCORE_ENVIRONMENT"]'))
if ($variables.Count -ne 1 -or $variables[0].GetAttribute('value') -ne 'Staging') {
	throw 'Le web.config publie doit contenir exactement ASPNETCORE_ENVIRONMENT=Staging. Configurez EnvironmentName dans le profil de publication.'
}
$certificate = Get-Item -LiteralPath "Cert:\LocalMachine\My\$CertificateThumbprint" -ErrorAction Stop
if (-not $certificate.HasPrivateKey -or $certificate.NotAfter -le (Get-Date) -or $certificate.NotBefore -gt (Get-Date)) {
	throw 'Le certificat HTTPS doit etre valide et posseder une cle privee.'
}
Write-Warning 'Verifiez que le certificat est approuve par les clients et que son SAN contient le nom DNS choisi.'

Import-Module ServerManager
$requiredFeatures = @('Web-Server', 'Web-Windows-Auth', 'Web-Mgmt-Console')
$missingFeatures = @($requiredFeatures | Where-Object { -not (Get-WindowsFeature -Name $_).Installed })
if ($missingFeatures.Count -gt 0) {
	throw "Fonctionnalites IIS manquantes : $($missingFeatures -join ', '). Installez-les puis relancez."
}
Import-Module WebAdministration
if (-not (Get-Module -ListAvailable -Name NetSecurity)) { throw 'Le module NetSecurity est requis.' }
Import-Module NetSecurity
if (-not (Get-Command dotnet.exe -ErrorAction SilentlyContinue)) { throw 'Le runtime .NET et le Hosting Bundle IIS sont requis.' }
$hostingModule = Join-Path $env:ProgramFiles 'IIS\Asp.Net Core Module\V2\aspnetcorev2.dll'
if (-not (Test-Path -LiteralPath $hostingModule -PathType Leaf)) { throw 'Installez le Hosting Bundle .NET 10 apres IIS.' }
$runtimes = & dotnet.exe --list-runtimes
if ($LASTEXITCODE -ne 0 -or -not ($runtimes | Where-Object { $_ -match '^Microsoft\.AspNetCore\.App 10\.' })) {
	throw 'Le runtime ASP.NET Core 10 est introuvable.'
}
$sqlServiceName = if ($SqlInstanceName -eq 'MSSQLSERVER') { 'MSSQLSERVER' } else { 'MSSQL$' + $SqlInstanceName }
$sqlServer = if ($SqlInstanceName -eq 'MSSQLSERVER') { '.' } else { ".\$SqlInstanceName" }
$sqlService = Get-Service -Name $sqlServiceName -ErrorAction Stop
if ($sqlService.Status -ne 'Running') { throw "Le service SQL $sqlServiceName doit etre demarre." }
if (Test-Path -LiteralPath "IIS:\AppPools\$AppPoolName") { throw "Le pool $AppPoolName existe deja ; aucune modification automatique." }
if (Get-Website -Name $SiteName -ErrorAction SilentlyContinue) { throw "Le site $SiteName existe deja ; aucune modification automatique." }
$bindingInformation = '*:{0}:{1}' -f $HttpsPort, $HostName
if (Get-WebBinding -Protocol https | Where-Object { $_.bindingInformation -match (':{0}:' -f $HttpsPort) }) {
	throw "Une liaison HTTPS existe deja sur le port $HttpsPort ; verifiez les conflits HTTP.sys avant toute modification."
}
$firewallName = "SLM-Staging-$SiteName-HTTPS"
if (Get-NetFirewallRule -Name $firewallName -ErrorAction SilentlyContinue) { throw "La regle de pare-feu $firewallName existe deja." }
$groups = @('SLM_Admin', 'SLM_Technicien', 'SLM_Exploitation', 'SLM_Demandeur', 'SLM_Validateur')
$poolLogin = "IIS APPPOOL\$AppPoolName"
$escapedLogin = $poolLogin.Replace("'", "''")
$loginIdentifier = $poolLogin.Replace(']', ']]')
$databaseIdentifier = $DatabaseName.Replace(']', ']]')
$checkSql = "IF DB_ID(N'$DatabaseName') IS NOT NULL THROW 50000, 'La base existe deja.', 1; IF SUSER_ID(N'$escapedLogin') IS NOT NULL THROW 50001, 'Le login IIS existe deja.', 1;"
Invoke-LocalSql -Query $checkSql

Write-Host "Plan : site $SiteName, pool $AppPoolName, https://$HostName`:$HttpsPort/, base locale $DatabaseName."
Write-Warning 'Le dossier publie et les ressources existantes ne sont pas ecrases. Aucun utilisateur ne sera ajoute aux groupes.'
if (-not $PSCmdlet.ShouldProcess("$env:COMPUTERNAME / $SiteName", 'Creer les ressources IIS, SQL et pare-feu Staging')) { return }

foreach ($group in $groups) {
	if (-not (Get-LocalGroup -Name $group -ErrorAction SilentlyContinue)) {
		New-LocalGroup -Name $group -Description "Server Lifecycle Manager - $group" | Out-Null
	}
}
New-WebAppPool -Name $AppPoolName | Out-Null
Set-ItemProperty "IIS:\AppPools\$AppPoolName" -Name managedRuntimeVersion -Value ''
Set-ItemProperty "IIS:\AppPools\$AppPoolName" -Name processModel.identityType -Value 'ApplicationPoolIdentity'
Set-ItemProperty "IIS:\AppPools\$AppPoolName" -Name processModel.loadUserProfile -Value $true
& icacls.exe $publishedDirectory /grant "IIS AppPool\${AppPoolName}:(OI)(CI)(RX)" | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Echec des droits de lecture du pool sur le dossier publie.' }
New-Website -Name $SiteName -PhysicalPath $publishedDirectory -ApplicationPool $AppPoolName -Port $HttpsPort -HostHeader $HostName -Ssl | Out-Null
Stop-Website -Name $SiteName
$binding = Get-WebBinding -Name $SiteName -Protocol https | Where-Object { $_.bindingInformation -eq $bindingInformation }
if (-not $binding) { throw 'Liaison HTTPS introuvable apres creation du site.' }
Set-WebBinding -Name $SiteName -BindingInformation $bindingInformation -PropertyName sslFlags -Value 1
$binding = Get-WebBinding -Name $SiteName -Protocol https | Where-Object { $_.bindingInformation -eq $bindingInformation }
$binding.AddSslCertificate($CertificateThumbprint, 'My')
Set-WebConfigurationProperty -PSPath 'IIS:\' -Location $SiteName -Filter 'system.webServer/security/authentication/windowsAuthentication' -Name enabled -Value $true
Set-WebConfigurationProperty -PSPath 'IIS:\' -Location $SiteName -Filter 'system.webServer/security/authentication/anonymousAuthentication' -Name enabled -Value $false
New-NetFirewallRule -Name $firewallName -DisplayName "$SiteName HTTPS" -Direction Inbound -Action Allow -Protocol TCP -LocalPort $HttpsPort -RemoteAddress $AllowedRemoteAddress | Out-Null
Invoke-LocalSql -Query "CREATE DATABASE [$databaseIdentifier];"
Invoke-LocalSql -Query "CREATE LOGIN [$loginIdentifier] FROM WINDOWS;"
Invoke-LocalSql -Query "USE [$databaseIdentifier]; CREATE USER [$loginIdentifier] FOR LOGIN [$loginIdentifier]; ALTER ROLE [db_owner] ADD MEMBER [$loginIdentifier];"
Start-Website -Name $SiteName
Write-Host "Site et base crees. Instance SQL : $sqlServer ; base : $DatabaseName."
Write-Warning "Ajoutez manuellement un administrateur au groupe SLM_Admin, configurez le DNS, les ACL et les certificats, puis appliquez les migrations depuis l'application."
Write-Warning 'La base existe deja : le pool dispose de db_owner sur cette base mais pas de CREATE DATABASE. Verifiez les droits et sauvegardez avant les migrations.'
Write-Warning 'Le script ne configure ni Web Deploy/WMSvc ni les cles Data Protection. Verifiez leur persistance, la restriction reseau et les secrets avant toute utilisation.'
