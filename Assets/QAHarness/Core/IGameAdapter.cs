using System.Collections.Generic;
using UnityEngine;

namespace QAHarness
{
    public struct Landmark
    {
        public string Name;      // unique, for example Enemy1
        public string Type;      // for example enemy, health pickup
        public Vector3 Position;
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
        void SetGodMode(bool on);    // lets the bot explore the whole level without dying
        void Teleport(Vector3 position);
        void BreakHealth(bool on);   // planted bug: put health above its maximum, then restore it

        // Closest enemy, preferring one the player can see. Return false if the game has none.
        bool TryGetEnemy(Vector3 eye, out Vector3 position, out bool visible);

        // Interesting things the AI may choose to test.
        IEnumerable<Landmark> GetLandmarks();
    }
}
