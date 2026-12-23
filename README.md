<div align="center">

# 🌱 Virtual Plant Caretaker (`v1.0.3`)

**An interactive 3D Functional–Structural Plant Model (FSPM) & procedural botanical simulation game built in Unity 6.7 LTS (`6000.7.0f1`), URP `17.7.0` Forward+, and C# — Department of Computer Engineering, AASTMT (ECE5702).**

Nurture three 100% procedurally synthesized botanical species from Seedling to full Blooming maturity, manage 24-hour lighting, weather, and PBR soil wetness, and compare our regulated coupled ODE/RK4 model live side-by-side against an unregulated baseline.

[![CI Guardrails](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/actions/workflows/ci-guardrails.yml/badge.svg)](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/actions/workflows/ci-guardrails.yml)
[![Release CD](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/actions/workflows/release-cd.yml/badge.svg)](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/actions/workflows/release-cd.yml)
[![Latest Release](https://img.shields.io/github/v/release/ahmedkamel382/ECE5702-VirtualPlantCaretaker?label=release&color=37B982)](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/releases/latest)
[![Unity 6.7 LTS](https://img.shields.io/badge/Unity-6000.7.0f1%20LTS-000000?logo=unity)](https://unity.com/)
[![URP Forward+](https://img.shields.io/badge/URP-17.7.0%20Forward%2B-1D473B)](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.7/manual/index.html)
[![Platform Windows x64](https://img.shields.io/badge/Platform-Windows%20x64-0078D6?logo=windows)](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/releases/latest)

</div>

---

## 📸 Visual Showcase

| Main Menu (Live Orbiting Greenhouse) | Three 100% Procedural Blooming Species |
| :---: | :---: |
| ![Main Menu](docs/screenshots/main_menu.png) | ![Blooming Greenhouse](docs/screenshots/blooming_greenhouse.png) |
| **Midnight Overcast + URP Forward+ Grow Lamp** | **Split-View: Proposed ODE vs. Unregulated Baseline** |
| ![Midnight Grow Lamp](docs/screenshots/night_growlamp.png) | ![Split-View Comparison](docs/screenshots/split_view_comparison.png) |

---

## 🎮 Download & Play (`v1.0.3` — Windows x64, Full HD `1920×1080`)

No Unity Editor installation required to play!

1. Open **[GitHub Releases → Latest (`v1.0.3`)](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/releases/latest)** and download **`VirtualPlantCaretaker_v1.0.3_Win64.zip`**.
2. Extract the `.zip` archive to any local folder (optional: verify integrity with `SHA256SUMS.txt`).
3. Double-click **`VirtualPlantCaretaker.exe`** to launch directly into the crisp native `1920×1080` (`4× MSAA`) Main Menu with cool **VSync** default frame pacing (switchable in **Settings** between `VSync (Cool)`, `60 FPS`, and `Uncapped`; benchmarks automatically run uncapped).
4. The GitHub Release also includes the **4-page IEEE Paper (`Paper.pdf`)**, **12 Reproducible IEEE Figures (`VirtualPlantCaretaker_v1.0.3_FiguresAndResults.zip`)**, and **2:40 Full HD Gameplay Video (`Demo.mp4`)** with authentic spatial sound effects and subtitles.

> **Minimum Specs & Laptop Efficiency:** Windows 10/11 (64-bit), DirectX 11 compatible GPU (tested at `>246 FPS` uncapped across 9 active procedural plants on integrated Intel Iris Xe Graphics; default VSync pacing + disabled unused URP opaque copy pass cut steady-state dedicated VRAM by `-59.5%`, private RAM by `-21.4%`, CPU usage by `-42.6%`, and GPU 3D load by `-36 pp` with zero visual loss), `1280×720` display or higher, audio output recommended for 3D spatial sound.

---

## 🌿 Game Features & Meet the 3 Procedural Species

- **Zero Downloaded Plant Models:** Every stem, lateral branch, arched leaf blade, fleshy volumetric succulent rosette, orchid labellum, and petal is synthesized dynamically in C# (`ProceduralPlantMesh.cs`) with parallel-transport quaternion tubes, golden-angle phyllotaxis ($137.508^\circ$), 3-level LOD, and a custom 4-pass URP 17.7 Forward+ HLSL wind/subsurface shader (`FoliageWindURP.shader`).
- **Coupled ODE/RK4 Physiology & 6-State Hysteresis FSM:** Continuous 5-variable state vector $[M, L, N, H, G]^T$ with runtime **RK4 / Euler** switching, `1x / 10x / 60x` acceleration, `±0.03` health hysteresis, and atomic JSON **Save / Load**.
- **Interactive Care, Environment & Spatial Audio:** 3D raycast care tools with procedural URP burst VFX, damped Overview/Close-Up orbit camera, 24-hour solar/lunar arc, `Sunny / PartlyCloudy / Overcast` weather, URP Forward+ Grow Lamp spotlight, PBR soil wetness darkening/gloss, soft bokeh dust motes, and equal-power day/night 44.1 kHz spatial PCM audio.
- **Built-In Evaluation & Presentation Tools:** Live **Proposed vs. Baseline Split View** (`Camera.rect`), responsive collapsible HUD, isolated 30-scenario scientific benchmarks, live FPS/P95 profiler, and a Full HD (`1920×1080`, `4× MSAA`) **Main Menu + How to Play + Settings + Credits** overlay.

| Species | Position | Visual Silhouette | Optimal Moisture ($M$) | Optimal Light ($L$) | Growth Style & Key Risk |
| :--- | :---: | :--- | :---: | :---: | :--- |
| **Sunburst Herb** | Left | Tall monopodial stem, phyllotactic branches, radiant radial flower crown | `0.35 – 0.75` | `0.35 – 0.95` | Fast balanced growth ($r_g=0.0105$); wilts under drought ($M < 0.18$), recovers via watering & pruning |
| **Desert Succulent** | Center | Compact fleshy 3D wedge rosette + tall yellow central bloom spire | `0.12 – 0.55` | `0.55 – 1.00` | Drought-tolerant ($M_{\text{crit}}=0.06$); **high overwatering root-rot penalty** ($3.0\times$ decay when $M > 0.75$) |
| **Shade Orchid** | Right | Basal strap leaves + arching inflorescence with bilateral lavender blossoms | `0.50 – 0.85` | `0.25 – 0.85` | Moisture-loving; **light scorch damage** ($1.2\times$ decay) if exposed to intense light ($L > 0.85$ for $> 6\,\text{s}$) |

---

## 🕹️ How to Play & Controls

| Input / Control | Action |
| :--- | :--- |
| **Left-Click Plant / Pot / Soil** | Select plant & apply active care tool (clicking the **Grow Lamp** stand toggles lamp power directly) |
| **`1` / `2` / `3` / `4`** | Select **Water** (`+0.26 M`), **Fertilize** (`+0.28 N`), **Prune** (`+0.12 H`, Vegetative+ only — blocked on Seedlings), or toggle **Grow Lamp** (`+0.58 L`) |
| **`Space`** | Apply active care tool to the currently selected plant |
| **Right-Drag** or **`Q` / `E`** | Smoothly orbit camera yaw & pitch around the greenhouse |
| **Mouse Scroll** | Smooth zoom in Overview & Close-Up modes |
| **`Esc`** or HUD **`Menu`** | Open / close Main Menu (pauses all 3 plants cleanly; access Resume, New Garden, Load, How to Play, Settings incl. **Frame Rate Limit** `VSync (Cool) / 60 FPS / Uncapped`, Credits) |
| **HUD Controls** | Whole-greenhouse `1x / 10x / 60x` & `Pause`, `Weather`, `Solver (RK4/Euler)`, `Cam (Overview/CloseUp)`, `Save / Load`, `Proposed / Baseline / Split View`, `Telemetry [-]/Controls [-]`, `Run Scientific 10`, `FPS Scaling` |

---

## 📊 Scientific Model, Benchmarks & 12 Reproducible IEEE Figures

All quantitative results are generated directly from Unity `6000.7.0f1` and verified via Python (`Results/reproduce_all_figures.py`):

| Subsystem / Benchmark | Verified Result | Canonical Artifact |
| :--- | :--- | :--- |
| **Physiology & ODE Engine Self-Test** | **8/8 PASS** (`PlantSimulationSelfTest.RunBatch`), `SSE(Euler vs RK4) = 0.00000` at `h_max = 0.05 s`, duplicate-name JSON save/load PASS | [Unity_Project/Assets/Scripts/Simulation/](Unity_Project/Assets/Scripts/Simulation/) |
| **Procedural FSPM Geometry & Shader** | **54/54 PASS** (3 species × 6 states × 3 LODs), `0.000000` max normal error, `0.96–2.10 ms` warm LOD0 rebuild, 4-pass URP Forward+ `Cull Back` shader | [Results/member2_geometry_metrics.csv](Results/member2_geometry_metrics.csv) |
| **3D Raycast Interaction & VFX** | **6/6** prefabs PASS, **14/14 (100.0%)** raycast & rejection accuracy (`mean = 0.0808 ms`), zero UI bleed-through | [Results/integrated/interaction_accuracy_latency.csv](Results/integrated/interaction_accuracy_latency.csv) |
| **Dynamic Environment & Spatial Audio** | **4/4** prefabs clean (`0` missing scripts, `0` error shaders), 24h solar arc + Grow Lamp Forward+ lighting + PBR soil wetness + 44.1 kHz spatial audio | [Unity_Project/Assets/Scripts/Environment/](Unity_Project/Assets/Scripts/Environment/) |
| **Scientific 30 & Euler vs. RK4** | Legacy **6/6 PASS**, Scientific **30/30 PASS** (`6/6` SHA-256 paired hashes), RK4 reduces SSE by **805×–101,739×** across `12` solver runs | [Results/benchmark_summary.json](Results/benchmark_summary.json) |
| **Standalone Windows x64 DX11 Scaling** | **18/18 PASS** across **147,488** focused frames (`1 / 3 / 9` plants × `LOD_Auto / LOD0_Forced`): **253.76 FPS** (9p Auto-LOD, `P95 = 5.24 ms`, >4× above 60 FPS target) | [Results/integrated/fps_scaling.csv](Results/integrated/fps_scaling.csv) |
| **IEEE Publication Figures** | **12/12 paired 300-DPI PNG + Vector PDF** figures (`fig01`–`fig12`) cleanly reproducible via one command | [Results/plots/FIGURE_INDEX.md](Results/plots/FIGURE_INDEX.md) |

### Reproduce All 12 IEEE Figures Locally
```bash
pip install -r Results/requirements.txt
python Results/reproduce_all_figures.py
```

---

## 🛠️ Build From Source, CI/CD & Repository Structure

### Open in Unity `6000.7.0f1` (Unity 6.7 LTS)
1. Clone: `git clone https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker.git`
2. Open `Unity_Project/` strictly in **Unity `6000.7.0f1`** (`ea2b73bb28cf`, URP `17.7.0`).
3. Open `Assets/Scenes/MainGarden.unity` and press **Play** (or regenerate the scene anytime via **Tools → Virtual Plant Caretaker → Build Complete Garden Scene**).

### Run Local CI & Build Windows x64 Release (CD)
*(Close Unity Editor first so batchmode does not collide with `Temp/UnityLockfile`.)*
```powershell
# Tier-1 Static Guardrails (Checks A–I: artifacts, .meta, Unity 6.7/Forward+/Full HD, C#, MPB, Compliance, Results & Privacy)
python Tools/ci_guardrails.py

# Tier-2 Full Local Unity 6000.7.0f1 CI (Compile, Shaders, Physiology 8/8, Geometry 54/54, Prefabs, Scientific 30/30, 12-Figure Dry-Run)
powershell -ExecutionPolicy Bypass -File Tools\run_unity_ci.ps1

# Local Release CD (Build Windows x64 .exe, run -m5AutoVerify & Full HD startup checks, strip backup folder, zip + SHA256SUMS.txt)
powershell -ExecutionPolicy Bypass -File Tools\build_release.ps1 -Version "v1.0.3"
```

### Repository Tree
```text
VirtualPlantCaretaker/
├── .github/workflows/
│   ├── ci-guardrails.yml             # Tier-1 GitHub Actions CI (Checks A–I + 12-figure dry-run)
│   └── release-cd.yml                # Tag-triggered CD: CI + 12 IEEE figures + Paper.pdf + GitHub Release
├── Tools/
│   ├── ci_guardrails.py              # Tier-1 static repo, API, quality, data & privacy guardrails
│   ├── run_unity_ci.ps1              # Tier-2 local Unity 6000.7.0f1 batchmode CI runner
│   └── build_release.ps1             # Local Windows x64 Release CD builder & verifier
├── Assets/CREDITS.md                 # 100% procedural provenance & asset credits
├── Paper/
│   ├── Paper.pdf                     # 4-page IEEE two-column conference manuscript
│   ├── Paper.tex                     # Matching IEEEtran LaTeX source
│   └── README.md                     # Manuscript overview
├── Results/
│   ├── metrics.csv                   # Canonical 30-scenario (10 × 3 species) benchmark CSV
│   ├── benchmark_summary.json        # Structured Proposed vs. Baseline JSON summary
│   ├── timeseries_trajectories.csv   # Canonical 2-second grid state trajectories
│   ├── member2_geometry_metrics.csv  # 54-config procedural geometry & LOD matrix
│   ├── integrated/                   # Post-merge scaling, RK4, raycast & camera framing data
│   ├── historical_pre_integration/   # Archived pre-integration Editor DX11 baselines
│   ├── plots/                        # 12 paired 300-DPI PNG + Vector PDF IEEE figures + FIGURE_INDEX.md
│   ├── screenshots/                  # 6 Full HD 1920×1080 runtime evaluation screenshots
│   ├── generate_plots.py             # Data-driven 300-DPI IEEE figure generator
│   ├── reproduce_all_figures.py      # One-command reproduction of all 12 IEEE figures
│   └── requirements.txt              # Python plotting dependencies
├── docs/
│   ├── screenshots/                  # 4 Full HD (1920×1080) showcase screenshots embedded in README.md
│   ├── Demo_Video_Script_And_Captions.md  # External Demo.mp4 shot list & narration guide
│   └── Demo_Video_Captions.srt       # External SubRip (.srt) captions for Demo.mp4
└── Unity_Project/                    # Self-contained Unity 6.7 LTS (6000.7.0f1) URP project
    └── Assets/
        ├── Config/                   # DefaultPlantConfig, HerbConfig, SucculentConfig, OrchidConfig
        ├── Prefabs/{Environment,Interaction}/  # Procedural Greenhouse & Care Feedback prefabs
        ├── Scenes/MainGarden.unity   # Integrated 3-species greenhouse scene
        ├── Shaders/FoliageWindURP.shader  # Custom 4-pass URP 17.7 Forward+ foliage shader
        └── Scripts/
            ├── Simulation/           # Physiology & ODE Engine (RK4/Euler, 3 species, FSM, SaveSystem)
            ├── Geometry/             # Procedural FSPM Geometry & URP Shader (ProceduralPlantMesh, Profiles)
            ├── Interaction/          # Interactive Care Mechanics & Camera (Raycast, Orbit, CareFeedbackVFX)
            ├── Environment/          # Dynamic Environment & Spatial Audio (DayNight, SoilWetness, Audio, VFX)
            ├── Evaluation/           # Evaluation & Split-View (Baseline, BenchmarkRunner, RuntimeProfiler)
            ├── UI/                   # Responsive Full HD HUD & Main Menu (GardenHUD, MainMenuOverlay)
            └── Editor/               # Scene Auto-Builder & Release Build Automation
```

---

## 👥 Team Contributions (Department of Computer Engineering — AASTMT)

| Author | GitHub | Technical Subsystem & Core Deliverables |
| :--- | :--- | :--- |
| **Roaa Ahmed Omran** | [`@roaaahmed6677-bot`](https://github.com/roaaahmed6677-bot) | **Physiology & ODE Engine** — Coupled 5-variable RK4/Euler ODE solver, 3 species `PlantConfig` assets, 6-state hysteresis FSM, atomic JSON Save/Load (`8/8` SelfTest PASS) |
| **Ahmed Khalid** | [`@ahmedkamel382`](https://github.com/ahmedkamel382) | **Procedural FSPM Geometry & URP Shader** — `ProceduralPlantMesh`, 3 botanical silhouettes, parallel-transport stems, LOD0–LOD2, 4-pass URP 17.7 Forward+ `FoliageWindURP.shader` (`54/54` PASS) |
| **Omar Abdel Nasser** | [`@amorycr`](https://github.com/AmoryCR) | **Interactive Care Mechanics & Camera** — New Input System 3D raycasting, stage/cooldown & UI guards, procedural burst VFX, diegetic rings, damped Overview/Close-Up orbit camera (`14/14` accuracy) |
| **Hazem Taha** | [`@hazemt05`](https://github.com/hazemt05) | **Dynamic Environment & Spatial Audio** — 24h solar/lunar URP lighting, weather attenuation, Forward+ Grow Lamp, MPB-safe PBR `SoilWetnessController`, soft bokeh dust motes, 44.1 kHz spatial PCM audio (`4/4` prefabs) |
| **Bassel Adel** | [`@Basselad`](https://github.com/Basselad) | **Evaluation, Split-View & UI** — Controlled `BaselinePlantModel`, synchronized Split-Viewport controller, responsive Full HD HUD & Main Menu, 30-scenario benchmark, DX11 scaling profiler & 12 reproducible IEEE plots |

- **Deliverables:** [IEEE Paper (`Paper/Paper.pdf`)](Paper/Paper.pdf) · [Latest Release & Gameplay Video (`v1.0.3`)](https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/releases/latest)
- **Asset Provenance & Credits:** See [Assets/CREDITS.md](Assets/CREDITS.md) (100% procedural botanical geometry, shaders, VFX, PBR textures, and synthesized audio).
- **Demo Script & External `.srt` Subtitles:** See [docs/Demo_Video_Script_And_Captions.md](docs/Demo_Video_Script_And_Captions.md) and [docs/Demo_Video_Captions.srt](docs/Demo_Video_Captions.srt).
- **Academic Scope Disclaimer:** *Virtual Plant Caretaker* is developed strictly as an interactive multimedia graphics, virtual reality, and simulation engineering project for the Department of Computer Engineering at AASTMT (ECE5702). Zero clinical, medical, or therapeutic stress-reduction claims are made.
