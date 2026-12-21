# Uses Tidy the way a person would, on a real Windows PC: tidies, undoes, turns the switches on, and drops
# new files in. Moves files in this PC's own Downloads and Screenshots, so only for a test PC.
param([string]$App, [string]$Pictures)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$A = [System.Windows.Automation.AutomationElement]
New-Item -ItemType Directory $Pictures -Force | Out-Null
$Pictures = Resolve-Path $Pictures
$down = (New-Object -ComObject Shell.Application).Namespace('shell:Downloads').Self.Path
$shots = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Screenshots'
$words = Resolve-Path tests/Tidy.Windows.Tests/Fixtures/screenshot.png
$failed = 0

function Check($what, $ok) { if ($ok) { "ok   $what" } else { "FAIL $what"; $script:failed++ } }
function Look($name) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($i).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $i.Save("$Pictures\$name.png")
}
function Until($seconds, $test) { $end = (Get-Date).AddSeconds($seconds); do { if (& $test) { return $true }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $end); return $false }
# anything in any of Tidy's windows, by the name a screen reader would say
function Find($name) {
  $mine = New-Object System.Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id
  $named = New-Object System.Windows.Automation.PropertyCondition $A::NameProperty, $name
  foreach ($w in $A::RootElement.FindAll('Children', $mine)) { $x = $w.FindFirst('Descendants', $named); if ($x) { return $x } }
}
# the button or switch with that name, not the words beside it
function Control($name) {
  $mine = New-Object System.Windows.Automation.PropertyCondition $A::ProcessIdProperty, $script:p.Id
  $named = New-Object System.Windows.Automation.PropertyCondition $A::NameProperty, $name
  foreach ($w in $A::RootElement.FindAll('Children', $mine)) { foreach ($x in $w.FindAll('Descendants', $named)) {
    $pat = $null
    if ($x.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat) -or $x.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$pat)) { return $pat }
  } }
}
function Press($name) {
  if (-not (Until 10 { Control $name })) { Look "missing-$($name -replace '\W', '-')"; throw "There is no '$name' to press" }
  $pat = Control $name
  if ($pat -is [System.Windows.Automation.TogglePattern]) { $pat.Toggle() } else { $pat.Invoke() }
  Start-Sleep -Milliseconds 700
}
function Put($path, $body, $days = 3) {
  New-Item -ItemType Directory (Split-Path $path) -Force | Out-Null
  Set-Content -LiteralPath $path $body
  $f = Get-Item -LiteralPath $path; $f.CreationTime = $f.LastWriteTime = (Get-Date).AddDays(-$days)
}
function Open { $script:p = Start-Process $App -PassThru; if (-not (Until 30 { $script:p.Refresh(); $script:p.MainWindowHandle -ne 0 })) { throw 'Tidy never showed a window' }; Start-Sleep 2 }

Put "$down\resume.pdf" 'a'; Put "$down\resume (1).pdf" 'a'; Put "$down\Harbor Studio lease.pdf" 'b' 9; Put "$down\guest list.csv" 'c' 5
Put "$down\cat-on-windowsill.jpg" 'd' 2; Put "$down\podcast-ep-12.mp3" 'e' 12; Put "$down\Steam.lnk" 'f' 30
$before = (Get-ChildItem $down -Recurse -Name | Sort-Object) -join '|'

Open
$r = $A::FromHandle($p.MainWindowHandle).Current.BoundingRectangle
Check "the whole window is on the screen ($r)" ($r.Top -ge 0 -and $r.Left -ge 0)
Look '1-welcome'
Press 'Look at Downloads'; Look '2-downloads'
Press 'Tidy Downloads'
Check 'it says Downloads are tidy' (Until 10 { Find 'Downloads are tidy' })
Look '3-tidied'
Check 'files are in their folders' ((Test-Path "$down\Documents\resume.pdf") -and (Test-Path "$down\Spreadsheets\guest list.csv") -and (Test-Path "$down\Images\cat-on-windowsill.jpg"))
Check 'the duplicate is in the Recycle Bin' (-not (Test-Path "$down\resume (1).pdf") -and -not (Test-Path "$down\Documents\resume (1).pdf"))
Check 'the shortcut stayed' (Test-Path "$down\Steam.lnk")
Press 'Undo'
Check 'Undo puts everything back' (Until 10 { ((Get-ChildItem $down -Recurse -Name | Sort-Object) -join '|') -eq $before })
Check 'and shows them again' (Until 10 { Find 'resume (1).pdf' })
Press 'Downloads'
Check 'so does clicking Downloads again' (Until 10 { (Find 'resume (1).pdf') -and -not (Find "Looking through your files$([char]0x2026)") })
Look '4-undone'

Start-Process $App; Start-Sleep 4
Check 'opening it again keeps one Tidy' (@(Get-Process Tidy).Count -eq 1)

Press 'Settings'; Look '5-settings'
Press 'Name screenshots'; Press 'Sort new downloads'; Start-Sleep 2; Look '6-switched-on'
# like a PC that has never taken a screenshot: Windows makes the folder with the first one
$when = Get-Date -Format 'yyyy-MM-dd HHmmss'
New-Item -ItemType Directory $shots -Force | Out-Null
Copy-Item $words "$shots\Screenshot $when.png"
Check 'a new screenshot gets a name from its words' (Until 25 { Test-Path "$shots\weekly-sync-summary*.png" })
Start-Sleep 1; Look '7-named-note'
Press 'Name it myself'; Look '7b-naming'
$box = Find 'New name'; $value = $null
if ($box -and $box.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$value)) { $value.SetValue('Team sync notes') }
Press 'Save'
Check 'your own name wins' (Until 10 { Test-Path "$shots\Team sync notes*.png" })
"  Screenshots: $((Get-ChildItem $shots -Name) -join ', ')"
Set-Content "$down\new-song.mp3" 'x'
Check 'a new download is sorted' (Until 60 { Test-Path "$down\Audio\new-song.mp3" })
Start-Sleep 1; Look '8-sorted-note'
Check 'files that were already there stay put' (Test-Path "$down\Harbor Studio lease.pdf")
Press 'Recent'; Look '9-recent'
$named = Get-Content "$env:LOCALAPPDATA\Tidy\history.json" -Raw | ConvertFrom-Json | Where-Object Kind -eq 'ScreenshotName' | Select-Object -First 1
Press "Undo, $($named.Title)"
Check 'undoing the first name brings the first file back' (Until 10 { (Test-Path "$shots\Screenshot $when.png") -and -not (Test-Path "$shots\Team sync notes*.png") })

$more = $A::RootElement.FindFirst('Descendants', (New-Object System.Windows.Automation.PropertyCondition $A::NameProperty, 'Show Hidden Icons'))
if ($more) { $more.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1; Look '9b-by-the-clock'; $more.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }

$p.CloseMainWindow() | Out-Null; Start-Sleep 3; $p.Refresh()
Check 'closing the window keeps it by the clock while a switch is on' (-not $p.HasExited)
if (-not $p.HasExited) { Stop-Process $p -Force; $p.WaitForExit() }

Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize AppsUseLightTheme 0
Open; Press 'Downloads'; Check 'and in dark mode' (Until 10 { Find 'resume (1).pdf' }); Look '10-dark'
Stop-Process $p -Force; $p.WaitForExit()
Set-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize AppsUseLightTheme 1
$log = "$env:LOCALAPPDATA\Tidy\problems.log"
if (Test-Path $log) { Get-Content $log | ForEach-Object { "  $_" } }
Check 'nothing went wrong behind the scenes' (-not (Test-Path $log))
if ($failed) { throw "$failed failed" }
'All good'
