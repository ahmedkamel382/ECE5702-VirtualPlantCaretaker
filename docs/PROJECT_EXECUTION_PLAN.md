# ECE5702 Final Project Execution Plan: Virtual Plant Caretaker (Topic 02)

- **Course:** Multimedia & Virtual Reality (AASTMT, Academic Year 2026–2027) — Prof. Omar Fahmy
- **Engine & Tooling:** Unity 6.7 LTS (`6000.7.0f1`), Universal Render Pipeline (URP `17.7.0`), C# (Visual Studio 2026 Community), GitHub, Antigravity
- **Team Size:** 5 Students (**All 5 members work directly in Unity + C#**)
- **Timeline:** 9 Days (Wednesday, December 16, 2026 $\rightarrow$ Friday, December 25, 2026)

---

## 1. Scientific Concept & Course Lecture Alignment

To exceed the course requirement (*"Basic 3D scenes, ready-made demonstrations and asset-only projects are not sufficient. Implement and explain your own interaction, rendering or processing logic"*), this project implements a **Real-Time Interactive Functional–Structural Plant Model (FSPM)** in Unity URP. Following botanical graphics literature (Prusinkiewicz & Lindenmayer, 1990; Vos et al., 2010), an FSPM bidirectionally couples a **continuous physiological ODE model** (moisture, light, nutrients, health) with a **procedural 3D geometric architecture** (stem extrusion, golden-angle phyllotaxis, turgor droop, phototropism, and blooming).

### 1.1 Core Mathematical Model

Each virtual plant tracks a continuous state vector $\mathbf{x}(t) = [M(t), L(t), N(t), H(t), G(t)]^T$, where soil moisture $M$, light exposure $L$, nutrient level $N$, and health $H \in [0, 1]$, and cumulative structural growth $G \in [0, G_{\max}]$:

1. **Soil Moisture $M(t)$ (Evapotranspiration Coupling):**
   $$\frac{dM}{dt} = -\Big(k_{\text{evap}} + k_{\text{trans}} \cdot L(t) \cdot \big(0.3 + 0.7\,g_{\text{norm}}\big)\Big)\,M(t) + I_{\text{water}}(t)$$
   where $g_{\text{norm}} = G(t)/G_{\max}$ is normalized canopy size and $I_{\text{water}}(t)$ is the user watering impulse.

2. **Light Exposure $L(t)$ (Solar Arc + Interactive Grow Lamp):**
   $$L(t) = \operatorname{clip}\!\left(\max\!\left(0,\,\sin\!\left(\frac{\pi(h - 6)}{12}\right)\right)\cdot \alpha_{\text{weather}} + L_{\text{lamp}}\cdot \mathbb{1}_{\text{lamp}},\; 0,\; 1\right)$$
   where $h \in [0, 24)$ is simulated hour of day and $\mathbb{1}_{\text{lamp}} \in \{0, 1\}$ is the grow-lamp state.

3. **Soil Nutrients $N(t)$ (Growth Uptake & Overwatering Leaching):**
   $$\frac{dN}{dt} = -k_{\text{uptake}} \cdot \frac{dG}{dt} - k_{\text{leach}} \cdot \max\!\big(0, M(t) - M_{\text{sat}}\big)\,N(t) + I_{\text{fert}}(t)$$

4. **Stress-Driven Health $H(t)$ (Band-Pass Viability & Root Hypoxia):**
   Let $S_z(z) \in [0, 1]$ be a smooth trapezoidal suitability function equal to $1$ inside $[z_{\min}^{\text{opt}}, z_{\max}^{\text{opt}}]$ and decaying linearly outside:
   $$\frac{dH}{dt} = k_{\text{heal}}\,S_M(M)\,S_L(L)\,S_N(N)\,(1 - H) - k_{\text{stress}}\Big(1 - \min(S_M, S_L, S_N)\Big) - k_{\text{rot}}\,\max(0, M - M_{\text{rot}})$$

5. **Growth Rate $G(t)$ (Liebig's Law of the Minimum + Logistic Cap):**
   $$\frac{dG}{dt} = k_{\text{grow}} \cdot \min\!\big(S_M(M),\, S_L(L),\, S_N(N)\big) \cdot H(t) \cdot \left(1 - \frac{G(t)}{G_{\max}}\right)$$

6. **Procedural Phyllotaxis & Turgor Droop:**
   - Golden-angle azimuth for branches/leaves: $\theta_i = i \cdot 137.508^\circ$.
   - Leaf droop angle driven by turgor pressure: $\alpha_{\text{droop}}(M, H) = \alpha_{\max}\,(1 - 0.65\,M - 0.35\,H)$.

### 1.2 Alignment With Course Lectures (1–8) & Sections

| Lecture / Section | Course Theory | Direct Implementation in Topic 02 |
| :--- | :--- | :--- |
| **Lecture 1 & Sec 1–2** | 3D scaling ($P' = SP$), smoothing filters, SSE error metric | Exponential smoothing on camera/audio; Sum of Squared Errors (SSE) comparing Euler vs. RK4 and Proposed vs. Baseline trajectories. |
| **Lecture 2** | Triangle meshes, transforms, animation, PBR lighting | Procedural triangle mesh synthesis, continuous growth animation, PBR greenhouse dressing. |
| **Lecture 3** | Vertex/fragment shaders, $M = T R S$, normal matrix $(M^{-1})^T$, LookAt | Local-to-world branch transforms, recalculated normals after bending, custom URP vertex-wind shader, smooth LookAt orbit camera. |
| **Lecture 5** | Human Visual System, depth cues (occlusion, shadows, shading) | Soft URP directional shadows, atmospheric depth, and multi-plant spatial layout for clear 3D depth perception on desktop. |
| **Lecture 6** | Multi-viewport rendering (`setViewport`), FOV geometry | Side-by-side **Proposed vs. Baseline Split-Viewport Mode** using two synced Unity cameras (`Camera.rect`). |
| **Lecture 7** | Coordinate frames, Quaternions vs. Euler, Taylor integration ($\theta(t+\Delta t) \approx \theta(t) + \dot{\theta}\Delta t$) | Sub-stepped Euler & RK4 ODE integration (analyzing $O(\Delta t^2)$ truncation error); quaternion branch frames avoiding gimbal lock. |
| **Lecture 8** | 3D-to-2D projection & inverse raycasting | `Camera.ScreenPointToRay` 3D picking for multi-plant selection, pot watering, and raycast hit-accuracy benchmarking. |

---

## 2. Five-Member Pure-Unity Division of Labor

**Core Rule:** Every single team member works directly in Unity 6.7 LTS + C# on their own Git branch and owns a distinct technical subsystem. **No single member is assigned solely to writing the paper or making the video**—instead, each member delivers a mandatory engineering report (`docs/MemberX_Report.md`), and the team assembles `Paper.pdf`, `Demo.mp4`, and `Presentation.pptx` together on Days 7–8.

### Confirmed 5-Member Team & GitHub Roster

| Role | Full Name | GitHub Handle | Feature Branch | Owned Unity Folders / Files |
| :---: | :--- | :--- | :--- | :--- |
| **Member 1** | **Roaa Ahmed Omran** (`ID: 221005006`) | [`@roaaahmed6677-bot`](https://github.com/roaaahmed6677-bot) | `feat/m1-simulation` | `Unity_Project/Assets/Scripts/Simulation/`, `Unity_Project/Assets/Config/` |
| **Member 2** | **Ahmed Khalid** (`ID: 231005397`) | [`@ahmedkamel382`](https://github.com/ahmedkamel382) | `feat/m2-geometry` | `Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/` |
| **Member 3** | **Omar Abdel Nasser** (`ID: 221006892`) | [`@amorycr`](https://github.com/AmoryCR) | `feat/m3-interaction` | `Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/` |
| **Member 4** | **Hazem Taha** (`ID: 221006723`) | [`@hazemt05`](https://github.com/hazemt05) | `feat/m4-environment` | `Unity_Project/Assets/Scripts/Environment/`, `Unity_Project/Assets/Prefabs/Environment/` |
| **Member 5** | **Bassel Adel** | [`@Basselad`](https://github.com/Basselad) | `feat/m5-eval-ui` | `Unity_Project/Assets/Scripts/Evaluation/`, `Unity_Project/Assets/Scripts/UI/`, `Unity_Project/Assets/Scripts/Editor/`, `Results/generate_plots.py` |

### Live Progress & Branch Status *(Updated Dec 18, 2026 — 4-Branch Unity `6000.7.0f1` Integration Verified)*

> **Branch & PR Status Notice:** All 4 completed branches (`feat/m1-simulation`, `feat/m2-geometry`, `feat/m3-interaction`, `feat/m4-environment`) were verified **together** in an isolated Unity `6000.7.0f1` 7-gate integration run (**0 C# errors, 0 C# warnings, 0 shader errors, M1 8/8 PASS, M2 54/54 PASS, M3 6/6 prefabs PASS, M4 4 prefabs + weather/audio PASS, M3+M4 Soil MPB coexistence PASS, 6/6 BenchmarkRunner PASS**). Feature branches remain separate on GitHub until each PR passes `CI Guardrails` + review. *(Note: Hazem's earlier PR #1 merge commit `134c920` is not present on current `origin/main` `96e5146`; his full M4 implementation is preserved cleanly on `origin/feat/m4-environment` `f5f8db0` and ready for a fresh PR.)*

| Role | Member (`GitHub` / ID) | Branch | Current Status | Highlights / Next Action |
| :---: | :--- | :--- | :--- | :--- |
| **Member 1** | **Roaa Ahmed Omran** (`@roaaahmed6677-bot` \| `221005006`) | `feat/m1-simulation` (`663af1e`, PR #2 Open) | **Feature Complete — PR #2 Polish** | 8/8 `PlantSimulationSelfTest` PASS + `docs/Member1_Report.md` complete. Small fixes before merge: `PlantSaveSystem.Apply()` duplicate-name guard, batchmode CI exit code + SSE metric, remove deprecated `FindObjectsSortMode` in report snippet. |
| **Member 2** | **Ahmed Khalid** (`@ahmedkamel382` \| `231005397`) | `feat/m2-geometry` (`d234f3c`) | **Feature Complete & Verified — Ready for PR** | 54/54 geometry PASS, URP 17.7 Forward+ shader (`_CLUSTER_LIGHT_LOOP`), `Cull Back`, 3 species silhouettes, LOD0–LOD2, smart collider sync, `docs/Member2_Report.md`. |
| **Member 3** | **Omar Abdel Nasser** (`@amorycr` \| `221006892`) | `feat/m3-interaction` (`0662398`) | **Feature Complete & Verified — Ready for PR** | `0662398` added soil `GetPropertyBlock` + AI disclosure; 6/6 prefabs PASS; Soil MPB coexistence with M4 verified. Note trivial 1-file `Assets/Prefabs.meta` resolution if M4 merges first. |
| **Member 4** | **Hazem Taha** (`@hazemt05` \| `221006723`) | `feat/m4-environment` (`f5f8db0`) | **Feature Complete & Verified — Re-open PR** | 4 URP prefabs, 24h weather/lamp lighting, `SoilWetnessController`, spatial PCM audio, dust VFX, `docs/Member4_Report.md` verified. Ready to re-open PR into `main` (+ optional M1 `SetLightSources` follow-up). |
| **Member 5** | **Bassel Adel** (`@Basselad`) | `feat/m5-eval-ui` | **Upcoming Integration** | Pull latest `main` (includes 2-Tier CI), wire M1–M4 in `GardenSceneBuilder.cs`, upgrade HUD/Split-View/BenchmarkRunner, and capture real Play-Mode GPU FPS scaling (1/3/9 plants). |

---

## 2A. Verified Engineering Findings, Locked Standards & 2-Tier CI (Dec 18, 2026)

Live 4-branch combined verification in **Unity `6000.7.0f1`** (`origin/main` + M1 + M2 + M3 + M4) passed **7/7 gates** with `0` C# errors, `0` C# warnings, and `0` shader errors. The following architectural contracts and CI gates are now locked across the team:

### Locked Cross-Module Architectural Standards
1. **Single Phototropism Pipeline (M4 $\rightarrow$ M1 $\rightarrow$ M2):** `DayNightCycle` computes solar/grow-lamp illumination (`CurrentEffectiveLight`, `DominantLightDirection`, `WindStrength`, `WindDirection`), forwards light sources to `PlantSimulation.SetLightSources(...)`, and `PlantVisualController` reads `sim.DominantLightDir` (or falls back to live sun light) plus `SetWindParameters(dayNight.WindStrength, dayNight.WindDirection)`.
2. **Soil Wetness Ownership (M4 Primary, M3 Coexistence-Safe):** Both `SoilWetnessController` (M4) and `GardenInteractionController.UpdateSoilVisuals` (M3 commit `0662398`) now call `GetPropertyBlock` before writing (verified in Gate 6: sentinel `77.25` and M4 `_Smoothness = 0.633` preserved). In `GardenSceneBuilder.cs`, leave M3's `soilRenderer` null once M4's `SoilWetnessController` is explicitly wired per pot.
3. **Care Audio Ownership (Zero Double-Play):** M3 already calls `GardenAudioManager.PlayWaterSfx()`, `PlayFertilizeSfx()`, `PlayPruneSfx()`, and `PlayLampToggleSfx(bool)` directly. M4's `GardenAudioManager` preserves all 0-arg calls while exposing spatial overloads (`PlayCareSFX(CareTool, Vector3?)`).
4. **Species Archetype Pairing (M1 $\leftrightarrow$ M2):** M1's `PlantConfig.speciesArchetype` strings (`"SunburstHerb"`, `"DesertSucculent"`, `"ShadeOrchid"`) match M2's `PlantSpeciesArchetype` enum names verbatim (`HerbConfig` $\leftrightarrow$ `HerbGeometryProfile`, `SucculentConfig` $\leftrightarrow$ `SucculentGeometryProfile`, `OrchidConfig` $\leftrightarrow$ `OrchidGeometryProfile`).
5. **URP `17.7.0` Forward+ & Unity `6000.7.0f1` Hygiene:** `PC_Renderer.asset` runs **Forward+ (`m_RenderingMode: 2`)**. Any custom lit shader with `_ADDITIONAL_LIGHTS` MUST include `_CLUSTER_LIGHT_LOOP` + `LIGHT_LOOP_BEGIN`/`LIGHT_LOOP_END`. All C# scripts MUST use `FindAnyObjectByType<T>()` and parameterless `FindObjectsByType<T>()` (never `FindFirstObjectByType` or `FindObjectsSortMode`).
6. **Sequential Merge Note for `Unity_Project/Assets/Prefabs.meta`:** Both M3 (`feat/m3-interaction`) and M4 (`feat/m4-environment`) created `Unity_Project/Assets/Prefabs/`. Whichever PR merges second simply keeps `main`'s `Unity_Project/Assets/Prefabs.meta` (zero C#/prefab conflicts).
7. **Critical Play-Mode FPS Requirement (Member 5):** Offline batchmode `Results/metrics.csv` reports `estimated_fps = 10000.0` and `measuredLiveFps = 0.0`. Before drafting `Paper.pdf`, M5 **MUST** capture real **Play-Mode GPU FPS and P95 frame-time (ms)** across `1`, `3`, and `9` active procedural plants (LOD Auto vs. LOD0 forced) alongside M2's `ActiveVertexCount`, `ActiveTriangleCount`, `CurrentLodLevel`, and `LastMeshRebuildMs`.

### 2-Tier Project CI & Branch Protection
- **Tier 1 — GitHub Actions (`CI Guardrails`):** `.github/workflows/ci-guardrails.yml` runs `python Tools/ci_guardrails.py` automatically on every PR and push to `main` (checks banned Unity/IDE files, `.meta` pairing, Unity `6000.7.0f1` + Forward+ lock, C# API hygiene, `MaterialPropertyBlock` `GetPropertyBlock` safety, Section 08 report compliance, and `MainGarden.unity` protection on M1–M4 PRs).
- **Tier 2 — Local Unity `6000.7.0f1` Batchmode CI:** Before opening or merging any PR, run:
  ```powershell
  powershell -ExecutionPolicy Bypass -File Tools\run_unity_ci.ps1
  ```
  This executes Tier-1 guardrails, verifies `0` C# errors / `0` C# warnings / `0` shader errors in Unity `6000.7.0f1`, runs every subsystem verifier present on the branch (M1, M2, M3, M4, M5), and preserves `Results/` cleanly.
- **Recommended GitHub Branch Protection on `main`** *(Repository Settings $\rightarrow$ Branches $\rightarrow$ Add branch protection rule for `main`)*:
  1. Enable **Require a pull request before merging** (`Required approvals: 1`).
  2. Enable **Require status checks to pass before merging** and select **`CI Guardrails`**.
  3. Keep **Allow force pushes** and **Allow deletions** **OFF** so `main` history is never overwritten or bypassed by direct pushes.

---

### Member 1 — Plant Physiology Engine, ODE/RK4 Solver & Multi-Species FSM
- **Git Branch:** `feat/m1-simulation`
- **Owned Files:**
  - `Unity_Project/Assets/Scripts/Simulation/PlantConfig.cs`
  - `Unity_Project/Assets/Scripts/Simulation/PlantSimulation.cs`
  - `Unity_Project/Assets/Scripts/Simulation/PlantStateMachine.cs`
  - `Unity_Project/Assets/Scripts/Simulation/PlantSaveSystem.cs`
  - `Unity_Project/Assets/Config/` (`HerbConfig.asset`, `SucculentConfig.asset`, `OrchidConfig.asset`)
- **Detailed Scope & What Needs to Be Done:**
  1. Implement the full coupled ODE system ($M, L, N, H, G$) with sub-stepped integration ($\Delta t_{\max} \le 0.05\text{ s}$) so `1x`, `10x`, and `60x` time scales remain numerically stable.
  2. Extract the 6-state FSM (`Seedling`, `Vegetative`, `Budding`, `Blooming`, `Wilting`, `Dormant`) into `PlantStateMachine.cs` with **hysteresis margins** ($\pm 0.03$) and an immutable transition log (`List<StateTransitionRecord>`).
  3. Create **3 distinct species `ScriptableObject` presets**:
     - *Sunburst Herb:* Balanced water/light, fast growth.
     - *Desert Succulent:* Low water need, high light tolerance, rapid root-rot if $M > 0.75$.
     - *Shade Orchid:* High moisture need, scorches if $L > 0.85$ continuously, rich blooming stage.
  4. Implement JSON save/load (`PlantSaveSystem.cs`) persisting all plants' states and simulated time.
  5. Expose clean C# events (`OnStateChanged`, `OnSimulationTick`, `OnCareApplied`) so Members 2, 3, 4, and 5 subscribe without tight coupling.
- **How to Make This Part Better (A+ Upgrades):**
  - Add a selectable **4th-Order Runge–Kutta (RK4)** solver alongside Euler integration and expose a toggle so Member 5 can benchmark Euler vs. RK4 SSE drift at `60x` speed (directly citing Lecture 7).
  - Compute a live **phototropism vector** (`Vector3 DominantLightDir`) weighted by sun + grow-lamp intensity for Member 2's stem curvature.
- **How Other Members Connect to Member 1:**
  - **M2** reads `PlantSimulation.State` ($G, M, H, N$, `CurrentStage`, `DominantLightDir`).
  - **M3** calls `ApplyWater()`, `ApplyFertilizer()`, `ApplyPrune()` and reads return status (`CareActionResult`).
  - **M4** feeds ambient light $L_{\text{sun}}(t)$ and lamp contribution into `PlantSimulation.SetExternalLight(...)`.
  - **M5** injects `IPlantDynamicsModel` (Proposed vs. Baseline) and reads `TransitionHistory` for benchmarks and HUD.

---

### Member 2 — Procedural FSPM Geometry, Dynamic Mesh Optimization & URP Foliage Shader
- **Git Branch:** `feat/m2-geometry`
- **Owned Files:**
  - `Unity_Project/Assets/Scripts/Geometry/ProceduralPlantMesh.cs`
  - `Unity_Project/Assets/Scripts/Geometry/SpeciesGeometryProfile.cs`
  - `Unity_Project/Assets/Scripts/Geometry/PlantVisualController.cs`
  - `Unity_Project/Assets/Shaders/FoliageWindURP.shadergraph` (or `.shader` HLSL)
- **Detailed Scope & What Needs to Be Done:**
  1. Upgrade `ProceduralPlantMesh.cs` to generate **3 visually distinct procedural silhouettes** driven by `SpeciesGeometryProfile` (branching herb stem, fleshy rosette succulent, arching orchid stalk + multi-petal blossom)—**100% custom C# geometry, zero pre-made plant models**.
  2. Implement **golden-angle phyllotaxis ($137.508^\circ$)**, smooth tapered cylindrical stem extrusion, double-sided curved leaf blades, and stage-gated flower buds/petals that unfurl during `Budding` $\rightarrow$ `Blooming`.
  3. Couple geometry directly to Member 1's state: turgor droop angle $\alpha_{\text{droop}}(M, H)$, subtle phototropism lean along `DominantLightDir`, and chlorophyll vertex-color interpolation (emerald $\rightarrow$ olive $\rightarrow$ dry ochre) from $H(t)$ and $N(t)$.
  4. Optimize GPU uploads: call `mesh.MarkDynamic()` once, reuse pre-allocated vertex/triangle/UV/color lists (zero per-frame GC allocations), throttle full topology rebuilds to growth delta thresholds, and call `RecalculateNormals()` after deformation.
- **How to Make This Part Better (A+ Upgrades):**
  - Build a custom **URP Foliage Wind Shader** using `UV3.x` as a vertex wind-weight mask (`0` at stem joint, `1` at leaf tip) so leaves sway organically in the breeze without detaching from branches.
  - Implement **3-level procedural LOD** (High / Medium / Low stem ring & leaf segments based on camera distance) and expose `ActiveVertexCount`, `ActiveTriangleCount`, and `LastMeshRebuildMs` properties for Member 5's profiler.
- **How Other Members Connect to Member 2:**
  - **M1** provides state values and `OnStateChanged` events.
  - **M4** provides wind strength (`DayNightCycle` / wind intensity) to the URP wind shader material.
  - **M5** reads `ActiveVertexCount`, `ActiveTriangleCount`, and `LastMeshRebuildMs` for the HUD and FPS scaling benchmarks.

---

### Member 3 — Interactive Care Mechanics, 3D Raycasting, Particle Feedback & Camera Controller
- **Git Branch:** `feat/m3-interaction`
- **Owned Files:**
  - `Unity_Project/Assets/Scripts/Interaction/GardenInteractionController.cs`
  - `Unity_Project/Assets/Scripts/Interaction/CameraOrbitController.cs`
  - `Unity_Project/Assets/Scripts/Interaction/CareFeedbackVFX.cs`
  - `Unity_Project/Assets/Prefabs/Interaction/` (Water, Fertilizer, Prune particle prefabs)
- **Detailed Scope & What Needs to Be Done:**
  1. Implement **New Input System** (`UnityEngine.InputSystem`) 3D raycasting (`Camera.ScreenPointToRay`) for multi-plant selection (click any of the 3 potted plants to select/focus it) and tool application (`1` Water, `2` Fertilize, `3` Prune, `4` Toggle Grow Lamp).
  2. Build **target & state validation** with cooldowns: reject invalid actions gracefully (e.g., clicking empty air, pruning a `Seedling`, spamming during cooldown) and emit structured `InteractionEvent` telemetry (`HitSuccess`, `RejectionReason`, `LatencyMs`) for Member 5's *Interaction Success* metric.
  3. Create polished procedural URP particle bursts in `CareFeedbackVFX.cs`: water droplet arc, rising golden nutrient sparkles, leaf-snip trim burst, and subtle selection highlight ring around the active pot.
  4. Implement `CameraOrbitController.cs` with smooth damped LookAt orbiting (right-drag / `Q`/`E`), zoom clamping, and smooth focus transitions between **Overview Mode** (all 3 plants) and **Close-Up Mode** (selected plant).
- **How to Make This Part Better (A+ Upgrades):**
  - Add a **3D diegetic tool cursor/preview** (e.g., subtle glowing ring on the pot rim when hovered) so users get immediate hover feedback before clicking.
  - Expose a programmatic `SimulateInteraction(ToolType tool, Vector2 screenPos)` API so Member 5's automated benchmark harness can test raycast hit accuracy and invalid-click rejection deterministically.
- **How Other Members Connect to Member 3:**
  - **M1** receives care impulses (`ApplyWater`, `ApplyFertilizer`, `ApplyPrune`) from M3.
  - **M4** receives grow-lamp toggle calls and triggers audio SFX on `OnCareFeedbackTriggered`.
  - **M5** subscribes to `OnPlantSelected` (updates HUD target) and `OnInteractionLogged` (records interaction success rate & latency).

---

### Member 4 — Dynamic Environment, Day/Night URP Lighting, Soil Wetness & 3D Spatial Audio
- **Git Branch:** `feat/m4-environment`
- **Owned Files:**
  - `Unity_Project/Assets/Scripts/Environment/DayNightCycle.cs`
  - `Unity_Project/Assets/Scripts/Environment/SoilWetnessController.cs`
  - `Unity_Project/Assets/Scripts/Environment/GardenAudioManager.cs`
  - `Unity_Project/Assets/Prefabs/Environment/` (Greenhouse bench, terracotta pots, grow-lamp rig)
- **Detailed Scope & What Needs to Be Done:**
  1. Upgrade `DayNightCycle.cs` with a realistic 24-hour solar arc: directional sun rotation, sunrise/noon/sunset/night color-temperature gradients, soft URP shadows, moonlight fill at night, and an interactive overhead **Grow Lamp** (emissive bulb + URP spotlight) that feeds exact $L(t)$ into every plant's `PlantSimulation`.
  2. Implement `SoilWetnessController.cs`: dynamically interpolate each pot's soil material albedo (dry light brown $\rightarrow$ dark saturated earth) and URP smoothness/specularity directly from Member 1's $M(t)$.
  3. Upgrade `GardenAudioManager.cs` with **3D spatialized audio**: smooth day-to-night ambient crossfade (gentle breeze/birds during day $\rightarrow$ soft night breeze/crickets at night) plus spatial SFX for watering, fertilizing, pruning, lamp switch, and blooming chime—retaining the procedural PCM synthesizer as an automatic fallback if optional CC0 clips are absent.
  4. Dress the greenhouse workbench and backdrop using **free CC0 textures/props only** (Poly Haven PBR clay/wood/soil/stone + Kenney Nature Kit exterior accents), logging every URL and license in `Assets/CREDITS.md`. **Never replace the procedural plants with external models.**
- **How to Make This Part Better (A+ Upgrades):**
  - Add a **Weather / Cloud Cover toggle** (Sunny $\alpha = 1.0$, Partly Cloudy $\alpha = 0.65$, Overcast $\alpha = 0.35$) that visibly softens directional shadows and lowers natural $L(t)$ so the Grow Lamp becomes strategically useful.
  - Add gentle **floating dust motes / sunbeam particles** in the greenhouse lighting for visual polish at minimal GPU cost.
- **How Other Members Connect to Member 4:**
  - **M1** receives live $L(t)$ and sun direction from `DayNightCycle`.
  - **M2** receives wind intensity from `DayNightCycle` for the foliage wind shader.
  - **M3** triggers SFX via `GardenAudioManager.PlayCareSFX(...)` and toggles the grow lamp.
  - **M5** reads simulated clock (`HourOfDay`, `WeatherMode`, `IsGrowLampOn`) for the HUD and benchmark scenarios.

---

### Member 5 — Controlled Baselines, Split-Viewport Mode, Automated Benchmarks & Runtime HUD
- **Git Branch:** `feat/m5-eval-ui`
- **Owned Files:**
  - `Unity_Project/Assets/Scripts/Evaluation/BaselinePlantModel.cs`
  - `Unity_Project/Assets/Scripts/Evaluation/BenchmarkRunner.cs`
  - `Unity_Project/Assets/Scripts/Evaluation/RuntimeProfiler.cs`
  - `Unity_Project/Assets/Scripts/Evaluation/SplitViewportController.cs`
  - `Unity_Project/Assets/Scripts/UI/GardenHUD.cs`
  - `Unity_Project/Assets/Scripts/Editor/GardenSceneBuilder.cs`
  - `Results/generate_plots.py`
- **Detailed Scope & What Needs to Be Done:**
  1. **Controlled Baseline & Split-Viewport Comparison:** Implement `BaselinePlantModel.cs` (fixed decay, no light-canopy coupling, no overwatering toxicity, no Liebig minimum) and `SplitViewportController.cs` (Lecture 6 `Camera.rect` split-screen showing **Proposed Model on Left** vs. **Baseline Model on Right** under identical care inputs).
  2. **Automated Evaluation Harness (`BenchmarkRunner.cs` & `RuntimeProfiler.cs`):**
     - **State-Transition Correctness:** 10 deterministic scenarios across all 3 species (Optimal, Drought, Drought Recovery, Overwatering Root-Rot, Low-Light, Nutrient Depletion, Pruning, `60x` Stability, Baseline Optimal, Baseline Overwater).
     - **Interaction Success Rate:** Programmatically invoke Member 3's `SimulateInteraction(...)` across valid, off-target, and invalid-stage clicks; log accuracy (%) and latency (ms).
     - **FPS & Scaling Benchmark:** Measure mean FPS, 1% low FPS, frame time (ms), and mesh rebuild time (ms) across `1`, `3`, and `9` active procedural plants (and LOD On vs. Off).
     - Export `Results/metrics.csv`, `Results/timeseries_trajectories.csv`, `Results/fps_scaling.csv`, and `Results/benchmark_summary.json`, plus 300-DPI IEEE plots via `Results/generate_plots.py`.
  3. **Polished Runtime HUD (`GardenHUD.cs`):** Clean Canvas / UI Toolkit dashboard showing selected plant's $M, L, N, H, G$ bars with optimal-band guides, FSM stage badge, tool bar, `1x / 10x / 60x` time controls, Weather/Lamp/Save/Load buttons, Split-View Baseline toggle, Benchmark trigger, and live FPS/vertex telemetry.
  4. **Scene Auto-Builder (`GardenSceneBuilder.cs`):** Maintain the one-click menu `Tools > Virtual Plant Caretaker > Build Complete Garden Scene` that wires all 5 members' components cleanly into `MainGarden.unity` (preventing `.unity` scene merge conflicts).
- **How to Make This Part Better (A+ Upgrades):**
  - Add an **Euler vs. RK4 SSE Drift** table to `BenchmarkRunner.cs` (comparing `60x` Euler vs. RK4 against a `1x` reference trajectory).
  - Add a compact **live scrolling mini-graph** in the HUD plotting $M(t)$ and $H(t)$ over time.
- **How Other Members Connect to Member 5:**
  - M5 consumes public APIs/events from M1, M2, M3, and M4—zero private-field hacks.

---

## 3. Mandatory Individual Deliverable: `docs/MemberX_Report.md`

To guarantee fair grading, smooth integration, and effortless assembly of `Paper.pdf`, `README.md`, and `Presentation.pptx`, **every member must commit a detailed Markdown report** (`docs/Member1_Report.md` through `docs/Member5_Report.md`) to GitHub by **Day 6 (Mon Dec 21)** using this exact template:

```markdown
# Member [X] Technical Implementation Report — [Full Name] ([Student ID])

## 1. Module Overview & Owned Files
- Exact file paths, classes, ScriptableObjects, Shaders, and Prefabs created/modified.

## 2. Technical Design, Equations & Course Theory Links
- Exact math/algorithms implemented (with equations/diagrams) and which Lectures (1–8) they apply.

## 3. Code Summary & Architecture
- Concise summary of each C# class, key methods, data structures, and performance optimizations (e.g., zero-GC, MarkDynamic, sub-stepping).

## 4. Integration Contract (How Other Members Connect to My Work)
- Public methods, C# events, ScriptableObject fields, or Prefab hooks exposed to teammates.
- Exact inputs required from other members' modules.

## 5. Verification, Edge Cases & Quantitative Results
- How the module was tested in Unity 6.7 LTS, edge cases handled, and measured numbers (screenshots/logs).

## 6. Limitations & Future Improvements
- Honest technical limitations for the IEEE paper's Limitations section and live defense.
```

---

## 4. Safe External Assets (CC0) & Academic References

- **CC0 Background Assets Only (Credit all in `Assets/CREDITS.md`):**
  - *Poly Haven (`polyhaven.com`, CC0):* 2K seamless PBR textures for terracotta clay, wet soil, weathered wood bench, and stone floor + soft outdoor HDRI skybox.
  - *Kenney Nature Kit (`kenney.nl/assets/nature-kit`, CC0):* Distant exterior garden fence/stones only (never interactive plants).
  - *Freesound (`freesound.org`, filter `CC0`):* Optional ambient breeze/birdsong/water loops (with procedural PCM fallback).
- **Academic References for `Paper.pdf` ($\ge 3$ required, $\ge 1$ scientific paper):**
  1. P. Prusinkiewicz and A. Lindenmayer, *The Algorithmic Beauty of Plants*, New York, NY, USA: Springer-Verlag, 1990.
  2. J. Vos et al., "Functional–structural plant modelling: a new versatile tool in crop science," *Journal of Experimental Botany*, vol. 61, no. 8, pp. 2101–2115, May 2010.
  3. J. Weber and J. Penn, "Creation and rendering of realistic trees," in *Proc. ACM SIGGRAPH '95*, pp. 119–128, 1995.
  4. A. Runions, B. Lane, and P. Prusinkiewicz, "Modeling trees with a space colonization algorithm," in *Proc. Eurographics Workshop Natural Phenomena*, pp. 63–70, 2007.
  5. Unity Technologies, *Unity 6.7 LTS & URP Documentation*, 2026.

---

## 5. 9-Day Execution Schedule (Wed Dec 16 $\rightarrow$ Fri Dec 25, 2026)

| Day | Date | Unity + C# Milestones (All 5 Members) |
| :---: | :--- | :--- |
| **Day 1** | Wed Dec 16 | Push clean repo to GitHub (`main`). All 5 teammates install Unity `6000.7.0f1`, clone repo, verify 0 errors, and create branches (`feat/m1`–`feat/m5`). |
| **Day 2** | Thu Dec 17 | **M1:** Coupled ODEs + RK4 + `PlantStateMachine` + 3 species. **M2:** 3 species procedural silhouettes + phyllotaxis + `MarkDynamic()`. **M3:** Multi-plant raycasting + `CameraOrbitController`. **M4:** `DayNightCycle` + `SoilWetnessController` + CC0 textures. **M5:** `BaselinePlantModel` + `SplitViewportController` + HUD layout. |
| **Day 3** | Fri Dec 18 | **M1:** Save/load + phototropism vector + events. **M2:** URP Foliage Wind Shader + turgor droop + chlorophyll tint. **M3:** Particle VFX + validation telemetry + `SimulateInteraction`. **M4:** Weather toggle + 3D spatial day/night audio + greenhouse bench. **M5:** 10-scenario `BenchmarkRunner` + `RuntimeProfiler` + HUD wiring. |
| **Day 4** | Sat Dec 19 | **Integration Checkpoint #1:** All 5 open PRs into `main`. Merge and run `GardenSceneBuilder` to verify the full 3-plant interactive greenhouse runs end-to-end with 0 errors. |
| **Day 5** | Sun Dec 20 | **Optimization & Stress Testing:** M2 adds 3-level procedural LOD; M3/M4 polish VFX, lighting & audio; M5 runs 1/3/9-plant FPS scaling + Euler vs. RK4 ablation + exports all `Results/` CSVs/JSONs. |
| **Day 6** | Mon Dec 21 | **Code Freeze (6:00 PM)** & **Mandatory Reports Due:** All 5 members commit `docs/Member1_Report.md`–`docs/Member5_Report.md`. M5 runs `generate_plots.py` for 300-DPI IEEE figures. |
| **Day 7** | Tue Dec 22 | **Collective Deliverables Sprint:** Using the 5 `MemberX_Report.md` files, the team collaboratively assembles `Paper.pdf` (each member writes/verifies their own subsection) and records `Demo.mp4` (1–3 min). |
| **Day 8** | Wed Dec 23 | Finalize `Paper.pdf` (strictly 3–4 IEEE pages, all 5 names/IDs), `Presentation.pptx` (each member owns their 2 slides), `README.md`, and `Assets/CREDITS.md`. |
| **Day 9** | Thu Dec 24 | **Clean-Machine Audit & Rehearsal:** Unzip final package on a second laptop, verify Unity `6000.7.0f1` opens with 0 errors and benchmarks run cleanly, and rehearse the 5-person live defense. |
| **Due** | **Fri Dec 25** | **Final Submission.** |