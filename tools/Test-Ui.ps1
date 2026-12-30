# Drives the debug app through Windows' accessibility API, without touching the mouse or keyboard.
#   Test-Ui.ps1 list | press "name" | size 380 720 | shot file.png | text "value" | toggle "name" | tab "name"
param([string]$do = 'list', [string]$a, [string]$b)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class W {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  public struct R { public int L, T, Rr, B; } }
"@
[void][W]::SetProcessDPIAware()
$A_ = [Windows.Automation.AutomationElement]; $T_ = [Windows.Automation.TreeScope]
$window = $null
$until = (Get-Date).AddSeconds(5)
while (!$window -and (Get-Date) -lt $until) {
    foreach ($w in $A_::RootElement.FindAll($T_::Children, (New-Object Windows.Automation.PropertyCondition($A_::ClassNameProperty, 'ApplicationFrameWindow')))) { if ($w.Current.Name -eq 'Simple Sideload') { $window = $w } }
    if (!$window) { Start-Sleep -Milliseconds 200 }
}
if (!$window) { 'no window'; exit 1 }
$h = [IntPtr]$window.Current.NativeWindowHandle
# Waits for the thing to appear, so scripts don't need to guess how long a page takes.
function Find($name, $property = $A_::NameProperty) {
    $until = (Get-Date).AddSeconds(5)
    do {
        # "*install " finds anything that starts with "install ".
        $all = if ("$name".StartsWith('*')) { $window.FindAll($T_::Descendants, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name.StartsWith($name.Substring(1)) } } else { $window.FindAll($T_::Descendants, (New-Object Windows.Automation.PropertyCondition($property, $name))) }
        foreach ($e in $all) { if ($e.Current.IsEnabled -and $e.GetSupportedPatterns().Count) { return $e } }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $until)
    "nothing called '$name'"; exit 1
}
function Do-Step($do, $a, $b) {
switch ($do) {
    'list' { foreach ($e in $window.FindAll($T_::Descendants, [Windows.Automation.Condition]::TrueCondition)) { $c = $e.Current; if ($c.Name -and !$c.IsOffscreen) { "$($c.ControlType.ProgrammaticName.Replace('ControlType.','')): $($c.Name)" } } }
    'press' {
        $e = Find $a; $p = $null
        if ($e.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke() } else { "can't press '$a': $($e.GetSupportedPatterns().ProgrammaticName)" }
    }
    'tab' { (Find $a).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
    'toggle' { (Find $a).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
    'wait' { [void](Find $a) }
    'text' {
        # A dialog that's still opening can lose the text, so put it in until it stays.
        $box = (Find ([Windows.Automation.ControlType]::Edit) $A_::ControlTypeProperty).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
        do { $box.SetValue($a); Start-Sleep -Milliseconds 400 } while ($box.Current.Value -ne $a)
    }
    'size' { $s = [W]::GetDpiForWindow($h) / 96; [void][W]::SetWindowPos($h, [IntPtr]1, 60, 60, [int]([int]$a * $s), [int]([int]$b * $s), 0x10) }
    'shot' {
        $r = New-Object W+R; [void][W]::GetWindowRect($h, [ref]$r)
        $bmp = New-Object Drawing.Bitmap ($r.Rr - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($bmp); $dc = $g.GetHdc()
        [void][W]::PrintWindow($h, $dc, 2); $g.ReleaseHdc($dc); $bmp.Save($a); "$($bmp.Width)x$($bmp.Height)"
    }
}
}
if ($do -ne 'run') { Do-Step $do $a $b; exit 0 }
foreach ($step in $a.Split('|')) {
    $verb, $rest = $step.Split(' ', 2)
    if ($verb -eq 'pause') { Start-Sleep -Milliseconds $rest; continue }
    if ($verb -eq 'size') { $rest, $b = $rest.Split(' ') }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Do-Step $verb $rest $b
    "  $step ($($clock.ElapsedMilliseconds) ms)"
}
