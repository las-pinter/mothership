using System.Collections;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mothership.Game.Tests
{
    public class MainSceneTests
    {
        [UnityTest]
        public IEnumerator MainScene_Loads()
        {
            yield return SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Main"));
        }
    }
}
