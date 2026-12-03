using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mothership.Game.Tests
{
    // Smoke test for the M1 spike demo (Assets/Spikes/Swarm). It runs the scene for a while; any error
    // logged during the run fails the test.
    public class SwarmDemoTests
    {
        private const string ScenePath = "Assets/Spikes/Swarm/SwarmDemo.unity";

        [UnityTest]
        public IEnumerator SwarmDemo_RunsAndTicks()
        {
#if UNITY_EDITOR
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("The spike demo is only loaded in the Editor.");
#endif
            var swarm = GameObject.Find("Swarm");
            Assert.That(swarm, Is.Not.Null, "the demo has a Swarm object");
            var demo = swarm.GetComponent("SwarmDemo");
            Assert.That(demo, Is.Not.Null, "the Swarm object has the SwarmDemo component");

            var start = Time.time;
            while (Time.time - start < 2f)
            {
                yield return null;
            }

            var tick = (long)demo.GetType().GetProperty("Tick").GetValue(demo);
            Assert.That(tick, Is.GreaterThan(0), "the swarm advanced");
        }
    }
}
