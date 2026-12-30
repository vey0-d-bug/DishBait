# Sound

All sounds are recordings in the public domain, cut by `Tools/sound/build_sounds.py`. Sources and licenses: [CREDITS.md](../Assets/_Project/Audio/CREDITS.md). The game still starts muted; the Esc menu or `-sound` turns the sound on.

## Who plays what

| Part | Plays | Driven by |
|---|---|---|
| `Feel/SoundSynth.cs` | Drag clicks, reel, sinker entering the water, net, fish against the hull | The 240 Hz simulation. Each drag click starts at the sample where the spool passes the next click. The reel recording follows the spool's speed. |
| `Client/OutboardEngines.cs`, `LeviathanOutboard.dll` | The two V8s of the player's own boat | A live simulation of cylinders and pipes at 96,000 steps a second, turned by throttle and propeller load. See `Native/LeviathanOutboard/README.md`. |
| `Client/SeaSound.cs` | Outboard (recorded, for the other boats, and for our own when the DLL can't be loaded), bow wave, slaps on the hull, of the five nearest boats | Speed and throttle. A slap sounds when the sea rises fast against the bow or a side, usually no more than one in about seven seconds; small waves only lap. The steady water along the hull has no knocks of its own. |
| `Client/AudioDirector.cs` | Wind, rain, swell, surf, underwater, gulls and terns, steps, splashes, thunder | Weather, hour, place, and what happens in the game. A far sound arrives late, at 343 m/s. Under water the air goes dull and the hydrophone recording takes over. |

The rules that can be tested without Unity are in `Core/SoundLogic.cs`. `Feel/Takes.cs` holds the recordings as plain samples for the simulation; without them `SoundSynth` makes its older synthetic sounds.

A name ending in a number is one take of a family: `Audio.At("Splash", ...)` picks one of `Splash0` to `Splash3`, never the same twice in a row, at a slightly different pitch.

## Joining

1. Merge `sound-design`. It sits on `fifth-reef`.
2. `AudioForge` is gone. `Generated/Audio` in an old checkout is unused and can be deleted.
3. Run the build step that fills `GameAssets`. The old asset bank points at the old sounds. The step stops with an error if recordings are missing.

## Checked, and not checked

- `Tools/soundtests/run.sh`: 67 tests of the rules and the simulation's sound, outside Unity.
- All scripts were compared before and after against Unity 2021.3 libraries: no new compile errors. HDRP and the Input System were not there, so this doesn't replace a compile in Unity 7.
- Not done: compiled in Unity 7, run in the game, or listened to in the game. Levels were set by measurement and need an ear.

## To check in Unity

- [ ] Compiles, and the tests pass.
- [ ] The log has no line `[LVN] sound: ... can't be read`. If it does, the reef falls back to the synthetic sounds.
- [ ] Drag clicks are single clicks at slow slip and a buzz in a fast run, and are heard once, not twice.
- [ ] `LeviathanOutboard.dll` loads: the log has no line `[LVN] sound: recorded engine`. The boat's engine starts with the key sound, one engine after the other, and is heard from the stern.
- [ ] `SeaSound.Engines`: `Share` is the part of one core that both engines need, `Starved` counts gaps in the sound. Gaps should stay at 0.
- [ ] Closing the game, and leaving play mode in the editor, doesn't hang.
- [ ] The other boats' recorded engines have no steps between the three recordings.
- [ ] The game ships `LICENSE-firing-order.txt`.
- [ ] Hull slaps fit what the boat does in a chop, and are not too many.
- [ ] Wind doesn't drown the drag. Going under water and coming up sounds right.
- [ ] Frame time with sound on against muted.
