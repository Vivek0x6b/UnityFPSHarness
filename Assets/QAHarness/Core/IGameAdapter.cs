using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace QAHarness
{
    public struct Landmark
    {
        public string Name;      // unique, for example Enemy1
        public string Type;      // for example enemy, health pickup
        public Vector3 Position;
    }

    public struct EnemyState
    {
        public string Name;      // the same enemy keeps the same name
        public Vector3 Position;
        public float Health;
    }

    // The only game-specific part of the harness. One small adapter per game.
    public interface IGameAdapter
    {
        string GameName { get; }
        bool TryBind();              // find the player in the current scene, return true when ready
        Transform Player { get; }
        float CurrentHealth { get; }
        float MaxHealth { get; }
        bool IsPlayerDead { get; }
        bool IsGameOver { get; }
        bool SprintIsToggle { get; } // true if one press switches sprint on or off, false if it is held
        Key CrouchKey { get; }
        bool CanFly { get; }         // true while the player has a jetpack or similar
        bool NeedsReload { get; }    // true if the player has to press R before shooting again
        void SetGodMode(bool on);    // lets the bot explore the whole level without dying
        void Teleport(Vector3 floorPosition);
        void BreakHealth(bool on);   // planted bug: put health above its maximum, then restore it

        // Closest enemy, preferring one the player can see. Return false if the game has none.
        bool TryGetEnemy(Vector3 eye, out Vector3 position, out bool visible);

        // Every enemy that is still in the level, also one with no health left.
        IEnumerable<EnemyState> GetEnemies();

        // Interesting things the AI may choose to test.
        IEnumerable<Landmark> GetLandmarks();
    }
}
