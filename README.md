# Virtual Plant Caretaker (Topic 02)

An interactive 3D virtual plant simulation and procedural botany prototype built in **Unity 6.7 LTS (`6000.7.0f1`)** with the Universal Render Pipeline (URP). The project combines continuous coupled environmental-biological modeling, real-time procedural 3D mesh generation, interactive plant care with day/night lighting and procedural spatial audio, and an automated benchmark harness comparing the Proposed model against an unregulated Baseline model.

## Repository Structure

```text
VirtualPlantCaretaker/
├── .gitignore                # Unity 6.7 LTS team-safe Git ignore rules
├── README.md                 # Project overview & quickstart
├── Assets/
│   └── CREDITS.md            # Asset provenance & procedural credits
├── Results/                  # Automated benchmark outputs (metrics.csv, benchmark_summary.json)
├── Paper/                    # Course report, figures, and LaTeX/DOCX sources
└── Unity_Project/            # Unity 6.7 LTS (6000.7.0f1) URP project
    ├── Assets/
    │   ├── Scenes/           # MainGarden.unity (auto-built via Editor tool)
    │   └── Scripts/
    │       ├── Simulation/   # Member 1: PlantConfig, PlantSimulation (ODE + FSM)
    │       ├── Geometry/     # Member 2: ProceduralPlantMesh (dynamic 3D stem/branches/leaves/bloom)
    │       ├── Environment/  # Member 3: GardenInteractionController, DayNightCycle, GardenAudioManager
    │       ├── Evaluation/   # Member 4: BaselinePlantModel, BenchmarkRunner (CSV/JSON export)
    │       ├── UI/           # Member 5: GardenHUD (runtime HUD & controls)
    │       └── Editor/       # Member 5: GardenSceneBuilder (one-click scene builder)
    ├── Packages/
    └── ProjectSettings/
```

## Quick Start (Unity 6.7 LTS)

1. Open `Unity_Project` in **Unity 6000.7.0f1**.
2. Open `Assets/Scenes/MainGarden.unity` (or regenerate it at any time via **Tools → Virtual Plant Caretaker → Build Complete Garden Scene**).
3. Press **Play** in the Unity Editor:
   - Select a care tool in the HUD (**Water**, **Fertilize**, **Prune**, or **Grow Lamp**) and click the plant/pot (or press keys `1`–`4`, `Space` to apply care directly).
   - Switch simulation speed between **1x**, **10x**, and **60x**.
   - Toggle between **Proposed Model** and **Baseline Model** to compare dynamic biological coupling against static response.
   - Click **Run Automated Benchmark** to run all 5 evaluation scenarios (Optimal Care, Drought/Neglect, Overwatering, Low-Light, and Baseline Comparison) and export `Results/metrics.csv` and `Results/benchmark_summary.json`.

## Team Module Ownership

| Member | Folder | Responsibilities |
| --- | --- | --- |
| Member 1 | `Assets/Scripts/Simulation/` | `PlantConfig` ScriptableObject, differential/Euler plant equations, deterministic 6-state FSM |
| Member 2 | `Assets/Scripts/Geometry/` | Real-time procedural 3D stem, branch, leaf, and bloom mesh driven by $G(t), M(t), H(t)$ |
| Member 3 | `Assets/Scripts/Environment/` | Raycast care interactions & particle bursts, Day/Night directional sun & grow lamp, procedural audio |
| Member 4 | `Assets/Scripts/Evaluation/` | Toggleable `BaselinePlantModel` and multi-scenario `BenchmarkRunner` exporting CSV/JSON metrics |
| Member 5 | `Assets/Scripts/UI/` & `Assets/Scripts/Editor/` | Interactive runtime `GardenHUD` and one-click `GardenSceneBuilder` |
