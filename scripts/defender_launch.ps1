# Launch test: the check Defender ran when the v1.3 exe was flagged.
# Copies the exe, adds the "downloaded from GitHub" mark, then starts it in --page mode
# (builds a page, opens no window and no browser). A new, unknown exe with that mark gets
# Defender's cloud "first sight" check at launch; a plain scan does not trigger it.
#   powershell -ExecutionPolicy Bypass -File scripts\defender_launch.ps1 dist\SuperMarkdown.exe
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference = "Stop"

$src = (Resolve-Path $Exe).Path
$dir = Join-Path $env:TEMP ("smd-launch-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $dir | Out-Null
$copy = Join-Path $dir "SuperMarkdown.exe"
Copy-Item $src $copy
Write-Output ("sha256 " + (Get-FileHash $copy -Algorithm SHA256).Hash)
$zone = "[ZoneTransfer]`r`nZoneId=3`r`nReferrerUrl=https://github.com/weellio/supermarkdown/releases`r`nHostUrl=https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown.exe`r`n"
Set-Content -Path $copy -Stream Zone.Identifier -Value $zone -Encoding Ascii
$md = Join-Path $dir "test.md"
Set-Content -Path $md -Value "# Launch test" -Encoding Ascii

$since = Get-Date
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $copy
$psi.Arguments = "--page `"$md`""
$psi.UseShellExecute = $false
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.CreateNoWindow = $true
$result = "CLEAN"
try {
    $p = [System.Diagnostics.Process]::Start($psi)
    if (-not $p.WaitForExit(60000)) { $p.Kill(); $result = "TIMEOUT" }   # our own process
    else { Write-Output ("exit " + $p.ExitCode + " " + $p.StandardOutput.ReadToEnd().Trim() + $p.StandardError.ReadToEnd().Trim()) }
} catch {
    Write-Output ("start failed: " + $_.Exception.Message)
    $result = "BLOCKED"
}
Start-Sleep -Seconds 5
$hits = Get-MpThreatDetection | Where-Object { $_.InitialDetectionTime -ge $since.AddSeconds(-2) }
foreach ($h in $hits) {
    $name = (Get-MpThreat | Where-Object { $_.ThreatID -eq $h.ThreatID }).ThreatName
    Write-Output ("defender: " + $name + " source " + $h.DetectionSourceTypeID)
    $result = "FLAGGED"
}
if (-not (Test-Path $copy)) { Write-Output "the exe copy was removed"; $result = "FLAGGED" }
Write-Output ("RESULT: " + $result)
Remove-Item -Recurse -Force $dir -ErrorAction SilentlyContinue
