using UnityEngine;

namespace QAHarness
{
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
    }
}
