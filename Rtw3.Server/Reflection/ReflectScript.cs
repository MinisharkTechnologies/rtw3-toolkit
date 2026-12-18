namespace Rtw3.Server.Reflection;

public static class ReflectScript
{
    public const string Text = """
param(
  [Parameter(Mandatory=$true)][ValidateSet("read","apply")][string]$Mode,
  [string]$PayloadFile = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

function Emit-Result($obj) {
  $json = $obj | ConvertTo-Json -Depth 10 -Compress
  [Console]::Out.WriteLine($json)
  exit 0
}
function Fail-Result([string]$message) {
  Emit-Result @{ ok = $false; error = $message }
}

try {
  Add-Type -AssemblyName UIAutomationClient
  Add-Type -AssemblyName UIAutomationTypes
  Add-Type -AssemblyName System.Windows.Forms

  if (-not ("RtwReflect.RtwWin" -as [type])) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
namespace RtwReflect {
  public class RtwWin {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageRaw(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageText(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam);
    [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr hWnd);
  }
}
"@
  }

  $procs = @(Get-Process RTW3 -ErrorAction SilentlyContinue)
  if ($procs.Count -eq 0) { Fail-Result "Rule the Waves III is not running." }
  $designer = $null
  foreach ($proc in $procs) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    $wins = [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
    foreach ($w in $wins) {
      if ($w.Current.Name -like "*Ship design*") { $designer = $w; break }
    }
    if ($null -ne $designer) { break }
  }
  if ($null -eq $designer) { Fail-Result "RTW3 is running, but the Ship design screen is not open." }

  $all = $designer.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
  $items = @()
  foreach ($e in $all) {
    try {
      $id = [string]$e.Current.AutomationId
      if (-not $id) { continue }
      $r = $e.Current.BoundingRectangle
      $w = [double]$r.Width; $h = [double]$r.Height
      if ($w -le 0 -or $h -le 0) { continue }
      $items += [pscustomobject]@{ id = $id; cls = [string]$e.Current.ClassName; name = [string]$e.Current.Name; x = [double]$r.X; y = [double]$r.Y; w = $w; h = $h; en = [bool]$e.Current.IsEnabled; el = $e }
    } catch { }
  }

  function Find-Group([string]$caption) {
    $found = @($items | Where-Object { $_.cls -eq "TGroupBox" -and $_.name -eq $caption } | Select-Object -First 1)
    if ($found.Count -eq 0) { return $null }
    return $found[0]
  }
  function Test-Inside($c, $g) {
    $cx = $c.x + $c.w / 2.0
    $cy = $c.y + $c.h / 2.0
    return ($cx -ge $g.x -and $cx -le ($g.x + $g.w) -and $cy -ge $g.y -and $cy -le ($g.y + $g.h))
  }
  function Get-Spins-In($g) {
    return @($items | Where-Object { $_.cls -eq "TSpinEdit" -and $_.en -and (Test-Inside $_ $g) } | Sort-Object y, x)
  }
  function To-Double([string]$s) {
    if (-not $s) { return 0.0 }
    $t = $s.Trim().Replace(",", ".")
    $v = 0.0
    [void][double]::TryParse($t, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$v)
    return $v
  }

  $winRect = $designer.Current.BoundingRectangle
  $midX = [double]$winRect.X + ([double]$winRect.Width / 2.0)

  $leftCombos = @($items | Where-Object { $_.cls -eq "TComboBox" -and $_.en -and $_.w -ge 52 -and $_.w -le 72 -and $_.x -lt $midX } | Sort-Object y)
  if ($leftCombos.Count -ne 9) { Fail-Result ("Designer layout not recognised: expected 9 armour combos, found " + $leftCombos.Count + ". Make sure the Guns tab is open.") }
  $armourKeys = @("B", "BE", "BU", "D", "DE", "CT", "T", "TT", "SEC")
  $armourCtrls = @{}
  for ($i = 0; $i -lt 9; $i++) { $armourCtrls[$armourKeys[$i]] = $leftCombos[$i] }

  $armourTop = $leftCombos[0].y
  $leftSpins = @($items | Where-Object { $_.cls -eq "TSpinEdit" -and $_.en -and $_.w -ge 55 -and $_.w -le 70 -and $_.x -lt $midX -and $_.y -lt $armourTop } | Sort-Object y)
  if ($leftSpins.Count -lt 2) { Fail-Result "Designer layout not recognised: speed field not found." }
  $speedCtrl = $leftSpins[$leftSpins.Count - 1]

  $mainGroup = Find-Group "Main guns"
  $secGroup = Find-Group "Secondary guns"
  $terGroup = Find-Group "Tertiary guns"
  $aaGroup = Find-Group "Medium and light anti aircraft guns"
  if ($null -eq $mainGroup -or $null -eq $secGroup -or $null -eq $terGroup) { Fail-Result "The designer's Guns tab is not open (group boxes not found)." }

  $mainSpins = @(Get-Spins-In $mainGroup)
  if ($mainSpins.Count -lt 1) { Fail-Result "Main gun calibre field not found." }
  $mainCalCtrl = $mainSpins[0]

  $secSpins = @(Get-Spins-In $secGroup)
  if ($secSpins.Count -lt 2) { Fail-Result "Secondary gun fields not found." }
  $secTop = @($secSpins | Where-Object { $_.y -le ($secSpins[0].y + 8) } | Sort-Object x)
  if ($secTop.Count -lt 2) { Fail-Result "Secondary gun fields not found." }
  $secCalCtrl = $secTop[0]
  $secCountCtrl = $secTop[1]

  $terSpins = @(Get-Spins-In $terGroup)
  if ($terSpins.Count -lt 2) { Fail-Result "Tertiary gun fields not found." }
  $terTop = @($terSpins | Where-Object { $_.y -le ($terSpins[0].y + 8) } | Sort-Object x)
  if ($terTop.Count -lt 2) { Fail-Result "Tertiary gun fields not found." }
  $terCalCtrl = $terTop[0]
  $terCountCtrl = $terTop[1]

  $aaCtrlLAA = $null; $aaCtrlMAA = $null
  if ($null -ne $aaGroup) {
    $aaSpins = @(Get-Spins-In $aaGroup)
    if ($aaSpins.Count -ge 2) { $aaCtrlLAA = $aaSpins[0]; $aaCtrlMAA = $aaSpins[1] }
  }

  $nameCtrls = @($items | Where-Object { $_.cls -eq "TEdit" -and $_.en -and $_.w -ge 120 -and $_.y -lt $mainGroup.y } | Sort-Object y)
  $nameCtrl = $null
  if ($nameCtrls.Count -gt 0) { $nameCtrl = $nameCtrls[0] }

  function Get-ComboText($ctrl) {
    $h = [IntPtr][long]$ctrl.id
    $cur = [RtwReflect.RtwWin]::SendMessageRaw($h, 0x0147, [IntPtr]::Zero, [IntPtr]::Zero).ToInt32()
    if ($cur -lt 0) { return "" }
    $sb = New-Object System.Text.StringBuilder 256
    [void][RtwReflect.RtwWin]::SendMessageText($h, 0x0148, [IntPtr]$cur, $sb)
    return $sb.ToString()
  }

  function Get-SpinText($ctrl) {
    return [string]$ctrl.el.Current.Name
  }

  function Build-Readback {
    $arm = @{}
    foreach ($k in $armourKeys) { $arm[$k] = (To-Double (Get-ComboText $armourCtrls[$k])) }
    $g = @{
      main = (To-Double (Get-SpinText $mainCalCtrl));
      secondary = (To-Double (Get-SpinText $secCalCtrl));
      tertiary = (To-Double (Get-SpinText $terCalCtrl));
      secondaryCount = (To-Double (Get-SpinText $secCountCtrl));
      tertiaryCount = (To-Double (Get-SpinText $terCountCtrl));
    }
    $light = $null; $medium = $null
    if ($null -ne $aaCtrlLAA -and $null -ne $aaCtrlMAA) {
      $light = (To-Double (Get-SpinText $aaCtrlLAA)); $medium = (To-Double (Get-SpinText $aaCtrlMAA));
    }
    $nm = ""
    if ($null -ne $nameCtrl) { $nm = [string]$nameCtrl.el.Current.Name }
    return @{
      className = $nm;
      speed = (To-Double (Get-SpinText $speedCtrl));
      armour = $arm;
      guns = $g;
      aa = @{ light = $light; medium = $medium };
    }
  }

  if ($Mode -eq "read") {
    $rb = Build-Readback
    Emit-Result @{
      ok = $true; connected = $true; windowTitle = [string]$designer.Current.Name;
      hwnd = [int]$designer.Current.NativeWindowHandle;
      aaAvailable = ($null -ne $aaCtrlLAA -and $null -ne $aaCtrlMAA);
      values = $rb;
    }
  }

  if (-not $PayloadFile -or -not (Test-Path -LiteralPath $PayloadFile)) { Fail-Result "No payload file supplied." }
  $payload = Get-Content -LiteralPath $PayloadFile -Raw -Encoding UTF8 | ConvertFrom-Json

  function Invoke-ClickCtrl($ctrl) {
    $cx = [int]($ctrl.x + $ctrl.w / 2.0)
    $cy = [int]($ctrl.y + $ctrl.h / 2.0)
    [void][RtwReflect.RtwWin]::SetCursorPos($cx, $cy)
    Start-Sleep -Milliseconds 80
    [RtwReflect.RtwWin]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 45
    [RtwReflect.RtwWin]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 150
  }
  function Set-SpinValue($ctrl, [string]$value) {
    Invoke-ClickCtrl $ctrl
    [System.Windows.Forms.SendKeys]::SendWait("^a")
    Start-Sleep -Milliseconds 50
    [System.Windows.Forms.SendKeys]::SendWait($value)
    Start-Sleep -Milliseconds 60
    [System.Windows.Forms.SendKeys]::SendWait("{TAB}")
    Start-Sleep -Milliseconds 230
  }
  function Set-NameValue($ctrl, [string]$value) {
    Invoke-ClickCtrl $ctrl
    [System.Windows.Forms.SendKeys]::SendWait("^a")
    Start-Sleep -Milliseconds 50
    if ($value.Length -gt 0) {
      Set-Clipboard -Value $value
      Start-Sleep -Milliseconds 80
      [System.Windows.Forms.SendKeys]::SendWait("^v")
    } else {
      [System.Windows.Forms.SendKeys]::SendWait("{BACKSPACE}")
    }
    Start-Sleep -Milliseconds 60
    [System.Windows.Forms.SendKeys]::SendWait("{TAB}")
    Start-Sleep -Milliseconds 220
  }
  function Set-ComboIndex($ctrl, [int]$index) {
    $h = [IntPtr][long]$ctrl.id
    $n = [RtwReflect.RtwWin]::SendMessageRaw($h, 0x0146, [IntPtr]::Zero, [IntPtr]::Zero).ToInt32()
    if ($n -gt 0 -and $index -ge $n) { $index = $n - 1 }
    if ($index -lt 0) { $index = 0 }
    [void][RtwReflect.RtwWin]::SendMessageRaw($h, 0x014E, [IntPtr]$index, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 35
    $par = [RtwReflect.RtwWin]::GetParent($h)
    [void][RtwReflect.RtwWin]::SendMessageRaw($par, 0x0111, [IntPtr]1, $h)
    Start-Sleep -Milliseconds 70
  }

  $aaRequested = $false
  if ($null -ne $payload.aa) {
    if ([double]$payload.aa.LAA -gt 0 -or [double]$payload.aa.MAA -gt 0) { $aaRequested = $true }
  }
  if ($aaRequested -and ($null -eq $aaCtrlLAA -or $null -eq $aaCtrlMAA)) {
    Fail-Result "AA controls are not available in this designer (this game year has no AA technology yet)."
  }

  $hwnd = [IntPtr][int]$designer.Current.NativeWindowHandle
  [void][RtwReflect.RtwWin]::ShowWindow($hwnd, 9)
  Start-Sleep -Milliseconds 120
  [void][RtwReflect.RtwWin]::SetForegroundWindow($hwnd)
  Start-Sleep -Milliseconds 300

  Set-SpinValue $speedCtrl ([string]([int]$payload.speed))
  Set-SpinValue $mainCalCtrl ([string]([int]$payload.guns.main))
  Set-SpinValue $secCalCtrl ([string]([int]$payload.guns.secondary))
  Set-SpinValue $secCountCtrl ([string]([int]$payload.guns.secondaryCount))
  Set-SpinValue $terCalCtrl ([string]([int]$payload.guns.tertiary))
  Set-SpinValue $terCountCtrl ([string]([int]$payload.guns.tertiaryCount))
  if ($null -ne $aaCtrlLAA -and $null -ne $aaCtrlMAA -and $null -ne $payload.aa) {
    Set-SpinValue $aaCtrlLAA ([string]([int]$payload.aa.LAA))
    Set-SpinValue $aaCtrlMAA ([string]([int]$payload.aa.MAA))
  }

  foreach ($k in $armourKeys) {
    $inches = [double]$payload.armour.PSObject.Properties[$k].Value
    $idx = [int][Math]::Round($inches / 0.5)
    Set-ComboIndex $armourCtrls[$k] $idx
  }

  $hasNameProp = $null -ne $payload.PSObject.Properties["className"]
  if ($null -ne $nameCtrl -and $hasNameProp) {
    $nm = [string]$payload.className
    if ($nm.Length -gt 0) { Set-NameValue $nameCtrl $nm }
  }

  Start-Sleep -Milliseconds 350
  $rb = Build-Readback
  Emit-Result @{ ok = $true; readback = $rb; aaAvailable = ($null -ne $aaCtrlLAA -and $null -ne $aaCtrlMAA) }
} catch {
  Emit-Result @{ ok = $false; error = ($_.Exception.Message) }
}
""";
}
