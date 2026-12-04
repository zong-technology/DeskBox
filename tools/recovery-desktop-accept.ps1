param([Parameter(Mandatory=$true)][string]$Executable)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'The Explorer restart acceptance requires the disposable GitHub-hosted Windows desktop.'
}
$app = (Resolve-Path -LiteralPath $Executable).Path
$testExe = Join-Path (Split-Path -Parent $app) 'recovery-desktop-accept.exe'
$launchFixture = Join-Path (Split-Path -Parent $app) 'recovery-launch-fixture.exe'
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe "/out:$launchFixture" (Join-Path $PSScriptRoot 'recovery-launch-fixture.cs')
if ($LASTEXITCODE -ne 0) { throw 'Desktop file-open fixture compilation failed.' }
& $compiler /nologo /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll "/r:$app" "/out:$testExe" (Join-Path $PSScriptRoot 'recovery-desktop-accept.cs')
if ($LASTEXITCODE -ne 0) { throw 'Desktop recovery acceptance compilation failed.' }
& $testExe $app 'hosted-acceptance'
if ($LASTEXITCODE -ne 0) { throw 'Desktop recovery acceptance failed.' }
