# Test angler from MetaHuman

Goal: one person made with MetaHuman, standing in our Unity 7 game, before any money is spent on a tool. The script makes that person in Unreal 5.9 and exports it. **It has never been run.** The import into Unity isn't written yet.

## Before the run

- The player is at the PC and has said that it's free. No game, Unity build or test is running, and nothing else uses the graphics card.
- Unreal Engine 5.9 is installed with "MetaHuman Creator Core Data". The script looks in `Epic Games\UE_5.9` in the user's folder. Pass `-Engine` if it is somewhere else.
- At least 10 GB free on C: and 40 GB on D:. The script checks both and won't start with less.

## Run

```powershell
powershell -ExecutionPolicy Bypass -File Tools\metahuman\run.ps1
```

- **Epic sign-in:** the first run should open a browser page. The player signs in to Epic there, nobody else. The face rig and skin textures are made on Epic's servers, so those steps fail without it.
- **Time:** 30 to 60 minutes is a guess. The first start prepares Unreal's shaders. No Unreal window opens.
- **Limits:** it stops itself at 20 GB of PC memory or after 60 minutes. The memory limit is the player's rule, so don't raise `-MaxGB` without their yes. `-Minutes` may be raised.
- **Files:** everything goes to `D:\LeviathanBuilds\metahuman`, Unreal's caches too. That folder can be deleted and made again.

Other options: `-Name` for the new person, `-Preset` for the ready-made character it starts from (Walter by default, 29 to choose from in the plugin's `Content\Optional\Presets`), and `-Steps` for only some of the steps.

## What comes out

In `D:\LeviathanBuilds\metahuman\out\<name>`:

| Path | Content |
| --- | --- |
| `report.json` | every step with its result, time and error, and every exported file |
| `built` | the finished person with the default shirt and shorts, FBX and PNG |
| `geometry` | head, body and full body, plus the head of a plain new character |
| `dcc` | Epic's own export: `.dna`, `.png`, `.json` |
| `hair` | hair, beard and brows as card meshes with their textures |
| `unreal.log` | Unreal's full log. Lines of this script start with `ANGLER` |

## If it stops or fails

- **One step failed:** the others still ran. Read its error in `report.json`, fix it, and run only what is missing, for example `-Steps build,geometry,files`. Finished steps are saved in the project. Order: `rig,textures,outfit,build,geometry,dcc,files,hair`.
- **`rig` or `textures` failed:** most likely the sign-in. Run again with `-Steps rig,textures` and sign in when the page opens.
- **"Stopped at the limit":** it prints the memory really in use and the memory that Windows charges, which can include graphics memory. Show the player both numbers.
- **"Stopped after 60 minutes":** run it again. Prepared shaders are kept in the cache.
- **"Unreal is already running":** close it yourself or ask the player. The script never closes an Unreal it didn't start.

## After the run

1. Look at the FBX and PNG files, first the hair and the clothes. They are the least certain part.
2. Hair cards are shaped for the plain head. `geometry` has that head, so the cards can be moved onto the new one.
3. Write the import for Unity 7000.0.0b2 and HDRP: skin, eyes and hair need their own materials.
4. Show the player pictures before anything goes into the game.
5. Fishing clothes have to be made. The install has only the shirt and shorts.

## License

MetaHumans may be used in games made with other engines, and are free under 1 million dollars of revenue a year: https://www.metahuman.com/license. Read Epic's current rules on AI before a live AI chat uses these faces. **This repository is public: don't commit the exported people, textures or any file from Unreal's folders.**
