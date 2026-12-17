# Member 1 Technical Implementation Report — Roaa Ahmed (GitHub: roaaahmed6677-bot | ID: [Student ID])

- **Subsystem:** Plant Physiology Engine, Coupled ODE/RK4 Solver & Multi-Species FSM
- **Git Branch:** `feat/m1-simulation`
- **Owned Paths:** `Unity_Project/Assets/Scripts/Simulation/`, `Unity_Project/Assets/Config/`

---

## 1. Overview & Scope
- Summarize the biological and environmental simulation responsibilities completed for **Topic 02: Virtual Plant Caretaker**.
- List the 3 species presets (`HerbConfig`, `SucculentConfig`, `OrchidConfig`), ODE/RK4 solver options, hysteresis FSM states, and JSON save/load support.

## 2. Implemented Files & Equations/Logic
- **Files Created / Modified:**
  - `Unity_Project/Assets/Scripts/Simulation/PlantConfig.cs`
  - `Unity_Project/Assets/Scripts/Simulation/PlantSimulation.cs`
  - `Unity_Project/Assets/Scripts/Simulation/PlantStateMachine.cs` *(planned / added)*
  - `Unity_Project/Assets/Scripts/Simulation/PlantSaveSystem.cs` *(planned / added)*
- **Mathematical Model & Course Theory Links (Lectures 1, 7):**
  - Soil moisture evapotranspiration $dM/dt$, light exposure $L(t)$, nutrient uptake & overwatering leaching $dN/dt$, stress-driven health $dH/dt$, Liebig-limited logistic growth $dG/dt$.
  - Sub-stepped Euler vs. RK4 numerical integration stability at `1x`, `10x`, and `60x`.

## 3. Integration Contract for Other Members
- **Public Properties & Events Exposed:**
  - `Moisture`, `LightExposure`, `Nutrients`, `Health`, `Growth`, `NormalizedGrowth`, `CurrentState`, `TransitionLog`
  - Events: `OnStateChanged`, `OnSimulationTicked`
  - Care API: `ApplyWater()`, `ApplyFertilizer()`, `ApplyPrune()`, `SetExternalLight(float)`
  - Dynamics Injection: `IPlantDynamicsModel` / `RegisterBaselineModel(...)` / `SetBaselineMode(bool)`
- **Inputs Required from Teammates:**
  - M3 calls care methods on valid raycast interactions.
  - M4 supplies continuous $L_{\text{target}}(t)$ from `DayNightCycle` + Grow Lamp.
  - M5 injects `BaselinePlantModel` and queries `TransitionLog` in `BenchmarkRunner`.

## 4. Verification & Test Output
- Unity `6000.7.0f1` compilation status (`0 errors, 0 warnings`).
- Deterministic FSM transition verification logs (Seedling → Vegetative → Budding → Blooming; Drought/Overwatering/Low-Light → Wilting → Dormant).
- Numerical drift comparison (`1x` vs `60x`, Euler vs RK4 SSE).

## 5. Known Limitations
- Document honest simplifying assumptions (e.g., homogeneous soil moisture profile, no root-zone temperature or pest dynamics) for the IEEE paper and live defense.
