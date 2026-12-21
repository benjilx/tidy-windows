# Waits for Tidy's window, takes a picture of the screen, and closes Tidy.
param([string]$Picture)
$ErrorActionPreference = 'Stop'
$p = $null
foreach ($i in 1..60) {
  Start-Sleep -Milliseconds 500
  $p = Get-Process Tidy -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($p -and $p.MainWindowHandle -ne 0) { break }
}
Start-Sleep 3
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$b = [System.Windows.Forms.SystemInformation]::VirtualScreen
$i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
[System.Drawing.Graphics]::FromImage($i).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
New-Item -ItemType Directory (Split-Path $Picture) -Force | Out-Null
$i.Save([IO.Path]::GetFullPath($Picture, $PWD))
$p = Get-Process Tidy -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { throw 'Tidy is not running' }
if ($p.MainWindowHandle -eq 0) { throw 'Tidy never showed a window' }
"Window: $($p.MainWindowTitle), $([math]::Round($p.WorkingSet64 / 1MB)) MB of memory, from $($p.Path)"
Stop-Process $p -Force
$p.WaitForExit()
