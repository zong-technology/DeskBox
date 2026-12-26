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
    Add-Content -LiteralPath $summary -Value $line -Encoding UTF8
    Write-Host $line
}

function Invoke-Logged([string]$File, [string[]]$Arguments, [string]$Stage) {
    $log = Join-Path $run "$Stage.log"
    Write-Result "START $Stage"
    # Windows PowerShell turns redirected native stderr into ErrorRecord objects.
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = -1
    & $File @Arguments 2>&1 | Out-File -LiteralPath $log -Encoding utf8 -Width 4096 -ErrorAction Stop
    $status = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    Write-Result "$Stage exit=$status"
    if ($status -ne 0) { throw "$Stage failed. See $log" }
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
}

$exitCode = 1
Push-Location -LiteralPath $root
try {
    Write-Result "Output=$run OS=$([Environment]::OSVersion) PS=$($PSVersionTable.PSVersion)"
    $env:DESKBOX_HOME = (New-Item -ItemType Directory -Path "$run\auto").FullName
    $env:TEMP = (New-Item -ItemType Directory -Path "$run\tmp").FullName
    $env:TMP = $env:TEMP
    $compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "Missing $compiler" }
    $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
    if ($release -lt 528040) { throw '.NET Framework 4.8 or newer required' }
    Write-Result "Framework release=$release"
    if ((Test-Path .git) -and (Get-Command git.exe -ErrorAction SilentlyContinue)) {
        $head = & git.exe rev-parse HEAD 2>$null
        if ($LASTEXITCODE -eq 0) { Write-Result "HEAD=$head (see inputs.sha256 for working files)" }
    }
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

    Write-Result 'START build.ps1'
    $common = @(Build-Candidate)
    $app = Get-Item -LiteralPath "$run\DeskBox.exe"
    Write-Result "PASS build SHA256=$((Get-FileHash -LiteralPath $app.FullName).Hash)"
    $failed = 0
    foreach ($name in $tests.Keys) {
        try {
            $binary = Join-Path $run "$name.exe"
            $options = $common + @('/target:exe', "/main:$($tests[$name])", "/out:$binary", "tools\$name.cs")
            Invoke-Logged $compiler $options "$name-build"
            $parameters = @()
            $pattern = '^.+: PASS [1-9][0-9]* / FAIL 0$'
            if ($name -eq 'v5-runtime-accept') {
                $interpreter = (Get-Command $Python -CommandType Application).Source
                if ($interpreter -like '*\Microsoft\WindowsApps\python*.exe') { throw 'Use -Python with a real Python 3 executable' }
                Invoke-Logged $interpreter @('-c', 'import sys;print(sys.version);sys.exit(sys.version_info.major!=3)') 'python-version'
                $parameters = @($interpreter, $fixture)
                $pattern = '^PASS [1-9][0-9]* checks with loopback HTTP/SSE and a separate stdio fixture\.$'
            }
            Invoke-Logged $binary $parameters $name
            $last = Get-Content -LiteralPath "$run\$name.log" -Encoding UTF8 -Tail 1
            if ($last -notmatch $pattern) { throw "Missing success summary in $name.log" }
            Write-Result "PASS $name $last"
        } catch {
            $failed++
            Write-Result "FAIL $name $_"
        }
    }
    if ($failed) { throw "$failed of $($tests.Count) suites failed or blocked" }
    Write-Result 'PASS all 6 automated suites. Manual Windows checks pending.'
    $exitCode = 0
} catch {
    Write-Result "FAIL $_ $($_.ScriptStackTrace)"
} finally {
    $env:DESKBOX_HOME = $oldHome
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
exit $exitCode
