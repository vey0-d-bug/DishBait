using Leviathan.Client;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Leviathan.Tests
{
    public class ClickTests
    {
        [Test] public void AClickThatBeginsAndEndsWithinOneFrameCounts()
        {
            var mouse = InputSystem.AddDevice<Mouse>("Click test mouse"); QuickClicks.Listen(); QuickClicks.Take();
            try
            {
                InputSystem.Update(); Assert.IsFalse(PlayerControls.FromKeyboardAndMouse(null, mouse).Reel);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left)); InputSystem.QueueStateEvent(mouse, new MouseState()); InputSystem.Update();
                Assert.IsFalse(mouse.leftButton.isPressed); Assert.IsTrue(PlayerControls.FromKeyboardAndMouse(null, mouse).Reel, "the click was lost");
                InputSystem.Update(); Assert.IsFalse(PlayerControls.FromKeyboardAndMouse(null, mouse).Reel, "and it ends with the next frame");
            }
            finally { QuickClicks.Stop(); InputSystem.RemoveDevice(mouse); }
        }
        [Test] public void TestWindowsSayWhatTheyAre()
        {
            Assert.IsNull(TestWindow.Name(new[] { "Leviathan.exe", "-sector", "JerseyReef", "-name", "Mike" })); StringAssert.Contains("small camera", TestWindow.Name(new[] { "-reeftest", "-smallcam" })); StringAssert.Contains("big camera", TestWindow.Name(new[] { "-reeftest" }));
        }
    }
}
