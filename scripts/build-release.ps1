param(
    [Parameter(Mandatory = $true)]
    [string]$DoorpiVersion,

    [string]$UpdaterVersion = "0.1.3",
    [string]$MinUpdaterVersion = "0.1.3",
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [bool]$SelfContained = $true,
    [string]$BaseDownloadUrl = "",
    [string]$ManifestPrivateKeyPath = "",
    [long]$ManifestVersion = 0,
    [int]$ExpiresInDays = 14,
    [string]$ReleaseNotesPath = "",
    [switch]$ForceUpdate,
    [switch]$AllowRollback,
    [switch]$DevUpdatePolicy,
    [switch]$UpdaterBridge,
    [string]$BridgeDoorpiPackagePath = ""
)

$ErrorActionPreference = "Stop"

$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$artifacts = Join-Path $root "artifacts"
$publishRoot = Join-Path $artifacts "publish"
$releaseRoot = Join-Path $artifacts "release"
if ($UpdaterBridge) {
    $publishRoot = Join-Path $artifacts "publish-updater-bridge"
    $releaseRoot = Join-Path $artifacts "release-updater-bridge"
    if ($AllowRollback) { throw "O manifesto ponte nao pode autorizar downgrade." }
    if ([string]::IsNullOrWhiteSpace($BridgeDoorpiPackagePath) -or !(Test-Path -LiteralPath $BridgeDoorpiPackagePath)) {
        throw "A ponte exige -BridgeDoorpiPackagePath apontando para o ZIP real anterior do Doorpi."
    }
    $BridgeDoorpiPackagePath = (Resolve-Path -LiteralPath $BridgeDoorpiPackagePath).Path
    foreach ($outputRoot in @($publishRoot, $releaseRoot)) {
        $outputPrefix = [System.IO.Path]::GetFullPath($outputRoot).TrimEnd('\') + '\'
        if ($BridgeDoorpiPackagePath.StartsWith($outputPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Preserve o ZIP legado fora das pastas de saida que serao reconstruidas."
        }
    }
}
$doorpiPublish = Join-Path $publishRoot "Doorpi"
$updaterPublish = Join-Path $publishRoot "Updater"

if ([string]::IsNullOrWhiteSpace($BaseDownloadUrl)) {
    $BaseDownloadUrl = if ($UpdaterBridge) {
        "https://github.com/Doorpi/Doorpi/releases/download/updater-v$UpdaterVersion"
    } else { "https://github.com/Doorpi/Doorpi/releases/download/v$DoorpiVersion" }
}

$manifestVersionWasProvided = $ManifestVersion -gt 0
if (!$manifestVersionWasProvided) {
    $ManifestVersion = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
}

foreach ($previousManifestPath in @(
    (Join-Path $root "manifests\beta.json"),
    (Join-Path $artifacts "release\manifest-beta.json"),
    (Join-Path $artifacts "release-updater-bridge\manifest-beta.json")
)) {
    if (Test-Path -LiteralPath $previousManifestPath) {
        $previousManifest = Get-Content -LiteralPath $previousManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($ManifestVersion -le [long]$previousManifest.manifestVersion) {
            if ($manifestVersionWasProvided) { throw "ManifestVersion deve ser maior que a versao dos manifestos existentes." }
            $ManifestVersion = [long]$previousManifest.manifestVersion + 1
        }
    }
}
if ($ExpiresInDays -lt 1 -or $ExpiresInDays -gt 90) {
    throw "ExpiresInDays deve estar entre 1 e 90."
}

function Assert-MinimumVersion([string]$value, [string]$minimum, [string]$name) {
    if ($value -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$') {
        throw "$name invalida. Informe uma versao major.minor.patch."
    }
    $numeric = [Version]($value.Split('-')[0].Split('+')[0])
    $minimumNumeric = [Version]$minimum
    if ($numeric -lt $minimumNumeric -or ($numeric -eq $minimumNumeric -and $value.Contains('-'))) {
        throw "$name deve ser $minimum ou superior para este armazenamento."
    }
}
if (!$UpdaterBridge) { Assert-MinimumVersion $DoorpiVersion "0.4.31" "DoorpiVersion" }
Assert-MinimumVersion $MinUpdaterVersion "0.1.3" "MinUpdaterVersion"
Assert-MinimumVersion $UpdaterVersion ($MinUpdaterVersion.Split('-')[0].Split('+')[0]) "UpdaterVersion"

if ($UpdaterBridge) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $bridgeArchive = [System.IO.Compression.ZipFile]::OpenRead($BridgeDoorpiPackagePath)
    try {
        $entry = $bridgeArchive.GetEntry('package-manifest.json')
        if ($null -eq $entry) { throw "O ZIP anterior nao contem manifesto de pacote." }
        $reader = New-Object System.IO.StreamReader($entry.Open())
        try { $bridgePackage = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($bridgePackage.component -ne 'doorpi' -or $bridgePackage.version -ne $DoorpiVersion -or
            $bridgePackage.architecture -ne $Runtime -or $bridgePackage.entryPoint -ne 'Doorpi.exe' -or
            $null -eq $bridgeArchive.GetEntry('Doorpi.exe')) {
            throw "O ZIP anterior nao corresponde ao componente, versao ou arquitetura informados."
        }
        if ([Version]($DoorpiVersion.Split('-')[0]) -ge [Version]'0.4.31' -or $bridgePackage.storageSchemaVersion -gt 0) {
            throw "A ponte exige o pacote legado anterior ao cutover SQLite."
        }
    }
    finally { $bridgeArchive.Dispose() }
}

function Reset-Directory([string]$path) {
    $resolvedTarget = [System.IO.Path]::GetFullPath($path)
    $resolvedArtifacts = [System.IO.Path]::GetFullPath($artifacts).TrimEnd('\') + '\'
    if (!$resolvedTarget.StartsWith($resolvedArtifacts, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Destino de limpeza fora da pasta artifacts."
    }
    if (Test-Path $path) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
    New-Item -ItemType Directory -Path $path | Out-Null
}

function Write-Utf8NoBom([string]$path, [string]$content) {
    $encoding = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($path, $content, $encoding)
}

function Write-PackageManifest([string]$folder, [string]$component, [string]$version, [string]$entryPoint) {
    $manifest = [ordered]@{
        component = $component
        version = $version
        architecture = $Runtime
        entryPoint = $entryPoint
        createdAt = (Get-Date).ToUniversalTime().ToString("O")
    }
    if ($component -eq "doorpi") {
        $manifest["storageSchemaVersion"] = 2
        $manifest["minUpdaterVersion"] = $MinUpdaterVersion
    }

    Write-Utf8NoBom (Join-Path $folder "package-manifest.json") (($manifest | ConvertTo-Json -Depth 5) + "`n")
}

function New-UpdatePackageFromFolder([string]$folder, [string]$packagePath) {
    if (Test-Path $packagePath) {
        Remove-Item -LiteralPath $packagePath -Force
    }

    $temporaryZipPath = "$packagePath.zip"
    if (Test-Path $temporaryZipPath) {
        Remove-Item -LiteralPath $temporaryZipPath -Force
    }

    Compress-Archive -Path (Join-Path $folder "*") -DestinationPath $temporaryZipPath -Force
    Move-Item -LiteralPath $temporaryZipPath -Destination $packagePath -Force
}

function Get-Sha256([string]$path) {
    $stream = [System.IO.File]::OpenRead($path)
    $algorithm = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $algorithm.ComputeHash($stream)
        return ([BitConverter]::ToString($bytes)).Replace("-", "").ToLowerInvariant()
    }
    finally {
        $algorithm.Dispose()
        $stream.Dispose()
    }
}

function Invoke-Checked([string]$file, [string[]]$arguments) {
    & $file @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$file falhou com codigo $LASTEXITCODE."
    }
}

function Resolve-ManifestPrivateKeyPath([string]$privateKeyPath) {
    if (![string]::IsNullOrWhiteSpace($privateKeyPath)) {
        return $privateKeyPath
    }

    $answer = Read-Host "Caminho da chave privada do manifesto"
    return $answer.Trim('"')
}

function Add-SigningLine([System.Text.StringBuilder]$builder, [string]$name, [object]$value) {
    $text = if ($null -eq $value) { "" } else { [string]$value }
    $text = $text.Replace("`r", "\r").Replace("`n", "\n")
    [void]$builder.Append($name)
    [void]$builder.Append("=")
    [void]$builder.Append($text)
    [void]$builder.Append("`n")
}

function Get-ManifestUnixTime([object]$value) {
    $publishedAt = [DateTimeOffset]::Parse([string]$value)
    $epoch = [DateTimeOffset]::new(1970, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
    return [int64][Math]::Floor(($publishedAt.ToUniversalTime() - $epoch).TotalSeconds)
}

function Add-ReleaseSigningPayload([System.Text.StringBuilder]$builder, [string]$prefix, [object]$release) {
    Add-SigningLine $builder "$prefix.version" $release.version
    Add-SigningLine $builder "$prefix.downloadUrl" $release.downloadUrl
    Add-SigningLine $builder "$prefix.sha256" $release.sha256
    Add-SigningLine $builder "$prefix.sizeBytes" $release.sizeBytes
    Add-SigningLine $builder "$prefix.minUpdaterVersion" $release.minUpdaterVersion
    Add-SigningLine $builder "$prefix.forceUpdate" ($(if ($release.forceUpdate) { "true" } else { "false" }))
    Add-SigningLine $builder "$prefix.allowRollback" ($(if ($release.allowRollback) { "true" } else { "false" }))
}

function Get-ManifestField([object]$value, [string]$name) {
    if ($null -eq $value) {
        return $null
    }

    if ($value -is [System.Collections.IDictionary]) {
        return $value[$name]
    }

    $property = $value.PSObject.Properties[$name]
    if ($null -eq $property) {
        return $null
    }

    return $property.Value
}

function Get-ManifestMemberNames([object]$value) {
    if ($null -eq $value) {
        return @()
    }

    if ($value -is [System.Collections.IDictionary]) {
        return @($value.Keys | ForEach-Object { [string]$_ })
    }

    return @($value.PSObject.Properties.Name | ForEach-Object { [string]$_ })
}

function Get-ManifestSigningPayload([object]$manifest) {
    $builder = [System.Text.StringBuilder]::new()
    Add-SigningLine $builder "schemaVersion" $manifest.schemaVersion
    Add-SigningLine $builder "channel" $manifest.channel
    Add-SigningLine $builder "manifestVersion" $manifest.manifestVersion
    Add-SigningLine $builder "publishedAtUnix" (Get-ManifestUnixTime $manifest.publishedAt)
    Add-SigningLine $builder "expiresAtUnix" (Get-ManifestUnixTime $manifest.expiresAt)
    Add-SigningLine $builder "minimumSupportedManifestVersion" $manifest.minimumSupportedManifestVersion
    Add-ReleaseSigningPayload $builder "doorpi" $manifest.doorpi
    Add-ReleaseSigningPayload $builder "updater" $manifest.updater

    for ($i = 0; $i -lt $manifest.changelog.Count; $i++) {
        $entry = $manifest.changelog[$i]
        Add-SigningLine $builder "changelog.$i.version" $entry.version
        Add-SigningLine $builder "changelog.$i.title" $entry.title
        for ($itemIndex = 0; $itemIndex -lt $entry.items.Count; $itemIndex++) {
            Add-SigningLine $builder "changelog.$i.items.$itemIndex" $entry.items[$itemIndex]
        }
    }

    return $builder.ToString()
}

function Ensure-SigningKey([string]$privateKeyPath) {
    $privateKeyPath = Resolve-ManifestPrivateKeyPath $privateKeyPath

    if ([string]::IsNullOrWhiteSpace($privateKeyPath)) {
        throw "Informe -ManifestPrivateKeyPath para gerar um release assinado."
    }

    if (!(Test-Path $privateKeyPath)) {
        throw "Chave privada nao encontrada: $privateKeyPath. Use scripts\create-signing-key.ps1 uma unica vez para cria-la."
    }

    $rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider
    $rsa.PersistKeyInCsp = $false
    $rsa.FromXmlString((Get-Content $privateKeyPath -Raw))
    return $rsa
}

function Add-ManifestSignature([object]$manifest, [System.Security.Cryptography.RSA]$rsa) {
    $payload = Get-ManifestSigningPayload $manifest
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($payload)
    $signatureBytes = $rsa.SignData($bytes, [System.Security.Cryptography.CryptoConfig]::MapNameToOID("SHA256"))
    $publicXml = $rsa.ToXmlString($false)
    $keyBytes = [System.Text.Encoding]::UTF8.GetBytes($publicXml)
    $keyHash = ([System.Security.Cryptography.SHA256]::Create()).ComputeHash($keyBytes)
    $keyId = ([BitConverter]::ToString($keyHash)).Replace("-", "").Substring(0, 16).ToLowerInvariant()

    $manifest["signature"] = [ordered]@{
        algorithm = "RSA-SHA256-PKCS1"
        keyId = $keyId
        value = [Convert]::ToBase64String($signatureBytes)
    }
}

function Assert-TrustedSigningKey([System.Security.Cryptography.RSA]$rsa) {
    $publicXml = $rsa.ToXmlString($false)
    $keyHash = ([System.Security.Cryptography.SHA256]::Create()).ComputeHash([System.Text.Encoding]::UTF8.GetBytes($publicXml))
    $keyId = ([BitConverter]::ToString($keyHash)).Replace("-", "").Substring(0, 16).ToLowerInvariant()
    $trustedSource = Get-Content -LiteralPath (Join-Path $root "Doorpi.UpdateCore\TrustedUpdateKeys.cs") -Raw
    $entries = [regex]::Matches($trustedSource, '\["(?<id>[0-9a-fA-F]+)"\]\s*=\s*"(?<key><RSAKeyValue>[^\"]+</RSAKeyValue>)"')
    foreach ($entry in $entries) {
        if ($entry.Groups["id"].Value -eq $keyId -and $entry.Groups["key"].Value -eq $publicXml) { return }
    }
    throw "A chave informada nao corresponde a uma chave de producao ja confiavel. Nenhuma confianca foi alterada."
}

# Fail before deleting old artifacts or publishing if the signing identity is wrong.
$signingKey = Ensure-SigningKey $ManifestPrivateKeyPath
Assert-TrustedSigningKey $signingKey

$updateTests = Join-Path $root "Doorpi.UpdateCore.Tests\Doorpi.UpdateCore.Tests.csproj"
foreach ($testProjectName in @('Doorpi.Persistence.Tests', 'Doorpi.UpdateCore.Tests', 'Doorpi.Storage.Tests', 'Doorpi.Control.Tests', 'Doorpi.ProfileSync.Tests', 'Doorpi.Steam.Tests', 'Doorpi.Browser.Tests', 'Doorpi.Boot.Tests', 'Doorpi.Themes.Tests')) {
    $testProject = Join-Path $root "$testProjectName\$testProjectName.csproj"
    if (!(Test-Path -LiteralPath $testProject)) { throw "Teste obrigatorio de release ausente: $testProjectName." }
    Invoke-Checked 'dotnet' @('build', $testProject, '-c', 'Release', '-m:1', '-nr:false', '-p:UseSharedCompilation=false')
    Invoke-Checked 'dotnet' @('run', '--no-build', '--project', $testProject, '-c', 'Release')
}
foreach ($frontendCheck in @('Test-FrontendIntegrity.cjs', 'Test-BootIntroLifecycle.cjs', 'Test-WebPermissionSettings.cjs', 'Test-SteamAccountSettings.cjs', 'Test-SteamSyncReconciliation.cjs')) {
    Invoke-Checked 'node' @((Join-Path $root "scripts\$frontendCheck"))
}

Reset-Directory $publishRoot
Reset-Directory $releaseRoot

$selfContainedArg = if ($SelfContained) { "true" } else { "false" }
$devPolicyArgs = if ($DevUpdatePolicy) { @("-p:DoorpiAllowDevUpdatePolicy=true") } else { @() }

$doorpiPublishArgs = @(
    "publish", (Join-Path $root "Doorpi\Doorpi.csproj"),
    "-c", $Configuration,
    "-r", $Runtime,
    "--self-contained", $selfContainedArg,
    "-p:PublishSingleFile=false",
    "-p:Version=$DoorpiVersion",
    "-o", $doorpiPublish
) + $devPolicyArgs
if (!$UpdaterBridge) {
    Invoke-Checked "dotnet" $doorpiPublishArgs
    if (!(Get-ChildItem -LiteralPath $doorpiPublish -Recurse -File -Filter "e_sqlite3.dll")) {
        throw "A publicacao do Doorpi nao contem a biblioteca nativa SQLite exigida."
    }
    foreach ($sound in @("achievement.wav", "achievement-platinum.wav")) {
        $soundPath = Join-Path $doorpiPublish "wwwroot\sounds\$sound"
        if (!(Test-Path -LiteralPath $soundPath -PathType Leaf) -or (Get-Item -LiteralPath $soundPath).Length -eq 0) {
            throw "A publicacao do Doorpi nao contem o som de conquista $sound."
        }
    }
}

$updaterPublishArgs = @(
    "publish", (Join-Path $root "DoorpiUpdater\DoorpiUpdater.csproj"),
    "-c", $Configuration,
    "-r", $Runtime,
    "--self-contained", $selfContainedArg,
    "-p:PublishSingleFile=false",
    "-p:Version=$UpdaterVersion",
    "-o", $updaterPublish
) + $devPolicyArgs
Invoke-Checked "dotnet" $updaterPublishArgs
if (!(Get-ChildItem -LiteralPath $updaterPublish -Recurse -File -Filter "e_sqlite3.dll")) {
    throw "A publicacao do atualizador nao contem a biblioteca nativa SQLite exigida."
}

$publishedData = Join-Path $doorpiPublish "Data"
if (Test-Path $publishedData) {
    Remove-Item -LiteralPath $publishedData -Recurse -Force
}

if (!$UpdaterBridge) { Write-PackageManifest $doorpiPublish "doorpi" $DoorpiVersion "Doorpi.exe" }
Write-PackageManifest $updaterPublish "updater" $UpdaterVersion "Updater.exe"

$doorpiPackageName = "doorpi-$DoorpiVersion.doorpiupdate.zip"
$updaterPackageName = "updater-$UpdaterVersion.doorpiupdate.zip"
$doorpiPackage = Join-Path $releaseRoot $doorpiPackageName
$updaterPackage = Join-Path $releaseRoot $updaterPackageName

if ($UpdaterBridge) {
    Copy-Item -LiteralPath $BridgeDoorpiPackagePath -Destination $doorpiPackage
} else { New-UpdatePackageFromFolder $doorpiPublish $doorpiPackage }
New-UpdatePackageFromFolder $updaterPublish $updaterPackage

$doorpiHash = Get-Sha256 $doorpiPackage
$updaterHash = Get-Sha256 $updaterPackage
$doorpiSize = (Get-Item $doorpiPackage).Length
$updaterSize = (Get-Item $updaterPackage).Length
$publishedAt = (Get-Date).ToUniversalTime()
$expiresAt = $publishedAt.AddDays($ExpiresInDays)

$releaseTitle = "Doorpi $DoorpiVersion"
$releaseItems = @("Descreva as mudanças desta versão.")
$releaseLocales = [ordered]@{
    "pt-BR" = [ordered]@{ title = $releaseTitle; items = @($releaseItems) }
    "en" = [ordered]@{ title = $releaseTitle; items = @($releaseItems) }
}
$hasLocalizedReleaseNotes = $false
if (![string]::IsNullOrWhiteSpace($ReleaseNotesPath) -and (Test-Path $ReleaseNotesPath)) {
    $notes = Get-Content $ReleaseNotesPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($notes.title) {
        $releaseTitle = [string]$notes.title
    }
    if ($notes.items) {
        $releaseItems = @($notes.items | ForEach-Object { [string]$_ })
    }

    if ($notes.locales) {
        $hasLocalizedReleaseNotes = $true
        $releaseLocales = [ordered]@{}
        foreach ($localeProperty in $notes.locales.PSObject.Properties) {
            $locale = $localeProperty.Value
            $releaseLocales[$localeProperty.Name] = [ordered]@{
                title = [string]$locale.title
                items = @($locale.items | ForEach-Object { [string]$_ })
            }
        }
    }
}

if (!$hasLocalizedReleaseNotes) {
    $releaseLocales["pt-BR"] = [ordered]@{ title = $releaseTitle; items = @($releaseItems) }
    $releaseLocales["en"] = [ordered]@{ title = $releaseTitle; items = @($releaseItems) }
}

if ($releaseLocales.Contains("pt-BR")) {
    $releaseTitle = [string]$releaseLocales["pt-BR"].title
    $releaseItems = @($releaseLocales["pt-BR"].items)
}

$draftManifest = [ordered]@{
    schemaVersion = 1
    channel = "beta"
    manifestVersion = $ManifestVersion
    publishedAt = $publishedAt.ToString("O")
    expiresAt = $expiresAt.ToString("O")
    minimumSupportedManifestVersion = 1
    doorpi = [ordered]@{
        version = $DoorpiVersion
        downloadUrl = "$BaseDownloadUrl/$doorpiPackageName"
        sha256 = $doorpiHash
        sizeBytes = $doorpiSize
        minUpdaterVersion = $MinUpdaterVersion
        forceUpdate = [bool]$ForceUpdate
        allowRollback = [bool]$AllowRollback
    }
    updater = [ordered]@{
        version = $UpdaterVersion
        downloadUrl = "$BaseDownloadUrl/$updaterPackageName"
        sha256 = $updaterHash
        sizeBytes = $updaterSize
        forceUpdate = [bool]$ForceUpdate
        allowRollback = [bool]$AllowRollback
    }
    changelog = @(
        [ordered]@{
            version = $DoorpiVersion
            title = $releaseTitle
            items = $releaseItems
            locales = $releaseLocales
        }
    )
}

if ($null -ne $signingKey) {
    Add-ManifestSignature $draftManifest $signingKey
}

$manifestPath = Join-Path $releaseRoot "manifest-beta.json"
Write-Utf8NoBom $manifestPath (($draftManifest | ConvertTo-Json -Depth 10) + "`n")
try {
    $validationArgs = @("run", "--no-build", "--project", $updateTests, "-c", "Release", "--", "--validate-manifest", $manifestPath, $releaseRoot)
    if ($UpdaterBridge) { $validationArgs += '--updater-bridge' }
    Invoke-Checked "dotnet" $validationArgs
}
catch {
    Remove-Item -LiteralPath $manifestPath -Force
    throw
}
$signingKey.Dispose()

Write-Host ""
Write-Host "Release gerado em: $releaseRoot"
Write-Host "Doorpi pacote:  $doorpiPackage"
Write-Host "Doorpi SHA:     $doorpiHash"
Write-Host "Updater pacote: $updaterPackage"
Write-Host "Updater SHA:    $updaterHash"
Write-Host "Manifesto:   $manifestPath"
