# Windows PowerShell 5.1. Run with -File in an isolated Windows test account.
[CmdletBinding()]
param([string]$Python = 'python.exe')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$relative = 'dist\ui-qa-candidate-b\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')
$run = Join-Path $root $relative
New-Item -ItemType Directory -Path $run | Out-Null
$summary = Join-Path $run 'summary.log'
$oldHome = $env:DESKBOX_HOME
$oldTemp = $env:TEMP
$oldTmp = $env:TMP

function Write-Result([string]$Message) {
    $line = "$(Get-Date -Format o) $Message"
    Write-Host $line
    Add-Content -LiteralPath $summary -Value $line -Encoding UTF8
}

function Write-LogTail([string]$Path) {
    # Let Windows PowerShell detect the BOM (build.ps1 uses UTF-16, suite logs UTF-8).
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        Get-Content -LiteralPath $Path -Tail 16 | ForEach-Object {
            Write-Result "[$([IO.Path]::GetFileName($Path))] $_"
        }
    }
}

function Invoke-Logged([string]$File, [string[]]$Arguments, [string]$Stage, [int]$TimeoutSeconds = 0) {
    $log = Join-Path $run "$Stage.log"
    Write-Result "START $Stage"
    if ($TimeoutSeconds -gt 0) {
        # Per-suite timeout: run detached with redirected streams so a hung
        # suite fails its own phase instead of eating the whole job budget.
        $outLog = "$log.out"; $errLog = "$log.err"
        $quoted = @($Arguments | ForEach-Object { '"' + ($_ -replace '"', '\"') + '"' })
        $launch = @{}
        if ($quoted.Count) { $launch.ArgumentList = $quoted }
        $proc = Start-Process -FilePath $File @launch -NoNewWindow -PassThru `
            -RedirectStandardOutput $outLog -RedirectStandardError $errLog
        # Retain the native handle before Windows PowerShell can lose the exit status.
        $handle = $proc.Handle
        if (!$proc.WaitForExit($TimeoutSeconds * 1000)) {
            try { $proc.Kill() } catch { }
            $proc.WaitForExit()
            $proc.Dispose()
            Get-Content -LiteralPath $outLog, $errLog -ErrorAction SilentlyContinue |
                Out-File -LiteralPath $log -Encoding utf8 -Width 4096
            Write-Result "$Stage timeout after ${TimeoutSeconds}s"
            Write-LogTail $log
            throw "$Stage timed out after ${TimeoutSeconds}s. See $log"
        }
        $proc.WaitForExit()
        $status = $proc.ExitCode
        $proc.Dispose()
        Get-Content -LiteralPath $outLog, $errLog -ErrorAction SilentlyContinue |
            Out-File -LiteralPath $log -Encoding utf8 -Width 4096
        Remove-Item -LiteralPath $outLog, $errLog -ErrorAction SilentlyContinue
    } else {
        # Windows PowerShell turns redirected native stderr into ErrorRecord objects.
        $ErrorActionPreference = 'Continue'
        $global:LASTEXITCODE = -1
        & $File @Arguments 2>&1 | Out-File -LiteralPath $log -Encoding utf8 -Width 4096 -ErrorAction Stop
        $status = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
    }
    Write-Result "$Stage exit=$status"
    if ($null -eq $status) {
        Write-LogTail $log
        throw "$Stage missing exit code. See $log"
    }
    if ($status -ne 0) {
        Write-LogTail $log
        throw "$Stage failed (exit=$status). See $log"
    }
}

function Invoke-CaptureWorker([int]$AppId, [string]$Mode) {
    $argsLine = '-NoProfile -NonInteractive -File "{0}" {1} {2}' -f $captureScript, $AppId, $Mode
    $worker = Start-Process "$PSHOME\powershell.exe" -ArgumentList $argsLine -WorkingDirectory $run -NoNewWindow -PassThru
    try {
        if (!$worker.WaitForExit(15000)) {
            $worker.Kill()
            if (!$worker.WaitForExit(3000)) { throw "$Mode worker failed to stop" }
            throw "$Mode timed out after 15s"
        }
        $message = Get-Content -Raw -LiteralPath "$run\$Mode.log" -Encoding UTF8
        if ($message -notlike "OK $Mode *") { throw $message }
        $message.Trim()
    } finally { $worker.Dispose() }
}

function Save-WindowEvidence {
    $process = $null
    $forced = $false
    $stderr = Join-Path $run 'DeskBox.stderr.log'
    try {
        $env:DESKBOX_HOME = (New-Item -ItemType Directory -Path "$run\ui-home").FullName
        $env:TEMP = $env:TMP = (New-Item -ItemType Directory -Path "$run\ui-temp").FullName
        $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
        $existing = @(Get-Process -Name DeskBox -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })
        Write-Result "UI session=$session interactive=$([Environment]::UserInteractive) existingPids=$($existing.Id -join ',') home=$env:DESKBOX_HOME stderr=$stderr"
        if ($existing.Count) { throw 'DeskBox already running in this session. Use an isolated desktop.' }
        $process = Start-Process -FilePath $app.FullName -WorkingDirectory $run -PassThru -RedirectStandardError $stderr
        $handle = $process.Handle
        Write-Result "UI pid=$($process.Id) alive=$(!$process.HasExited)"
        if ($process.HasExited) { throw 'DeskBox exited before window inspection' }
        $window = & $captureScript -AppId $process.Id -Mode WaitForWindow -Run $run
        Write-Result "UI pid=$($process.Id) hwnd=$window (see windows.log)"
        Start-Sleep -Seconds 2
        try {
            $shot = Invoke-CaptureWorker $process.Id PrintWindow
        } catch {
            Write-Result "WARN PrintWindow $_"
            try { $shot = Invoke-CaptureWorker $process.Id CopyFromScreen }
            catch { $shot = "ERROR CopyFromScreen $_" }
        }
        Write-Result "SCREENSHOT $shot"
        try { Write-Result "UIA $(Invoke-CaptureWorker $process.Id UIA)" }
        catch { Write-Result "UIA ERROR $_" }
    } catch {
        Write-Result "SCREENSHOT ERROR $_"
        Write-Result 'UIA unavailable without main window'
    } finally {
        if ($process) {
            try {
                if (!$process.HasExited) {
                    try { [void][CaptureNative]::Close($process.Id) }
                    catch { Write-Result "WARN DeskBox close $_" }
                    if (!$process.WaitForExit(5000)) {
                        $forced = $true
                        $process.Kill()
                        if (!$process.WaitForExit(5000)) { throw 'DeskBox still running after Kill' }
                    }
                }
                $code = $process.ExitCode
                if ($null -eq $code) { $code = 'unavailable' }
                Write-Result "UI pid=$($process.Id) alive=False exit=$code forced=$forced"
            } finally { $process.Dispose() }
        }
    }
}

function Build-Candidate {
    # Keep build.ps1 variables local. Reuse its exact references, resources and
    # sources for tests that need access to internal DeskBox types.
    . .\build.ps1 -OutDir $relative -NoPause *> (Join-Path $run 'build.log')
    if (!$cscArgs -or !$src) { throw 'Missing build.ps1 compiler inputs' }
    $cscArgs | Where-Object { $_ -notmatch '^/(target|out):' }
}

$tests = [ordered]@{
    'v5-candidate-b-accept'      = 'CandidateBAccept'
    'v5-context-accept'          = 'V5ContextAcceptance'
    'v5-project-workflow-accept' = 'V5ProjectWorkflowAcceptance'
    'v5-work-report-accept'      = 'V5WorkReportAcceptance'
    'v5-report-plan-accept'      = 'V5ReportPlanAcceptance'
    'v5-runtime-accept'          = 'V5RuntimeAccept'
    'v5-next-batch-accept'       = 'NextBatchAccept'
    'tool-accept'                = 'ToolAccept'
    'v5-workflow-file-trigger-accept' = 'V5WorkflowFileTriggerAcceptance'
    'document-skills-accept'     = 'DocumentSkillsAccept'
    'backup-restore-accept'      = 'BackupRestoreAccept'
    'knowledge-search-accept'    = 'KnowledgeSearchAccept'
    'workflow-accept'            = 'WfAccept'
}

# Per-suite wall-clock budget (build and run separately); job timeout stays 30m.
$suiteTimeoutSeconds = 300

# Modeled suffixes below TEMP, including separators. The backup suite can
# create two pre_restore snapshots in one second (an extra "_" + 8 hex digits).
$tempSuffixLengths = @{
    'v5-context-accept'          = 186  # agent task atomic write
    'v5-project-workflow-accept' = 187  # workflow run backup
    'v5-report-plan-accept'      = 171  # weekly plan backup
    'v5-runtime-accept'          = 198  # recovery task atomic write
    'backup-restore-accept'      = 200  # pre_restore collision with evidence
}

$exitCode = 1
$phase = 'setup'
Push-Location -LiteralPath $root
try {
    Write-Result "Output=$run OS=$([Environment]::OSVersion) PS=$($PSVersionTable.PSVersion)"
    $env:DESKBOX_HOME = (New-Item -ItemType Directory -Path "$run\auto").FullName
    $defaultTemp = (New-Item -ItemType Directory -Path "$run\tmp").FullName
    $env:TEMP = $env:TMP = $defaultTemp
    $phase = 'compiler'
    $compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "Missing $compiler" }
    $phase = 'framework'
    $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
    if ($release -lt 528040) { throw '.NET Framework 4.8 or newer required' }
    Write-Result "Framework release=$release"
    $phase = 'git'
    if ((Test-Path .git) -and (Get-Command git.exe -ErrorAction SilentlyContinue)) {
        $head = & git.exe rev-parse HEAD 2>$null
        if ($LASTEXITCODE -eq 0) { Write-Result "HEAD=$head (see inputs.sha256 for working files)" }
    }
    $phase = 'inputs'
    $fixture = (Resolve-Path .\tools\v5-mcp-stdio-fixture.py).Path
    $inputs = @(Get-ChildItem src -Recurse -File -Filter *.cs)
    foreach ($key in $tests.Keys) { $inputs += Get-Item "tools\$key.cs" }
    $captureScript = Join-Path $PSScriptRoot 'capture.ps1'
    $inputs += Get-Item -LiteralPath @('build.ps1', $fixture, $PSCommandPath, $captureScript)
    $inputs += Get-Item -LiteralPath @(
        'assets\deskbox.ico', 'assets\engineering-factory.png', 'assets\workspace-alpine.png',
        'public\assets\silverwing-avatar.png', 'skills\documents\worker.py',
        'skills\documents\SKILL.md', 'skills\documents\windows-ocr.ps1'
    )
    $inputs | Sort-Object FullName | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName).Hash, $_.FullName.Substring($root.Length + 1)
    } | Set-Content -LiteralPath "$run\inputs.sha256" -Encoding UTF8

    $phase = 'build.ps1'
    Write-Result "START build.ps1 inputs=$($inputs.Count) compiler=$compiler"
    $common = @(Build-Candidate)
    $app = Get-Item -LiteralPath "$run\DeskBox.exe"
    Write-Result "PASS build SHA256=$((Get-FileHash -LiteralPath $app.FullName).Hash)"
    $failed = 0
    foreach ($name in $tests.Keys) {
        $suiteTemp = $null
        try {
            $phase = "$name-build"
            $binary = Join-Path $run "$name.exe"
            # Framework csc starts a new input set for a late /target or /out.
            # $common already contains all src files, so put output switches first.
            $options = @('/target:exe', "/main:$($tests[$name])", "/out:$binary") + $common + @("tools\$name.cs")
            Invoke-Logged $compiler $options $phase $suiteTimeoutSeconds
            $parameters = @()
            $pattern = '^.*PASS [1-9][0-9]* / FAIL 0( ====)?$'
            if ($name -eq 'v5-runtime-accept') {
                $phase = 'python-version'
                $interpreter = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
                if ($interpreter -like '*\Microsoft\WindowsApps\python*.exe') { throw 'Use -Python with a real Python 3 executable' }
                Write-Result "Python=$interpreter"
                Invoke-Logged $interpreter @('-c', 'import sys;print(sys.version);sys.exit(sys.version_info.major!=3)') $phase
                $parameters = @($interpreter, $fixture)
                $pattern = '^PASS [1-9][0-9]* checks with loopback HTTP/SSE and a separate stdio fixture\.$'
            }
            if ($name -in @('tool-accept', 'document-skills-accept')) {
                $interpreter = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
                if ($interpreter -like '*\Microsoft\WindowsApps\python*.exe') { throw 'Use -Python with a real Python 3 executable' }
                $env:DESKBOX_DOCUMENT_PYTHON = $interpreter
            }
            try {
                if ($tempSuffixLengths.ContainsKey($name)) {
                    $phase = "$name-temp"
                    $scratch = Join-Path "$root\dist" ([IO.Path]::GetRandomFileName())
                    $maxTemp = 239 - $tempSuffixLengths[$name]
                    if ($scratch.Length -gt $maxTemp) {
                        throw "Suite temp path too long ($($scratch.Length) chars, max $maxTemp). Use a shorter checkout path."
                    }
                    $suiteTemp = (New-Item -ItemType Directory -Path $scratch).FullName
                    $env:TEMP = $env:TMP = $suiteTemp
                    Write-Result "$name temp=$suiteTemp length=$($suiteTemp.Length) max=$maxTemp"
                }
                $phase = $name
                Invoke-Logged $binary $parameters $phase $suiteTimeoutSeconds
            } finally {
                if ($suiteTemp) {
                    $env:TEMP = $env:TMP = $defaultTemp
                    # Cleanup failure must not fail a suite that already ran.
                    try { Remove-Item -LiteralPath $suiteTemp -Recurse -Force }
                    catch { Write-Result "WARN $name temp cleanup failed: $suiteTemp $_" }
                }
            }
            $phase = "$name-summary"
            $last = Get-Content -LiteralPath "$run\$name.log" -Encoding UTF8 -Tail 1
            if (!$last -or $last -notmatch $pattern) {
                Write-LogTail "$run\$name.log"
                throw "Missing success summary in $name.log"
            }
            Write-Result "PASS $name $last"
        } catch {
            $failed++
            Write-Result "FAIL $name phase=$phase $_ $($_.ScriptStackTrace)"
        }
    }
    try { Save-WindowEvidence }
    catch { Write-Warning "Window evidence cleanup/logging failed: $_" }
    $phase = 'suites'
    if ($failed) { throw "$failed of $($tests.Count) suites failed or blocked" }
    Write-Result 'PASS all 13 automated suites. Manual Windows checks pending.'
    $exitCode = 0
} catch {
    Write-Result "FAIL phase=$phase $_ $($_.ScriptStackTrace)"
    if ($phase -eq 'build.ps1') { Write-LogTail (Join-Path $run 'build.log') }
} finally {
    $env:DESKBOX_HOME = $oldHome
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
exit $exitCode
