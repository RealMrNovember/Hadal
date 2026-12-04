using Hadal.UI;
using NUnit.Framework;

namespace Hadal.Tests.EditMode
{
    /// <summary>The page bar's chips share the space right of the title instead of overflowing it (bag on 9:20 phones).</summary>
    public sealed class BarChipsTests
    {
        [TestCase(386f, 3, true)]   // 540x1200 or 1080x2400 phone: the bag (3 chips and the overview button)
        [TestCase(386f, 3, false)]
        [TestCase(432f, 3, true)]   // 9:16
        [TestCase(386f, 1, false)]
        public void Chips_and_button_fit_the_bar(float available, int chips, bool button)
        {
            var width = SocialView.ChipWidth(available, chips, button, 20f, 8f);
            var used = 20f + chips * width + 8f * (chips - 1 + (button ? 1 : 0)) + (button ? 70f : 0f);
            Assert.LessOrEqual(used, available + 0.01f);
            Assert.GreaterOrEqual(width, 84f);
        }

        [Test]
        public void Chips_never_grow_past_their_old_width()
        {
            Assert.AreEqual(150f, SocialView.ChipWidth(2000f, 2, false, 20f, 8f));
        }
    }
}
