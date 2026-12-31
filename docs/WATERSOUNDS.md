# Water sounds of the Jersey reef

The water of the reef can be played from sound files instead of being synthesized. The files come from a licensed library that may be used in games but not handed out by itself, so **they are never in this repository**, whole or edited. Without them everything still builds and runs, and the synthesized sounds play as before.

## Files

`AudioForge` takes every WAV file of `GeneratedRaw/audio` into the build. That folder and the one it copies to are both ignored by git. If one of the water files is missing, all of them are left out and the log names the missing ones.

| File | Plays |
|---|---|
| `Water_Open` | open sea around the boat, in place of `SeaSwell`. In a storm `SeaSwell` joins in |
| `Water_Drift`, `Water_Wake` | hull at rest, hull under way: they cross over between 0.8 and 4 m/s |
| `Water_RainLight`, `RainMid`, `RainHeavy` | rain on the sea, in place of `RainWater`. Rain on the boat stays `RainFiberglass` |
| `Water_Beach`, `Water_Breakers` | surf, from 120 m and 450 m off dry land. The old reef has no land, so there it is silent |
| `Water_Below` | camera under water, in place of `Hydrophone` |
| `Water_SinkerIn_a` ... | a sinker enters the water: the player's, an AI angler's or a friend's |
| `Water_FishOut`, `FishBack`, `Thrash` | a hooked fish breaks the surface, falls back, or fights in it |
| `Water_NetOut` | a net is lifted out |
| `Water_Flop`, `Water_Release` | a fish on the deck, a fish let go |
| `Water_Dive`, `Water_Surface` | the camera goes under and comes up |
| `Water_LineSnap`, `Water_Rope` | the line parts, a rope is tied to another boat |
| `LeverOpen`, `LeverShut` | the reel's lever goes to free spool and back |

Single sounds have takes `_a`, `_b`, ... from light to strong. The moment's strength picks among three neighbours, never the same one twice in a row.

## Code

- `Feel/WaterCues.cs` decides what plays and how loud. It needs neither Unity nor files. Tests: `Tools/soundtests/run.sh`.
- `Client/WaterSounds.cs` plays it. `App.Audio.Water` is safe to call at any time: without the files, or away from the reef, it does nothing.
- One splash is one sound. While the files play, `SoundSynth.Recorded` takes sinkers and lifted nets instead of the synth. For a diver the synth still makes them, because through water they sound different.
- A sound that is playing is never cut off for a new one.
- The levels are calculated from measurements of the files. They haven't been judged in the game yet.
