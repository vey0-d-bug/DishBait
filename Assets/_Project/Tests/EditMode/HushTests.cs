using Leviathan.Client;
using NUnit.Framework;

namespace Leviathan.Tests
{
    public class HushTests
    {
        [Test] public void AMutedGameLetsNothingThrough()
        {
            bool was = AudioDirector.Muted;
            try
            {
                AudioDirector.SetMuted(true); var data = new[] { .5f, -.7f, .1f }; Hush.Pass(data); CollectionAssert.AreEqual(new[] { 0f, 0f, 0f }, data);
                AudioDirector.SetMuted(false); data = new[] { .5f, -.7f, .1f }; Hush.Pass(data); CollectionAssert.AreEqual(new[] { .5f, -.7f, .1f }, data);
            }
            finally { AudioDirector.SetMuted(was); }
        }
    }
}
