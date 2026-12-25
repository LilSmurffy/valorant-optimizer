# Drives the WinPulse window through UI Automation, the interface screen readers use. Dot-source this file.
# It never moves the mouse, and starts the app in sandbox mode, so nothing in Windows is changed.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class WindowShot {
  [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Rect r);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w, IntPtr dc, uint flags);
  [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr w, int x, int y, int width, int height, bool repaint);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
  // Shows a minimized window again without taking the focus
  public static void Unminimize(IntPtr w) { if (IsIconic(w)) { ShowWindow(w, 4); System.Threading.Thread.Sleep(600); } }
  public static bool Minimize(IntPtr w) { return ShowWindow(w, 7); }
  static WindowShot() { SetProcessDPIAware(); }
  public static void Save(IntPtr w, string file) {
    Rect r; GetWindowRect(w, out r);
    using (Bitmap b = new Bitmap(r.R - r.L, r.B - r.T)) { using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(w, dc, 2); g.ReleaseHdc(dc); }
      using (Bitmap c = b.Clone(new Rectangle(8, 1, b.Width - 16, b.Height - 9), b.PixelFormat)) c.Save(file); } }
  public static void Size(IntPtr w, int width, int height) { Rect r; GetWindowRect(w, out r); MoveWindow(w, r.L, r.T, width, height, true); }
}
'@
$script:Ae = [Windows.Automation.AutomationElement]
$script:Tree = [Windows.Automation.TreeScope]

function Start-App([string]$Exe, [string[]]$Arguments = @('--sandbox')) {
    $script:Stopped = $false
    $script:App = Start-Process $Exe -ArgumentList $Arguments -PassThru
    [void]$script:App.Handle  # without this, Windows PowerShell cannot read the exit code later
    $script:Root = Wait-For { $script:App.Refresh(); if ($script:App.MainWindowHandle -ne 0) { $script:Ae::FromHandle($script:App.MainWindowHandle) } } 'the window'
}
function Assert-Running { if (-not $script:Stopped -and $script:App.HasExited) { throw 'WinPulse is no longer running.' } }
function Wait-For([scriptblock]$Get, [string]$What, [int]$Seconds = 20) {
    $until = (Get-Date).AddSeconds($Seconds)
    do { Assert-Running; $r = & $Get; if ($r) { return $r }; Start-Sleep -Milliseconds 100 } while ((Get-Date) -lt $until)
    throw "Timed out waiting for $What."
}
function Get-All { $script:Root.FindAll($script:Tree::Descendants, [Windows.Automation.Condition]::TrueCondition) }
function Find-Id([string]$Id, $Within = $script:Root) { $Within.FindFirst($script:Tree::Descendants, [Windows.Automation.PropertyCondition]::new($script:Ae::AutomationIdProperty, $Id)) }
function Find-Name([string]$Name, [string]$Type) {
    Get-All | Where-Object { $_.Current.Name -like $Name -and (-not $Type -or $_.Current.ControlType.ProgrammaticName -eq "ControlType.$Type") } | Select-Object -First 1
}
function Get-Texts { @(Get-All | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' } | ForEach-Object { $_.Current.Name }) }
function Invoke-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Select-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Switch-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
function Expand-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() }
function Open-Page([string]$Name) { Select-Element (Wait-For { Find-Id "Nav$Name" } "the $Name menu item"); Start-Sleep -Milliseconds 700 }
function Save-Shot([string]$File) { $script:App.Refresh(); [WindowShot]::Unminimize($script:App.MainWindowHandle); [WindowShot]::Save($script:App.MainWindowHandle, $File) }
function Stop-App {
    Assert-Running
    $script:Stopped = $true
    [void]$script:App.CloseMainWindow()
    if (-not $script:App.WaitForExit(8000)) { Stop-Process -Id $script:App.Id; throw 'WinPulse did not close by itself.' }
    if ($script:App.ExitCode -ne 0) { throw ('WinPulse crashed while closing. Exit code 0x{0:X8}.' -f $script:App.ExitCode) }
}
