# Fight bench

Whole fights, from hook to net, on the real reef water, rod, fish and net code, without Unity. Repeatable, but a script is not a person.

    dotnet build fightbench.csproj -c Release -o out -p:Extra=HULL -p:Reef=<checkout of reef-join> -p:Maths=<Unity.Mathematics>/src
    REEF=<checkout of reef-join> HEIGHTS=<jersey.lvh> DRAG=.28 bash run.sh out results.txt 8 player:flounder:1.4
    python3 sum.py results.txt

Copy `out/fightbench.dll` to `out/all.dll`, or change the name in `run.sh`. The heights file comes from the repo's terrain script.
Styles: `player` reels hard, eases off when the drag slips and nets alone; `held` never lets go of the reel button; `rough` never eases off (use `DRAG=.6`); `patient` reels slowly while a mate nets. `WRECK=1` starts beside a wreck.

## Results, 2026-12-30, 50 ft, drag .28

| Fish | Style | Landed | Middle time, hook to net |
|---|---|---|---|
| Flounder 0.7 kg | player | 9 of 11 | 27 s |
| Flounder 1.4 kg | player | 10 of 12 | 48 s |
| Flounder 2.4 kg | player | 5 of 7 | 67 s |
| Flounder 3.5 kg | player | 7 of 8 | 89 s |
| Flounder 5 kg | player | 12 of 12 | 151 s |
| Flounder 7 kg | player | 2 of 4, 2 still on when the run ended at 260 s | 212 s |
| Flounder 5 kg | rough, drag .6 | 12 of 14 | 84 s |
| Sea bass 0.9 kg, by a wreck | player | 11 of 12 | 21 s |
| Sea bass 2.3 kg, by a wreck | player | 11 of 12 | 35 s |

Open: a trophy handled with care was never lost in these runs, and sea bass by a wreck are still nearly always landed. At the boat in a 0.35 m sea with 7 degrees of roll, a mate netted 23 of 24 flounder of 1.4 kg, in about 10 s (24 of 24 in about 30 s before the change).
