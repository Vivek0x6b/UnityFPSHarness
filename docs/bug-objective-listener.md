# Objective display never removes its event listener

| Field | Value |
|---|---|
| Game | Unity FPS Microgame, template 5.1.6 |
| Unity | 6000.7.1f1, Windows |
| File | `Assets/FPS/Scripts/UI/ObjectiveHUDManager.cs`, line 83 |
| Severity | Minor in normal play |
| How it was found | The harness reported a NullReferenceException in 7 of 9 benchmark runs |

## What is wrong

`OnDestroy` calls `EventManager.AddListener<ObjectiveUpdateEvent>(OnUpdateObjective)`. It should call `RemoveListener`.

`EventManager` is static, so the old listener stays after the objective display is gone. The six other scripts in the template that listen to these events all remove their listeners.

## What happens

In normal play the old listener stays in memory and nothing visible goes wrong, because its list of objectives no longer matches.

The error shows up in the editor when scripts are recompiled during Play mode. The list inside the old object is lost, `OnDestroy` leaves its listener behind, and the template has domain reload turned off, so it is still there the next time you press Play. The first enemy kill then throws a NullReferenceException at line 64.

## Steps to reproduce the error

1. Open `MainScene` and press Play.
2. Change and save any script so Unity recompiles while the game is running.
3. Stop the game and press Play again.
4. Kill an enemy and look at the Console.

I worked these steps out from the code and from when the error appeared in my runs. I still have to repeat them by hand.

## Expected result

The listener is removed when the objective display is destroyed.

## Suggested fix

Change `AddListener` to `RemoveListener` on line 83.
