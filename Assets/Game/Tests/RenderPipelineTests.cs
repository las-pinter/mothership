using NUnit.Framework;
using UnityEngine.Rendering;

namespace Mothership.Game.Tests
{
    public class RenderPipelineTests
    {
        [Test]
        public void Project_UsesUniversalRenderPipeline()
        {
            var pipeline = GraphicsSettings.defaultRenderPipeline;

            Assert.That(pipeline, Is.Not.Null, "the project still uses the Built-in Render Pipeline");
            Assert.That(pipeline.GetType().Name, Is.EqualTo("UniversalRenderPipelineAsset"));
        }
    }
}
