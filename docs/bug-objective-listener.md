# Enemy stays alive at 0 HP because the objective display never stops listening

| Field | Value |
|---|---|
| Game | Unity FPS Microgame, template 5.1.6 |
| Unity | 6000.7.1f1, Windows |
| File | `Assets/FPS/Scripts/UI/ObjectiveHUDManager.cs`, line 83 |
| Severity | Major in the editor. In a finished build I'd only expect a small leak. |
| Reproduced by hand | Yes, on December 22, 2026, without the harness playing |
| How it was found | The harness reported the same NullReferenceException in 7 of 9 benchmark runs |

## Steps to reproduce

1. Open `MainScene` and press Play.
2. Change and save any script so Unity recompiles while the game is running.
3. Stop the game and press Play again.
4. Shoot an enemy until its health is 0.

## Expected result

The enemy dies and disappears.

## Actual result

The enemy's health is 0 but it stays alive, and more shots do nothing. The Console shows a NullReferenceException. The objective is to kill every enemy, so from the code the level can't be won after this.

```
NullReferenceException: Object reference not set to an instance of an object
Unity.FPS.UI.ObjectiveHUDManager.OnUpdateObjective (ObjectiveHUDManager.cs:64)
Unity.FPS.Game.EventManager.Broadcast (EventManager.cs:52)
Unity.FPS.Game.Objective.UpdateObjective (Objective.cs:44)
Unity.FPS.Gameplay.ObjectiveKillEnemies.OnEnemyKilled (ObjectiveKillEnemies.cs:56)
Unity.FPS.Game.EventManager.Broadcast (EventManager.cs:52)
Unity.FPS.AI.EnemyManager.UnregisterEnemy (EnemyManager.cs:32)
Unity.FPS.AI.EnemyController.OnDie (EnemyController.cs:367)
Unity.FPS.Game.Health.HandleDeath (Health.cs:83)
```

Shortened to the lines that matter.

## Cause

`ObjectiveHUDManager.OnDestroy` calls `EventManager.AddListener` where it should call `RemoveListener`. `EventManager` is static and the template has domain reload turned off, so the old listener is still there the next time you press Play. The six other scripts in the template that use these events all remove their listeners.

Recompiling during Play mode wipes the old object's list of objectives. When an enemy dies, the old listener tries to read that list and throws.

`EnemyController.OnDie` tells everyone about the kill before it removes the enemy. The exception stops it halfway, so `Destroy` never runs. `Health` has already marked the enemy as dead, so it can't die a second time.

## Fix

Change `AddListener` to `RemoveListener` on line 83 of `ObjectiveHUDManager.cs`.

I made this change in my own copy and repeated the steps above. The enemy died as it should.
