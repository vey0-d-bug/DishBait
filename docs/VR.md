# Keeping VR possible

There is no VR mode yet. The headset to plan for is the Steam Frame, with the game running on the PC and streamed to it. A version that runs on the headset itself is not planned. This page says what is ready for one, the rules that keep it cheap to add, and what is still missing. Checked 29 December 2026.

## Rules for everybody's code

1. **Ask `Views`, never `Camera.main` or the window.** There may be two pictures, their edges may be lopsided, and their shape isn't the window's.
2. **History belongs to a view number.** Anything kept from the last frame, such as motion, noise removal and DLSS, is found by `RenderView.ViewId`, which starts at 1.
3. **Walking, looking and aiming are three directions.** The mouse may drive all three, but no code may work one out from another.
4. **The body moves, the head is the player's.** Bob, sway, stagger, landing and boat tilt reach the camera through one function with a strength from 0 to 1. A headset uses 0.
5. **Hands and rod hang off the body, not the camera.** The rod grip is a pose of its own, on the network too: `AnglerPose.RodButt` and `RodRotation`. `SpaceFormulas` is the one way from hand to world.
6. **Read devices in one place.** The rest of the game sees the controls struct, so a hand controller is one more way to fill it.
7. **Information goes in the HUD texture, not in a full-screen effect.** The HUD is already a picture of its own and finds clicks through one function, so it can hang in the world. Lens rain, frosted glass, blur, vignette, grain and changes of field of view are for a monitor only.
8. **One unit is one metre**, for everything a hand can reach.
9. **Do work once per frame, not once per picture**: simulation, sonar, waves, ripples, the ray-tracing scene.

`ViewTests` checks rules 1 and 6 in the source and fails when new code breaks them.

## Ready

| Part | State |
|---|---|
| Views | `Views.cs` and `ViewFormulas.cs`. Hiding, light, lightning and line width use them. Tested in Unity, also with a pretend headset. The frame rate on a monitor did not drop |
| Shared contracts | `RenderView`, `AnglerPose`, `IViewSource` and `IAnglerSource`, locked as version 2. Changes go through the architecture thread |
| Hand controllers | `AnglerControlInput` already takes a rod pose, crank speed and thumb pressure |
| Fishing simulation | Never knew about a camera, so nothing changes |

## Missing for a real VR mode

- **Speed.** One 2160 x 2160 eye takes the path tracer 4.4 ms on average and 6.9 ms at worst on an RTX 5090, in a small test scene with water. If two eyes cost twice that, they take about 9 ms, but that hasn't been measured, and the real reef will cost more. The Steam Frame has 2160 x 2160 pixels per eye, together 2.5 times a 1440p monitor, and at 72 Hz both eyes have to be done in 13.9 ms. Streaming also needs the graphics card to compress the picture and adds some delay, so aim below that. This game now runs at 27 to 76 frames a second at 1440p, which is 13 to 37 ms for one picture ([BUILD_REPORT.md](BUILD_REPORT.md)).
- **Two pictures from the renderer.** NVIDIA supports DLSS and ray reconstruction for VR with one instance per eye ([DLSS guide, 3.17](https://github.com/NVIDIA/DLSS/tree/main/doc)). Unity's HDRP can draw two eyes, but users report that [Unity won't fix DLSS in VR](https://discussions.unity.com/t/unity-6-regressions-for-xr-in-hdrp-are-rejected-with-wont-fix-by-qa/1538482) and has [no plans for foveated rendering in HDRP](https://discussions.unity.com/t/xr-foveated-rendering-does-not-work-with-hdrp/1664857). So the path tracer should draw the eyes, not HDRP. It already draws one 2160 x 2160 picture with lopsided edges correctly, still and moving; a second eye is not built.
- **Headset connection**: SteamVR on the PC, through Unity's OpenXR package for tracking and controllers. First thing to try: whether it can show eye pictures that the path tracer made.
- **Hands**: gripping, cranking and casting with real motion, and rumble per hand.
- **Comfort**: standing still or teleporting, turning in steps, a seated mode, and a steady horizon on the boat.
- **Menus in the world**, with a pointer from the hand, and key hints that name the right buttons.
- **Closeness.** The rod is drawn from the newest pose, but other things are drawn about 85 ms in the past. Whatever touches a tracked hand must not be.
