# Drives the RemedyOs window through UI Automation, the interface screen readers use. Dot-source this file.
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
  // For the file dialog, whose old controls do not answer UI Automation on a desktop that is not on the screen
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr w, uint message, IntPtr wide, string text);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, uint message, IntPtr wide, IntPtr text);
  public static void Type(IntPtr edit, string text) { SendMessage(edit, 0x000C, IntPtr.Zero, text); }
  // The command that a press of the button sends. A real press only works in the active window
  public static void Press(IntPtr dialog, int id, IntPtr button) { PostMessage(dialog, 0x0111, (IntPtr)id, button); }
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
    $script:App = if ($Arguments) { Start-Process $Exe -ArgumentList $Arguments -PassThru } else { Start-Process $Exe -PassThru }
    [void]$script:App.Handle  # without this, Windows PowerShell cannot read the exit code later
    $script:Root = Wait-For { $script:App.Refresh(); if ($script:App.MainWindowHandle -ne 0) { $script:Ae::FromHandle($script:App.MainWindowHandle) } } 'the window'
}
function Assert-Running { if (-not $script:Stopped -and $script:App.HasExited) { throw 'RemedyOs is no longer running.' } }
function Wait-For([scriptblock]$Get, [string]$What, [int]$Seconds = 20) {
    $until = (Get-Date).AddSeconds($Seconds)
    do { Assert-Running; $r = & $Get; if ($r) { return $r }; Start-Sleep -Milliseconds 100 } while ((Get-Date) -lt $until)
    throw "Timed out waiting for $What."
}
# Asks for the names and types of everything at once. One question for each element would take seconds on a full page
function Get-All([string]$Type, $Within = $script:Root) {
    $condition = if ($Type) { [Windows.Automation.PropertyCondition]::new($script:Ae::ControlTypeProperty, [Windows.Automation.ControlType]::$Type) } else { [Windows.Automation.Condition]::TrueCondition }
    $request = [Windows.Automation.CacheRequest]::new()
    foreach ($p in $script:Ae::NameProperty, $script:Ae::ControlTypeProperty, $script:Ae::AutomationIdProperty, $script:Ae::IsEnabledProperty) { $request.Add($p) }
    $active = $request.Activate()
    try { $Within.FindAll($script:Tree::Descendants, $condition) } finally { $active.Dispose() }
}
function Find-Id([string]$Id, $Within = $script:Root) { $Within.FindFirst($script:Tree::Descendants, [Windows.Automation.PropertyCondition]::new($script:Ae::AutomationIdProperty, $Id)) }
function Find-Name([string]$Name, [string]$Type) { foreach ($e in Get-All $Type) { if ($e.Cached.Name -like $Name) { return $e } } }
function Get-Texts { @(foreach ($e in Get-All 'Text') { $e.Cached.Name }) }
# On a desktop that is not on the screen, Windows takes two seconds for each of these, because it first tries to bring the window to the front
function Invoke-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Select-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Switch-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
function Expand-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() }
function Open-Page([string]$Name) { Select-Element (Wait-For { Find-Id "Nav$Name" } "the $Name menu item"); Start-Sleep -Milliseconds 400 }
function Save-Shot([string]$File) { $script:App.Refresh(); [WindowShot]::Unminimize($script:App.MainWindowHandle); [WindowShot]::Save($script:App.MainWindowHandle, $File) }
# Types a path into the file dialog of Windows, which belongs to the RemedyOs process but is a window of its own
function Select-File([string]$Path) {
    $ours = [Windows.Automation.PropertyCondition]::new($script:Ae::ProcessIdProperty, $script:App.Id)
    $dialog = Wait-For { foreach ($w in $script:Root.FindAll($script:Tree::Children, $ours)) { if ($w.Current.ClassName -eq '#32770') { return $w } }
        foreach ($w in $script:Ae::RootElement.FindAll($script:Tree::Children, $ours)) { if ($w.Current.ClassName -eq '#32770') { return $w } } } 'the file dialog'
    $edit = Wait-For { $dialog.FindFirst($script:Tree::Descendants, [Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new($script:Ae::AutomationIdProperty, '1148'), [Windows.Automation.PropertyCondition]::new($script:Ae::ClassNameProperty, 'Edit'))) } 'the box for the file name'
    [WindowShot]::Type([IntPtr]$edit.Current.NativeWindowHandle, $Path)
    [WindowShot]::Press([IntPtr]$dialog.Current.NativeWindowHandle, 1, [IntPtr](Wait-For { Find-Id '1' $dialog } 'the Open button').Current.NativeWindowHandle)
}
function Stop-App {
    Assert-Running
    $script:Stopped = $true
    [void]$script:App.CloseMainWindow()
    if (-not $script:App.WaitForExit(8000)) { Stop-Process -Id $script:App.Id; throw 'RemedyOs did not close by itself.' }
    if ($script:App.ExitCode -ne 0) { throw ('RemedyOs crashed while closing. Exit code 0x{0:X8}.' -f $script:App.ExitCode) }
}
