# Virtual Plant Caretaker — Live Demo Script & Timed Captions (`Demo.mp4`)

> **In-Game Live Captions:** Press **`F9`** anytime inside Unity Play Mode or `VirtualPlantCaretaker.exe` to toggle the click-through bottom subtitle bar (`DemoCaptionOverlay.cs`). Use **`Right Arrow` / `PageDown`** (Next) and **`Left Arrow` / `PageUp`** (Previous) to step cleanly through all 10 cues during live recording or defense presentation.

---

## Timed Recording Shot List (~3:00–3:30 min at 1080p / 720p 60 FPS)

| Time | Caption Slide (`F9`) | On-Screen Action | Spoken Narration Cue |
| :---: | :---: | :--- | :--- |
| `0:00–0:18` | **01 / 10** | Launch game on Main Menu (`01_main_menu`), let sunlit greenhouse orbit gently; briefly open **How to Play** and **Credits**, then click **Start New Garden**. | *"Welcome to Virtual Plant Caretaker, built in Unity 6.7 LTS with URP Forward+. Every plant mesh, foliage shader, texture, and sound is 100% procedural."* |
| `0:18–0:36` | **02 / 10** | Click across **Sunburst Herb**, **Desert Succulent**, and **Shade Orchid**; toggle `Cam: CloseUp` and right-drag orbit around Shade Orchid, then return to `Overview`. | *"Our greenhouse hosts three distinct botanical species generated live in C# using golden-angle phyllotaxis and quaternion-transported Bézier stems."* |
| `0:36–0:54` | **03 / 10** | Press `1` (Water) and click Sunburst Herb; press `2` (Fertilize) and click Desert Succulent. Point out cyan droplet arc, golden sparkles, and PBR soil darkening/gloss. | *"Care tools use 3D inverse-projection raycasts, burst particle VFX, spatial 3D audio, and exponential-smoothed PBR soil wetness."* |
| `0:54–1:08` | **04 / 10** | Press `3` (Prune) and click Seedling Shade Orchid to show `InvalidStage` rejection message on bottom status bar. | *"Biological validation and per-tool cooldowns prevent invalid actions — seedlings cannot be pruned until they reach the Vegetative stage."* |
| `1:08–1:30` | **05 / 10** | Cycle `Weather`: `Sunny -> PartlyCloudy -> Overcast`; let night fall (or jump to night) and toggle `4: Lamp (ON)` to showcase the warm magenta Forward+ spotlight & soft bokeh dust motes. | *"A 24-hour solar arc, weather attenuation, equal-power day/night audio crossfade, and our URP Forward+ Grow Lamp dynamically drive photosynthetic light exposure."* |
| `1:30–1:54` | **06 / 10** | Click `Solver: RK4 -> Euler -> RK4`, click `60x` (whole greenhouse accelerates together), apply water/fertilizer as all 3 species visibly grow into full **Blooming** maturity; prune mature Herb. | *"Sub-stepped RK4 and Euler solvers maintain numerical stability up to 60x speed while meshes rebuild dynamically in under 2 milliseconds at LOD0."* |
| `1:54–2:14` | **07 / 10** | Overwater Desert Succulent (root-rot + glossy dark soil), expose Shade Orchid to Sunny + Grow Lamp (light scorch), and show Herb drought wilting + rim-clear droop. | *"Species respond authentically to mistreatment: the Succulent suffers root-rot, the Orchid scorches under intense light, and the Herb wilts cleanly with hysteresis."* |
| `2:14–2:36` | **08 / 10** | Click `Split View` (`Camera.rect` Left Proposed vs. Right Baseline), apply synchronized overwatering at `60x` so Left degrades while Right ignores toxicity and keeps thriving. | *"Lecture-6 Split View runs synchronized care on our regulated ODE versus an unregulated baseline, demonstrating biological divergence in real time."* |
| `2:36–2:52` | **09 / 10** | Exit Split View, click `Save`, perturb the garden, press `Esc` → **Continue / Load Saved Garden** to restore exact state. | *"All three species, FSM transition logs, solver selection, and greenhouse clock serialize atomically to JSON."* |
| `2:52–3:15` | **10 / 10** | Click `Telemetry [-]` & `Controls [-]` for full blooming panorama, then re-open HUD and click `Run Scientific 10` (`30/30 PASS` isolated) and show `Results/plots/` 12 IEEE figures. | *"Finally, our isolated 30-scenario benchmark, Euler-vs-RK4 study, 18-run DX11 scaling (>246 FPS at 9 plants), and 12 one-command IEEE figures verify the full system."* |

---

## Matching SubRip (`.srt`) Subtitles

```srt
1
00:00:00,000 --> 00:00:18,000
Welcome to Virtual Plant Caretaker (Unity 6.7 LTS, URP Forward+) — a 100% procedural 3D botanical simulation with zero downloaded plant models.

2
00:00:18,000 --> 00:00:36,000
Three distinct species generated live in C#: Sunburst Herb (balanced growth), Desert Succulent (drought-tolerant rosette), and Shade Orchid (bilateral blossoms).

3
00:00:36,000 --> 00:00:54,000
Clicking a plant fires 3D inverse-projection raycasts, procedural URP water and sparkle bursts, spatial 3D audio, and dynamic PBR soil darkening and gloss.

4
00:00:54,000 --> 00:01:08,000
Care actions enforce biological rules and cooldowns: pruning a Seedling is rejected (InvalidStage), while mature plants gain +0.12 health and overwater relief.

5
00:01:08,000 --> 00:01:30,000
24-hour solar arc, weather attenuation (Sunny, PartlyCloudy, Overcast), equal-power day/night audio crossfade, and an overhead URP Forward+ Grow Lamp spotlight.

6
00:01:30,000 --> 00:01:54,000
Sub-stepped RK4 and Euler ODE solvers keep 1x, 10x, and 60x acceleration numerically stable while meshes rebuild dynamically from Seedling to Blooming at LOD0.

7
00:01:54,000 --> 00:02:14,000
Each species reacts differently to mistreatment: Desert Succulent suffers overwatering root-rot, Shade Orchid scorches under intense light, and Herb wilts with hysteresis.

8
00:02:14,000 --> 00:02:36,000
Side-by-side Camera.rect Split View runs synchronized care on our Regulated Proposed ODE (Left) vs. an Unregulated Baseline (Right), exposing overwatering divergence.

9
00:02:36,000 --> 00:02:52,000
Full garden state — all 3 species' physiology, FSM transition logs, integrator choice, and greenhouse clock — persists atomically to JSON and restores cleanly.

10
00:02:52,000 --> 00:03:15,000
Isolated 30-scenario Scientific suite (30/30 PASS), Euler-vs-RK4 SSE study, 18-run DX11 scaling (>246 FPS at 9 plants), and 12 one-command reproducible IEEE plots.
```
