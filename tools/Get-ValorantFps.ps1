<#
.SYNOPSIS
  Reports your real in-match FPS from the log files Valorant already writes.
.DESCRIPTION
  Valorant logs a performance summary after every round. This script only reads
  those text logs: no overlay, no injection, nothing Vanguard would care about.
  It never prints account or match IDs.

  Compare the same game mode before and after a change. Deathmatch and small
  modes run much faster than a normal 5v5 match.
.EXAMPLE
  .\Get-ValorantFps.ps1
.EXAMPLE
  .\Get-ValorantFps.ps1 -Since '2026-12-25'
#>
param([datetime]$Since = [datetime]::MinValue, [switch]$PerRound)

$dir = Join-Path $env:LOCALAPPDATA 'VALORANT\Saved\Logs'
if (-not (Test-Path $dir)) { throw "No Valorant logs found in $dir" }

$rounds = foreach ($file in Get-ChildItem $dir -Filter 'ShooterGame*.log' | Where-Object LastWriteTime -ge $Since) {
    # Share ReadWrite so this also works while the game is running
    $stream = [IO.FileStream]::new($file.FullName, 'Open', 'Read', 'ReadWrite')
    $reader = [IO.StreamReader]::new($stream)
    $r = $null
    try {
        while ($null -ne ($line = $reader.ReadLine())) {
            if ($null -eq $r) {
                if ($line.Contains('End of Round Perf') -and $line -match '^\[(\d{4})\.(\d\d)\.(\d\d)-(\d\d)\.(\d\d)\.(\d\d)') {
                    $utc = [datetime]::new([int]$matches[1], [int]$matches[2], [int]$matches[3], [int]$matches[4], [int]$matches[5], [int]$matches[6], [DateTimeKind]::Utc)
                    $r = @{ Session = $file.Name; Time = $utc.ToLocalTime(); Low = 0; Mid = 0; High = 0 }
                }
            }
            elseif ($line -match 'Avg\.Frametime \(ms\): ([\d.]+)') { $r.Ms = [double]::Parse($matches[1], [cultureinfo]::InvariantCulture) }
            elseif ($line -match 'Total Frames: (\d+)') { $r.Frames = [int]$matches[1] }
            elseif ($line -match 'Game Thread Frames (Under|Over) (\d+) fps: (\d+)') {
                $limit = [int]$matches[2]; $count = [int]$matches[3]
                if ($limit -ge 240) { $r.High += $count } elseif ($limit -ge 144) { $r.Mid += $count } else { $r.Low += $count }
                if ($limit -eq 480) {
                    if ($r.Ms -gt 0 -and $r.Frames -gt 0 -and $r.Time -ge $Since) { $r.Fps = 1000 / $r.Ms; [pscustomobject]$r }
                    $r = $null
                }
            }
        }
    }
    finally { $reader.Dispose() }
}
if (-not $rounds) { Write-Warning 'No finished rounds found for that period. Play a match first.'; return }

if ($PerRound) {
    $rounds | Sort-Object Time | Select-Object Time, @{n = 'Fps'; e = { [int]$_.Fps } }, @{n = 'Pct240plus'; e = { [math]::Round(100 * $_.High / $_.Frames, 1) } }
    return
}

$rounds | Group-Object Session | ForEach-Object {
    $g = @($_.Group | Sort-Object Time)
    $frames = ($g | Measure-Object Frames -Sum).Sum
    $ms = ($g | ForEach-Object { $_.Ms * $_.Frames } | Measure-Object -Sum).Sum
    [pscustomobject]@{
        Started        = $g[0].Time.ToString('yyyy-MM-dd HH:mm')
        Rounds         = $g.Count
        AvgFps         = [int](1000 * $frames / $ms)
        SlowestRound   = [int]($g | Measure-Object Fps -Minimum).Minimum
        FastestRound   = [int]($g | Measure-Object Fps -Maximum).Maximum
        'Frames240+ %' = [math]::Round(100 * ($g | Measure-Object High -Sum).Sum / $frames, 1)
        '144-240 %'    = [math]::Round(100 * ($g | Measure-Object Mid -Sum).Sum / $frames, 1)
        'Under144 %'   = [math]::Round(100 * ($g | Measure-Object Low -Sum).Sum / $frames, 2)
    }
} | Sort-Object Started
