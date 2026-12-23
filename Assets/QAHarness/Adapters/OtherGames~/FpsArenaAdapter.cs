using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using MyFPS.Combat;
using MyFPS.Game;
using MyFPS.Weapons;

namespace QAHarness.Adapters
{
    // Connects the harness to FPS Arena by LStiffel: https://github.com/LStiffel/unity-fps-arena
    // Unity ignores this folder because of the "~". To use it, copy this file into Assets/QAHarness/Adapters
    // in the FPS Arena project and leave FpsMicrogameAdapter.cs out.
    public class FpsArenaAdapter : MonoBehaviour, IGameAdapter
    {
        const float ChestHeight = 1.2f;

        PlayerMotor player;
        CharacterController body;
        HealthComponent health;
        WeaponController weapon;
        bool sawEnemies;
        bool sawCountdown;
        RestartTarget restartCube;
        float realMaxHealth = -1f;

        public string GameName => "FPS Arena";

        public bool TryBind()
        {
            player = FindAnyObjectByType<PlayerMotor>();
            if (player == null) return false;

            // The game blocks movement during the 3-2-1 countdown and allows it again on GO.
            // RoundManager can't be used for this, because MainArena doesn't have one.
            var controls = player.GetComponent<InputManager>();
            if (controls == null) return false;
            bool canMove = controls.onFoot.Movement.enabled;
            if (!canMove) sawCountdown = true;
            if (!canMove || (!sawCountdown && FindAnyObjectByType<GameFlowManager>() != null)) return false;

            body = player.GetComponent<CharacterController>();
            health = player.GetComponent<HealthComponent>();
            weapon = player.GetComponentInChildren<WeaponController>();
            restartCube = FindAnyObjectByType<RestartTarget>(FindObjectsInactive.Include);
            return body != null && health != null;
        }

        public Transform Player => player != null ? player.transform : null;
        public float CurrentHealth => health != null ? health.CurrentHealth : 0f;
        public float MaxHealth => health != null ? health.MaxHealth : 0f;
        public bool IsPlayerDead => health != null && health.IsDead;
        public bool SprintIsToggle => true;
        public Key CrouchKey => Key.LeftCtrl;
        public bool CanFly => false;
        public bool NeedsReload => weapon != null && weapon.CurrentAmmo <= 0;

        public bool IsGameOver
        {
            get
            {
                if (Enemy.Active.Count > 0) sawEnemies = true;
                // The game shows a cube to shoot when the level is won.
                return sawEnemies && Enemy.Active.Count == 0 && (restartCube == null || restartCube.gameObject.activeInHierarchy);
            }
        }

        public void SetGodMode(bool on)
        {
            if (health != null) health.Invulnerable = on;
        }

        public void Teleport(Vector3 floorPosition)
        {
            // This player's position is the middle of the body, not the feet.
            body.enabled = false;
            player.transform.position = floorPosition + Vector3.up * (body.height * 0.5f + 0.1f);
            body.enabled = true;
        }

        public void BreakHealth(bool on)
        {
            // Max health is private in this game, and only the planted bug needs to change it.
            var field = typeof(HealthComponent).GetField("_maxHealth", BindingFlags.Instance | BindingFlags.NonPublic);
            if (health == null || field == null) return;
            if (on && realMaxHealth < 0f)
            {
                realMaxHealth = health.MaxHealth;
                field.SetValue(health, health.CurrentHealth * 0.5f);
            }
            else if (!on && realMaxHealth >= 0f)
            {
                field.SetValue(health, realMaxHealth);
                realMaxHealth = -1f;
            }
        }

        public bool TryGetEnemy(Vector3 eye, out Vector3 position, out bool visible)
        {
            position = Vector3.zero;
            visible = false;
            bool found = false;
            float best = float.MaxValue;
            foreach (var enemy in Enemy.Active)
            {
                if (enemy == null) continue;
                Vector3 target = enemy.transform.position + Vector3.up * ChestHeight;
                float distance = Vector3.Distance(eye, target);
                bool canSee = CanSee(eye, target, enemy);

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
            foreach (var enemy in FindObjectsByType<Enemy>(FindObjectsSortMode.None))
            {
                var enemyHealth = enemy.GetComponent<HealthComponent>();
                if (enemyHealth != null)
                    yield return new EnemyState { Name = enemy.name + " " + enemy.GetHashCode(), Position = enemy.transform.position, Health = enemyHealth.CurrentHealth };
            }
        }

        public IEnumerable<Landmark> GetLandmarks()
        {
            var list = new List<Landmark>();
            int n = 0;
            foreach (var enemy in Enemy.Active)
                if (enemy != null)
                    list.Add(new Landmark { Name = "Enemy" + ++n, Type = "enemy", Position = enemy.transform.position });
            return list;
        }

        static bool CanSee(Vector3 eye, Vector3 target, Enemy enemy)
        {
            if (!Physics.Linecast(eye, target, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return true;
            return hit.collider.GetComponentInParent<Enemy>() == enemy;
        }
    }
}
