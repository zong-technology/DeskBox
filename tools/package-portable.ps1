param(
    [string]$Executable = 'dist\DeskBox.exe',
    [string]$InstallReport = 'dist\installer-qa\install-report.json',
    [string]$OutputDir = 'dist\installer'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$exe = (Resolve-Path -LiteralPath $Executable).Path
$reportPath = (Resolve-Path -LiteralPath $InstallReport).Path
$output = [IO.Path]::GetFullPath((Join-Path $root $OutputDir))
New-Item -ItemType Directory -Path $output -Force | Out-Null

$versionInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
$version = $versionInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') { throw ('Unexpected candidate version: ' + $version) }
$payloadHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
if ($report.Result -ne 'PASS' -or $report.Version -ne $version -or
    $report.SourceSHA256.ToLowerInvariant() -ne $payloadHash -or $report.Count -lt 80 -or $report.NativeChecks -lt 1) {
    throw 'Portable packaging requires a passing install report for this exact executable hash and version.'
}

$setup = Join-Path $output ('DeskBox-' + $version + '-Setup.exe')
if (-not (Test-Path -LiteralPath $setup)) { throw 'The verified setup package is missing.' }
$setupHash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
$sourceCommit = $env:GITHUB_SHA
if (-not $sourceCommit) { $sourceCommit = (& git rev-parse HEAD | Out-String).Trim() }
$runUrl = if ($env:GITHUB_RUN_ID -and $env:GITHUB_REPOSITORY) {
    'https://github.com/' + $env:GITHUB_REPOSITORY + '/actions/runs/' + $env:GITHUB_RUN_ID
} else { '' }
$manifest = [ordered]@{
    Product = 'DeskBox'
    Version = $version
    FileVersion = $versionInfo.FileVersion
    SourceCommit = $sourceCommit
    WindowsRun = $runUrl
    PackagedAtUTC = [DateTime]::UtcNow.ToString('o')
    Platform = 'Windows x64 / .NET Framework 4.8+'
    NativeAndInstallerVerified = $true
    PortablePayloadMatchesInstalledExecutable = $true
    PortableLaunchReceipt = 'PORTABLE-LAUNCH.json'
    VerificationResult = $report.Result
    InstallChecks = [int]$report.Count
    NativeChecks = [int]$report.NativeChecks
    PayloadSHA256 = $payloadHash
    SetupSHA256 = $setupHash
}
$manifestJson = $manifest | ConvertTo-Json -Depth 5

$portableName = 'DeskBox-' + $version + '-Portable.zip'
$portable = Join-Path $output $portableName
$tempBase = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [IO.Path]::GetTempPath() }
$stageRoot = Join-Path $tempBase ('deskbox-portable-' + [Guid]::NewGuid().ToString('N'))
$stage = Join-Path $stageRoot 'DeskBox'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
try {
    Copy-Item -LiteralPath $exe -Destination (Join-Path $stage 'DeskBox.exe')
    New-Item -ItemType Directory -Path (Join-Path $stage 'tools') | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'install-document-skills.ps1') -Destination (Join-Path $stage 'tools')
    Copy-Item -LiteralPath (Join-Path $root 'docs\WINDOWS-INSTALL.md') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $root 'packaging\RELEASE-NOTES.md') -Destination $stage
    $manifestJson | Set-Content -LiteralPath (Join-Path $stage 'BUILD-MANIFEST.json') -Encoding UTF8
    if (Test-Path -LiteralPath $portable) { Remove-Item -LiteralPath $portable -Force }
    Compress-Archive -LiteralPath $stage -DestinationPath $portable -CompressionLevel Optimal
} finally {
    if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($portable)
try {
    $entry = $archive.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq 'DeskBox/DeskBox.exe' } | Select-Object -First 1
    if (-not $entry) { throw 'Portable ZIP does not contain the expected DeskBox executable.' }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = $entry.Open()
        try { $zipPayloadHash = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
        finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
    if ($zipPayloadHash -ne $payloadHash) { throw 'Portable ZIP payload differs from the installed and verified executable.' }
    $metadataEntry = $archive.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq 'DeskBox/BUILD-MANIFEST.json' } | Select-Object -First 1
    if (-not ($archive.Entries | Where-Object { $_.FullName.Replace('\', '/') -eq 'DeskBox/tools/install-document-skills.ps1' })) { throw 'Portable ZIP is missing its documented optional document helper.' }
    if (-not $metadataEntry) { throw 'Portable ZIP is missing its build manifest.' }
    $metadataStream = $metadataEntry.Open()
    $reader = [IO.StreamReader]::new($metadataStream)
    try { $embedded = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if ($embedded.SourceCommit -ne $sourceCommit -or $embedded.PayloadSHA256 -ne $payloadHash -or -not $embedded.NativeAndInstallerVerified) {
        throw 'Portable ZIP build manifest does not match the verified source and payload.'
    }
} finally { $archive.Dispose() }

& (Join-Path $PSScriptRoot 'test-portable-launch.ps1') -Archive $portable -ExpectedPayloadHash $payloadHash -Receipt (Join-Path $output $manifest.PortableLaunchReceipt)
$manifest.PortableStandaloneLaunchTested = $true
$manifestJson = $manifest | ConvertTo-Json -Depth 5
Copy-Item -LiteralPath $exe -Destination (Join-Path $output 'DeskBox.exe') -Force
$manifestJson | Set-Content -LiteralPath (Join-Path $output 'BUILD-MANIFEST.json') -Encoding UTF8
$hashes = foreach ($name in @('DeskBox.exe', (Split-Path $setup -Leaf), $portableName)) {
    $file = Join-Path $output $name
    if (-not (Test-Path -LiteralPath $file)) { throw ('Release artifact missing: ' + $name) }
    (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $name
}
$hashes | Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Encoding ascii
Write-Output ('PASS Portable ZIP payload matches the byte-verified Windows installation: ' + $payloadHash)
Write-Output ('PASS Windows setup, portable ZIP and executable SHA-256 manifest written to ' + $output)
