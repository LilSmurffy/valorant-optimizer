# Measuring

How RemedyOS measures, what the numbers mean, and what was really measured so far.

## Before and after

The page **Benchmarks** takes snapshots. A snapshot runs the tests you ticked, one, three or five times each, and keeps the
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

The page Games measures a running game through Windows' own events (Event Tracing for Windows). It does not touch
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

Packaged x64 builds on 28 December 2026: 4.0.0 and the coming 4.1.0, three times each and in turns. GIGABYTE G6 KF, Core i7-13620H, 16 GB,
Windows 11 26H2, on an invisible desktop, while the PC was hardly used otherwise.

| | 4.1.0 | 4.0.0 | Goal |
| --- | --- | --- | --- |
| Window is there, middle of 5 starts | 1.4 s | 1.5 s | under 2 s |
| Home is complete, middle of 5 starts | 1.9 to 2.1 s | 2.3 to 2.5 s | under 2 s, **just missed** |
| Processor, Home open | 0.01 to 0.03 % | 0.24 to 0.27 % | under 0.5 % |
| Processor, minimized | 0.00 to 0.01 % | 0.00 % | under 0.5 % |
| Memory of its own, as in Task Manager | 68 MB | 86 to 93 MB | under 150 MB |
| Memory including files shared with other programs | 205 to 207 MB | 226 to 233 MB | |

**Not the same Home:** the one of 4.0 showed live readings, and was complete with the first of them. The new one says what needs a look, and the
live readings are on PC details. That is why it needs less, and not because the readings got cheaper.

**Memory while pages are changed.** A page that was left stays in memory until .NET cleans up, and .NET does not see how large the controls of Windows behind a page are. So
4.1.0 asks it to, after every tenth page. That takes 20 to 65 milliseconds. Private memory of a build that changed its pages by itself, on this laptop:

| Pages in turns | Without that | With it |
| --- | --- | --- |
| Settings and Help, 120 changes | 142 MB, then rising to 251 MB | 143 MB, and 171 to 186 MB from the 14th change on |
| 18 pages, 9 times each | not measured | 196 MB, then 235 to 261 MB |
| The other 17 pages, 9 times each | not measured | 214 MB, then 246 to 312 MB, and 335 MB at the end |
| App Center and Help, 120 changes | not measured | 166 MB, and 231 to 279 MB from the 10th change on |

The 17 pages looked as if something stays. Measured again in smaller groups and one by one, 100 to 130 changes each, they levelled out between 170 and 280 MB. With a complete
cleanup after every second change, the first pair stayed between 131 and 145 MB. The number of handles does not grow either.

**It still rises while another program reads the window,** as a screen reader or the window tests do. With every page opened eleven times, in two halves of 17 and 18 pages, it went from 291 MB
after the second round to 377 MB after the last one, and from 311 to 384 MB. Without the cleanup it was 311 to 412 MB and 308 to 435 MB. One page alone, or
the pages of Home, level off even then. It takes many different ones, most of all those with long lists. The cause is not known yet.

The program files were in Windows' cache for these starts. The first start after switching on the PC takes longer and
was not measured. Measure it yourself with [tests/ui/Measure-App.ps1](../tests/ui/Measure-App.ps1).
