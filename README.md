# ECE5702 — Virtual Plant Caretaker (Topic 02)

> **New Teammate? Start Here → [docs/TEAMMATE_AGENT_SETUP.md](./docs/TEAMMATE_AGENT_SETUP.md)** (Universal copy-paste AI agent setup prompt for Claude Code, Codex CLI, Antigravity, Cursor, Windsurf, and Copilot Agent).  
> **Project Plan & Milestones → [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md)**

An interactive 3D Functional–Structural Plant Model (FSPM) and virtual plant caretaker built in **Unity 6.7 LTS (`6000.7.0f1`)** with the Universal Render Pipeline (URP `17.7.0`) and C# for **AASTMT ECE5702 — Multimedia & Virtual Reality**.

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
| **Member 5** | **Bassel Adel** | `221004095` | [`@Basselad`](https://github.com/Basselad) | Push (`write`) | Draft PR #4 Audited & Phase 13.1 Verified *(Awaiting `patch_B` Push)* | `feat/m5-eval-ui` |

> **2-Tier CI Active on `main`:** Every PR and push to `main` runs GitHub Actions **`CI Guardrails`** (`.github/workflows/ci-guardrails.yml` via `Tools/ci_guardrails.py`), and the full local Unity `6000.7.0f1` batchmode suite runs via `powershell -ExecutionPolicy Bypass -File Tools\run_unity_ci.ps1` (`0` errors, `0` warnings, M1 `8/8` via `RunBatch`, M2 `54/54` + `6/6` Benchmark, M3 `5/5` prefabs, M4 `4/4` prefabs). See [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md) Section 2A for locked integration contracts.

---

## Organized Repository Structure

```text
VirtualPlantCaretaker/
├── .gitignore                        # Unity 6.7 LTS team-safe Git ignore rules
├── README.md                         # Project overview, team roster & quickstart
├── Assets/
│   └── CREDITS.md                    # Section 08 external-asset credits & provenance only
├── Paper/
│   └── README.md                     # IEEE course paper sources, figures & final PDF
├── Results/
│   ├── README.md                     # Evaluation outputs overview
│   ├── metrics.csv                   # Automated 6-scenario benchmark metrics
│   └── benchmark_summary.json        # Structured Proposed vs. Baseline JSON summary
├── docs/
│   ├── TEAMMATE_AGENT_SETUP.md       # Universal teammate AI-agent onboarding prompt
│   ├── PROJECT_EXECUTION_PLAN.md     # 5-member technical plan & 9-day schedule
│   ├── Member1_Report.md             # Member 1 engineering report template
│   ├── Member2_Report.md             # Member 2 engineering report template
│   ├── Member3_Report.md             # Member 3 engineering report template
│   ├── Member4_Report.md             # Member 4 engineering report template
│   └── Member5_Report.md             # Member 5 engineering report template
└── Unity_Project/                    # Self-contained Unity 6.7 LTS (6000.7.0f1) URP project
    ├── Assets/
    │   ├── Config/                   # DefaultPlantConfig.asset (ScriptableObject)
    │   ├── Materials/                # URP Lit materials for plant, pot, soil & lamp
    │   ├── Scenes/                   # MainGarden.unity (auto-built via Editor tool)
    │   ├── Scripts/
    │   │   ├── Simulation/           # Member 1: PlantConfig, PlantSimulation (ODE + 6-state FSM)
    │   │   ├── Geometry/             # Member 2: ProceduralPlantMesh (dynamic 3D stem/leaves/bloom)
    │   │   ├── Interaction/          # Member 3: GardenInteractionController (raycast care, VFX, orbit)
    │   │   ├── Environment/          # Member 4: DayNightCycle, GardenAudioManager (lighting & audio)
    │   │   ├── Evaluation/           # Member 5: BaselinePlantModel, BenchmarkRunner (CSV/JSON export)
    │   │   ├── UI/                   # Member 5: GardenHUD (live telemetry, tools & benchmark button)
    │   │   └── Editor/               # Member 5: GardenSceneBuilder (one-click scene builder)
    │   └── Settings/                 # URP 17.7 renderer & pipeline assets
    ├── Packages/                     # manifest.json & packages-lock.json
    └── ProjectSettings/              # Force Text + Visible Meta Files + Input System
```

---

## Quick Start (Unity 6.7 LTS `6000.7.0f1`)

1. Clone the repository and open `Unity_Project/` in **Unity `6000.7.0f1`** (do not open in any other Unity version).
2. Open `Assets/Scenes/MainGarden.unity` (or regenerate it anytime via **Tools → Virtual Plant Caretaker → Build Complete Garden Scene**).
3. Press **Play**:
   - **Care Tools:** Click the plant/pot/lamp or use keys `1` (Water), `2` (Fertilize), `3` (Prune), `4` (Grow Lamp), `Space` (Apply Active Tool). Right-drag or hold `Q`/`E` to orbit; scroll to zoom.
   - **Time Scale & Model Toggle:** Switch between `1x`, `10x`, and `60x`, and toggle live between **Proposed Model** and **Baseline Model**.
   - **Automated Benchmark:** Click **Run Automated Benchmark (CSV + JSON)** in the HUD (or **Tools → Virtual Plant Caretaker → Run Automated Benchmark (Export Results)**) to run all scenarios and update `Results/metrics.csv` and `Results/benchmark_summary.json`.

---

## Team Module Ownership & Feature Branches

> **Pure-Unity 5-Member Workflow:** All 5 members code directly in **Unity 6.7 LTS + C#** on isolated folders and personal branches (see [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md)). No member is assigned solely to the paper or video—every member maintains `docs/MemberX_Report.md`, and final deliverables are assembled collectively.

| Member | Name (`GitHub`) | Branch | Owned Paths | Core Responsibilities |
| --- | --- | --- | --- | --- |
| **Member 1** | Roaa Ahmed (`@roaaahmed6677-bot`) | `feat/m1-simulation` | `Unity_Project/Assets/Scripts/Simulation/`, `Unity_Project/Assets/Config/` | Coupled ODE/RK4 physiology solver, 3 species `ScriptableObject` configs, hysteresis FSM, save/load |
| **Member 2** | Ahmed Khalid (`@ahmedkamel382`) | `feat/m2-geometry` | `Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/` | 100% procedural 3D plant mesh, phyllotaxis, turgor droop, chlorophyll tint, URP foliage wind shader & LOD |
| **Member 3** | Omar Abdel Nasser (`@amorycr`) | `feat/m3-interaction` | `Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/` | New Input System 3D raycast care tools, particle feedback VFX, damped orbit/focus camera, interaction telemetry |
| **Member 4** | Hazem Taha (`@hazemt05`) | `feat/m4-environment` | `Unity_Project/Assets/Scripts/Environment/`, `Unity_Project/Assets/Prefabs/Environment/` | Day/Night URP lighting, Grow Lamp, soil wetness shader, 3D spatial/synthesized audio, CC0 greenhouse dressing |
| **Member 5** | Bassel Adel (`@Basselad`) | `feat/m5-eval-ui` | `Unity_Project/Assets/Scripts/Evaluation/`, `Unity_Project/Assets/Scripts/UI/`, `Unity_Project/Assets/Scripts/Editor/`, `Results/generate_plots.py` | `BaselinePlantModel`, split-viewport comparison, `BenchmarkRunner`, `RuntimeProfiler`, `GardenHUD`, `GardenSceneBuilder`, IEEE plots |
