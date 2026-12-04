param(
    [Parameter(Mandatory=$true)][string]$Archive,
    [Parameter(Mandatory=$true)][string]$ExpectedPayloadHash,
    [Parameter(Mandatory=$true)][string]$Receipt,
    [switch]$ObserveLegacyProbe
)
$ErrorActionPreference = 'Stop'
$zip = (Resolve-Path -LiteralPath $Archive).Path
$receiptPath = [IO.Path]::GetFullPath($Receipt)
if (Test-Path -LiteralPath $receiptPath) { Remove-Item -LiteralPath $receiptPath }
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
if (-not ('DeskBoxPortableWindow' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class DeskBoxPortableWindow {
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
'@
}
$temp = Join-Path ([IO.Path]::GetTempPath()) ('DeskBox portable QA ' + [guid]::NewGuid().ToString('N'))
$data = Join-Path $temp 'user data'
$desktop = Join-Path $data 'Desktop'
$process = $null
try {
    New-Item -ItemType Directory -Path $desktop -Force | Out-Null
    $probe = Join-Path $data '.write-probe'
    'existing synthetic operator file' | Set-Content -LiteralPath $probe
    $probeHash = (Get-FileHash -LiteralPath $probe).Hash
    $stateFile = Join-Path $data 'state.json'
    @{ Settings = @{ ReferenceUi=$true; DesktopDir=$desktop; TakeoverIcons=$false; AutoStart=$false; LocalSyncEnabled=$false; Theme='daylight' }; Categories=@(); Items=@{} } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $stateFile -Encoding UTF8
    $extract = Join-Path $temp 'Unpacked application'
    Expand-Archive -LiteralPath $zip -DestinationPath $extract
    $exe = (Resolve-Path -LiteralPath (Join-Path $extract 'DeskBox\DeskBox.exe')).Path
    $payloadHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($payloadHash -ne $ExpectedPayloadHash) { throw 'Extracted executable differs from the expected payload.' }
    $manifest = Get-Content -Raw -LiteralPath (Join-Path $extract 'DeskBox\BUILD-MANIFEST.json') | ConvertFrom-Json
    if ($manifest.PayloadSHA256 -ne $payloadHash -or $manifest.Version -ne [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion) {
        throw 'Extracted build manifest does not identify the running candidate.'
    }
    $launch = New-Object Diagnostics.ProcessStartInfo
    $launch.FileName = $exe
    $launch.WorkingDirectory = $temp
    $launch.UseShellExecute = $false
    $launch.EnvironmentVariables['DESKBOX_HOME'] = $data
    $pids = @()
    $navCondition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, 'nav-desktop')
    foreach ($attempt in 1..2) {
        $process = [Diagnostics.Process]::Start($launch)
        $pids += $process.Id
        $windowCondition = [Windows.Automation.AndCondition]::new(
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id),
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'DeskBox'))
        $deadline = [DateTime]::UtcNow.AddSeconds(45)
        $ready = $false
        do {
            if ($process.HasExited) { throw "Portable process exited before showing the workbench (launch $attempt)." }
            $process.Refresh()
            $window = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $windowCondition)
            if ($null -ne $window) {
                $nav = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $navCondition)
                $ready = $null -ne $nav -and $nav.Current.IsEnabled -and !$nav.Current.IsOffscreen
            }
            if (!$ready) { Start-Sleep -Milliseconds 150 }
        } while (!$ready -and [DateTime]::UtcNow -lt $deadline)
        if (!$ready -or !$process.Responding -or $process.MainModule.FileName -ne $exe) { throw 'Extracted process did not present its usable desktop navigation.' }
        $handle = [IntPtr]$window.Current.NativeWindowHandle
        if (![DeskBoxPortableWindow]::PostMessage($handle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) -or !$process.WaitForExit(15000) -or $process.ExitCode -ne 0) { throw 'Portable DeskBox did not exit normally.' }
        $process.Dispose()
        $process = $null
        $saved = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
        if ($saved.Settings.DesktopDir -ne $desktop -or $saved.Settings.Theme -ne 'daylight') { throw 'Isolated profile settings changed after closing the application.' }
    }
    $startupRecords = @(Get-Content -LiteralPath (Join-Path $data 'logs.jsonl') -Encoding utf8 | ForEach-Object { $_ | ConvertFrom-Json } |
        Where-Object { $_.Action -eq 'system' -and $_.Message.StartsWith('DeskBox ') -and $_.Message.Contains($data) })
    if ($startupRecords.Count -lt 2) { throw 'Missing the two application startup records from the isolated data directory.' }
    $preserved = (Test-Path -LiteralPath $probe) -and ((Get-FileHash -LiteralPath $probe).Hash -eq $probeHash)
    if (!$ObserveLegacyProbe -and !$preserved) { throw 'Opening the portable application damaged a pre-existing data file.' }
    $record = [ordered]@{
        Result='PASS'; Version=$manifest.Version; SourceCommit=$manifest.SourceCommit; PayloadSHA256=$payloadHash
        ArchiveSHA256=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        ArchiveName=[IO.Path]::GetFileName($zip); LaunchProcessIds=$pids; ObservedControl='nav-desktop'
        StartedFromExtractedExecutable=$true; WorkingDirectoryOutsideApplication=$true; NormalExits=2
        ProfileSettingsPreserved=$true; StartupRecords=$startupRecords.Count; ExistingProbePreserved=$preserved; VerifiedAtUTC=[DateTime]::UtcNow.ToString('o')
    }
    $record | ConvertTo-Json | Set-Content -LiteralPath $receiptPath -Encoding UTF8
    Write-Output ('PASS extracted portable DeskBox displayed its desktop navigation and closed normally twice: ' + $record.ArchiveSHA256)
} finally {
    if ($null -ne $process) {
        if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
