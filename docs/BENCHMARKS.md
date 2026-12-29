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

**The new look, updates and drivers cost next to nothing.** 29 December 2026, a build of what became 4.1.0-alpha.2 and the published preview 4.1.0-alpha.1 in turns, two rounds, on the same laptop. A game was
running beside them, so compare the columns with each other and not with the table above:

| | New look | 4.1.0-alpha.1 |
| --- | --- | --- |
| Window is there, middle of 5 starts | 1.3 and 1.4 s | 1.3 and 1.2 s |
| Home is complete, middle of 5 starts | 1.9 and 2.0 s | 1.8 and 1.8 s |
| Processor, Home open | 0.01 % | 0.00 to 0.01 % |
| Memory of its own, as in Task Manager | 66 and 67 MB | 69 and 68 MB |

What the graphics chip needs while something moves was not measured. Movements end after less than two seconds, except for a pulse while RemedyOS is working.

**Memory while pages are changed.** It rises for a while and then levels off, so what matters is how high. After the preview 4.1.0-alpha.1, RemedyOS changed to the
[segment heap](https://learn.microsoft.com/windows/win32/sbscs/application-manifests), the newer memory manager of Windows. Private memory on this laptop, before and after that change, both at the same time:

| | Preview | Segment heap |
| --- | --- | --- |
| With the keyboard, the 20 pages of the menu 26 times, 520 changes: highest | 414 and 416 MB in two runs | 293, 297 and 304 MB in three runs |
| The lowest point of a round, from rounds 15 to 20 to rounds 21 to 26 | 24 and 28 MB more | 1 MB less to 7 MB more |
| While another program reads every element of the window, 13 pages 28 times, 364 changes: highest | 424 MB | 300 MB |
| Window is there, middle of 5 starts, three times | 1.1 to 1.2 s | 1.0 to 1.2 s |
| Processor, Home open | 0.00 % | 0.01 to 0.05 % |
| Memory of its own at the start, as in Task Manager | 68 to 69 MB | 67 MB |

**Why it rose.** Two things, and only one of them can be changed in RemedyOS:

- **Free memory was scattered.** After those 364 changes the old memory manager held 317 MB, and only 121 MB of that were in use. The rest was free, but in pieces between used ones, so
  Windows did not get it back. The segment heap held 186 MB for 119 MB in use. None of the pages of RemedyOS had stayed in memory, and the objects of .NET needed 5 MB.
- **What a reading program gets, stays until that program ends.** With a screen reader or another program that reads every element, the memory in use still goes up, by about 1.5 MB for
  every 13 pages. In rounds 16 to 21 it was 91 MB on average. It was 60 MB when the reading program had ended after round 10, and 58 MB when a program only looked for one element. It made no
  difference whether the reading program cleaned up its own memory. Neither pages nor .NET objects of RemedyOS add up
  meanwhile, so it is held below RemedyOS, by Windows or its window library. Which of the two was not found out. With a screen reader that runs all day, memory
  still goes up slowly. Starting RemedyOS again, or the screen reader, frees it.

These numbers are from one PC, and the reading program was a test and not a real screen reader. Handles do not add up: apart from events, whose number swings by hundreds, their number stayed
within 17 from the second round on, on four virtual PCs over 252 changes.

**Cleaning up after every tenth page.** A page that was left stays in memory until .NET cleans up, and .NET does not see how large the controls of Windows behind a page are. So RemedyOS asks it
to, which stops the window for 20 to 65 milliseconds. Measured before the change to the segment heap: Settings and Help in turns, 120 changes, reached 186 MB with it and 251 MB without.

The program files were in Windows' cache for these starts. The first start after switching on the PC takes longer and
was not measured. Measure it yourself with [tests/ui/Measure-App.ps1](../tests/ui/Measure-App.ps1).
