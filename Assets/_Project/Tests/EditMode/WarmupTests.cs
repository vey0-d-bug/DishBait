using Leviathan.Client;
using NUnit.Framework;

namespace Leviathan.Tests
{
    public class WarmupTests
    {
        static int Until(Settling s, params float[] frames) { for (int i = 0; i < frames.Length; i++) if (s.Frame(frames[i])) return i + 1; return -1; }
        [Test] public void AnEvenPictureSettlesQuickly() => Assert.AreEqual(5, Until(new Settling(3, .1f, 60), .01f, .01f, .01f, .01f, .01f, .01f));
        [Test] public void ASlowFrameStartsTheCountAnew() { var s = new Settling(3, .1f, 60); Assert.AreEqual(8, Until(s, .01f, .01f, .01f, .01f, 1.9f, .01f, .01f, .01f, .01f)); Assert.IsFalse(s.GaveUp); Assert.AreEqual(1.9f, s.Slowest, 1e-5f); }
        [Test] public void APictureThatNeverSettlesDoesNotKeepThePlayerWaitingForEver() { var s = new Settling(3, .1f, 5); Assert.AreEqual(11, Until(s, .5f, .5f, .5f, .5f, .5f, .5f, .5f, .5f, .5f, .5f, .5f, .5f)); Assert.IsTrue(s.GaveUp); }
    }
}
