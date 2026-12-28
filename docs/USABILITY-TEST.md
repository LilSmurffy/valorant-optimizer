# Usability test

A script for watching three people use RemedyOS for the first time.

**State: nobody has done it yet.** The new pages were tested by programs only. Programs find buttons that do not work. They do not find words that people do not
understand. Until this page has results, nobody can say that RemedyOS is easy to use.

## Before you start

- Three people who have not seen version 4.1. At least one who does not change Windows settings otherwise.
- One person at a time, 15 to 20 minutes. Ask whether you may take notes. Do not write down names, only A, B and C.
- Use a PC of yours, not theirs. Start `RemedyOs.exe --sandbox`, so that nothing can be changed for real. Delete
  `%LOCALAPPDATA%\LilSmurffy\RemedyOs\Sandbox` between two people if it is there, so that everybody starts new.
- Say: "I am testing the program, not you. Please think aloud. I cannot help you, but I will write down where the program was unclear."

## Tasks

Read them aloud one by one. **Do not name a button, a page or a menu**, and do not point. If somebody is stuck for two minutes, go on with the next task and write "stuck".

| # | Say this | Done when | Aim |
| --- | --- | --- | --- |
| 1 | "Find out what can be improved, without changing anything." | The suggestions are on the screen, and the person can say that nothing was changed | First useful click within 10 seconds |
| 2 | "Look at apps you may not want, but your games have to keep working." | Reached the review, and Game Pass and Xbox is still kept | No help |
| 3 | "Tell me what will be removed, and what would happen to its data." | Names the right things in their own words, before the last button | No help |
| 4 | "Make one of these changes. Then undo your last change." | The start page says that it was restored | No help |
| 5 | "Start a game without applying a profile." | Pressed Play and not the button next to it. In the sandbox the launcher of a game would still open, so stop before the click if there is one | No help |

Then ask, and write the answers down word by word:

1. What do you think this program did to the PC?
2. Was there a word that you did not understand?
3. Was there a moment when you were afraid to press something?
4. What would you have looked for that was not there?

## Results

| | A | B | C |
| --- | --- | --- | --- |
| Changes Windows settings otherwise? | | | |
| 1: seconds to the first useful click | | | |
| 1: done without help? | | | |
| 2 | | | |
| 3 | | | |
| 4 | | | |
| 5 | | | |
| Words that were not understood | | | |
| Where they stopped or went back | | | |

**What to do with it:** everything that two of three people stumble over is a fault of the program and gets fixed before anything new is built. What one person stumbles over is written down.
