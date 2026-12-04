using Mothership.Game.Command;
using NUnit.Framework;
using UnityEngine;

namespace Mothership.Game.Tests
{
    /// <summary>Plain logic: selection, control groups and the click threshold, no scene.</summary>
    public class SelectionTests
    {
        [Test]
        public void Click_Replaces_AndShiftAdds_InPickOrder()
        {
            var selection = new Selection();
            selection.Click(4, additive: false);
            selection.Click(2, additive: true);
            selection.Click(4, additive: true);
            Assert.That(selection.Ships, Is.EqualTo(new[] { 4, 2 }));
            selection.Click(7, additive: false);
            Assert.That(selection.Ships, Is.EqualTo(new[] { 7 }));
        }

        [Test]
        public void Box_Replaces_AndShiftAdds()
        {
            var selection = new Selection();
            selection.Box(new[] { 1, 2 }, additive: false);
            selection.Box(new[] { 2, 3 }, additive: true);
            Assert.That(selection.Ships, Is.EqualTo(new[] { 1, 2, 3 }));
            selection.Box(new int[0], additive: false);
            Assert.That(selection.Ships, Is.Empty);
        }

        [Test]
        public void Groups_SaveAndRecall_AndADoubleTapIsReported()
        {
            var selection = new Selection();
            selection.Box(new[] { 5, 6 }, additive: false);
            selection.Save(1);
            selection.Clear();
            Assert.That(selection.Recall(1, now: 1f), Is.False);
            Assert.That(selection.Ships, Is.EqualTo(new[] { 5, 6 }));
            Assert.That(selection.Recall(1, now: 1.2f), Is.True, "double tap");
            Assert.That(selection.Recall(1, now: 1.3f), Is.False, "a third tap starts over");
            Assert.That(selection.Recall(1, now: 2f), Is.False, "too slow");
        }

        [Test]
        public void AnEmptyGroup_KeepsTheSelection()
        {
            var selection = new Selection();
            selection.Click(3, additive: false);
            Assert.That(selection.Recall(9, now: 1f), Is.False);
            Assert.That(selection.Ships, Is.EqualTo(new[] { 3 }));
        }

        [Test]
        public void IsClick_BelowSixPixels()
        {
            Assert.That(CommandInput.IsClick(new Vector2(100f, 100f), new Vector2(104f, 103f)), Is.True);
            Assert.That(CommandInput.IsClick(new Vector2(100f, 100f), new Vector2(106f, 100f)), Is.False);
        }
    }
}
