# Virtual Plant Caretaker — Live Demo Script & External Captions (`Demo.mp4`)

> **External Video Subtitles Only:** Subtitles are kept **strictly outside the game UI** so gameplay stays clean and uncluttered. Import [`docs/Demo_Video_Captions.srt`](Demo_Video_Captions.srt) directly into **CapCut, Adobe Premiere Pro, DaVinci Resolve, or VLC** when editing or presenting `Demo.mp4`.

---

## Timed Recording Shot List (Exact `2:40` / `160.0 s` at Full HD `1920×1080` 30 FPS — Matches `Demo.mp4` & `Demo_Video_Captions.srt`)

| Time | Chapters | On-Screen Live Action (`VirtualPlantCaretaker.exe`) |
| :---: | :---: | :--- |
| `0:00–0:18` | **Ch. 1** | Main Menu over live orbiting 3D greenhouse → open **How to Play** → click **Start New Garden**. |
| `0:18–0:36` | **Ch. 2** | Select **Sunburst Herb**, **Desert Succulent**, and **Shade Orchid**; toggle `Cam: CloseUp` and smoothly orbit Orchid, then return to `Overview`. |
| `0:36–0:58` | **Ch. 3** | Apply **Water** (droplets + PBR soil darkening/gloss), **Fertilize** (golden sparkles), and attempt **Prune** on a Seedling (`InvalidStage` stage guard). |
| `0:58–1:18` | **Ch. 4** | Cycle Weather (`PartlyCloudy -> Overcast`), advance to midnight with soft bokeh dust motes, and toggle **Grow Lamp ON** (URP Forward+ illumination). |
| `1:18–1:42` | **Ch. 5** | Run **`10x` RK4** growth in bright daylight (`PartlyCloudy`) across all 6 FSM states into full Blooming maturity with live mesh rebuilds & `M(t)/H(t)` trend graph; apply mature **Prune**. |
| `1:42–2:04` | **Ch. 6** | Trigger Desert Succulent overwatering root-rot (`OVERWTR`) and Sunburst Herb drought wilting droop cleanly clearing the terracotta rim while Shade Orchid stays healthy. |
| `2:04–2:28` | **Ch. 7** | Open Lecture-6 **Split View** (Left Proposed ODE vs. Right Baseline) in bright midday sun under synchronized overwatering, exposing biological divergence (`Dormant` vs. `Blooming`). |
| `2:28–2:40` | **Ch. 8** | Click **Save**, perturb state, click **Load** to restore atomically from JSON, then collapse HUD for a blooming 3-species panorama finale. |

*(Full 16-cue timed subtitles are stored directly in [`docs/Demo_Video_Captions.srt`](Demo_Video_Captions.srt) and burned into `Demo.mp4`.)*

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
