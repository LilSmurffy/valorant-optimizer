<#
.SYNOPSIS
  Game-like CPU frame-pacing test. Compares power plans in under a minute.
.DESCRIPTION
  Each "frame" does main-thread work, wakes 4 sleeping workers, then waits for
  them. That is roughly how a CPU-bound game behaves, so it shows both clock
  speed (average) and core wake-up delays (1% / 0.1% lows).
  It does not touch Valorant. The numbers only mean something relative to each
  other, they are NOT Valorant FPS.
  Plans run in mirrored order (A B B A) so heat build-up hits each one equally.
.EXAMPLE
  .\Test-FramePacing.ps1 -Plan SCHEME_CURRENT
.EXAMPLE
  .\Test-FramePacing.ps1 -Plan <guidA>,<guidB> -Seconds 8
#>
param(
    [Parameter(Mandatory)][string[]]$Plan,
    [ValidateRange(3, 60)][int]$Seconds = 7
)
$ErrorActionPreference = 'Stop'

if (-not ('FramePacing' -as [type])) {
    Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Diagnostics; using System.Threading; using System.Threading.Tasks;
public static class FramePacing {
  static double Work(int n){ double x=1; for(int i=0;i<n;i++) x=Math.Sqrt(x+i); return x; }
  public static double sink;
  static double[] Run(int seconds){
    const int W=4; bool stop=false;
    var go=new SemaphoreSlim[W]; var done=new CountdownEvent(W); var ts=new Thread[W];
    for(int k=0;k<W;k++){ int id=k; go[k]=new SemaphoreSlim(0);
      ts[k]=new Thread(()=>{ while(true){ go[id].Wait(); if(Volatile.Read(ref stop)) return; sink=Work(120000); done.Signal(); } }); ts[k].IsBackground=true; ts[k].Start(); }
    var times=new List<double>(200000); var total=Stopwatch.StartNew(); long last=Stopwatch.GetTimestamp();
    while(total.Elapsed.TotalSeconds<seconds){
      sink=Work(250000); done.Reset(); for(int k=0;k<W;k++) go[k].Release(); done.Wait();
      long now=Stopwatch.GetTimestamp(); times.Add((now-last)*1000.0/Stopwatch.Frequency); last=now; }
    Volatile.Write(ref stop,true); for(int k=0;k<W;k++) go[k].Release();
    return times.ToArray(); }
  public static Task<double[]> Start(int s){ return Task.Factory.StartNew(()=>Run(s), TaskCreationOptions.LongRunning); }
}
'@
}

$original = [regex]::Match((powercfg /getactivescheme), '[0-9a-f-]{36}').Value
$order = @($Plan) + @($Plan[($Plan.Count - 1)..0])
$all = @{}
try {
    [void][FramePacing]::Start(3).Result          # warm-up, discarded
    foreach ($p in $order) {
        powercfg /setactive $p
        Start-Sleep -Milliseconds 700
        $t = [FramePacing]::Start($Seconds)
        Start-Sleep -Milliseconds ([int]($Seconds * 500))
        # CIM classes instead of Get-Counter: counter names are translated on non-English Windows
        $cpu = Get-CimInstance Win32_PerfFormattedData_Counters_ProcessorInformation -Filter "Name='_Total'" -ErrorAction SilentlyContinue
        $heat = Get-CimInstance Win32_PerfFormattedData_Counters_ThermalZoneInformation -ErrorAction SilentlyContinue | Measure-Object Temperature -Maximum
        if (-not $all[$p]) { $all[$p] = [Collections.Generic.List[object]]::new() }
        $s = [double[]]$t.Result; [array]::Sort($s)
        $all[$p].Add([pscustomobject]@{
            Avg = ($s | Measure-Object -Average).Average
            P99 = $s[[int]($s.Count * .99)]; P999 = $s[[Math]::Min($s.Count - 1, [int]($s.Count * .999))]
            Clock = $cpu.PercentProcessorPerformance; Limit = $cpu.PercentPerformanceLimit
            TempC = if ($heat.Maximum -gt 273) { $heat.Maximum - 273 } else { $null }   # many PCs have no such sensor
        })
    }
}
finally { powercfg /setactive $original }

foreach ($p in $Plan) {
    $r = $all[$p]
    [pscustomobject]@{
        Plan        = $p
        AvgFps      = [int](1000 / ($r | Measure-Object Avg -Average).Average)
        Low1pct     = [int](1000 / ($r | Measure-Object P99 -Average).Average)
        Low01pct    = [int](1000 / ($r | Measure-Object P999 -Average).Average)
        RunsAvgFps  = ($r | ForEach-Object { [int](1000 / $_.Avg) }) -join ' / '
        RunsLow1pct = ($r | ForEach-Object { [int](1000 / $_.P99) }) -join ' / '
        ClockPct    = [int]($r | Measure-Object Clock -Average).Average
        LimitPct    = [int]($r | Measure-Object Limit -Average).Average
        TempC       = [int]($r | Measure-Object TempC -Average).Average
    }
}
