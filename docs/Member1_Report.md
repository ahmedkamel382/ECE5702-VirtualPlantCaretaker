# Member 1 Technical Implementation Report — Roaa Ahmed Omran (221005006)

- **GitHub:** [`@roaaahmed6677-bot`](https://github.com/roaaahmed6677-bot)
- **Branch:** `feat/m1-simulation` (Pull Request #2)
- **Role:** Plant Physiology Engine, ODE/RK4 Solver & Multi-Species FSM
- **Engine:** Unity 6.7 LTS (`6000.7.0f1`), URP 17.7.0, C#

---

## 1. Module Overview & Owned Files

All files are under `Unity_Project/Assets/`.

| File | Type | Purpose |
| :--- | :--- | :--- |
| `Scripts/Simulation/PlantConfig.cs` | `ScriptableObject` | All biological parameters, optimal bands, FSM thresholds, care impulses, scorch rules, integration sub-step. Also contains `EvaluateBandSuitability(...)`. |
| `Scripts/Simulation/PlantSimulation.cs` | `MonoBehaviour` | Coupled ODE system for M, L, N, H, G; Euler and RK4 solvers; sub-stepping; care API; light API; events. Also defines the shared types `PlantState`, `IntegrationMethod`, `CareType`, `PlantStateSnapshot`, `StateTransitionRecord`, `CareActionRecord` and the interface `IPlantDynamicsModel`. |
| `Scripts/Simulation/PlantStateMachine.cs` | plain C# class | 6-state lifecycle FSM with hysteresis and an append-only transition log. |
| `Scripts/Simulation/PlantSaveSystem.cs` | static class | JSON save/load for all plants and the global simulated clock. Also defines `PlantSaveEntry` and `PlantSaveData`. |
| `Scripts/Simulation/Editor/SpeciesConfigCreator.cs` | Editor tool | Menu `Tools > Virtual Plant Caretaker > M1 > Create Species Configs`; generates the 3 species assets. |
| `Scripts/Simulation/Editor/PlantSimulationSelfTest.cs` | Editor tool | Menu `Tools > Virtual Plant Caretaker > M1 > Run Self Test`; 8 automated checks. |
| `Config/HerbConfig.asset` | `PlantConfig` | Sunburst Herb: balanced water and light, fast growth. |
| `Config/SucculentConfig.asset` | `PlantConfig` | Desert Succulent: low water need, high light tolerance, root-rot at high moisture. |
| `Config/OrchidConfig.asset` | `PlantConfig` | Shade Orchid: high moisture need, light scorch under strong continuous light. |

`Config/DefaultPlantConfig.asset` already existed in the repository and is used as the runtime fallback.

The exact per-species parameter values are stored in the three `.asset` files and can be read in the Unity Inspector. Each config has a `speciesArchetype` string that matches Member 2's `PlantSpeciesArchetype` (`SunburstHerb`, `DesertSucculent`, `ShadeOrchid`).

---

## 2. Technical Design, Equations & Course Theory Links

### 2.1 State vector

Each plant has the state $\mathbf{x}(t) = [M, L, N, H, G]^T$ with moisture $M$, light exposure $L$, nutrients $N$, health $H$ (all in $[0,1]$) and cumulative growth $G \in [0, G_{\max}]$.

Let $g = G / G_{\max}$ and let $S_M, S_L, S_N \in [0,1]$ be band suitabilities. $S_z$ is 1 inside the optimal band $[z_{\min}, z_{\max}]$ and decays linearly outside it with margin $m = 0.22$:

$$S_z(z) = \operatorname{clamp}_{[0,1]}\!\left(1 - \frac{\max(z_{\min} - z,\; z - z_{\max},\; 0)}{m}\right)$$

### 2.2 Differential equations as implemented

1. **Light (first-order tracking of the target light):**
   $$\dot L = k_{\text{adapt}}\,\big(L_{\text{target}} - L\big)$$
2. **Moisture (evapotranspiration coupled to light and canopy size):**
   $$\dot M = -k_{\text{evap}}\,\big(0.55 + 0.90\,L\big)\,\big(0.70 + 0.65\,g\big)$$
   Watering is not a term in the ODE. It is applied as an instantaneous impulse by `ApplyWater()` (see 2.4).
3. **Nutrients (metabolic uptake and overwatering leaching):**
   $$\dot N = -k_{\text{cons}}\,\big(0.35 + 0.95\,S_M S_L H\big)\,\big(0.60 + 0.60\,g\big) - k_{\text{leach}}\,\max(0,\, M - M_{\text{over}})$$
4. **Stress terms** (each is 0 inside its safe range and rises linearly beyond the critical value):
   drought, overwatering ($M > M_{\text{over}}$), low light, low nutrient, and light scorch. Scorch is active only after $L$ has stayed above the scorch threshold for `lightScorchDelaySeconds`. The total is $\sigma = \sigma_{\text{drought}} + \sigma_{\text{over}} + \sigma_{\text{lowL}} + \sigma_{\text{lowN}} + \sigma_{\text{scorch}}$, and each term is weighted by a species multiplier.
5. **Health:**
   $$\dot H = r(\sigma)\,k_{\text{heal}}\,\bar S\,(1.15 - H) - k_{\text{decay}}\,\sigma,\qquad r(\sigma)=\begin{cases}1 & \sigma < 0.10\\ 0 & \text{otherwise}\end{cases},\quad \bar S = \tfrac{1}{3}(S_M + S_L + S_N)$$
6. **Growth (Liebig minimum with synergy and a logistic-style cap):**
   $$\dot G = \begin{cases} k_{\text{grow}}\,\sqrt{\min(S_M,S_L,S_N)\cdot S_M S_L S_N}\;H\,\big(0.25 + 0.75\,(1-g)\big) & H > H_{\text{wilt}}\ \text{and}\ \sigma < 0.35\\ 0 & \text{otherwise}\end{cases}$$

**Note on the report vs. the plan's paper equations:** the plan's Section 1.1 gives a simplified form (for example $dM/dt$ proportional to $M$, and a growth term with $\min(S_M,S_L,S_N)\cdot H$). The implemented system above is the one actually running in Unity, and the paper should cite these forms.

### 2.3 Numerical integration (Lecture 7)

Each Unity frame advances the model by $\Delta t = \text{deltaTime} \times \text{timeScale}$. It is split into $n = \operatorname{clamp}(\lceil \Delta t / h_{\max} \rceil, 1, 2000)$ equal sub-steps with $h = \Delta t / n$ and $h_{\max} = 0.05\,\text{s}$ (`PlantConfig.maxSubStep`). This keeps 1x, 10x and 60x numerically stable.

- **Euler** (first-order Taylor expansion, local truncation error $O(h^2)$):
  $$\mathbf{x}_{n+1} = \mathbf{x}_n + h\,f(\mathbf{x}_n)$$
- **RK4** (local truncation error $O(h^5)$):
  $$\mathbf{x}_{n+1} = \mathbf{x}_n + \tfrac{h}{6}\,(k_1 + 2k_2 + 2k_3 + k_4)$$
  with $k_1 = f(\mathbf{x}_n)$, $k_2 = f(\mathbf{x}_n + \tfrac{h}{2}k_1)$, $k_3 = f(\mathbf{x}_n + \tfrac{h}{2}k_2)$, $k_4 = f(\mathbf{x}_n + h\,k_3)$.

The solver is selectable at runtime with `SetIntegrationMethod(IntegrationMethod.Euler | RK4)`. After every stage, all variables are clamped to their valid ranges.

### 2.4 Care impulses

| Action | Effect | Defaults |
| :--- | :--- | :--- |
| `ApplyWater(m)` | $M \mathrel{+}= \Delta M \cdot m$. If $M > M_{\text{over}}$, health is reduced by $0.12\,(M - M_{\text{over}})$ (proposed model only). | $\Delta M = 0.26$ |
| `ApplyFertilizer(m)` | $N \mathrel{+}= \Delta N \cdot m$. If $N > 0.95$, $H \mathrel{-}= 0.03$ (fertilizer burn, proposed model only). | $\Delta N = 0.28$ |
| `ApplyPrune()` | $H \mathrel{+}= 0.12$. If $M > M_{\text{opt,max}}$, $M \mathrel{-}= 0.08$ (overwater relief). | $\Delta H = 0.12$ |

These defaults match Member 3's contract (`ΔM ≈ +0.26`, `ΔN ≈ +0.28`, `ΔH ≈ +0.12`, `moistureOptimalMax` fallback `0.75`). Each call returns `true` if the action was beneficial (for example, watering a plant that was not already saturated at $M \ge 0.98$).

### 2.5 Lifecycle FSM with hysteresis

States: `Seedling`, `Vegetative`, `Budding`, `Blooming`, `Wilting`, `Dormant`. `PlantStateMachine.Evaluate(...)` is a pure function, evaluated in this priority order:

1. $H \le H_{\text{dormant}}$, or the plant was Dormant and $H < H_{\text{dormant}} + h$ → **Dormant**.
2. $H \le H_{\text{wilt}}$, or the plant was Wilting or Dormant and $H < H_{\text{recover}} + h$ → **Wilting**.
3. $G \ge G_{\text{bloom}}$ → **Blooming**; else $G \ge G_{\text{bud}}$ → **Budding**; else $G \ge G_{\text{veg}}$ → **Vegetative**; else **Seedling**.

The hysteresis margin is $h = \pm 0.03$ (`stateHysteresis`). Every transition is stored as a `StateTransitionRecord` (time, from, to, reason, and the full state) in `TransitionHistory`.

### 2.6 Phototropism direction

`SetLightSources(sun, towardSun, lamp, towardLamp)` sets the target light $L_{\text{target}} = \operatorname{clamp}(I_{\text{sun}} + I_{\text{lamp}}, 0, 1)$ and computes the dominant direction as the normalized intensity-weighted sum of the two unit direction vectors:

$$\mathbf{d} = \frac{I_{\text{sun}}\,\hat{\mathbf{s}} + I_{\text{lamp}}\,\hat{\mathbf{l}}}{\left\lVert I_{\text{sun}}\,\hat{\mathbf{s}} + I_{\text{lamp}}\,\hat{\mathbf{l}}\right\rVert}$$

### 2.7 Course lecture mapping

| Lecture | Where it appears in this module |
| :--- | :--- |
| **Lecture 1** (error metrics, SSE) | Euler vs. RK4 comparison via $\lvert\Delta G\rvert$ and $\lvert\Delta H\rvert$ in the self-test; M5 builds the full SSE table from `SetIntegrationMethod`. |
| **Lecture 3** (vector math) | Unit-vector normalization and intensity-weighted blending for `DominantLightDir`. |
| **Lecture 7** (Taylor integration, truncation error) | Euler and RK4 solvers, sub-stepping with $h_{\max} = 0.05$ s, stability at 60x. |

Lectures 2, 5, 6 and 8 are covered by other members' modules. This module does not use quaternions; the quaternion branch frames in Lecture 7 belong to Member 2's geometry.

---

## 3. Code Summary & Architecture

- **`PlantConfig`** is a `ScriptableObject`, so each species is a data asset with no code changes. `CreateRuntimeDefault()` gives a safe fallback if no config is assigned.
- **`PlantSimulation`**
  - `Update()` converts frame time to simulated time and calls `StepSimulation(dt)`.
  - `StepSimulation` splits $\Delta t$ into sub-steps and calls `SubStep(h)`, which runs either the Proposed model (`StepProposed`, Euler or RK4) or a registered baseline model.
  - `Derivatives(Vec5)` evaluates the ODE right-hand side. `Vec5` is a small struct, so there are no heap allocations in the integration loop.
  - Care actions apply impulses, re-evaluate the FSM, and fire `OnCareApplied`.
  - `RestoreState(...)` and `ScorchTimer` are the only additions made for the save system, so no other class touches private fields.
- **`PlantStateMachine`** holds the current state and an internal list for the log. It exposes `Reset`, `Restore`, `TryUpdate` and the static pure function `Evaluate`.
- **`PlantSaveSystem`**
  - `Capture` builds a `PlantSaveData` object from live plants. `Save` writes it with `JsonUtility`, first to a `.tmp` file and then moves it into place, so a crash cannot corrupt an old save.
  - `TryLoad` reads the file and calls `Apply`, which matches each saved entry to a live plant by `GameObject` name and falls back to index.
  - The default path is `Application.persistentDataPath/plant_save.json`.
- **Performance:** no per-frame allocations in the solver, hard sub-step cap (2000), and no `FindObjectOfType` calls.

---

## 4. Integration Contract (How Other Members Connect to My Work)

**Public properties (read-only):** `Config`, `Moisture`, `LightExposure`, `Nutrients`, `Health`, `Growth`, `NormalizedGrowth`, `CurrentState`, `SimulationTime`, `TimeScale`, `TargetExternalLight`, `Integrator`, `UseBaselineMode`, `IsPaused`, `IsScorching`, `ScorchTimer`, `DominantLightDir`, `TransitionLog` / `TransitionHistory`, `ActiveModelName`.

**Public methods:**

| Method | Used by | Notes |
| :--- | :--- | :--- |
| `ApplyWater(float m = 1)`, `ApplyFertilizer(float m = 1)`, `ApplyPrune()` | M3 | Return `bool` (beneficial). |
| `SetExternalLight(float)` | M4 | Target light in [0,1]. |
| `SetLightSources(sun, towardSun, lamp, towardLamp)` | M4 | Sets target light and `DominantLightDir`. |
| `SetTimeScale(float)`, `SetPaused(bool)` | M5 (HUD) | Time scale is clamped to [0, 120]. |
| `SetIntegrationMethod(IntegrationMethod)` | M5 | Euler vs. RK4 ablation. |
| `RegisterBaselineModel(IPlantDynamicsModel)`, `SetBaselineMode(bool)` | M5 | Proposed vs. Baseline comparison. |
| `ConfigureScenarioState(M, L, N, H, G)`, `ResetSimulation(bool)`, `SetConfig(cfg, reset)` | M5 | Deterministic benchmark scenarios. |
| `GetSnapshot()` | M2, M5 | Value-type copy of the full state. |
| `RestoreState(...)` | `PlantSaveSystem` | Not intended for other callers. |
| `PlantSaveSystem.Save(...)`, `TryLoad(...)` | M5 (HUD Save/Load) | Whole-garden save. |

**Events:**

| Event | Payload |
| :--- | :--- |
| `OnStateChanged` | `StateTransitionRecord` |
| `OnSimulationTicked` | `PlantStateSnapshot` |
| `OnCareApplied` | `CareActionRecord` (time, type, beneficial, magnitude) |

**Inputs I need from others:** M4 must call `SetExternalLight` or `SetLightSources` every frame (or on change) so $L_{\text{target}}$ follows the sun, weather and grow lamp. M3 must call `Apply*` for care. Nothing else is required, and the plant simulates on its own with the config default light if no light is fed.

---

## 5. Verification, Edge Cases & Quantitative Results

All tests ran in Unity `6000.7.0f1`, with **0 C# errors and 0 C# warnings**.

### 5.1 Automated editor self-test: `RESULT: 8 passed, 0 failed`

| # | Check | Measured result |
| :-: | :--- | :--- |
| 1 | Euler vs. RK4 stable at 60x | Euler $G = 1.2500$, $H = 0.972$; RK4 $G = 1.2500$, $H = 0.972$; $\lvert\Delta G\rvert = 0.00000$, $\lvert\Delta H\rvert = 0.00028$ |
| 2 | Herb drought leads to wilting | Final $H = 0.00$, state `Dormant`, 2 transitions logged |
| 3 | Succulent overwatering root-rot | Final $H = 0.00$, $M = 0.81$, state `Dormant` |
| 4 | Orchid scorches under strong light | $L = 0.6$: $H = 1.00$, no scorch. $L = 1.0$: $H = 0.00$, scorch active. |
| 5 | FSM hysteresis (±0.03) | Inside margin stays `Wilting`; above margin leaves to `Vegetative` |
| 6 | Care impulse and `OnCareApplied` | $M = 0.560$ (expected $0.30 + 0.26 = 0.560$), 1 event fired |
| 7 | `DominantLightDir` (sun + lamp) | Direction $(0.00, 1.00, 0.00)$, target light $1.00$ |
| 8 | Save/load round-trip (JSON) | Saved and loaded; values, stage (`Budding`), transition log (1 entry), light direction, target light and global clock all restored; the loaded plant continued to simulate correctly |

### 5.2 Live Play Mode check (10x, Herb, no care)

Moisture fell from 0.58 to 0; growth rose to about 0.68 while conditions were good and then stayed frozen once stress began (Liebig rule); health collapsed and the FSM moved `Budding` → `Wilting` → `Dormant`. All values stayed within range with no NaN.

### 5.3 Edge cases handled

- Null or missing config → runtime default config is created.
- All state variables clamped to their ranges after every integration stage.
- Very large frame times → sub-step count capped at 2000.
- Water or fertilizer on an already saturated plant → returns `false` (not beneficial).
- Save/load: missing file, unsupported version or a corrupt file returns `false` with a log message instead of throwing.

---

## 6. Limitations & Future Improvements

- The moisture equation has no drainage term or soil-volume model, and evaporation does not scale with current moisture. It is a deliberately simple evapotranspiration model.
- Hysteresis (±0.03) protects only the health-based transitions (Dormant and Wilting recovery). Growth-based stage thresholds have no margin, which is acceptable because growth is almost monotonic.
- With $h_{\max} = 0.05$ s, sub-stepping dominates the accuracy, so Euler and RK4 differ very little in the current scenarios ($\lvert\Delta H\rvert = 0.00028$). A fair Euler-vs-RK4 comparison for the paper should also test a larger `maxSubStep`.
- Clamping to $[0,1]$ inside each RK4 stage reduces the effective order of accuracy near the boundaries.
- The model parameters are plausible and tuned for gameplay, not calibrated against measured plant data. The model is a teaching and visualization model, not a scientific prediction tool.
- The save file stores plant state, integrator, baseline flag and time scale, but not the pause flag. It does not re-register a baseline model on load, so M5 must do that. Plants are matched by `GameObject` name or index, and a config-name mismatch only logs a warning.
- The self-test is an Editor-menu test, not a Unity Test Framework PlayMode suite.
- No clinical or stress-reduction claims are made. This is a simulation for the course.

---

## AI-Assisted Development Disclosure

I used Claude (Anthropic) as an AI coding assistant for this module. It helped me design the model structure, write and debug the C# code (`PlantConfig`, `PlantSimulation`, `PlantStateMachine`, `PlantSaveSystem`, the editor tools) and draft this report. I ran every script in Unity `6000.7.0f1`, checked the compile results and test output myself, and decided which changes to commit. The test numbers in Section 5 are my own measured results from Unity. I am responsible for the final submitted code and the content of this report.

---

## Appendix A — PR Handoff Notes for Teammates

### A.1 Member 2 (geometry)

```csharp
PlantSimulation sim = GetComponent<PlantSimulation>();

// Phototropism: unit vector pointing from the plant toward the dominant light.
Vector3 lightDir = sim.DominantLightDir;
// Pass it to PlantVisualController.SetPhototropismOverride(...). Check your exact signature.

// Turgor droop and chlorophyll tint inputs (all in 0..1 except Growth, which is 0..Config.maxGrowth):
float M = sim.Moisture, H = sim.Health, N = sim.Nutrients, G = sim.NormalizedGrowth;
PlantState stage = sim.CurrentState;

sim.OnStateChanged += record => { /* record.toState, record.reason, ... */ };
```

### A.2 Member 3 (interaction)

```csharp
bool beneficial = sim.ApplyWater();       // +0.26 moisture by default
bool beneficial2 = sim.ApplyFertilizer(); // +0.28 nutrients by default
bool beneficial3 = sim.ApplyPrune();      // +0.12 health by default

sim.OnCareApplied += rec => { /* rec.type, rec.beneficial, rec.magnitude, rec.simulationTime */ };
```

### A.3 Member 4 (environment)

```csharp
// Simple: only total light.
sim.SetExternalLight(sunIntensity * weatherAlpha + (lampOn ? lampIntensity : 0f));

// Full: also updates DominantLightDir for phototropism.
sim.SetLightSources(sunIntensity * weatherAlpha, dirTowardSun, lampOn ? lampIntensity : 0f, dirTowardLamp);
```

### A.4 Member 5 (evaluation and UI)

```csharp
// Proposed vs. Baseline
sim.RegisterBaselineModel(baselineModel); // BaselinePlantModel : IPlantDynamicsModel
sim.SetBaselineMode(true);

// Euler vs. RK4
sim.SetIntegrationMethod(IntegrationMethod.Euler);
sim.SetIntegrationMethod(IntegrationMethod.RK4);

// Deterministic benchmark scenario
sim.ConfigureScenarioState(startM, startL, startN, startH, startG);
sim.StepSimulation(1f);

// Transition log for the paper
foreach (StateTransitionRecord r in sim.TransitionHistory) Debug.Log(r);

// Save / Load all plants
PlantSimulation[] plants = FindObjectsByType<PlantSimulation>(FindObjectsSortMode.None);
PlantSaveSystem.Save(plants, currentHourOfDay);
PlantSaveSystem.TryLoad(plants, out float savedHour);
```

For a fair Euler-vs-RK4 SSE table, run it at `60x` against a `1x` reference trajectory, and also try a larger `PlantConfig.maxSubStep` so the integrator difference is visible.
