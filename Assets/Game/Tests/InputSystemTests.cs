using NUnit.Framework;

namespace Mothership.Game.Tests
{
    public class InputSystemTests
    {
        [Test]
        public void Project_UsesOnlyTheInputSystemPackage()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            Assert.Pass();
#else
            Assert.Fail("Active Input Handling must be 'Input System Package (New)' only");
#endif
        }
    }
}
