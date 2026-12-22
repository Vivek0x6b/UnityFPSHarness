using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Unity.FPS.Game;

public class HealthTests
{
    GameObject actor;
    Health health;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        actor = new GameObject("TestActor");
        health = actor.AddComponent<Health>();
        health.MaxHealth = 100f;
        yield return null; // lets Start() run so health begins at max
    }

    [TearDown]
    public void TearDown()
    {
        Object.Destroy(actor);
    }

    [Test]
    public void TakeDamage_ReducesHealth()
    {
        health.TakeDamage(30f, null);
        Assert.AreEqual(70f, health.CurrentHealth);
    }

    [Test]
    public void Heal_DoesNotGoAboveMax()
    {
        health.TakeDamage(10f, null);
        health.Heal(50f);
        Assert.AreEqual(100f, health.CurrentHealth);
    }

    [Test]
    public void LethalDamage_KillsOnce_AndHealthStopsAtZero()
    {
        int deaths = 0;
        health.OnDie += () => deaths++;

        health.TakeDamage(150f, null);
        health.TakeDamage(20f, null);

        Assert.AreEqual(0f, health.CurrentHealth);
        Assert.AreEqual(1, deaths, "OnDie should fire exactly once");
    }

    [Test]
    public void Invincible_TakesNoDamage()
    {
        health.Invincible = true;
        health.TakeDamage(50f, null);
        Assert.AreEqual(100f, health.CurrentHealth);
    }
}