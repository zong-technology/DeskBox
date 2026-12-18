$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'prepare-ci-display.ps1')

$probe = (Resolve-Path 'dist\v5-context-accept.exe').Path
$output = New-Item -ItemType Directory -Force 'dist\v5-qa\primary-visual'
$display = @([DeskBoxCIDisplay]::GetSystemMetrics(0), [DeskBoxCIDisplay]::GetSystemMetrics(1))
function Save-PrimaryRoutes([int]$dpi) {
    foreach ($theme in 'dark', 'light') {
        $folder = Join-Path $output.FullName $theme
        $receipt = Join-Path $output.FullName "$theme-$dpi.log"
        & $probe $folder $dpi "--${theme}-routes" | Tee-Object -FilePath $receipt
        $code = $LASTEXITCODE
        $summary = Get-Content -LiteralPath $receipt -Tail 1
        if ($code -ne 0 -or $summary -notmatch '^V5 context: PASS [1-9][0-9]* / FAIL 0$') {
            throw "Recovery primary views failed for $theme at $dpi DPI. $summary"
        }
    }
}

try {
    foreach ($size in @(@(3840,2160), @(2560,1440))) {
        $result = [DeskBoxCIDisplay]::SetSize($size[0], $size[1])
        Write-Output ('Visual capture display request ' + ($size -join 'x') + ' returned ' + $result)
        if ($result -eq 0) { break }
    }
    Save-PrimaryRoutes 96
    $scale = $null
    try { $scale = [DeskBoxCIDisplay]::ReadScale() }
    catch { Write-Output ('BLOCKED optional DPI capture: ' + $_.Exception.Message) }
    if ($scale) {
        foreach ($dpi in [DeskBoxCIDisplay]::ScaledDpis) {
            $relative = $scale.Minimum + ($dpi - 96) / 24
            if ($relative -gt $scale.Maximum) { Write-Output "BLOCKED visual capture at $dpi DPI: unsupported scale"; continue }
            $result = [DeskBoxCIDisplay]::SetScale($scale, [int]$relative)
            if ($result -ne 0) { Write-Output "BLOCKED visual capture at $dpi DPI: request returned $result"; continue }
            try {
                Start-Sleep -Milliseconds 750
                Save-PrimaryRoutes $dpi
            } finally {
                if ([DeskBoxCIDisplay]::SetScale($scale, $scale.Current) -ne 0) { throw 'Failed to restore runner scale' }
            }
        }
    }
} finally {
    if ([DeskBoxCIDisplay]::SetSize($display[0], $display[1]) -ne 0) { throw 'Failed to restore runner display resolution' }
}
