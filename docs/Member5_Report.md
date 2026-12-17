# Member 5 Technical Implementation Report — Bassel Adel (GitHub: Basselad | ID: [Student ID])

- **Subsystem:** Controlled Baselines, Split-Viewport Mode, Automated Benchmarks, Runtime HUD & Scene Auto-Builder
- **Git Branch:** `feat/m5-eval-ui`
- **Owned Paths:** `Unity_Project/Assets/Scripts/Evaluation/`, `Unity_Project/Assets/Scripts/UI/`, `Unity_Project/Assets/Scripts/Editor/`, `Results/generate_plots.py`

---

## 1. Overview & Scope
- Pure Unity C# engineering scope (all 5 team members develop directly in Unity 6.7 LTS + C#; final paper/video/slides are assembled collectively from `docs/Member1_Report.md`–`Member5_Report.md`).
- Summarize the toggleable Fixed/Unregulated Baseline model, automated multi-scenario benchmark harness (`metrics.csv`, `timeseries_trajectories.csv`, `fps_scaling.csv`, `benchmark_summary.json`), runtime profiler, split-viewport comparison mode, runtime HUD, and one-click `GardenSceneBuilder` tool.

## 2. Implemented Files & Equations/Logic
- **Files Created / Modified:**
  - `Unity_Project/Assets/Scripts/Evaluation/BaselinePlantModel.cs`
  - `Unity_Project/Assets/Scripts/Evaluation/BenchmarkRunner.cs`
  - `Unity_Project/Assets/Scripts/Evaluation/RuntimeProfiler.cs` *(planned / added)*
  - `Unity_Project/Assets/Scripts/Evaluation/SplitViewportController.cs` *(planned / added)*
  - `Unity_Project/Assets/Scripts/UI/GardenHUD.cs`
  - `Unity_Project/Assets/Scripts/Editor/GardenSceneBuilder.cs`
  - `Results/generate_plots.py` *(planned / added)*
- **Evaluation & UI Logic & Course Theory Links (Lectures 1, 6, 7):**
  - Controlled Proposed vs. Baseline ablation (highlighting root-rot/overwatering toxicity and evapotranspiration coupling).
  - Multi-viewport camera comparison (`Camera.rect`) and automated state-transition / FPS / frame-time / interaction-success verification.

## 3. Integration Contract for Other Members
- **Public APIs & Scene Wiring:**
  - `BaselinePlantModel` implements `IPlantDynamicsModel` from Member 1.
  - `GardenHUD` exposes `IsPointerOverHUD(Vector2)` to Member 3 and consumes read-only telemetry from M1–M4.
  - `GardenSceneBuilder` (`Tools > Virtual Plant Caretaker > Build Complete Garden Scene`) wires all 5 subsystems deterministically into `Assets/Scenes/MainGarden.unity` so teammates never fight `.unity` merge conflicts.

## 4. Verification & Test Output
- Unity `6000.7.0f1` compilation status (`0 errors, 0 warnings`).
- Automated benchmark results (`6/6` initial scenarios verified PASS in `Results/metrics.csv` and `Results/benchmark_summary.json`).
- Live Play-Mode FPS, frame time (ms), and HUD responsiveness verification.

## 5. Known Limitations
- Document honest evaluation & UI limitations (e.g., offline batchmode FPS reflects simulation step time rather than full GPU render frame time; IMGUI HUD vs. full responsive UI Toolkit scaling on ultra-wide displays).
