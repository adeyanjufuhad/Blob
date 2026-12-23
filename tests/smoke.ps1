# Starts a built Blob.exe, asks it to open, and checks that the bubble really appears.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
Add-Type -Namespace Smoke -Name Win -MemberDefinition @'
public struct Rect { public int Left, Top, Right, Bottom; }
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern System.IntPtr FindWindow(string kind, string title);
[DllImport("user32.dll")] public static extern bool GetWindowRect(System.IntPtr window, out Rect rect);
'@
function Test-Open {
    $rect = New-Object Smoke.Win+Rect
    $window = [Smoke.Win]::FindWindow([NullString]::Value, 'Blob')
    $window -ne [IntPtr]::Zero -and [Smoke.Win]::GetWindowRect($window, [ref]$rect) -and $rect.Left -gt -20000
}

$blob = Start-Process $Exe -PassThru
try {
    $opened = $false
    $end = (Get-Date).AddSeconds(45)
    while (-not $opened -and (Get-Date) -lt $end) {
        Start-Sleep -Milliseconds 1500
        if ($blob.HasExited) { throw "Blob stopped by itself, exit code $($blob.ExitCode)" }
        Start-Process $Exe # starting it again asks the running one to open
        for ($i = 0; $i -lt 20 -and -not $opened; $i++) { Start-Sleep -Milliseconds 100; $opened = Test-Open }
    }
    if (-not $opened) { throw 'Blob is running but the bubble never opened.' }
    Start-Sleep 3
    $blob.Refresh()
    if ($blob.HasExited) { throw "Blob stopped while open, exit code $($blob.ExitCode)" }
    'The bubble opened. Memory: {0:N0} MB' -f ($blob.PrivateMemorySize64 / 1MB)
}
finally { if (-not $blob.HasExited) { Stop-Process -Id $blob.Id -Force } }
