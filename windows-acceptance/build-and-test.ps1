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
        $proc = Start-Process -FilePath $File -ArgumentList $quoted -NoNewWindow -PassThru `
            -RedirectStandardOutput $outLog -RedirectStandardError $errLog
        if (!$proc.WaitForExit($TimeoutSeconds * 1000)) {
            try { $proc.Kill() } catch { }
            $proc.WaitForExit()
            Get-Content -LiteralPath $outLog, $errLog -ErrorAction SilentlyContinue |
                Out-File -LiteralPath $log -Encoding utf8 -Width 4096
            Write-Result "$Stage timeout after ${TimeoutSeconds}s"
            Write-LogTail $log
            throw "$Stage timed out after ${TimeoutSeconds}s. See $log"
        }
        $status = $proc.ExitCode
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
    if ($status -ne 0) {
        Write-LogTail $log
        throw "$Stage failed (exit=$status). See $log"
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

$exitCode = 1
$phase = 'setup'
Push-Location -LiteralPath $root
try {
    Write-Result "Output=$run OS=$([Environment]::OSVersion) PS=$($PSVersionTable.PSVersion)"
    $env:DESKBOX_HOME = (New-Item -ItemType Directory -Path "$run\auto").FullName
    $env:TEMP = (New-Item -ItemType Directory -Path "$run\tmp").FullName
    $env:TMP = $env:TEMP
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
    $inputs += Get-Item -LiteralPath @('build.ps1', $fixture, $PSCommandPath)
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
        $runtimeTemp = $null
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

                # The recovery sandbox adds 198 characters through Json.WriteAtomic.
                # Keep logs in $run but leave room for the legacy 259-character file limit.
                $phase = 'runtime-temp'
                $scratch = Join-Path "$root\dist" ([IO.Path]::GetRandomFileName())
                if ($scratch.Length + 198 -ge 260) {
                    throw "Runtime temp path too long ($($scratch.Length) chars, max 61). Use a shorter checkout path."
                }
                $runtimeTemp = (New-Item -ItemType Directory -Path $scratch).FullName
                Write-Result "Runtime temp=$runtimeTemp length=$($runtimeTemp.Length)"
            }
            if ($name -in @('tool-accept', 'document-skills-accept')) {
                $interpreter = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
                if ($interpreter -like '*\Microsoft\WindowsApps\python*.exe') { throw 'Use -Python with a real Python 3 executable' }
                $env:DESKBOX_DOCUMENT_PYTHON = $interpreter
            }
            $phase = $name
            try {
                if ($runtimeTemp) { $env:TEMP = $env:TMP = $runtimeTemp }
                Invoke-Logged $binary $parameters $phase $suiteTimeoutSeconds
            } finally {
                if ($runtimeTemp) {
                    $env:TEMP = $env:TMP = Join-Path $run 'tmp'
                    # Cleanup failure must not fail a suite that already ran.
                    try { Remove-Item -LiteralPath $runtimeTemp -Recurse -Force }
                    catch { Write-Result "WARN runtime temp cleanup failed: $runtimeTemp $_" }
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
