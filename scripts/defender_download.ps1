# Download test: hand the exe to Windows' Attachment Manager the way Chrome and Edge do when a
# download finishes (IAttachmentExecute::Save). That runs Defender's download scan (IOAV),
# the check that flagged v1.3, and writes the "downloaded from GitHub" mark.
#   powershell -ExecutionPolicy Bypass -File scripts\defender_download.ps1 dist\SuperMarkdown.exe
param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference = "Stop"

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

[ComImport, Guid("73db1241-1e85-4581-8e4f-a81e1d0f8c57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IAttachmentExecute
{
    void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
    void SetClientGuid(ref Guid guid);
    void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
    void SetSource([MarshalAs(UnmanagedType.LPWStr)] string url);
    void SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string url);
    [PreserveSig] int CheckPolicy();
    [PreserveSig] int Prompt(IntPtr hwnd, int prompt, out int action);
    [PreserveSig] int Save();
}

[ComImport, Guid("4125dd96-e03a-4103-8f70-e0597d803b9c")]
public class AttachmentServices { }

public static class Attach
{
    public static int Save(string path, string source, string referrer)
    {
        IAttachmentExecute ae = (IAttachmentExecute)new AttachmentServices();
        Guid g = new Guid("5d1a9d5b-7c2e-4e0f-9a51-6a3f4c2b8e10");
        ae.SetClientGuid(ref g);
        ae.SetLocalPath(path);
        ae.SetSource(source);
        ae.SetReferrer(referrer);
        int hr = ae.Save();
        Marshal.ReleaseComObject(ae);
        return hr;
    }
}
'@

$src = (Resolve-Path $Exe).Path
$dir = Join-Path $env:TEMP ("smd-download-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $dir | Out-Null
$copy = Join-Path $dir "SuperMarkdown.exe"
Copy-Item $src $copy
Write-Output ("sha256 " + (Get-FileHash $copy -Algorithm SHA256).Hash)

$since = Get-Date
$hr = [Attach]::Save($copy, "https://github.com/weellio/supermarkdown/releases/latest/download/SuperMarkdown.exe", "https://github.com/weellio/supermarkdown/releases")
Write-Output ("Attachment Manager result 0x{0:X8}" -f $hr)
$result = "CLEAN"
if ($hr -ne 0) { $result = "FLAGGED" }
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
