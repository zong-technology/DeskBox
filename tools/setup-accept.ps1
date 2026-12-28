param(
    [Parameter(Mandatory=$true)][string]$SetupPath,
    [string]$SourceExe = 'dist\DeskBox.exe',
    [string]$OutputDir = 'dist\installer-qa',
    [ValidateSet(96,120,144,168,192)][int]$ExpectedDpi = 96,
    [string]$TiaFixtureDir = '',
    [string]$BuiltNativeLog = '',
    [switch]$SmokeOnly,
    [switch]$IsolatedTestAccount
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$setup = (Resolve-Path -LiteralPath $SetupPath).Path
$source = (Resolve-Path -LiteralPath $SourceExe).Path
if ($TiaFixtureDir) { $TiaFixtureDir = (Resolve-Path -LiteralPath $TiaFixtureDir).Path }
if ($SmokeOnly) {
    if ($env:OS -ne 'Windows_NT' -or -not $IsolatedTestAccount) {
        throw 'Smoke testing requires a disposable Windows account and -IsolatedTestAccount.'
    }
    if (Get-Process -Name DeskBox -ErrorAction SilentlyContinue) { throw 'DeskBox is already running.' }
    $OutputDir = 'dist\setup-smoke'
    if (Test-Path -LiteralPath (Join-Path $root $OutputDir)) { throw 'Use a fresh workspace for the smoke test.' }
    $setupHash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    $sums = Join-Path (Split-Path -Parent $setup) 'SHA256SUMS.txt'
    if ((Get-Content -LiteralPath $sums -Raw).Trim() -cne ($setupHash + '  ' + [IO.Path]::GetFileName($setup))) {
        throw 'Installer checksum mismatch.'
    }
}
$output = [IO.Path]::GetFullPath((Join-Path $root $OutputDir))
New-Item -ItemType Directory -Path $output -Force | Out-Null
$target = Join-Path $output 'test install\DeskBox'
$installed = Join-Path $target 'DeskBox.exe'
$expected = (Get-FileHash -LiteralPath $source).Hash
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($source).ProductVersion
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{C6D8C809-F8BD-4D24-AB93-7F3AC1902101}_is1'
if (Test-Path -LiteralPath $registration) {
    $existing = (Get-ItemProperty -LiteralPath $registration).InstallLocation
    if ($SmokeOnly -or -not $existing -or -not [string]::Equals([IO.Path]::GetFullPath($existing).TrimEnd('\'), $target.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'An existing DeskBox installation is registered for this Windows user. Use a disposable test user/VM; the current installation was not changed.'
    }
}
$checks = New-Object 'Collections.Generic.List[string]'
function Check([bool]$Value, [string]$Name) {
    if (-not $Value) { throw ('FAIL ' + $Name) }
    $checks.Add($Name)
    Write-Output ('PASS ' + $Name)
}
function Run-Setup([string]$Name, [bool]$ExpectSuccess = $true) {
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/TASKS=', ('/DIR="' + $target + '"'), ('/LOG="' + (Join-Path $output ($Name + '.log')) + '"'))
    $process = Start-Process -FilePath $setup -ArgumentList $arguments -PassThru
    try {
        $handle = $process.Handle
        if (-not $process.WaitForExit(90000)) { $process.Kill(); throw ('Setup timed out: ' + $Name) }
        if ($null -eq $process.ExitCode) { throw 'Missing Setup exit code.' }
        if ($ExpectSuccess) { Check ($process.ExitCode -eq 0) ('Setup completed: ' + $Name) }
        else { Check ($process.ExitCode -ne 0) ('Running application blocks setup: ' + $Name) }
    } finally { $process.Dispose() }
}

function Install-Candidate {
    Run-Setup 'fresh-install'
    Check ((Get-FileHash -LiteralPath $installed).Hash -eq $expected) 'Installed payload equals the Windows build'
    Check ([Diagnostics.FileVersionInfo]::GetVersionInfo($installed).ProductVersion -eq $version) 'Installed version identity'
    Check (Test-Path -LiteralPath (Join-Path $target 'tools\rollback-install.ps1')) 'Rollback helper is installed'
    Check (Test-Path -LiteralPath (Join-Path $target 'tools\install-document-skills.ps1')) 'Optional document helper is installed'
    Check (-not (Test-Path -LiteralPath (Join-Path $target 'data'))) 'Fresh setup does not ship user data'
    Check ((Get-ItemProperty -LiteralPath $registration).DisplayVersion -eq $version) 'Per-user uninstall registration'
}

$uninstaller = Join-Path $target 'unins000.exe'
function Uninstall-Candidate {
    $arguments = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="' + (Join-Path $output 'uninstall.log') + '"'))
    $uninstall = Start-Process -FilePath $uninstaller -ArgumentList $arguments -PassThru
    try {
        $handle = $uninstall.Handle
        $completed = $uninstall.WaitForExit(60000)
        if (-not $completed) { $uninstall.Kill() }
        Check $completed 'Uninstaller completes'
        Check ($uninstall.ExitCode -eq 0) 'Uninstaller returns success'
    } finally { $uninstall.Dispose() }
    Check (-not (Test-Path -LiteralPath $installed)) 'Uninstall removes the program'
    foreach ($path in $markers.Keys) { Check ((Get-FileHash -LiteralPath $path).Hash -eq $markers[$path]) ('Uninstall preserves ' + [IO.Path]::GetFileName($path)) }
    Check (-not (Test-Path -LiteralPath $registration)) 'Uninstall removes only its registration'
}

# Launch the real installed executable with an isolated synthetic profile.
$profile = Join-Path $output 'isolated-profile'
$desktop = Join-Path $profile 'synthetic-desktop'
New-Item -ItemType Directory -Path $desktop -Force | Out-Null
$state = @{ Settings = @{ TakeoverIcons=$false; AutoStart=$false; ReferenceUi=$true; Theme='cyber'; DesktopDir=$desktop; LocalSyncEnabled=$false; NotifyTray=$false }; Categories=@(); Items=@{} }
$state | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $profile 'state.json') -Encoding UTF8
$oldHome = $env:DESKBOX_HOME
$app = $null
if ($SmokeOnly) {
    # Keep the smoke receipt separate from the full release verification report.
    $markers = @{}
    $capture = Join-Path $root 'windows-acceptance\capture.ps1'
    $failure = $null
    $uninstalled = $false
    try {
        Install-Candidate
        Check (Test-Path -LiteralPath $uninstaller -PathType Leaf) 'Uninstaller is present'
        $location = (Get-ItemProperty -LiteralPath $registration).InstallLocation
        Check ($location -and [IO.Path]::GetFullPath($location).TrimEnd('\') -eq $target) 'Registration points to the isolated installation'
        $marker = Join-Path (New-Item -ItemType Directory -Path (Join-Path $target 'data')).FullName 'preserve.txt'
        'synthetic user file' | Set-Content -LiteralPath $marker -Encoding ascii
        $markers[$marker] = (Get-FileHash -LiteralPath $marker).Hash
        Run-Setup 'same-version-reinstall'
        Check ((Get-FileHash -LiteralPath $marker).Hash -eq $markers[$marker]) 'Reinstall preserves user data'
        $env:DESKBOX_HOME = $profile
        $app = Start-Process -FilePath $installed -WorkingDirectory $target -PassThru -RedirectStandardError (Join-Path $output 'DeskBox.stderr.log')
        $handle = $app.Handle
        $appId = $app.Id
        $window = & $capture -AppId $appId -Mode WaitForWindow -Run $output
        Check ($window -is [IntPtr] -and $window -ne [IntPtr]::Zero) "Visible DeskBox main window pid=$appId hwnd=$window"
        $runningPath = $app.MainModule.FileName
        Check ($runningPath -eq $installed) 'Running path is the installed candidate'
        Check ((Get-FileHash -LiteralPath $runningPath).Hash -eq $expected) 'Running executable hash matches the build'
        Start-Sleep -Seconds 2
        $arguments = '-NoProfile -NonInteractive -File "{0}" {1} PrintWindow' -f $capture, $appId
        $worker = Start-Process "$PSHOME\powershell.exe" -ArgumentList $arguments -WorkingDirectory $output -NoNewWindow -PassThru
        try {
            $handle = $worker.Handle
            if (-not $worker.WaitForExit(15000)) { $worker.Kill(); throw 'Installed PrintWindow timed out.' }
            Check ($worker.ExitCode -eq 0 -and (Get-Item -LiteralPath "$output\DeskBox.png").Length -gt 0) 'Captured non-uniform installed main window'
        } finally { $worker.Dispose() }
        Check ([CaptureNative]::Close($appId)) 'Installed window accepts a normal close request'
        Check ($app.WaitForExit(15000) -and $app.ExitCode -eq 0) 'Installed application exits normally'
    } catch {
        # Preserve the first error even if the same damaged marker also fails cleanup.
        $failure = $_
        "$_ $($_.ScriptStackTrace)" | Set-Content -LiteralPath "$output\failure.log" -Encoding UTF8
        throw
    } finally {
        $env:DESKBOX_HOME = $oldHome
        try {
            if ($app) {
                if (-not $app.HasExited) { $app.Kill(); [void]$app.WaitForExit(5000) }
                $app.Dispose()
            }
        } finally {
            if (Test-Path -LiteralPath $uninstaller -PathType Leaf) {
                try {
                    Uninstall-Candidate
                    $uninstalled = $true
                } catch {
                    if (-not $failure) { throw }
                    Write-Warning "Additional uninstall failure: $_"
                }
            }
        }
    }
    Check $uninstalled 'Silent uninstall completed and was verified'
    Check ((Get-FileHash -LiteralPath $setup).Hash -eq $setupHash) 'Installer unchanged after smoke test'
    @{ Result='PASS'; Scope='SmokeOnly'; SourceCommit=$env:GITHUB_SHA; Version=$version
       SetupSHA256=$setupHash; PayloadSHA256=$expected; InstalledPath=$runningPath; ProcessId=$appId
       WindowHandle=$window.ToInt64(); Checks=$checks.ToArray(); Count=$checks.Count } |
        ConvertTo-Json | Set-Content -LiteralPath "$output\smoke.json" -Encoding UTF8
    return
}

Install-Candidate
$initialDisplay = $null
$dpiMatrix = New-Object 'Collections.Generic.List[Object]'
if (-not ('DeskBoxInstallCapture' -as [type])) {
    Add-Type -ReferencedAssemblies System.Drawing,System.Windows.Forms,UIAutomationClient,UIAutomationTypes,WindowsBase -Path (Join-Path $PSScriptRoot 'DeskBoxInstallCapture.cs')
}

try {
    $env:DESKBOX_HOME = $profile
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $initialDisplay = [System.Windows.Forms.SystemInformation]::PrimaryMonitorSize
        & (Join-Path $root 'tools\prepare-ci-display.ps1')
    }
    $app = Start-Process -FilePath $installed -WorkingDirectory $target -PassThru
    $until = [DateTime]::UtcNow.AddSeconds(30)
    do {
        Start-Sleep -Milliseconds 150
        $app.Refresh()
        $window = [DeskBoxInstallCapture]::FindMainWindow($app.Id)
        if ($app.HasExited) { throw 'The installed application exited during startup.' }
    } while ($window -eq [IntPtr]::Zero -and [DateTime]::UtcNow -lt $until)
    Check ($window -ne [IntPtr]::Zero) 'Real installed application starts to its main window'
    Check ([string]::Equals($app.MainModule.FileName, $installed, [StringComparison]::OrdinalIgnoreCase)) 'Running path is the installed candidate'
    Check ((Get-FileHash -LiteralPath $app.MainModule.FileName).Hash -eq $expected) 'Running executable hash matches the build'
    Start-Sleep -Milliseconds 300
    if ($env:GITHUB_ACTIONS -eq 'true') {
        Check ([DeskBoxInstallCapture]::SizeWorkbench($window)) 'The actual installed workbench is 1920 by 1080 before capture'
    }
    $dpi = [DeskBoxInstallCapture]::GetDpiForWindow($window)
    Check ($dpi -eq $ExpectedDpi) ('Actual installed window reports ' + $ExpectedDpi + ' DPI')
    $dpiMatrix.Add(@{Dpi=$dpi; Status='PASS'; Evidence='Installed window, input gestures, and TIA screenshots'})
    $capture = [DeskBoxInstallCapture]::Save($window, (Join-Path $output 'installed-main-window.png'))
    Check $capture 'Native capture of the real installed window'
    $typed = [DeskBoxInstallCapture]::ExerciseTiaPrompt($window)
    Check ($typed -match 'S71500[\r\n]+\p{IsCJKUnifiedIdeographs}{4}') 'Installed TIA input receives mouse focus, English typing, line breaks and Chinese clipboard text'
    Check ([DeskBoxInstallCapture]::Save($window, (Join-Path $output 'installed-tia-input.png'))) 'Native capture of the installed TIA input'
    $tiaScreenshotCount = [DeskBoxInstallCapture]::CaptureTiaPages($window, $output, $TiaFixtureDir)
    Check ($tiaScreenshotCount -eq 12) 'Twelve TIA screenshots captured directly from the installed DeskBox process'
    $pngs = @('installed-tia-input') + (Get-Content -LiteralPath (Join-Path $output 'installed-tia-screenshots.txt')) |
        ForEach-Object { Join-Path $output ($_ + '.png') }
    $index = Join-Path $output 'SCREENSHOT-INDEX.md'
    $dataState = if ($TiaFixtureDir) { 'Labeled export fixtures loaded in the real installed UI' } else { 'Empty state' }
    @(
        '# Installed DeskBox TIA screenshots', '',
        ('Version ' + $version + ' at ' + $dpi + ' DPI. These PNGs come from the installed executable.'),
        'TIA V20 project reads, compilation and connected provider audio are outside this screenshot evidence.', '',
        '| PNG | Function | Test state |', '| --- | --- | --- |',
        '| installed-tia-input.png | Programming and requirement input | PASS - mouse focus, typing and paste. Empty project. |',
        '| installed-tia-input-selection.png | Requirement selection | PASS - keyboard selection. Empty project. |',
        ('| installed-tia-analysis.png | Analysis | CAPTURED - ' + $dataState + ' |'),
        ('| installed-tia-hardware.png | Rack, module inventory and details | CAPTURED - ' + $dataState + ' |'),
        ('| installed-tia-topology.png | Zoomable topology and connection sources | CAPTURED - ' + $dataState + ' |'),
        ('| installed-tia-variables.png | Variables and address table | CAPTURED - ' + $dataState + ' |'),
        ('| installed-tia-diff.png | Draft difference | CAPTURED - ' + $(if ($TiaFixtureDir) { 'actual local template changes awaiting approval' } else { 'empty state' }) + ' |'),
        ('| installed-tia-validation.png | Verification report | ' + $(if ($TiaFixtureDir) { 'PASS - local static check ran. TIA compile BLOCKED.' } else { 'CAPTURED - no run.' }) + ' |'),
        '| installed-tia-environment.png | Installation and dependency inspection | CAPTURED - current machine. TIA round trip BLOCKED on the hosted runner. |',
        '| installed-tia-assistant-collapsed.png | Assistant pane collapse | CAPTURED - collapsed. |',
        '| installed-tia-layout-default.png | Default panes | CAPTURED - restored. |',
        '| installed-tia-voice.png | Engineering voice window | CAPTURED - idle. Active provider and microphone BLOCKED. |'
    ) | Set-Content -LiteralPath $index -Encoding UTF8
    Compress-Archive -Path ($pngs + @($index)) -DestinationPath (Join-Path $output 'installed-tia-screenshots.zip') -Force
    $windows = Get-CimInstance -ClassName Win32_OperatingSystem
    $inputProfiles = @(if (Get-Command Get-WinUserLanguageList -ErrorAction SilentlyContinue) { (Get-WinUserLanguageList).InputMethodTips })
    @{ Path=$app.MainModule.FileName; SHA256=$expected; Version=$version; DeviceDpi=$dpi; SyntheticProfile=$profile } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'installed-launch.json') -Encoding UTF8
    Check ([DeskBoxInstallCapture]::PostMessage($window, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)) 'Installed window accepts a normal close request'
    Check ($app.WaitForExit(15000)) 'Application exits normally and releases the tray instance'
    Check ($app.ExitCode -eq 0) 'Installed application exits without a process error'

    if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted' -and $ExpectedDpi -eq 96) {
        $displayScale = $null
        $probeFailure = ''
        try { $displayScale = [DeskBoxCIDisplay]::ReadScale() }
        catch { $probeFailure = $_.Exception.GetBaseException().Message }
        foreach ($level in [DeskBoxCIDisplay]::ScaledDpis) {
            $scaledApp = $null
            $scaleApplied = $false
            $result = @{Dpi=$level; Status='BLOCKED'; Evidence=$probeFailure}
            try {
                if (-not $displayScale) { continue }
                $relative = $displayScale.Minimum + ($level - 96) / 24
                if ($relative -gt $displayScale.Maximum) { $result.Evidence = 'Requested scale is outside the runner display range'; continue }
                $changed = [DeskBoxCIDisplay]::SetScale($displayScale, [int]$relative)
                if ($changed -ne 0) { $result.Evidence = 'Windows display scale request returned ' + $changed; continue }
                $scaleApplied = $true
                Start-Sleep -Milliseconds 750
                $scaledApp = Start-Process -FilePath $installed -WorkingDirectory $target -PassThru
                $scaledWindow = [IntPtr]::Zero
                for ($i=0; $i -lt 50 -and $scaledWindow -eq [IntPtr]::Zero -and -not $scaledApp.HasExited; $i++) {
                    Start-Sleep -Milliseconds 100
                    $scaledWindow = [DeskBoxInstallCapture]::FindMainWindow($scaledApp.Id)
                }
                if ($scaledWindow -eq [IntPtr]::Zero) { $result.Evidence = 'No installed owner window after changing scale'; continue }
                $actual = [DeskBoxInstallCapture]::GetDpiForWindow($scaledWindow)
                $result.ObservedDpi = $actual
                if ($actual -ne $level) { $result.Evidence = 'Installed window reported ' + $actual + ' DPI'; continue }
                $result.Status = 'FAIL'
                Start-Sleep -Milliseconds 400
                $text = [DeskBoxInstallCapture]::ExerciseTiaPrompt($scaledWindow)
                if ($text -notmatch 'S71500[\r\n]+\p{IsCJKUnifiedIdeographs}{4}') { throw 'The scaled input did not retain the multiline text' }
                $fileName = 'installed-tia-dpi-' + $level + '.png'
                if (-not [DeskBoxInstallCapture]::Save($scaledWindow, (Join-Path $output $fileName))) { throw 'The scaled workbench screenshot could not be written' }
                $result.Status = 'PASS'
                $result.Evidence = $fileName + ' / actual DPI and physical input verified'
            } catch { $result.Evidence = $_.Exception.GetBaseException().Message }
            finally {
                if ($scaledApp -and -not $scaledApp.HasExited) { $scaledApp.Kill(); $scaledApp.WaitForExit() }
                if ($scaleApplied) {
                    $restoredScale = [DeskBoxCIDisplay]::SetScale($displayScale, $displayScale.Current)
                    if ($restoredScale -ne 0) { throw ('Failed to restore the runner scale: ' + $restoredScale) }
                }
                $dpiMatrix.Add($result)
                Write-Output ($result.Status + ' ' + $level + ' DPI: ' + $result.Evidence)
            }
        }
    }
    if ($dpiMatrix.Count -eq 1) {
        foreach ($level in 96,120,144,168,192) { if ($level -ne $ExpectedDpi) { $dpiMatrix.Add(@{Dpi=$level; Status='BLOCKED'; Evidence='No hosted scale probe in this session'}) } }
    }
    @{ Windows=$windows.Caption; Build=$windows.BuildNumber; DeviceDpi=$dpi; InputMethodTips=$inputProfiles; MicrosoftPinyinTested=$false; DpiMatrix=$dpiMatrix.ToArray() } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'installed-tia-environment.json') -Encoding UTF8
} finally {
    if ($app -and -not $app.HasExited) { $app.Kill(); $app.WaitForExit() }
    $env:DESKBOX_HOME = $oldHome
    if ($initialDisplay -and [System.Windows.Forms.SystemInformation]::PrimaryMonitorSize -ne $initialDisplay) {
        $restored = [DeskBoxCIDisplay]::SetSize($initialDisplay.Width, $initialDisplay.Height)
        if ($restored -ne 0) { throw ('Could not restore CI display size after capturing the installer: ' + $restored) }
    }
}

# Use a distinctly hashed, executable old-version fixture; no real user data is involved.
$fixture = Join-Path $output 'old-version-fixture.exe'
$fixtureCode = 'using System; class OldDeskBoxFixture { static void Main() { Console.WriteLine("isolated previous-version fixture"); } }'
Add-Type -TypeDefinition $fixtureCode -OutputAssembly $fixture -OutputType ConsoleApplication
Copy-Item -LiteralPath $fixture -Destination $installed -Force
$oldHash = (Get-FileHash -LiteralPath $installed).Hash
$userData = Join-Path $target 'data'
New-Item -ItemType Directory -Path $userData -Force | Out-Null
$markers = @{}
foreach ($name in @('state.json', 'tasks.json', 'ai-providers.json', 'chats.json', 'realtime-voice.json', 'ai-environment.json', 'ai-providers-local.json', 'chats-local.json', 'realtime-voice-local.json', 'trusted-roots.json', 'trusted-roots-local.json', 'engineering-current.json', 'engineering-workspaces.json', 'chats-projects.json', 'chats-projects-local.json', 'tia-mcp-policy.json')) {
    $path = Join-Path $userData $name
    $(if ($name -eq 'ai-environment.json') { '"network"' } else { '{"fixture":"preserve-' + $name + '"}' }) | Set-Content -LiteralPath $path -Encoding UTF8
    $markers[$path] = (Get-FileHash -LiteralPath $path).Hash
}
Run-Setup 'upgrade'
Check ((Get-FileHash -LiteralPath $installed).Hash -eq $expected) 'Upgrade installs the candidate payload'
$previous = Join-Path $target 'DeskBox.previous.exe'
Check ((Get-FileHash -LiteralPath $previous).Hash -eq $oldHash) 'Upgrade backs up the exact previous executable'
Run-Setup 'same-version-reinstall'
Check ((Get-FileHash -LiteralPath $previous).Hash -eq $oldHash) 'Same-payload reinstall preserves the rollback copy'
foreach ($path in $markers.Keys) { Check ((Get-FileHash -LiteralPath $path).Hash -eq $markers[$path]) ('Upgrade preserves ' + [IO.Path]::GetFileName($path)) }

$guard = New-Object Threading.Mutex($false, 'DeskBox.SingleInstance.7F3A')
try {
    Run-Setup 'running-app-block' $false
    $rollbackArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + (Join-Path $target 'tools\rollback-install.ps1') + '"'), '-InstallDir', ('"' + $target + '"'))
    $blocked = Start-Process powershell -ArgumentList $rollbackArguments -PassThru -RedirectStandardOutput (Join-Path $output 'blocked-rollback.log') -RedirectStandardError (Join-Path $output 'blocked-rollback-error.log')
    if (-not $blocked.WaitForExit(30000)) { $blocked.Kill(); throw 'Blocked rollback did not exit.' }
    Check ($blocked.ExitCode -ne 0) 'Rollback refuses a running DeskBox instance'
    Check ((Get-FileHash -LiteralPath $installed).Hash -eq $expected) 'Blocked operations leave the candidate intact'
} finally { $guard.Dispose() }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $target 'tools\rollback-install.ps1') -InstallDir $target
Check ($LASTEXITCODE -eq 0) 'Rollback completes'
Check ((Get-FileHash -LiteralPath $installed).Hash -eq $oldHash) 'Rollback restores the exact old fixture'
Check ((Get-FileHash -LiteralPath (Join-Path $target 'DeskBox.before-rollback.exe')).Hash -eq $expected) 'Rollback retains the candidate for recovery'
foreach ($path in $markers.Keys) { Check ((Get-FileHash -LiteralPath $path).Hash -eq $markers[$path]) ('Rollback preserves ' + [IO.Path]::GetFileName($path)) }
Run-Setup 're-upgrade'

# This host links DeskBox.exe from its own build directory. With a hash-bound CI
# log, reuse that execution after independently checking the installed bytes.
$nativeLog = Join-Path $output 'installed-hologram.log'
if ($BuiltNativeLog) {
    $testedHash = (Get-Content -LiteralPath ($BuiltNativeLog + '.sha256') -Raw).Trim()
    if ($testedHash -ne $expected -or (Get-FileHash -LiteralPath $installed).Hash -ne $testedHash) {
        throw 'Native regression log does not match the installed candidate bytes.'
    }
    Copy-Item -LiteralPath $BuiltNativeLog -Destination $nativeLog
} else {
    $hologramHost = Join-Path $root 'dist\silverwing-accept.exe'
    $arguments = @(('"' + $installed + '"'), ('"' + (Join-Path $output 'installed-hologram') + '"'))
    $process = Start-Process -FilePath $hologramHost -ArgumentList $arguments -PassThru -RedirectStandardOutput $nativeLog -RedirectStandardError (Join-Path $output 'installed-hologram-error.log')
    if (-not $process.WaitForExit(90000)) { $process.Kill(); throw 'Native hologram host timed out.' }
    Check ($process.ExitCode -eq 0) 'Native hologram checks pass'
}
$nativeResult = [regex]::Match([IO.File]::ReadAllText($nativeLog), 'PASS (\d+) native checks')
Check $nativeResult.Success 'Native hologram regression passed for the installed payload hash'

# UI matrix uses an identical copy of the installed payload, with synthetic fixtures only.
if ($env:GITHUB_ACTIONS -eq 'true') { & (Join-Path $root 'tools\prepare-ci-display.ps1') }
& (Join-Path $root 'tools\ui-regression.ps1') -ExpectedDpi $ExpectedDpi -SourceExe $installed
Check ($?) ('Installed-payload 12-page navigation and three-layout matrix at ' + $ExpectedDpi + ' DPI')

Uninstall-Candidate
@{ Result='PASS'; Version=$version; SourceSHA256=$expected; Checks=$checks.ToArray(); Count=$checks.Count; NativeChecks=[int]$nativeResult.Groups[1].Value; UIExpectedDpi=$ExpectedDpi; TiaScreenshotCount=$tiaScreenshotCount; Windows=$windows.Caption; WindowsBuild=$windows.BuildNumber; RealVoiceTested=$false } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'install-report.json') -Encoding UTF8
Write-Output ('PASS Windows setup / upgrade / rollback / uninstall: ' + $checks.Count + ' checks')
