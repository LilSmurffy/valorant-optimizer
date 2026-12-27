# Measuring

How RemedyOS measures, what the numbers mean, and what was really measured so far.

## Before and after

The page **Benchmark Lab** takes snapshots. A snapshot runs the tests you ticked, one, three or five times each, and keeps the
conditions: hardware, drivers, Windows build, power plan, charger or battery, how busy the PC was before, and the temperature
of the graphics card where the driver tells it.

1. Close games and other programs.
2. Take a snapshot with three rounds or more.
3. Make **one** change. Restart if the change needs it.
4. Take another snapshot.

| Step | How it is done |
| --- | --- |
| Warm-up | Two seconds of load before the first round, so that a cold processor does not count |
| Order | Every test once per round, not all rounds of one test in a row. Otherwise a program that starts meanwhile would hit one test only |
| Result | The middle round (median), so that one odd round changes nothing |
| Chance | Half of the distance between the best and the worst round of a snapshot, but at least 5 % |
| Better or worse | Only if the change is larger than chance **and** no round of one snapshot lies within the other |
| One round only | No verdict, because chance cannot be judged |

If something else changed as well, for example the driver or the power plan, the comparison says so. There is no overall
score, because it would hide which part changed.

Snapshots can be exported as JSON and CSV. On the command line: `remedyos-cli lab take --name Before`, `lab compare`, `lab export`.

## The tests

| Test | What it does | What it does not say |
| --- | --- | --- |
| Frame pacing | Work of a small game loop, frame by frame: average and 1% low | How a real game runs |
| Processor | Arithmetic on one fast core, and on all threads | |
| Memory | Reading speed, and the delay of one access | |
| Storage | Reading and writing in one go, small reads. Writes a temporary file of 512 MB three times, so it is off by default in snapshots | |
| Graphics | Exact arithmetic on each graphics chip | FPS |
| Start of a program | Time from starting a small program to its end | How long a game loads |
| Connection to the router | Delay, jitter, lost packets | The way through the internet |
| Use while idle | Processor, memory and drive while nobody does anything | |

## Real games

The Gaming Center measures a running game through Windows' own events (Event Tracing for Windows). It does not touch
the game. It shows the average, 1% low, percentiles, hitches, and the use of processor, graphics card and memory. The 0.1% low
only appears after 10,000 frames, because it would be a guess before that. It needs administrator rights.

Checked against a test program that shows frames at a known pace: 94.1 FPS measured and 94.5 real, 1% low 25.0 and 24.9.
It was **not** checked with a real game yet.

## What was measured with RemedyOS

**No gain in a real game was measured so far, so RemedyOS promises none.**

| What | Result |
| --- | --- |
| Two processor tweaks together, synthetic, one laptop | 5 to 16 % more |
| The old Valorant Optimizer power plan against Balanced, synthetic, the same laptop | 2 %, which is less than two runs of one plan differ |
| Two snapshots in a row without any change | "No real difference", as it should be |

How far runs of the same test lie apart: 4 to 8 % for one core on a quiet PC, about 20 % while a game runs, and 1 % for
graphics.

## RemedyOS itself

Packaged x64 build of 4.0.0 on 27 December 2026. GIGABYTE G6 KF, Core i7-13620H, 16 GB, Windows 11 26H2. Other programs used a quarter to
two thirds of the processor, and the window was on an invisible desktop.

| | 4.0.0 | 4.0.0-alpha.1, in turns on the same evening | Goal |
| --- | --- | --- | --- |
| Window is there, middle of 5 starts, five rounds | 1.4 to 1.5 s | 1.0 to 1.1 s | under 2 s |
| Live readings show | 2.2 to 2.3 s | 1.8 to 1.9 s | under 2 s, **missed** |
| Processor, Home open with live charts | 0.22 % | 0.15 % | under 0.5 % |
| Processor, minimized | 0.00 % | 0.01 % | under 0.5 % |
| Memory of its own, as in Task Manager | 92 MB, minimized 91 MB | 80 MB, minimized 69 MB | under 150 MB |
| Memory including files shared with other programs | 224 MB | 208 MB | |

**Why it starts 0.4 seconds later than the preview:** the preview shipped libraries of Microsoft that were compiled again for a faster
start. That removed the signature of their maker. Now they stay as Microsoft signed them, and .NET compiles parts of them at every start.

Processor and memory of the preview were measured a day earlier. All pages were opened four times, in two halves. Private memory after each round:
231, 251, 276, 271 MB and 253, 296, 308, 312 MB. Handles did not grow.

The program files were in Windows' cache for these starts. The first start after switching on the PC takes longer and
was not measured. Measure it yourself with [tests/ui/Measure-App.ps1](../tests/ui/Measure-App.ps1).
