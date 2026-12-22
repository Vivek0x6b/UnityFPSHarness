using UnityEngine;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

namespace QAHarness.Adapters
{
    // Connects the harness to Unity's FPS Microgame. This is the only game-specific file.
    public class FpsMicrogameAdapter : MonoBehaviour, IGameAdapter
    {
        PlayerCharacterController player;
        Health health;
        GameFlowManager flow;

        public string GameName => "Unity FPS Microgame";

        public bool TryBind()
        {
            player = FindAnyObjectByType<PlayerCharacterController>();
            if (player == null) return false;
            health = player.GetComponent<Health>();
            flow = FindAnyObjectByType<GameFlowManager>();
            return health != null;
        }

        public Transform Player => player != null ? player.transform : null;
        public float CurrentHealth => health != null ? health.CurrentHealth : 0f;
        public float MaxHealth => health != null ? health.MaxHealth : 0f;
        public bool IsPlayerDead => player != null && player.IsDead;
        public bool IsGameOver => flow != null && flow.GameIsEnding;

        public void SetGodMode(bool on)
        {
            if (health != null) health.Invincible = on;
        }
    }
}
