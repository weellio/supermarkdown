# Scan an exe the way Defender sees a GitHub download: copy it, add the
# "downloaded from the internet" mark (Zone.Identifier, zone 3), scan with cloud on.
# Report only: -DisableRemediation keeps Defender from deleting the copy.
#   powershell -ExecutionPolicy Bypass -File scripts\defender_check.ps1 dist\SuperMarkdown.exe
param([Parameter(Mandatory=$true)][string]$Exe, [switch]$NoMark)

$ErrorActionPreference = "Stop"
$src = (Resolve-Path $Exe).Path
$dir = Join-Path $env:TEMP ("smd-defender-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $dir | Out-Null
$copy = Join-Path $dir "SuperMarkdown.exe"
Copy-Item $src $copy
$hash = (Get-FileHash $copy -Algorithm SHA256).Hash
$zone = "[ZoneTransfer]`r`nZoneId=3`r`nReferrerUrl=https://github.com/weellio/supermarkdown/releases`r`nHostUrl=https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown.exe`r`n"
if (-not $NoMark) { Set-Content -Path $copy -Stream Zone.Identifier -Value $zone -Encoding Ascii }

$mp = Join-Path $env:ProgramFiles "Windows Defender\MpCmdRun.exe"
$out = & $mp -Scan -ScanType 3 -File $copy -DisableRemediation 2>&1 | Out-String
Write-Output ("sha256 " + $hash)
Write-Output $out.Trim()
if ($out -match "found no threats") { Write-Output "RESULT: CLEAN" } else { Write-Output "RESULT: FLAGGED" }
Remove-Item -Recurse -Force $dir -ErrorAction SilentlyContinue
