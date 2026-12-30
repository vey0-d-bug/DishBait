# Feel, sound and the replay after a cast

Workstream 05 of ADR-001, Milestone 1. Assembly `Leviathan.Feel` in `Assets/_Project/Scripts/Feel`, tests in `Assets/_Project/Tests/Feel`, controller plugin in `Native/LeviathanPad`.

## What it does

- Reads the 240 Hz touch signal once and turns it into cues: knock, grain of the bottom, weed letting go, bite, line going slack, drag click, loose coils on the spool, a knot on the spool. Vibration, rumble, sound, the rod tip and the line meter all use the same cues, so they can't disagree.
- The spool whines at a note that follows its real speed. Loose line on the spool ticks more strongly the more there is, and makes the left trigger shiver harder and faster. While the spool is knotted the left trigger stands firm, and each turn picked out ticks. The line meter shows the turns as a number.
- The landing net, from `LandingNetState` alone: the hoop entering the water or knocking on a hull, water pushing on the mesh, the weight in it (`LoadN`) and the kicks of the fish (`HeadshakeImpulse` of the fight, only while that fish hangs in this net). With a DualSense the right trigger, which lifts the net, pushes back with the weight. Other anglers' nets are heard, not felt.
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
   The whine and the backlash read `SpoolRpm`, `LooseTurns` and `TangleTurns` from the touch frame (since contracts version 4). Nothing to connect: they start as soon as tackle writes the fields. When a tangle starts is decided by tackle alone.
   Set `feel.Anglers` to the `AnglerRoster`: the net's place is told from the body, and without seats no net is felt. Run feel after landing in each tick. `IFeedbackContext.Nets` is the landing code's nets (and the network's), and `TryGetFight` is `TackleModule.TryGetFight`.
   Set `feel.Net.InOwnHand = false` while a mate holds the net for the player. The contract doesn't say who holds it. `feel.Net.HoopRadius` must equal `LandingNetBody.Radius`.
   Set `feel.Net.Hull = (boatId, p) => distance`, metres from a point in the boat's space to the hull, negative inside. The contracts carry no hull shape and the landing code lets the hoop pass through the boat, so without this there is no knock on the hull.
4. Fill `ReelHands` from the mouse, or from `GamepadReel.Read(pad)`. `ControlShaper.Step` turns it into the `AnglerControlInput` for tackle.
5. The host fills `AnglerRoster` with every angler (seats, poses, what fish can see of them). `ViewList` passes on the pictures that `Client/Views.cs` writes and marks a cut after a world swap or a jump.
6. `SonarKnobs.Start` and `SonarKnobs.Range` fill `SonarSettings`. Ghost rejection has no control, because nothing uses it until Milestone 2.
7. Add `feel.Tip` to the drawn rod tip in `RodView`, times `FeelSettings.TipShake`.
8. Put `LineMeter`, `ReplayView` and `FeelPanel` in the HUD texture, and call their `Tick`. Bind keys to `Toggle`, `Select`, `Scrub`, `Play` and `Older`.
9. `ReplayWorld.Create(view, material, layer)` draws the paths in the world. It needs an unlit vertex-colour material in the right mask class.

Nothing here changes the mute at start: the sound goes through the game's listener. Vibration is separate from the mute.

## Old code this replaces

- `AudioDirector`: its `DragRun` and `ReelTurn` loops stay silent on the reef. Left on, drag clicks sound twice. The simulation plays recordings now, see [SOUND.md](SOUND.md).
- Any direct `SetMotorSpeeds` call. On a DualSense by USB it switches fine vibration off.
- The mouse and keyboard reel values in `PlayerControls`, which go through `ReelHands` instead.

## Checked in the cloud

Whole fights with the real rod, fish and landing code (branch `fish-landing` 87f2ec7, contracts version 6) were played through this code, from the drop to the net: one bite gave two or three taps, kicks in the net came about five times a second at most, and weight and splash came when the net did it. The hull knock has only been tested with a made-up hull.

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
- How strongly net, water and hull are felt and heard is estimated too.
- The replay shows where the net was and which fish was in it. It doesn't say that a fish was landed, because no record says so.
- The replay draws paths, senses and the fish's window to the surface. Scent clouds, pressure rings and the thermocline are not drawn.
