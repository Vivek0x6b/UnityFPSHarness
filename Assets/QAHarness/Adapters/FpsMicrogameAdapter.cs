using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.FPS.Game;
using Unity.FPS.Gameplay;

namespace QAHarness.Adapters
{
    // Connects the harness to Unity's FPS Microgame. This is the only game-specific file.
    public class FpsMicrogameAdapter : MonoBehaviour, IGameAdapter
    {
        PlayerCharacterController player;
        CharacterController body;
        Health health;
        Actor playerActor;
        Jetpack jetpack;
        GameFlowManager flow;
        ActorsManager actors;
        float realMaxHealth = -1f;

        public string GameName => "Unity FPS Microgame";

        public bool TryBind()
        {
            player = FindAnyObjectByType<PlayerCharacterController>();
            if (player == null) return false;
            body = player.GetComponent<CharacterController>();
            health = player.GetComponent<Health>();
            playerActor = player.GetComponent<Actor>();
            jetpack = player.GetComponent<Jetpack>();
            flow = FindAnyObjectByType<GameFlowManager>();
            actors = FindAnyObjectByType<ActorsManager>();
            return health != null;
        }

        public Transform Player => player != null ? player.transform : null;
        public float CurrentHealth => health != null ? health.CurrentHealth : 0f;
        public float MaxHealth => health != null ? health.MaxHealth : 0f;
        public bool IsPlayerDead => player != null && player.IsDead;
        public bool IsGameOver => flow != null && flow.GameIsEnding;

        public bool SprintIsToggle => false;
        public Key CrouchKey => Key.C;
        public bool CanFly => jetpack != null && jetpack.IsJetpackUnlocked;
        public bool NeedsReload => false;   // weapons refill by themselves

        public void SetGodMode(bool on)
        {
            if (health != null) health.Invincible = on;
        }

        public void BreakHealth(bool on)
        {
            if (health == null) return;
            if (on && realMaxHealth < 0f)
            {
                realMaxHealth = health.MaxHealth;
                health.MaxHealth = health.CurrentHealth * 0.5f;   // current health is now above max
            }
            else if (!on && realMaxHealth >= 0f)
            {
                health.MaxHealth = realMaxHealth;
                realMaxHealth = -1f;
            }
        }

        public void Teleport(Vector3 position)
        {
            // A CharacterController must be off while its position is changed.
            if (body != null) body.enabled = false;
            player.transform.position = position;
            if (body != null) body.enabled = true;
            player.CharacterVelocity = Vector3.zero;
        }

        public bool TryGetEnemy(Vector3 eye, out Vector3 position, out bool visible)
        {
            position = Vector3.zero;
            visible = false;
            if (actors == null || actors.Actors == null || playerActor == null) return false;

            bool found = false;
            float best = float.MaxValue;
            foreach (var actor in actors.Actors)
            {
                if (actor == null || actor.Affiliation == playerActor.Affiliation) continue;
                Vector3 target = actor.AimPoint != null ? actor.AimPoint.position : actor.transform.position;
                float distance = Vector3.Distance(eye, target);
                bool canSee = CanSee(eye, target, actor);

                bool better = !found || (canSee && !visible) || (canSee == visible && distance < best);
                if (!better) continue;
                found = true;
                best = distance;
                visible = canSee;
                position = target;
            }
            return found;
        }

        public IEnumerable<EnemyState> GetEnemies()
        {
            if (actors == null || actors.Actors == null || playerActor == null) yield break;
            foreach (var actor in actors.Actors)
            {
                if (actor == null || actor.Affiliation == playerActor.Affiliation) continue;
                var enemyHealth = actor.GetComponent<Health>();
                if (enemyHealth == null) continue;
                yield return new EnemyState { Name = actor.name + " " + actor.GetHashCode(), Position = actor.transform.position, Health = enemyHealth.CurrentHealth };
            }
        }

        public IEnumerable<Landmark> GetLandmarks()
        {
            var list = new List<Landmark>();
            int n = 0;
            if (actors != null && actors.Actors != null && playerActor != null)
                foreach (var actor in actors.Actors)
                    if (actor != null && actor.Affiliation != playerActor.Affiliation)
                        list.Add(new Landmark { Name = "Enemy" + ++n, Type = "enemy", Position = actor.transform.position });

            n = 0;
            foreach (var pickup in FindObjectsByType<Pickup>(FindObjectsSortMode.None))
                list.Add(new Landmark { Name = "Pickup" + ++n, Type = pickup is HealthPickup ? "health pickup" : "pickup", Position = pickup.transform.position });
            return list;
        }

        static bool CanSee(Vector3 eye, Vector3 target, Actor actor)
        {
            if (!Physics.Linecast(eye, target, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return true;
            return hit.collider.GetComponentInParent<Actor>() == actor;
        }
    }
}
