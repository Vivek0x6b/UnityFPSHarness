# Unity FPS QA harness

![Unity](https://img.shields.io/badge/Unity-6000.7-222?logo=unity) ![C#](https://img.shields.io/badge/C%23-Input_System-3fa372)

This tool plays a first-person Unity game by itself, watches for bugs and writes a report with a screenshot when something breaks.

This is the Hunter agent clearing the level. Nobody is touching the keyboard or mouse.

https://github.com/user-attachments/assets/2531af33-8343-4068-a7be-9b5925f9c513

I spent a year as a game tester at Keywords Studios. A lot of that job is walking into every corner, trying odd things and writing down exactly what happened. I built this to see how much of that a bot can do.

The game under test is Unity's FPS Microgame. I also tried it on FPS Arena, a small game on GitHub that is still being made. The harness doesn't change any of the game's code. It plugs in a virtual keyboard and mouse, so the game thinks a person is playing.

## The bug that blocks the level

The harness found a critical bug in Unity's own template. After a script reload, an enemy can sit at 0 health and never die, so the level can't be finished.

![An enemy with no health left that is still in the level](docs/level-blocked.jpg)

I ran three checks on the same version of the game:

| Check | Result |
|---|---|
| Movement (jumping and crouching) | Pass |
| Normal playthrough | Pass, level finished in 24 seconds |
| Playthrough after a script reload | Fail, the bot still couldn't finish after 3 minutes |

This happens in the Unity editor when scripts reload while the game is running. It affects people working on the game. Someone playing a finished build shouldn't see it. The cause and the fix are [further down](#a-real-bug-it-found).

## Letting an AI read the code

In the code review, a language model reads the game's scripts and guesses where the bugs are. Each guess has to name a file and a line. Then the bot plays the game to see if any of them happen.

On Unity's template it read 3,129 lines and made 8 guesses. The bot saw one of them happen. The model had pointed to the line in `EnemyManager.cs` that tells the other scripts about a kill before the enemy is removed. It said that if one of those scripts crashes, the dead enemy stays and the level can't end. When the bot ran the reload check, the error went through that same line.

This wasn't a blind test. I already knew about the bug, and the model's instructions tell it to look at events and destroyed objects. The next step is to try it on a game where I don't know the bugs yet.

The bot didn't see the other 7 guesses happen. At least one of those is still a real mistake in the code. `AmmoCounter.cs` has a cleanup function called `Destroy()`, but Unity only calls `OnDestroy()`, so it never runs. So far it hasn't caused a problem in any test.

## How it works

```mermaid
flowchart LR
    Game[FPS game] -->|position, health, enemies| Agent
    Agent -->|keys and mouse| Input[Virtual keyboard and mouse]
    Input --> Game
    Game --> Detectors[8 detectors]
    Detectors --> Report[Bug report and screenshot]
    Model[Language model] -.->|what to test next| Agent
```

## The agents

| Agent | How it plays |
|---|---|
| Monkey | Presses random keys. It walks off cliffs on purpose, because that is how you find holes in a level. |
| Hunter | Finds the enemies, aims and shoots. It cleared the level in 24 seconds but saw only 6% of it. |
| Rules | Goes to the nearest place it hasn't been to and tries something there. |
| AI | Same body as Rules, but a language model picks where to go, what to try and why. |

The AI can only choose from places the harness offers, so it can't make up a location. These are three choices from one of its runs, word for word:

| Time | Test | Its reason |
|---|---|---|
| 4s | Push into a wall | This corner may conceal a collision gap or snag point where the walls meet. |
| 25s | Push into a wall | This dead end may have an invisible blocker or a gap that traps the player. |
| 55s | Push into a wall | This low-coverage corner sits on a lower level, where the turn may hide a gap or snag the player. |

## Results

I ran three agents for 10 minutes each on 3 different seeds, so 90 minutes of play in total. For each seed they got the same planted bugs in the same places.

| Agent | Level covered, average | Lowest to highest | Planted bugs reached |
|---|---|---|---|
| AI (gpt-6-luna) | 86% | 86 to 87% | 10 of 15 |
| Rules | 57% | 33 to 69% | 9 of 15 |
| Monkey | 24% | 17 to 34% | 5 of 15 |

These are the maps from one of the seeds. Green is visited, grey is not, blue is the path and red is a bug report.

| Monkey | Rules | AI |
|---|---|---|
| ![Monkey coverage map](docs/coverage-monkey.png) | ![Rules coverage map](docs/coverage-rules.png) | ![AI coverage map](docs/coverage-ai.png) |

The AI and Rules agents share the same movement code, so the difference comes from what they choose to do. Apart from a planted trap, the AI never got stuck. The Monkey got stuck in all three of its runs and Rules in one, and that pulled their numbers down.

Covering more of the level didn't make the AI much better at finding the planted bugs. It reached 10 and Rules reached 9. Three seeds is still a small test, so I'd call the coverage result promising and the bug result a tie.

There is one problem with these numbers. The bug below was active in at least 7 of the 9 runs, so some agents may have been held up by an enemy that couldn't die. I'm going to repeat the runs with a fresh start of Unity.

The three AI runs used about 101,000 tokens together, which cost around 2 cents.

## A real bug it found

In 7 of the 9 runs the harness reported an error I hadn't planted. I followed it to one wrong call in Unity's template. When the objective display is destroyed, it adds its event listener again when it should remove it.

Then I reproduced it by hand. If scripts recompile while the game is running, the next enemy you kill stays alive at 0 HP and more shots do nothing. It only happens in the editor, so someone playing a finished build shouldn't see it.

I changed that one call to `RemoveListener` in my own copy and repeated the steps. The enemy died as it should.

The steps, the cause, the stack trace and the fix are in [docs/bug-objective-listener.md](docs/bug-objective-listener.md).

## Do the detectors work?

The harness can break the game on purpose in 5 known ways, take the player to each one and check whether it gets reported. A report only counts if it comes from the right detector and from within 6 m of the bug.

| Planted bug | Caught | Distance from the bug |
|---|---|---|
| Missing floor | Yes | 1.2 m |
| Invisible trap | Yes | 1.3 m |
| Health above the maximum | Yes | 0.8 m |
| Script error | Yes | 1.4 m |
| 400 ms freeze | Yes | 1.2 m |

The first version of this check said 5 out of 5 too, but that was wrong. The bot had walked over the missing floor and fallen off a different edge 20 m away, and the check counted it. That is why the distance is part of it now.

That check starts with the player standing still. In the long runs the player was often moving, and 19 of the 24 planted bugs that were reached got reported. The invisible trap was the worst, with 1 of 4. I think a running player could slip out before the walls were in place, and one script error was hidden because it had the same text as the real bug above. I've changed both, but I haven't repeated the long runs yet.

## What it catches

| Detector | What it reports |
|---|---|
| Stuck | The player pushes in different directions and doesn't move |
| Fall | The player leaves the level |
| Console | Any error or exception |
| Health | Health below zero or above the maximum |
| Freeze | A frame that takes longer than 250 ms |
| NavMesh | Enemies that can't walk because they aren't on the level's walking map |
| Movement | Jumping again in the air, floating with no ground below, hanging at a ceiling |
| Progress | An enemy that can't die, or a level that doesn't end when all enemies are gone |

After a run, the harness tries most bugs 3 more times and writes down how often they came back. It then ends with pass or fail and opens a report page. Bugs you have marked as known don't fail the next run.

If the player leaves the level, the report is marked "Needs review". The harness can't tell a cliff from a missing floor, so a person has to look.

<details>
<summary>Example bug report</summary>

This one is the planted freeze.

> **BUG-001: Frame hitch of 418 ms**
>
> | Field | Value |
> |---|---|
> | Severity | Minor |
> | Category | Performance |
> | Found by | FrameHitchDetector |
> | Agent / seed | RulesAgent / 1234 |
> | Player position | (-0.70, 0.25, -22.10) |
>
> Expected: Frame time under 250 ms.
>
> Actual: One frame took 418 ms. Measured in the Editor, confirm in a build.

The full report also has the steps, the build, the scene, the last keys pressed and a screenshot.

</details>

## A second game

[FPS Arena](https://github.com/LStiffel/unity-fps-arena) is made by someone else and still in development. It needed its own adapter, and then the same bots could play it.

- While testing it I saw enemies standing still. In the GitHub version none of the 12 could walk, because the level pointed to an old walking map. I tested a fix and [reported it](https://github.com/LStiffel/unity-fps-arena/issues/22). The version on the developer's website doesn't have this problem. I added the NavMesh detector because of it.
- The movement check found a low crate where the player can jump again in the air. It happened again in 3 of 3 tries.
- It also reported the player hanging under a roof for a moment after a jump. I saw that by hand too, but the harness couldn't repeat it, so that part needs work.

I had seen the crate and the roof by hand before the movement check existed. The bot then found both places without being told where they are.

## Try it

The game's license doesn't allow sharing its files, so this repo has only the harness and the tests. You add them to your own copy of the game.

1. In Unity Hub, create a new project from the FPS Microgame template. I used Unity 6000.7.1f1 and template 5.1.6.
2. Copy `Assets/QAHarness` and `Assets/Tests` from this repo into the project's `Assets` folder.
3. Load `Assets/FPS/Scenes/MainScene`.
4. Pick a session from the QA Harness menu at the top.
5. Leave the mouse and keyboard alone until it stops.
6. Choose Open Reports Folder and open `report.html` in the newest folder. For most sessions it also opens by itself.

The AI agent needs an OpenAI key in an environment variable called `OPENAI_API_KEY`. The other agents don't need one. My first full AI session used about 18,000 tokens.

The Test Runner also has 4 health tests and 2 smoke tests that load the real level.

## Adding another game

Write one adapter that implements `IGameAdapter`. It tells the harness where the player is, how much health they have, where the enemies are and when the game is over. Start by copying `FpsMicrogameAdapter.cs`. The one for FPS Arena is in `Adapters/OtherGames~`.

The game has to use Unity's Input System with WASD and mouse. I've tried it on the FPS Microgame and FPS Arena so far.

## Limits

- All sessions run with god mode on, so the player can't die.
- The same seed doesn't guarantee the same run, because physics and enemies can vary.
- It can't judge things like bad animation, wrong text or whether a fight is fun.
- Frame times are measured in the Unity editor and should be checked again in a build.

## Credits

The FPS Microgame belongs to Unity Technologies, and FPS Arena belongs to its developer. None of their files are in this repo.
