# Functions used by Valorant-Optimizer.ps1. Nothing here runs on its own.
# Keep this file ASCII only: Windows PowerShell 5.1 misreads other characters.

$script:StateKey = 'HKLM:\SOFTWARE\ValorantOptimizer'   # saved originals, one set per PC, admin-only
$script:PlanName = 'Valorant Optimizer'
$script:Balanced = '381b4222-f694-41f0-9685-ff5bb260df2e'
$script:Guid = '[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}'

# ---------- Power plans ----------

function Invoke-PowerCfg {
    $ErrorActionPreference = 'Continue'   # 5.1 turns harmless native output into errors otherwise
    $out = & powercfg.exe @args 2>$null
    if ($LASTEXITCODE -ne 0) { throw "powercfg $args failed (code $LASTEXITCODE)." }
    $out
}

function Get-ActivePlan { [regex]::Match(((Invoke-PowerCfg /getactivescheme) -join "`n"), $script:Guid).Value }

function Test-Plan([string]$Id) {
    if (-not $Id) { return $false }
    ((Invoke-PowerCfg /list) -join "`n") -match [regex]::Escape($Id)
}

function Get-PowerValue([string]$Plan, $Setting) {
    # Plugged-in value is the second to last hex number, whatever the Windows language.
    # Returns $null when this Windows version does not have the setting.
    try { $text = (Invoke-PowerCfg /qh $Plan $Setting.subgroup $Setting.setting) -join "`n" } catch { return $null }
    $hex = [regex]::Matches($text, '0x[0-9a-fA-F]{8}')
    if ($hex.Count -lt 2) { return $null }
    [Convert]::ToInt32($hex[$hex.Count - 2].Value, 16)
}

# ---------- Registry ----------

function ConvertTo-NetPath([string]$Path) {
    $Path -replace '^HKLM:', 'HKEY_LOCAL_MACHINE' -replace '^HKCU:', 'HKEY_CURRENT_USER'
}

function Get-RegValue([string]$Path, [string]$Key) {
    [Microsoft.Win32.Registry]::GetValue((ConvertTo-NetPath $Path), $Key, $null)
}

function Set-RegValue([string]$Path, [string]$Key, $Value, [string]$Type) {
    if ($Type -eq 'String') { $Value = [string]$Value } else { $Type = 'DWord'; $Value = [int]$Value }
    [Microsoft.Win32.Registry]::SetValue((ConvertTo-NetPath $Path), $Key, $Value, [Microsoft.Win32.RegistryValueKind]$Type)
}

function Restore-RegValue($Saved) {
    if ($null -ne $Saved.original) { Set-RegValue $Saved.path $Saved.key $Saved.original $Saved.type; return }
    $item = Get-Item -LiteralPath $Saved.path -ErrorAction SilentlyContinue
    if ($item -and ($item.GetValueNames() -contains $Saved.key)) {
        Remove-ItemProperty -LiteralPath $Saved.path -Name ([Management.Automation.WildcardPattern]::Escape($Saved.key))
    }
}

function Test-RegOk($Tweak, $Current) {
    if ($null -eq $Current) { return [bool]$Tweak.missingIsOk }
    if ($Tweak.merge) { return ([string]$Current).Contains($Tweak.value) }
    if ($Tweak.accept) { return @($Tweak.accept) -contains $Current }
    $Current -eq $Tweak.value
}

function Get-NewRegValue($Tweak, $Current) {
    # "merge" changes one part of a text value and keeps whatever else is in it
    if (-not $Tweak.merge -or -not $Current) { return $Tweak.value }
    if ($Current -match $Tweak.merge) { return $Current -replace $Tweak.merge, $Tweak.value }
    "$Current$($Tweak.value)"
}

# ---------- PC detection ----------

function Initialize-Native {
    if ('PcNative' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class PcNative {
  [DllImport("kernel32.dll")] static extern bool GetSystemCpuSetInformation(IntPtr info, uint len, out uint ret, IntPtr process, uint flags);
  public static int EfficiencyClasses() {
    uint len; GetSystemCpuSetInformation(IntPtr.Zero, 0, out len, IntPtr.Zero, 0);
    if (len == 0) return 1;
    IntPtr p = Marshal.AllocHGlobal((int)len);
    try {
      if (!GetSystemCpuSetInformation(p, len, out len, IntPtr.Zero, 0)) return 1;
      HashSet<byte> classes = new HashSet<byte>(); int o = 0;
      while (o < len) { int size = Marshal.ReadInt32(p, o); if (size <= 0) break; classes.Add(Marshal.ReadByte(p, o + 18)); o += size; }
      return Math.Max(1, classes.Count);
    } finally { Marshal.FreeHGlobal(p); }
  }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Device {
    public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int Flags;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key; }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Mode {
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public ushort Spec, Driver, Size, Extra; public uint Fields;
    public int X, Y, Orientation, FixedOutput; public short Color, Duplex, YRes, TT, Collate;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public ushort LogPixels;
    public uint Bits, Width, Height, DisplayFlags, Hz, Icm1, Icm2, Media, Dither, R1, R2, PanW, PanH; }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string dev, uint i, ref Device d, uint flags);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string dev, int i, ref Mode m);
  public static string[] Displays() {
    List<string> list = new List<string>();
    for (uint i = 0; ; i++) {
      Device d = new Device(); d.cb = Marshal.SizeOf(typeof(Device));
      if (!EnumDisplayDevicesW(null, i, ref d, 0)) break;
      if ((d.Flags & 1) == 0) continue;
      Mode c = new Mode(); c.Size = (ushort)Marshal.SizeOf(typeof(Mode));
      if (!EnumDisplaySettingsW(d.Name, -1, ref c)) continue;
      uint max = c.Hz; Mode m = new Mode(); m.Size = c.Size;
      for (int k = 0; EnumDisplaySettingsW(d.Name, k, ref m); k++) if (m.Width == c.Width && m.Height == c.Height && m.Hz > max) max = m.Hz;
      list.Add(c.Width + "|" + c.Height + "|" + c.Hz + "|" + max + "|" + ((d.Flags & 4) != 0) + "|" + d.Text);
    }
    return list.ToArray();
  }
}
'@
}

function Get-ValorantExe {
    $yaml = Join-Path $env:ProgramData 'Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml'
    if (-not (Test-Path -LiteralPath $yaml)) { return $null }
    $m = [regex]::Match((Get-Content -LiteralPath $yaml -Raw), 'product_install_full_path:\s*"([^"]+)"')
    if (-not $m.Success) { return $null }
    $exe = ($m.Groups[1].Value -replace '/', '\').TrimEnd('\') + '\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe'
    if (Test-Path -LiteralPath $exe) { $exe } else { $null }
}

function Get-PcProfile {
    Initialize-Native
    $system = Get-CimInstance Win32_ComputerSystem
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $chassis = @((Get-CimInstance Win32_SystemEnclosure).ChassisTypes)
    $gpus = @(Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -match '^PCI\\VEN_(10DE|1002|8086)' } | ForEach-Object Name)
    $ram = @(Get-CimInstance Win32_PhysicalMemory)
    $antivirus = @(Get-CimInstance -Namespace root\SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction SilentlyContinue)
    $me = [Security.Principal.WindowsIdentity]::GetCurrent()
    $battery = @(Get-CimInstance Win32_Battery -ErrorAction SilentlyContinue)
    $laptop = ($system.PCSystemType -eq 2) -or [bool]($chassis | Where-Object { $_ -in 8, 9, 10, 14, 30, 31, 32 })
    [pscustomobject]@{
        Model        = "$($system.Manufacturer) $($system.Model)".Trim()
        Laptop       = $laptop
        Cpu          = "$($cpu.Name)".Trim()
        IntelHybrid  = ($cpu.Manufacturer -eq 'GenuineIntel') -and ([PcNative]::EfficiencyClasses() -gt 1)
        Gpus         = $gpus
        TwoGpus      = $gpus.Count -ge 2
        RamGB        = [int](($ram | Measure-Object Capacity -Sum).Sum / 1GB)
        RamSticks    = $ram.Count
        RamSlow      = [bool]($ram | Where-Object { $_.ConfiguredClockSpeed -and $_.Speed -and $_.ConfiguredClockSpeed -lt $_.Speed })
        Displays     = @([PcNative]::Displays() | ForEach-Object {
                $p = $_ -split '\|', 6
                [pscustomobject]@{ Size = "$($p[0])x$($p[1])"; Hz = [int]$p[2]; MaxHz = [int]$p[3]; Primary = $p[4] -eq 'True'; Gpu = $p[5] }
            })
        OnBattery    = $laptop -and [bool]($battery | Where-Object { $_.BatteryStatus -in 1, 4, 5 })
        AntivirusOn  = if ($antivirus) { [bool]($antivirus | Where-Object { ($_.productState -band 0xF000) -eq 0x1000 }) } else { $null }
        ValorantExe  = Get-ValorantExe
        SameUser     = (-not $system.UserName) -or ($system.UserName -eq $me.Name)
        Admin        = ([Security.Principal.WindowsPrincipal]$me).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    }
}

# ---------- Which tweaks fit this PC ----------

function Get-Decision($Tweak, $Pc) {
    # Pure logic, so tests can feed it made-up PCs
    $reasons = @{
        intelHybrid = 'only for Intel CPUs with P-cores and E-cores'
        twoGpus     = 'this PC has one graphics chip'
        valorant    = 'Valorant was not found'
    }
    $ok = @{ intelHybrid = $Pc.IntelHybrid; twoGpus = $Pc.TwoGpus; valorant = [bool]$Pc.ValorantExe }
    foreach ($need in @($Tweak.needs | Where-Object { $_ })) {
        if (-not $reasons.ContainsKey($need)) { throw "tweaks.json: unknown 'needs' value '$need' in '$($Tweak.id)'." }
        if (-not $ok[$need]) { return [pscustomobject]@{ Fit = 'skip'; Reason = $reasons[$need] } }
    }
    if ($Tweak.path -like 'HKCU:*' -and -not $Pc.SameUser) {
        return [pscustomobject]@{ Fit = 'skip'; Reason = 'run this from the Windows account you play on' }
    }
    $kind = if ($Pc.Laptop) { 'laptop' } else { 'desktop' }
    if ($Tweak.recommendedFor -contains 'any' -or $Tweak.recommendedFor -contains $kind) {
        return [pscustomobject]@{ Fit = 'recommended'; Reason = '' }
    }
    [pscustomobject]@{ Fit = 'optional'; Reason = "not recommended for a $kind by default" }
}

function Get-TweakList($Config, $Pc) {
    $plan = Get-ActivePlan
    foreach ($source in $Config.tweaks) {
        $t = $source | ConvertTo-Json -Depth 6 | ConvertFrom-Json   # work on a copy
        if ($t.type -eq 'registry') { $t.key = $t.key.Replace('{valorantExe}', [string]$Pc.ValorantExe) }
        $d = Get-Decision $t $Pc
        $row = [pscustomobject]@{ Id = $t.id; Name = $t.name; Fit = $d.Fit; Reason = $d.Reason; Current = ''; Wanted = ''; Ok = $false; Tweak = $t }
        if ($d.Fit -ne 'skip') {
            if ($t.type -eq 'power') {
                $found = @($t.settings | ForEach-Object { [pscustomobject]@{ Now = (Get-PowerValue $plan $_); Want = $_.value; Setting = $_ } } | Where-Object { $null -ne $_.Now })
                if (-not $found) { $row.Fit = 'skip'; $row.Reason = 'this Windows version does not have the setting' }
                else {
                    $t.settings = @($found | ForEach-Object Setting)
                    $row.Current = ($found.Now | Select-Object -Unique) -join '/'
                    $row.Wanted = ($found.Want | Select-Object -Unique) -join '/'
                    $row.Ok = -not ($found | Where-Object { $_.Now -ne $_.Want })
                }
            }
            else {
                $now = Get-RegValue $t.path $t.key
                $row.Current = if ($null -eq $now) { 'not set' } else { "$now" }
                $row.Wanted = "$($t.value)"
                $row.Ok = Test-RegOk $t $now
            }
        }
        $row
    }
}

# ---------- Saved originals ----------

function Get-State {
    $json = Get-RegValue $script:StateKey 'State'
    if (-not $json) { return $null }
    $s = $json | ConvertFrom-Json
    $s.registry = @($s.registry | Where-Object { $_ })
    $s
}

function Save-State($State) {
    Set-RegValue $script:StateKey 'State' ($State | ConvertTo-Json -Depth 5 -Compress) 'String'
}

function Import-Version1State([string]$File) {
    # Version 1 kept the originals in a file next to the script. Move them over once.
    if ((Get-State) -or -not (Test-Path -LiteralPath $File)) { return }
    $old = Get-Content -LiteralPath $File -Raw | ConvertFrom-Json
    if (-not (Test-Plan $old.ourPlan)) { return }   # belongs to another PC, or was already undone
    $registry = @($old.registry | Where-Object { $_ } | ForEach-Object { [pscustomobject]@{ path = $_.path; key = $_.key; type = 'DWord'; original = $_.original } })
    Save-State ([pscustomobject]@{ originalPlan = $old.originalPlan; ourPlan = $old.ourPlan; registry = $registry })
    Remove-Item -LiteralPath $File
}

# ---------- Apply and undo ----------

function Invoke-Apply($Rows) {
    # $Rows becomes the full set of active tweaks: anything applied earlier but not in it is put back.
    $active = Get-ActivePlan
    $state = Get-State
    if (-not $state) { $state = [pscustomobject]@{ originalPlan = $active; ourPlan = $null; registry = @() } }
    elseif ($active -ne $state.ourPlan) { $state.originalPlan = $active }   # the user picked another plan since
    if (-not (Test-Plan $state.originalPlan)) { $state.originalPlan = $script:Balanced }

    $reg = @($Rows | Where-Object { $_.Tweak.type -eq 'registry' } | ForEach-Object Tweak)
    foreach ($saved in @($state.registry)) {
        if (-not ($reg | Where-Object { $_.path -eq $saved.path -and $_.key -eq $saved.key })) {
            Restore-RegValue $saved
            $state.registry = @($state.registry | Where-Object { $_ -ne $saved })
            Save-State $state
        }
    }
    foreach ($t in $reg) {
        $now = Get-RegValue $t.path $t.key
        if (Test-RegOk $t $now) { continue }
        if (-not ($state.registry | Where-Object { $_.path -eq $t.path -and $_.key -eq $t.key })) {
            $state.registry = @($state.registry) + [pscustomobject]@{ path = $t.path; key = $t.key; type = $t.valueType; original = $now }
            Save-State $state   # save the original before changing it
        }
        Set-RegValue $t.path $t.key (Get-NewRegValue $t $now) $t.valueType
    }

    $power = @($Rows | Where-Object { $_.Tweak.type -eq 'power' } | ForEach-Object { $_.Tweak.settings })
    $oldPlan = $state.ourPlan
    if ($power) {
        # Always start from a fresh copy of the user's own plan, so no old tweak lingers
        $new = [regex]::Match(((Invoke-PowerCfg /duplicatescheme $state.originalPlan) -join "`n"), $script:Guid).Value
        if (-not $new) { throw 'Windows did not create the new power plan.' }
        $state.ourPlan = $new
        Save-State $state
        Invoke-PowerCfg /changename $new $script:PlanName | Out-Null
        foreach ($s in $power) { Invoke-PowerCfg /setacvalueindex $new $s.subgroup $s.setting $s.value | Out-Null }
        Invoke-PowerCfg /setactive $new | Out-Null
    }
    elseif ($oldPlan) {
        Invoke-PowerCfg /setactive $state.originalPlan | Out-Null
        $state.ourPlan = $null
        Save-State $state
    }
    if (Test-Plan $oldPlan) { Invoke-PowerCfg /delete $oldPlan | Out-Null }
}

function Invoke-Undo {
    $state = Get-State
    if (-not $state) { return $false }
    foreach ($saved in $state.registry) { Restore-RegValue $saved }
    if ($state.ourPlan) {
        if ((Get-ActivePlan) -eq $state.ourPlan) {
            $back = if (Test-Plan $state.originalPlan) { $state.originalPlan } else { $script:Balanced }
            Invoke-PowerCfg /setactive $back | Out-Null
        }
        if (Test-Plan $state.ourPlan) { Invoke-PowerCfg /delete $state.ourPlan | Out-Null }
    }
    Remove-Item -LiteralPath $script:StateKey -Recurse
    $true
}
