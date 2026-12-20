# ECE5702 — Virtual Plant Caretaker (Topic 02)

> **New Teammate? Start Here → [docs/TEAMMATE_AGENT_SETUP.md](./docs/TEAMMATE_AGENT_SETUP.md)** (Universal copy-paste AI agent setup prompt for Claude Code, Codex CLI, Antigravity, Cursor, Windsurf, and Copilot Agent).  
> **Project Plan & Milestones → [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md)**

An interactive 3D Functional–Structural Plant Model (FSPM) and virtual plant caretaker built in **Unity 6.7 LTS (`6000.7.0f1`)** with the Universal Render Pipeline (URP `17.7.0`) and C# for **AASTMT ECE5702 — Multimedia & Virtual Reality**. All simulation, procedural geometry, rendering, interaction, and evaluation work is scoped strictly to interactive graphics and engineering verification (no clinical or therapeutic claims). All five Unity subsystems are integrated on `main`, with final course deliverables (`Paper.pdf`, `Demo.mp4`, and `Presentation.pptx`) currently in progress.

- **Public GitHub Repository:** https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker
- **Clone URL (HTTPS):** `https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker.git`
- **Default Branch:** `main`
- **Required Unity Version:** `6000.7.0f1` (Unity 6.7 LTS, changeset `ea2b73bb28cf`)

---

## Team & Collaborators (5-Student Pure-Unity Team)

| Role | Full Name | Student ID | GitHub Handle | Access | Integration Status *(Unity `6000.7.0f1` Verified)* | Feature Branch |
| :---: | :--- | :---: | :--- | :--- | :--- | :--- |
| **Member 1** | **Roaa Ahmed Omran** | `221005006` | [`@roaaahmed6677-bot`](https://github.com/roaaahmed6677-bot) | Push (`write`) | **Merged & Verified on `main`** ✅ (PR #2) | `feat/m1-simulation` |
| **Member 2** | **Ahmed Khalid** | `231005397` | [`@ahmedkamel382`](https://github.com/ahmedkamel382) | Admin / Owner | **Merged & Verified on `main`** ✅ (PR #5) | `feat/m2-geometry` |
| **Member 3** | **Omar Abdel Nasser** | `221006892` | [`@amorycr`](https://github.com/AmoryCR) | Push (`write`) | **Merged & Verified on `main`** ✅ (PR #3) | `feat/m3-interaction` |
| **Member 4** | **Hazem Taha** | `221006723` | [`@hazemt05`](https://github.com/hazemt05) | Push (`write`) | **Merged & Verified on `main`** ✅ (`--no-ff`) | `feat/m4-environment` |
| **Member 5** | **Bassel Adel** | `221004095` | [`@Basselad`](https://github.com/Basselad) | Push (`write`) | **Merged & Verified on `main`** ✅ (PR #4) | `feat/m5-eval-ui` |

---

## 2-Tier CI & Verified Integration Summary (`main` @ `4a31b52`)

- **Tier-1 GitHub Actions `CI Guardrails`** (`.github/workflows/ci-guardrails.yml` via `Tools/ci_guardrails.py`): **PASS** (`0` errors, `0` warnings across all 7 static checks on every PR and push to `main`).
- **Tier-2 Local Unity `6000.7.0f1` CI** (`powershell -ExecutionPolicy Bypass -File Tools\run_unity_ci.ps1`): **PASS** (`0` C# errors, `0` warnings, `0` shader errors):
  - **Member 1 (Simulation):** `PlantSimulationSelfTest.RunBatch` **8/8 PASS** (Euler & RK4 solvers, 3 species, hysteresis FSM, phototropism, JSON save/load).
  - **Member 2 (Procedural Geometry & Shader):** `GeometryVerificationUtility` **54/54** geometry matrix PASS + custom 4-pass URP `17.7.0` Forward+ (`_CLUSTER_LIGHT_LOOP`, `Cull Back`) foliage shader PASS.
  - **Member 3 (Interaction):** `InteractionPrefabBuilder.ValidatePrefabs` **6/6** prefabs/rig PASS + `14/14` raycast accuracy verified.
  - **Member 4 (Environment):** **4/4** environment prefabs clean (`0` missing scripts, `0` bad shaders), Day/Night URP lighting, `SoilWetnessController`, and 3D spatial audio.
  - **Member 5 (Evaluation, UI & Plots):** Legacy **6/6 PASS**, Scientific **30/30 PASS**, Euler vs. RK4 study (**12** rows), standalone Windows x64 IL2CPP DX11 **18/18** scaling PASS across **147,488** focused frames, and **12/12** reproducible paired PNG+PDF IEEE figures.

See [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md) Section 2A for locked integration contracts.

---

## Organized Repository Structure

```text
VirtualPlantCaretaker/
├── .github/
│   └── workflows/
│       └── ci-guardrails.yml         # Tier-1 GitHub Actions CI Guardrails workflow
├── .gitignore                        # Unity 6.7 LTS team-safe Git ignore rules
├── README.md                         # Project overview, team roster, CI & quickstart
├── Tools/
│   ├── ci_guardrails.py              # Tier-1 static repo, API & compliance guardrails
│   └── run_unity_ci.ps1              # Tier-2 local Unity 6000.7.0f1 batchmode CI runner
├── Assets/
│   └── CREDITS.md                    # Section 08 external-asset credits & provenance
├── Paper/
│   └── README.md                     # IEEE course paper sources, figures & draft workspace
├── Results/
│   ├── README.md                     # Evaluation datasets & reproduction guide
│   ├── metrics.csv                   # Canonical 30-scenario (10 × 3 species) benchmark CSV
│   ├── benchmark_summary.json        # Structured Proposed vs. Baseline JSON summary
│   ├── timeseries_trajectories.csv   # Canonical state trajectories for plotting
│   ├── member2_geometry_metrics.csv  # 54-config procedural geometry & LOD matrix
│   ├── integrated/                   # Post-merge M1–M5 scaling, RK4, raycast & framing data
│   ├── historical_pre_integration/   # Archived pre-integration Phase 10.1–10.2 baselines
│   ├── plots/                        # 12 paired PNG+PDF IEEE figures + FIGURE_INDEX.md
│   ├── generate_plots.py             # Data-driven 300-DPI IEEE figure generator
│   ├── reproduce_all_figures.py      # One-command reproduction of all 12 IEEE figures
│   └── requirements.txt              # Python dependencies for figure reproduction
├── docs/
│   ├── TEAMMATE_AGENT_SETUP.md       # Universal teammate AI-agent onboarding prompt
│   ├── PROJECT_EXECUTION_PLAN.md     # 5-member technical plan & integration contracts
│   ├── Member1_Report.md             # Completed Member 1 technical implementation report
│   ├── Member2_Report.md             # Completed Member 2 technical implementation report
│   ├── Member3_Report.md             # Completed Member 3 technical implementation report
│   ├── Member4_Report.md             # Completed Member 4 technical implementation report
│   └── Member5_Report.md             # Completed Member 5 technical implementation report
└── Unity_Project/                    # Self-contained Unity 6.7 LTS (6000.7.0f1) URP project
    ├── Assets/
    │   ├── Config/                   # DefaultPlantConfig, HerbConfig, SucculentConfig, OrchidConfig
    │   ├── Materials/                # Shared URP Lit materials for scene props
    │   ├── Prefabs/
    │   │   ├── Environment/          # Member 4: Bench, TerracottaPot, GrowLampRig, EnvironmentRig
    │   │   └── Interaction/          # Member 3: Water/Fertilizer/Prune VFX, Ring & FeedbackRig
    │   ├── Scenes/                   # MainGarden.unity (3-species integrated greenhouse scene)
    │   ├── Shaders/
    │   │   ├── FoliageWindURP.shader # Member 2: Custom 4-pass URP 17.7 Forward+ foliage shader
    │   │   └── Materials/            # FoliageStemURP, FoliageLeafURP, FoliagePetalURP
    │   ├── Scripts/
    │   │   ├── Simulation/           # Member 1: PlantConfig, PlantSimulation, FSM, SaveSystem
    │   │   ├── Geometry/             # Member 2: ProceduralPlantMesh, PlantVisualController, Profiles
    │   │   ├── Interaction/          # Member 3: GardenInteractionController, CameraOrbit, CareFeedbackVFX
    │   │   ├── Environment/          # Member 4: DayNightCycle, SoilWetness, AudioManager, AtmosphereVFX
    │   │   ├── Evaluation/           # Member 5: Baseline, BenchmarkRunner, RuntimeProfiler, SplitView, Bridges
    │   │   ├── UI/                   # Member 5: GardenHUD (responsive uGUI telemetry & controls)
    │   │   └── Editor/               # Member 5: GardenSceneBuilder (deterministic scene auto-builder)
    │   └── Settings/                 # URP 17.7 Forward+ renderer & pipeline assets
    ├── Packages/                     # manifest.json & packages-lock.json
    └── ProjectSettings/              # Force Text + Visible Meta Files + New Input System
```

---

## Quick Start & Reproducibility (Unity 6.7 LTS `6000.7.0f1`)

### Run the Integrated 3-Species Greenhouse Scene
1. Clone the repository and open `Unity_Project/` in **Unity `6000.7.0f1`** (do not open in any other Unity version).
2. Open `Assets/Scenes/MainGarden.unity` (or regenerate it anytime via **Tools → Virtual Plant Caretaker → Build Complete Garden Scene**).
3. Press **Play** to interact with all three botanical species (**Sunburst Herb**, **Desert Succulent**, **Shade Orchid**):
   - **Care Tools & Camera:** Click a plant, pot, soil, or lamp, or press `1` (Water), `2` (Fertilize), `3` (Prune), `4` (Grow Lamp), and `Space` (Apply Active Tool). Right-drag or hold `Q`/`E` to orbit; scroll to zoom; toggle **Overview** / **Close-Up** framing from the HUD.
   - **Simulation & Environment Controls:** Switch time scale (`1x`, `10x`, `60x`), cycle **Weather** (`Sunny`, `PartlyCloudy`, `Overcast`), switch numerical solver (**Euler** / **RK4**), **Save** / **Load** garden state, and toggle **Split View** (live **Proposed** vs. **Baseline** side-by-side comparison).
   - **Automated Benchmarks:** Run Legacy 6 or Scientific 30 suites from the HUD or **Tools → Virtual Plant Caretaker**.

### Run Local Unity `6000.7.0f1` CI Suite
*(Close the Unity Editor first so batchmode does not collide with `UnityLockfile`.)*
```powershell
powershell -ExecutionPolicy Bypass -File Tools\run_unity_ci.ps1
```

### Regenerate All 12 Paired PNG + PDF IEEE Figures
```bash
pip install -r Results/requirements.txt
python Results/reproduce_all_figures.py
```

---

## Team Module Ownership & Feature Branches

> **Pure-Unity 5-Member Workflow:** All 5 members code directly in **Unity 6.7 LTS + C#** on isolated folders and personal branches (see [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md)). Every member maintains `docs/MemberX_Report.md`, and final course deliverables (`Paper.pdf`, `Demo.mp4`, `Presentation.pptx`) are assembled collectively from the verified repository outputs.

| Member | Name (`GitHub`) | Branch | Owned Paths | Core Responsibilities |
| --- | --- | --- | --- | --- |
| **Member 1** | Roaa Ahmed Omran (`@roaaahmed6677-bot`) | `feat/m1-simulation` | `Unity_Project/Assets/Scripts/Simulation/`, `Unity_Project/Assets/Config/` | Coupled ODE/RK4 physiology solver, 3 species `ScriptableObject` configs, hysteresis FSM, save/load |
| **Member 2** | Ahmed Khalid (`@ahmedkamel382`) | `feat/m2-geometry` | `Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/` | 100% procedural 3D plant mesh, phyllotaxis, turgor droop, chlorophyll tint, URP Forward+ wind shader & LOD |
| **Member 3** | Omar Abdel Nasser (`@amorycr`) | `feat/m3-interaction` | `Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/` | New Input System 3D raycast care tools, particle feedback VFX, damped orbit/focus camera, interaction telemetry |
| **Member 4** | Hazem Taha (`@hazemt05`) | `feat/m4-environment` | `Unity_Project/Assets/Scripts/Environment/`, `Unity_Project/Assets/Prefabs/Environment/` | Day/Night URP lighting, Grow Lamp, soil wetness shader, 3D spatial/synthesized audio, procedural greenhouse prefabs |
| **Member 5** | Bassel Adel (`@Basselad`) | `feat/m5-eval-ui` | `Unity_Project/Assets/Scripts/Evaluation/`, `Unity_Project/Assets/Scripts/UI/`, `Unity_Project/Assets/Scripts/Editor/`, `Results/` | `BaselinePlantModel`, split-viewport comparison, `BenchmarkRunner`, `RuntimeProfiler`, `GardenHUD`, `GardenSceneBuilder`, 12 IEEE plots |
