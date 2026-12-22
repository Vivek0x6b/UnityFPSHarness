using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Unity.FPS.Game;

public class GameplaySmokeTests
{
    [UnitySetUp]
    public IEnumerator LoadLevel()
    {
        SceneManager.LoadScene("MainScene");
        yield return new WaitForSeconds(2f); // let the level load and settle
    }

    [UnityTest]
    public IEnumerator Player_SpawnsAtFullHealth_AndDoesNotFallThroughFloor()
    {
        var player = GameObject.Find("Player");
        Assert.IsNotNull(player, "Player not found in MainScene");

        var health = player.GetComponent<Health>();
        Assert.AreEqual(health.MaxHealth, health.CurrentHealth, "Player should spawn at full health");

        float startY = player.transform.position.y;
        yield return new WaitForSeconds(3f);
        Assert.Greater(player.transform.position.y, startY - 1f, "Player fell through the floor");
    }

    [UnityTest]
    public IEnumerator PlayerDeath_EndsGame_AndLoadsLoseScreen()
    {
        var health = GameObject.Find("Player").GetComponent<Health>();

        health.TakeDamage(health.MaxHealth / 2f, null);
        yield return new WaitForSeconds(1f);

        health.Kill();
        yield return new WaitForSeconds(5f);

        Assert.AreEqual("LoseScene", SceneManager.GetActiveScene().name,
            "Lose screen did not load after player death");
    }
}