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

**Memory while pages are changed.** It rises for a while and then levels off, so what matters is how high. Private memory on this laptop. For the first row the pages were
changed with the keyboard, for the others by a build that did it by itself:

| Pages in turns | Highest |
| --- | --- |
| The 20 pages of the menu, 26 times, 520 changes | 422 MB, reached after 18 rounds. The lowest point of a round went from 149 over 360 to about 420 MB |
| Settings and Help, 120 changes | 186 MB |
| App Center and Help, 120 changes | 279 MB |

With a complete cleanup after every second change, Settings and Help stayed between 131 and 145 MB. The number of handles jumps
between 2,100 and 3,000, but its lowest point in each round stayed between 2,116 and 2,215 from the third round to the last.

**While another program reads the window, memory still goes up slowly,** for example with a screen reader. The window tests read it too. On four virtual PCs with Windows Server 2022 and 2025,
half of the pages were opened 14 times, 252 changes. The lowest point of a round went from 165 to 196 MB in the second round to 215 to 243 MB in the last one, and still rose by 1.5 to 2.5 MB per round
in the second half, on one PC by 6. The highest was 264 MB. In the normal, shorter tests it was 285 MB once. Whether it levels off after more changes was not measured, and the cause is not known. Starting RemedyOS again frees it. Handles do not add
up: apart from events, whose number swings by hundreds, their number stayed within 17 from the second round on.

A page that was left stays in memory until .NET cleans up, and .NET does not see how large the controls of Windows behind a page are. So 4.1.0 asks it to, after every tenth page, which
stops the window for 20 to 65 milliseconds. That helps when you move between a few pages: without it, Settings and Help reached 251 MB. It does not lower the level that all pages together
reach, which is about 425 MB either way.

The program files were in Windows' cache for these starts. The first start after switching on the PC takes longer and
was not measured. Measure it yourself with [tests/ui/Measure-App.ps1](../tests/ui/Measure-App.ps1).
