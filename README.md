# Unity FPS QA harness

A tool that plays a first-person Unity game by itself, watches for bugs and writes a bug report with a screenshot when something breaks.

I spent a year as a game tester at Keywords Studios. A lot of that job is walking into every corner, trying odd things and writing down exactly what happened. I built this to see how much of that a bot can do.

The game being tested is Unity's FPS Microgame. The harness doesn't change any of its code. It plugs in a virtual keyboard and mouse, so the game thinks a person is playing.

## The four agents

The monkey presses random keys. It walks off cliffs on purpose, because that is how you find holes in a level.

The hunter goes straight for the enemies, aims and shoots. It can clear the level, but it sees very little of it.

The rules agent visits the nearest place it hasn't been to and tries something there, like jumping or pushing into a wall.

The AI agent has the same body as the rules agent, but a language model picks where to go, what to try and why. It can only choose from places the harness offers, so it can't make up a location. Every reason it gives is saved in the session report.

## What it looks for

- Player stuck in one place while pushing in different directions
- Player falling out of the level
- Errors and exceptions in the console
- Health below zero or above the maximum
- Frames that take longer than 250 ms

Each report has the steps, expected and actual result, build, scene, player position, the last keys pressed and a screenshot. If the player falls out of the level, the report is marked "Needs review". The harness can't tell a cliff from a missing floor, so a person has to look.

## First results

The benchmark breaks the game in 5 known ways, then checks which bugs each agent walks into and which ones get reported.

| Agent | Time played | Level covered | Planted bugs reached | Caught |
|---|---|---|---|---|
| Monkey | 180 s | 7% | 1 of 5 | 1 of 1 |
| Hunter | 24 s | 6% | 0 of 5 | none reached |
| Rules | 180 s | 23% | 1 of 5 | 1 of 1 |
| AI (gpt-6-luna) | 180 s | 37% | 1 of 5 | 1 of 1 |

This is one run per agent, so it's an early look and not proof. The only planted bug anyone reached was the freeze, which means the other four are still untested. The hunter's run is short because the game ends when every enemy is dead.

I'm working on runs with 5 different seeds and a check that takes the player to every planted bug.

## Try it

You need Unity 6000.7.1f1.

1. Open the project and load `Assets/FPS/Scenes/MainScene`.
2. Pick a session from the QA Harness menu at the top.
3. Leave the mouse and keyboard alone until it stops.
4. Choose Open Reports Folder and read `SUMMARY.md` in the newest folder.

The AI agent needs an OpenAI key in an environment variable called `OPENAI_API_KEY`. The other agents don't need one. My first full AI session used about 18,000 tokens.

The Test Runner also has 4 health tests and 2 smoke tests that load the real level.

## Adding another game

Write one adapter that implements `IGameAdapter`. It tells the harness where the player is, how much health they have, where the enemies are and when the game is over. `FpsMicrogameAdapter.cs` is the example to copy.

The game has to use Unity's Input System with WASD and mouse. I've only tried it on the FPS Microgame so far.

## Limits

- All sessions run with god mode on, so the player can't die.
- Two runs with the same seed are close but not identical, because physics and enemies can vary.
- It can't judge things like bad animation, wrong text or whether a fight is fun.
- Frame times are measured in the Unity editor and should be checked again in a build.

## Credits

The game, its art and its sounds are Unity's FPS Microgame template and belong to Unity Technologies. My work is in `Assets/QAHarness` and `Assets/Tests`.
