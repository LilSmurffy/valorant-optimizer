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
  // What a message window of Windows says. Its text does not answer UI Automation on such a desktop either
  [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr w, int id);
  [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] static extern IntPtr ReadMessage(IntPtr w, uint message, IntPtr size, System.Text.StringBuilder text);
  public static string MessageOf(IntPtr box) { var text = new System.Text.StringBuilder(4000); ReadMessage(GetDlgItem(box, 0xFFFF), 0x000D, (IntPtr)text.Capacity, text); return text.ToString(); }
  // The command that a press of the button sends. A real press only works in the active window
  public static void Press(IntPtr dialog, int id, IntPtr button) { PostMessage(dialog, 0x0111, (IntPtr)id, button); }
  [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, int id);
  [DllImport("kernel32.dll")] static extern bool TerminateThread(IntPtr thread, uint code);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
  public static void EndThread(int id) { IntPtr t = OpenThread(1, false, id); if (t != IntPtr.Zero) { TerminateThread(t, 1); CloseHandle(t); } }
  static WindowShot() { SetProcessDPIAware(); }
  public static void Save(IntPtr w, string file) {
    Rect r; GetWindowRect(w, out r);
    using (Bitmap b = new Bitmap(r.R - r.L, r.B - r.T)) { using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(w, dc, 2); g.ReleaseHdc(dc); }
      using (Bitmap c = b.Clone(new Rectangle(8, 1, b.Width - 16, b.Height - 9), b.PixelFormat)) c.Save(file); } }
  [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr w);
  public static int Dpi(IntPtr w) { return GetDpiForWindow(w); }
  // Keys for the window itself, also when it is on a desktop that nobody sees. SendKeys needs the window in front of the user
  [StructLayout(LayoutKind.Sequential)] struct Input { public int Size, Flags; public IntPtr Active, Focus, Capture, Menu, Move, Caret; public Rect Place; }
  [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref Input info);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint process);
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, System.Text.StringBuilder name, int size);
  delegate bool EachWindow(IntPtr w, IntPtr extra);
  [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, IntPtr extra);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
  /// <summary>The visible dialog box of Windows that a program has open, or zero.</summary>
  public static IntPtr Dialog(int program) {
    IntPtr found = IntPtr.Zero;
    EnumWindows((w, extra) => {
      uint p; GetWindowThreadProcessId(w, out p); if (p != (uint)program || !IsWindowVisible(w)) return true;
      var name = new System.Text.StringBuilder(200); GetClassName(w, name, 200); if (name.ToString() != "#32770") return true;
      found = w; return false;
    }, IntPtr.Zero);
    return found;
  }
  public static IntPtr Focus(IntPtr top) { uint p; Input i = new Input(); i.Size = Marshal.SizeOf(typeof(Input)); GetGUIThreadInfo(GetWindowThreadProcessId(top, out p), ref i); return i.Focus; }
  public static string FocusName(IntPtr top) { IntPtr w = Focus(top); if (w == IntPtr.Zero) return "no window"; System.Text.StringBuilder s = new System.Text.StringBuilder(200); GetClassName(w, s, 200); return s.ToString(); }
  // Somebody who types while the test starts would leave Shift or Ctrl down for it
  public static void AllKeysUp(IntPtr top) { uint p, t = GetWindowThreadProcessId(top, out p), me = GetCurrentThreadId(); AttachThreadInput(me, t, true); SetKeyboardState(new byte[256]); AttachThreadInput(me, t, false); }
  public static bool Key(IntPtr top, int key) { IntPtr w = Focus(top); if (w == IntPtr.Zero) return false; int more = key >= 0x21 && key <= 0x28 ? 1 << 24 : 0; PostMessage(w, 0x100, (IntPtr)key, (IntPtr)(1 | more)); PostMessage(w, 0x101, (IntPtr)key, (IntPtr)unchecked((int)0xC0000001 | more)); return true; }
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
    $until = (Get-Date).AddSeconds($Seconds); $why = ''
    # While a page is drawn again, asking it can fail for a moment. That means "not yet", and only counts when it stays so
    do { Assert-Running; try { $why = ''; $r = & $Get } catch { $r = $null; $why = " The last answer was: $($_.Exception.Message)" }; if ($r) { return $r }; Start-Sleep -Milliseconds 100 } while ((Get-Date) -lt $until)
    throw "Timed out waiting for $What.$why"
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
# The same for something that has to be there. A slow PC may need a moment to draw it
function Get-Id([string]$Id, $Within = $script:Root) { Get-Sure { Find-Id $Id $Within } "'$Id'" }
function Get-Named([string]$Name, [string]$Type) { Get-Sure { Find-Name $Name $Type } "'$Name'" }
# Writes down what was not there at once, and for how long. The report shows it, so that something that is often missing does not stay unseen
$script:Late = @()
function Get-Sure([scriptblock]$Get, [string]$What) {
    $first = try { & $Get } catch { $null }
    if ($first) { return $first }
    $clock = [Diagnostics.Stopwatch]::StartNew(); $found = Wait-For $Get $What
    $script:Late += "$What after $($clock.ElapsedMilliseconds) ms"; $found
}
# For something that not every PC has. It gets a few seconds to appear, and then there is nothing
function Find-Optional([string]$Name, [string]$Type) { try { Wait-For { Find-Name $Name $Type } "'$Name'" 4 } catch { Assert-Running } }
function Get-Texts { @(foreach ($e in Get-All 'Text') { $e.Cached.Name }) }
# On a desktop that is not on the screen, Windows takes two seconds for each of these, because it first tries to bring the window to the front
function Invoke-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Select-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
function Switch-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
function Collapse-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() }
function Expand-Element($Element) { $Element.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() }
# Every page and the entry of the menu it belongs to. A unit test compares this with the app
$script:Pages = [ordered]@{
    GoHome = 'Dashboard', 'PcDetails', 'Health', 'Recommendations'
    GoOptimize = 'Cleanup', 'Optimize', 'Telemetry', 'Privacy', 'Power', 'Personalization', 'WindowsAi'
    GoApps = 'AppCenter', 'Apps'
    GoGaming = 'Games', 'Benchmark'
    GoDrivers = 'Drivers', 'Graphics'
    GoUndo = 'History', 'Recovery'
    GroupExpert = 'Services', 'Startup', 'Tasks', 'Features', 'Tweaks', 'Profiles', 'Processor', 'Devices', 'Sound', 'Storage', 'Network', 'Firmware', 'Detector', 'Diagnostics', 'Tools', 'Registry'
    Bottom = 'Settings', 'About'
}
function Get-PageIds { $script:Pages.Values | ForEach-Object { $_ } }
# An entry of an open box. The menu can have an entry with the same name, for example Storage
function Find-InBox([string]$Name) { Get-All 'ListItem' | Where-Object { $_.Cached.Name -eq $Name -and $_.Current.AutomationId -notmatch '^(Nav|Go|Group)' } | Select-Object -First 1 }
function Open-Page([string]$Name) {
    if (-not (Find-Id "Nav$Name")) {
        $place = foreach ($p in $script:Pages.Keys) { if ($script:Pages[$p] -contains $Name) { $p } }
        if ($place -eq 'GroupExpert') { Expand-Element (Get-Id $place) } elseif ($place -like 'Go*') { Select-Element (Get-Id $place) }
    }
    Select-Element (Wait-For { Find-Id "Nav$Name" } "the entry of the page $Name"); Start-Sleep -Milliseconds 400
}
function Save-Shot([string]$File) { $script:App.Refresh(); [WindowShot]::Unminimize($script:App.MainWindowHandle); [WindowShot]::Save($script:App.MainWindowHandle, $File) }
# Types a path into the file dialog of Windows, which belongs to the RemedyOs process but is a window of its own
function Select-File([string]$Path) {
    # Windows itself is asked for the dialog. The interface for screen readers did not always list it. The first dialog on a new PC can take long
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $dialog = Wait-For { $w = [WindowShot]::Dialog($script:App.Id); if ($w -ne [IntPtr]::Zero) { $script:Ae::FromHandle($w) } } 'the file dialog' 60
    if ($clock.ElapsedMilliseconds -gt 5000) { $script:Late += "the file dialog after $($clock.ElapsedMilliseconds) ms" }
    $edit = Wait-For { $dialog.FindFirst($script:Tree::Descendants, [Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new($script:Ae::AutomationIdProperty, '1148'), [Windows.Automation.PropertyCondition]::new($script:Ae::ClassNameProperty, 'Edit'))) } 'the box for the file name'
    [WindowShot]::Type([IntPtr]$edit.Current.NativeWindowHandle, $Path)
    [WindowShot]::Press([IntPtr]$dialog.Current.NativeWindowHandle, 1, [IntPtr](Wait-For { Find-Id '1' $dialog } 'the Open button').Current.NativeWindowHandle)
}
# Where every thread of a stuck program is, if the debugger of the Windows SDK is on this PC
function Get-Stacks {
    $script:App.Refresh(); "        Window $($script:App.MainWindowHandle), answers: $($script:App.Responding), $($script:App.Threads.Count) threads, $([int]$script:App.TotalProcessorTime.TotalSeconds) s of processor time"
    $debugger = 'x64', 'arm64' | ForEach-Object { "${env:ProgramFiles(x86)}\Windows Kits\10\Debuggers\$_\cdb.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($debugger) { & $debugger -pv -p $script:App.Id -c '.symfix; .reload; ~*k 45; q' 2>&1 | ForEach-Object { "        $_" } }
}
# A program that is stuck at its very end counts as ending already, so neither Stop-Process nor taskkill can end it. Its last thread can be ended
function Remove-App {
    Stop-Process -Id $script:App.Id -Force -ErrorAction SilentlyContinue
    if ($script:App.WaitForExit(3000)) { return }
    Get-CimInstance Win32_Thread -Filter "ProcessHandle='$($script:App.Id)'" | ForEach-Object { [WindowShot]::EndThread([int]$_.Handle) }
    if (-not $script:App.WaitForExit(5000)) { "        The stuck RemedyOs, process $($script:App.Id), could not be ended." }
}
function Stop-App {
    Assert-Running
    $script:Stopped = $true
    $asked = $script:App.CloseMainWindow()
    if (-not $script:App.WaitForExit(8000)) { Get-Stacks; Remove-App; throw "RemedyOs did not close by itself. The window took the request: $asked" }
    if ($script:App.ExitCode -ne 0) { throw ('RemedyOs crashed while closing. Exit code 0x{0:X8}.' -f $script:App.ExitCode) }
}
