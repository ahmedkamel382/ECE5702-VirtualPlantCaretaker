# ECE5702 — Virtual Plant Caretaker (Topic 02)

> **New Teammate? Start Here → [docs/TEAMMATE_AGENT_SETUP.md](./docs/TEAMMATE_AGENT_SETUP.md)** (Universal copy-paste AI agent setup prompt for Claude Code, Codex CLI, Antigravity, Cursor, Windsurf, and Copilot Agent).  
> **Project Plan & Milestones → [docs/PROJECT_EXECUTION_PLAN.md](./docs/PROJECT_EXECUTION_PLAN.md)**

An interactive 3D Functional–Structural Plant Model (FSPM) and virtual plant caretaker built in **Unity 6.7 LTS (`6000.7.0f1`)** with the Universal Render Pipeline (URP `17.7.0`) and C# for **AASTMT ECE5702 — Multimedia & Virtual Reality**.

- **Public GitHub Repository:** https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker
- **Clone URL (HTTPS):** `https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker.git`
- **Default Branch:** `main`
- **Required Unity Version:** `6000.7.0f1` (Unity 6.7 LTS, changeset `ea2b73bb28cf`)

---

## Team & Collaborators (5-Student Team)

| GitHub Handle | Access | Status | Notes |
| --- | --- | --- | --- |
| [`@ahmedkamel382`](https://github.com/ahmedkamel382) | Admin / Owner | Active | Repository lead & initial scaffold |
| [`@amorycr`](https://github.com/AmoryCR) | Push (`write`) | Invited | Collaborator invitation sent |
| [`@Basselad`](https://github.com/Basselad) | Push (`write`) | Invited | Collaborator invitation sent |
| *Teammate 4 (TBD)* | Push (`write`) | Pending | Will be added soon to complete the 5-student team |
| *Teammate 5 (TBD)* | Push (`write`) | Pending | Will be added soon to complete the 5-student team |

> **Note:** `amorycr` and `Basselad` are currently invited with `push` access, and **two additional teammates will be added soon** to complete the 5-student team.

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
    │   │   ├── Simulation/           # PlantConfig, PlantSimulation (ODE + 6-state FSM)
    │   │   ├── Geometry/             # ProceduralPlantMesh (dynamic 3D stem/leaves/bloom)
    │   │   ├── Environment/          # DayNightCycle, GardenInteractionController, GardenAudioManager
    │   │   ├── Evaluation/           # BaselinePlantModel, BenchmarkRunner (CSV/JSON export)
    │   │   ├── UI/                   # GardenHUD (live telemetry, tools & benchmark button)
    │   │   └── Editor/               # GardenSceneBuilder (one-click scene builder)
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

| Member | Branch | Primary Paths | Core Responsibilities |
| --- | --- | --- | --- |
| **Member 1** | `feat/m1-simulation` | `Unity_Project/Assets/Scripts/Simulation/` | Coupled ODE/RK4 physiology solver, 3 species `ScriptableObject` configs, hysteresis FSM |
| **Member 2** | `feat/m2-geometry` | `Unity_Project/Assets/Scripts/Geometry/` | 100% procedural 3D plant mesh, phyllotaxis, turgor droop, chlorophyll tint, URP wind shader |
| **Member 3** | `feat/m3-environment` | `Unity_Project/Assets/Scripts/Environment/GardenInteractionController.cs` | New Input System 3D raycast care tools, particle VFX, orbit camera, interaction telemetry |
| **Member 4** | `feat/m4-evaluation` | `Unity_Project/Assets/Scripts/Environment/` | Day/Night URP lighting, Grow Lamp, soil wetness shader, 3D spatial/synthesized audio |
| **Member 5** | `feat/m5-ui-integration` | `Unity_Project/Assets/Scripts/Evaluation/`, `UI/`, `Editor/` | `BaselinePlantModel`, split-viewport comparison, `BenchmarkRunner`, `GardenHUD`, `GardenSceneBuilder` |
