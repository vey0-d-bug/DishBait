# Feel, sound and the replay after a cast

Workstream 05 of ADR-001, Milestone 1. Assembly `Leviathan.Feel` in `Assets/_Project/Scripts/Feel`, tests in `Assets/_Project/Tests/Feel`, controller plugin in `Native/LeviathanPad`.

## What it does

- Reads the 240 Hz touch signal once and turns it into cues: knock, grain of the bottom, weed letting go, bite, line going slack, drag click, loose coils on the spool, a knot on the spool. Vibration, rumble, sound, the rod tip and the line meter all use the same cues, so they can't disagree.
- The spool whines at a note that follows its real speed. Loose line on the spool ticks more strongly the more there is, and makes the left trigger shiver harder and faster. While the spool is knotted the left trigger stands firm, and each turn picked out ticks. The line meter shows the turns as a number.
- After a cast, shows what each fish sensed. Every line of text comes from a `FishDiagnosticTrace`. When records were lost, or none were made, the replay says so. While a cast is open it is shown only when the session allows it (practice).
- Clears everything when `Session.WorldNumber` changes.

| Controller | Vibration | Triggers |
|---|---|---|
| DualSense, USB | Fine | Yes |
| DualSense, Bluetooth | Rumble. Fine vibration is an experiment, off by default | Yes. All of Bluetooth counts as experimental |
| Other gamepads | Rumble | No |
| Mouse and keyboard | None: sound, rod tip and an optional line meter instead | No |

Pad reel: right trigger reels, left trigger is the thumb, left shoulder lets line run, d-pad up and down sets the drag.

## Joining it to the game

1. Add `Leviathan.Feel` to the Client assembly's references.
2. `var feel = new FeelModule(feedbackContext)`, register it as an `ISimModule` (micro and meso loops), then `FeelDevices.Create(feel)`.
3. Each frame set `Angler`, `Gear`, `Ears`, `RodTip`, `RodRight` and `FreeSpool`. Set `FeelDevices.Pad` from `PlayerControls`, null for mouse and keyboard.
   Connect the spool, once contracts version 4 is in: `feel.Touch.Spool = (in TactileTelemetryFrame f) => new SpoolState { Rpm = f.SpoolRpm, LooseTurns = f.LooseTurns, TangleTurns = f.TangleTurns };`. Until then it is null, and there is no whine and no backlash to feel. When a tangle starts is decided by the tackle simulation alone.
4. Fill `ReelHands` from the mouse, or from `GamepadReel.Read(pad)`. `ControlShaper.Step` turns it into the `AnglerControlInput` for tackle.
5. The host fills `AnglerRoster` with every angler (seats, poses, what fish can see of them). `ViewList` passes on the pictures that `Client/Views.cs` writes and marks a cut after a world swap or a jump.
6. `SonarKnobs.Start` and `SonarKnobs.Range` fill `SonarSettings`. Ghost rejection has no control, because nothing uses it until Milestone 2.
7. Add `feel.Tip` to the drawn rod tip in `RodView`, times `FeelSettings.TipShake`.
8. Put `LineMeter`, `ReplayView` and `FeelPanel` in the HUD texture, and call their `Tick`. Bind keys to `Toggle`, `Select`, `Scrub`, `Play` and `Older`.
9. `ReplayWorld.Create(view, material, layer)` draws the paths in the world. It needs an unlit vertex-colour material in the right mask class.

Nothing here changes the mute at start: the sound goes through the game's listener. Vibration is separate from the mute.

## Old code this replaces

- `AudioDirector`: the `DragClicks` and `ReelTurn` loops. Left on, drag clicks sound twice.
- Any direct `SetMotorSpeeds` call. On a DualSense by USB it switches fine vibration off.
- The mouse and keyboard reel values in `PlayerControls`, which go through `ReelHands` instead.

## Checked in the cloud

Tests of the C# code and of the controller messages pass. The Unity-facing files compile against Unity 2021.3 libraries with small stand-ins for two newer APIs. One 60 Hz frame of feel and sound costs about 0.2 ms on the cloud machine.

## Still to check in Unity and on the PC

- [ ] Compiles in Unity 7000.0.0b2. No Burst is used.
- [ ] `Leviathan.Tests.Feel` passes in edit mode.
- [ ] `LeviathanPad.dll` loads. It has never been loaded: it was built on Linux, and Wine doesn't work there.
- [ ] Sound plays when unmuted, stays silent when muted, and is worth listening to.
- [ ] Replay, line meter and settings show in the HUD texture. `ReplayWorld` shows with the path tracer on.
- [ ] DualSense by USB: fine vibration, triggers, and whether Windows gives its sound output four channels.
- [ ] DualSense by Bluetooth: rumble and triggers, then the experiment.
- [ ] Another gamepad: rumble.
- [ ] Pausing, or leaving the window, stops all vibration.
- [ ] Steam Input: it can take over a DualSense, and then the plugin may not see it.

## Limits

- How timber, weed and steel feel is our estimate. Silt, sand, gravel, cobble and bedrock follow the design documents.
- Twelve notes of whine per turn of the spool, and how strongly loose line is felt, are our estimates too. `GearFeel.WhinePerTurn` is 0 for spinning reels.
- Whine and backlash wait for contracts version 4. They are tested with made-up spool values, not yet with the tackle simulation's.
- The replay draws paths, senses and the fish's window to the surface. Scent clouds, pressure rings and the thermocline are not drawn.
