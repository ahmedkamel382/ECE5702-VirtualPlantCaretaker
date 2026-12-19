# Member 5 Technical Implementation Report — Bassel Adel (221004095, GitHub: @Basselad)

- **Course:** AASTMT ECE5702 — Multimedia & Virtual Reality (Topic 02: Virtual Plant Caretaker)
- **Role:** Member 5 — Controlled Baselines, Automated Scientific Benchmarks, Real-Time Performance Profiling, Split-Viewport Comparison, Responsive Runtime HUD, Scene Auto-Builder & Publication-Grade Plotting
- **Git Branch:** `feat/m5-eval-ui` (synchronized with documentation-only `origin/main` commit `de56a64`; teammate feature branches intentionally kept separate until team integration checkpoint)
- **Engine & Environment:** Unity `6000.7.0f1` LTS, URP `17.7.0` (Forward+ PC renderer), Direct3D 11, Visual Studio 2026 Community, Python `3.13.2` (`matplotlib 3.10.1`, `numpy 2.2.4`, `pandas 2.2.3`)

---

## 1. Module Overview & Owned Files

Member 5 owns the evaluation harness, controlled ablation baseline, runtime performance profiling, synchronized split-viewport comparison, responsive uGUI runtime HUD, deterministic scene auto-builder, cold-start runtime service bootstrap, and data-driven IEEE scientific plotting pipeline for Virtual Plant Caretaker. Every module consumes only genuine public teammate APIs without modifying teammate scripts, mathematical equations, shaders, prefabs, shared materials, or configuration assets.

### Owned File Inventory

| File Path | Type | Primary Responsibility |
|---|---|---|
| `Unity_Project/Assets/Scripts/Evaluation/BaselinePlantModel.cs` | Runtime C# (`IPlantDynamicsModel`) | Fixed/unregulated controlled baseline model (linear decay, no evapotranspiration coupling, no overwatering toxicity/leaching, no Liebig minimum). |
| `Unity_Project/Assets/Scripts/Evaluation/BenchmarkContracts.cs` | Runtime C# Contracts | Serializable data models for scenarios, canonical trajectories, per-variable RMSE/SSE, schedule equivalence records, matched control references, action audits, configuration provenance, and `IInteractionBenchmarkAdapter`. |
| `Unity_Project/Assets/Scripts/Evaluation/BenchmarkIsolationRig.cs` | Runtime C# (`IDisposable`) | Self-contained, inactive, hidden simulation rig (`HideFlags.HideAndDontSave`) isolating offline benchmark execution from live player state, audio, lighting, and scene geometry, with persistent-asset/live-mesh destruction guards. |
| `Unity_Project/Assets/Scripts/Evaluation/BenchmarkScenarioDefinitions.cs` | Runtime C# Catalog | Deterministic 1-based completed-tick `BenchmarkCareSchedule` with SHA-256 hashing, `PlantConfigProvenance` parameter fingerprinting, 10 mandatory scientific scenarios, 3 equal-duration diagnostic controls, and 6 legacy regression scenarios. |
| `Unity_Project/Assets/Scripts/Evaluation/BenchmarkExporter.cs` | Runtime C# Exporter | Two-phase transactional multi-file CSV/JSON exporter (UTF-8 without BOM, invariant culture, NaN/Infinity rejection, zero machine-specific paths, rollback on partial I/O failure). |
| `Unity_Project/Assets/Scripts/Evaluation/BenchmarkRunner.cs` | Runtime C# Harness | Orchestrates isolated `LegacyRegression6` (backward-compatible parameterless `RunAllScenarios()`, locked to 6 scenarios on single default config even with multiple species present) and `Scientific10` (`RunScientific10Suite(...)` / explicit `BenchmarkRunOptions`, HUD, separate Editor menu), enforces paired schedule equivalence and mandatory low-light matched controls, executes canonical 2 s timestep sensitivity studies, and exports scientific reports. |
| `Unity_Project/Assets/Scripts/Evaluation/Member5RuntimeBootstrap.cs` | Runtime C# Bootstrap | Safe, idempotent Play-Mode runtime initializer (`AfterSceneLoad`) that automatically attaches and wires missing `RuntimeProfiler` and `SplitViewportController` services on original tracked `MainGarden.unity`, upgrades the legacy solid pot/rim at runtime via `OpenPotPresentation`, and reuses pre-wired components on newly generated scenes without Edit-Mode leaks or persistent scene edits. |
| `Unity_Project/Assets/Scripts/Evaluation/OpenPotPresentation.cs` | Runtime C# Presentation Helper | Shared Member 5 open terracotta planter (`594 v / 704 t`) + recessed soil (`133 v / 160 t`) assembly (`M5_OpenTerracottaPlanter_Fallback`, replaceable via `optionalM4PotPrefab` once M4 merges), `OpenPotRuntimeMeshBinder` (`[ExecuteAlways]`), runtime upgrade for untouched `MainGarden.unity`, geometry-derived `MeasureStemBase(...)` (`Submesh0StemBaseRingCentroid`, separating placement anchor, physical stem-base ring center, and `wholeRendererMinY`), and `PotPlacementRecord` evaluator shared across `MainGarden`, `GardenSceneBuilder`, `SplitViewportController`, and `RuntimeProfiler` 1/3/9 scaling. |
| `Unity_Project/Assets/Scripts/Evaluation/RuntimeProfilerStats.cs` | Runtime C# Stats & Exporter | Allocation-conscious frame-time statistics (`Mean FPS`, `P50/P95/P99`, `1% low FPS`, CPU/GPU `FrameTimingManager`), explicit focus/interruption telemetry, `ILodControlAdapter`, event-aware piecewise resampling (`ResampleToCanonicalGridEventAware`, `ValidateEventSnapshotIntegrity`), separate plant/pot/soil triangle budgets, and `F7`-precision CSV/JSON exporters (`fps_scaling.csv`, `realtime_60x_stability.json`, `realtime_60x_canonical_errors.csv`). |
| `Unity_Project/Assets/Scripts/Evaluation/RuntimeProfiler.cs` | Runtime C# (`MonoBehaviour`) | Bounded ring-buffer live telemetry provider, focus-gated Play-Mode `1 / 3 / 9` **potted** active procedural plant scaling harness (1 open pot + recessed soil per plant on `GardenGround`, common camera pose between expanded HUD panels, clean hide/restore of legacy props), and genuine `PlantSimulation.Update()` `1x` vs. `60x` runtime stability harness with explicit `pre_care`/`post_care` snapshots, 5-variable project-bounds validation, and strict `[0.85,1.15]` / `[45,75]` achieved-rate checks. |
| `Unity_Project/Assets/Scripts/Evaluation/SplitViewportController.cs` | Runtime C# (`MonoBehaviour`) | Lecture-6 `Camera.rect` side-by-side comparison mode (`Proposed` Left `[0, 0.5]` vs. `Baseline` Right `[0.5, 1]`) with shared `OpenPotPresentation` right-viewport open terracotta pot & recessed soil, synchronized orbit/zoom/FOV, synchronized care across HUD, Left/Right viewport clicks, Spacebar, and Grow Lamp, visual equivalence (cloned Grow Lamp rig, spotlight, MPB-safe `GetPropertyBlock` before `SetPropertyBlock` on soil and lamp bulb), machine-readable `SplitCareSyncEvent` audit log, and full restoration. |
| `Unity_Project/Assets/Scripts/UI/GardenHUD.cs` | Runtime C# (`MonoBehaviour`) | Responsive uGUI Canvas botanical dashboard with `CanvasScaler`, compact-mode spacing preventing `RECENT FSM TRANSITIONS` clipping at `1100×506` and narrow-header crowding at `586×501`, collapsible scrollable panels, optimal-band biological meters, live scrolling `M(t)/H(t)` mini-graph with axis labels, Split-View banner & divider, visibly disabled M1/M4 controls, `IsPointerOverHUD(Vector2)` hit testing, and `EventSystem` + `GraphicRaycaster` per-button `RunDetailedLayoutValidation(...)`. |
| `Unity_Project/Assets/Scripts/Editor/GardenSceneBuilder.cs` | Editor C# Utility | One-click `Tools > Virtual Plant Caretaker > Build Complete Garden Scene` plus safe non-destructive Additive `BuildGardenSceneToPath(...)` and `BuildIsolatedVerificationScene(...)` with unambiguous `BuildSucceeded`, `SaveRequested`, `SaveAttempted`, `SavedSuccessfully`, `ReloadAttempted`, `ReloadVerified` semantics, shared `OpenPotPresentation` hollow pot + recessed soil, zero broad `AssetDatabase.SaveAssets()`, persistent `DefaultPlantConfig.asset` binding, and flat `BoxCollider`s. |
| `Results/generate_plots.py` | Python 3 CLI Script | Fully data-driven 300-DPI PNG + vector PDF IEEE plotting pipeline and dynamic `FIGURE_INDEX.md` generator with zero hardcoded experimental conclusions, composite-identity scaling deduplication `(campaign_id, lod_mode, integration_stage, execution_mode, resolution, species_config_id, pot_mode, plant_count, run_id)` with pre-dedup rejection filtering and conflicting-duplicate reporting, event-aware 60x labeling, and honest `N/A` handling. |

---

## 2. Technical Design, Equations & Course Theory Links

### 2.1 Alignment With ECE5702 Lectures (1–8)
- **Lecture 1 & Sections 1–2 (Error Metrics & Filtering):** Canonical trajectory comparison computes per-variable and aggregate Sum of Squared Errors ($\text{SSE}$) and Root Mean Squared Error ($\text{RMSE}$) across $\mathbf{x}(t) = [M, L, N, H, G]^T$. Rolling runtime profiling bounds frame-time variance cleanly via percentile and tail statistics.
- **Lecture 2 & Lecture 3 (Meshes, Transforms & Rendering):** `OpenPotPresentation` generates a single watertight 32-segment hollow tapered terracotta planter (`594 v / 704 t`, `4.5 cm` annular lip wall thickness, descending inner cavity wall, open top with zero opaque cap, non-convex `MeshCollider`) paired with a separate recessed earthy soil disk (`133 v / 160 t`, `3.0 cm` below the rim lip: `PotBottom = 0.160 m` flush on pedestal, `SoilTop = 0.730 m`, `RimTop = 0.760 m`). `OpenPotPresentation.MeasureStemBase(...)` derives the physical main-stem base-ring centroid from submesh 0 (`Submesh0StemBaseRingCentroid`, 8 distinct ring vertices) while retaining whole-renderer `bounds.min.y` as a separate foliage diagnostic. `RuntimeProfiler` reports separate plant, pot, soil, and overall scene triangle budgets and camera frustum visibility under URP Forward+.
- **Lecture 5 (Depth Cues & Visual Legibility):** The uGUI botanical dashboard preserves a wide unobstructed central 3D viewport (auto-collapsing side drawers in Split View and shifting expanded drawers cleanly beneath the Split banner with zero overlap) so directional shadows, canopy silhouette, and pot depth cues remain clearly legible.
- **Lecture 6 (Multi-Viewport Rendering — `Camera.rect`):** `SplitViewportController` partitions normalized viewport space into Left `[0.0, 0.5] × [0.0, 1.0]` (`Main Camera`, Proposed ODE) and Right `[0.5, 1.0] × [0.0, 1.0]` (`BaselineComparisonCamera`, `depth = primary.depth + 1`, UI layer masked out, Baseline model), matching FOV, clip planes, background sky, Grow Lamp lighting, and relative LookAt camera offset while maintaining exactly one `AudioListener`.
- **Lecture 7 (Taylor / Euler Numerical Integration):** Standard explicit Euler integration $\mathbf{x}_{n+1} = \mathbf{x}_n + \Delta t \cdot \mathbf{f}(\mathbf{x}_n, t_n)$ exhibits **local truncation error $O(\Delta t^2)$** and **global accumulated error $O(\Delta t)$** under global Lipschitz smoothness. Because `PlantSimulation` introduces hard clamping (`[0, 1]`, `[0, G_{\max}]`), piecewise stress penalties, and discrete FSM hysteresis thresholds (`wiltingHealthThreshold = 0.42`, `recoveryHealthThreshold = 0.50`), global smoothness does not hold everywhere; therefore our timestep sensitivity sweep (`dt = 0.25, 0.10, 0.05 s`) quantifies discretization sensitivity relative to the **`dt = 0.05 s` numerical reference** rather than claiming analytical ground truth or formal convergence proof.
- **Lecture 8 (3D-to-2D Projection & Inverse Raycasting):** `GardenHUD.IsPointerOverHUD(Vector2)` implements accurate screen-space `RectTransformUtility.RectangleContainsScreenPoint` occlusion guarding wired into Member 3's `RegisterPointerOverUICheck(Func<Vector2, bool>)` and `SplitViewportController`, and `IInteractionBenchmarkAdapter` prepares deterministic screen-space raycast accuracy/latency testing via Member 3's `SimulateInteraction(...)`.

### 2.2 Canonical-Grid Numerical Discrepancy Equations
To eliminate phase-shift and non-grid event row distortion, scheduled care interventions use **1-based completed ticks** (`completedTick = Round(T / dt)`), ensuring physical intervention time `completedTick * dt == T` across `0.25, 0.10, 0.05 s`. For canonical grid timestamps $t_k$ ($k = 0, \dots, K-1$) and state variables $v \in \{M, L, N, H, G\}$:
$$\text{SSE}_v = \sum_{k=0}^{K-1}\left(x_{v,k} - x^{\text{ref}}_{v,k}\right)^2, \qquad \text{RMSE}_v = \sqrt{\frac{\text{SSE}_v}{K}}, \qquad \text{SSE}_{\text{agg}} = \sum_{v} \text{SSE}_v, \qquad \text{RMSE}_{\text{agg}} = \sqrt{\frac{\text{SSE}_{\text{agg}}}{5K}}$$
$$\text{MaxAbsError} = \max_{v, k} \left|x_{v,k} - x^{\text{ref}}_{v,k}\right|$$

### 2.3 Real-Time Frame Statistics & Acceptance Rules
Given $N$ valid positive finite focused unscaled frame durations $\Delta t_i > 0$ (s) sorted ascending in milliseconds as $t_{(0)} \le t_{(1)} \le \dots \le t_{(N-1)}$:
$$\bar{t}_{\text{ms}} = \frac{1000}{N}\sum_{i=1}^{N}\Delta t_i, \qquad \text{FPS}_{\text{mean}} = \frac{N}{\sum_{i=1}^{N}\Delta t_i} = \frac{1000}{\bar{t}_{\text{ms}}}$$
$$P_q = t_{(\lfloor idx \rfloor)} + \left(idx - \lfloor idx \rfloor\right)\left(t_{(\lceil idx \rceil)} - t_{(\lfloor idx \rfloor)}\right), \quad idx = q(N - 1), \quad q \in \{0.50, 0.95, 0.99\}$$
$$\text{FPS}_{1\%\text{ low}} = \frac{1000}{\frac{1}{k}\sum_{j=N-k}^{N-1} t_{(j)}}, \qquad k = \max\!\left(1, \left\lceil 0.01 N \right\rceil\right)$$
**Defensible Acceptance Rule:** Every planned $T$-second scaling repetition records per-frame `Application.isFocused`, Unity Editor focus (`InternalEditorUtility.isApplicationActive`), `Application.runInBackground`, and `long_frame_over_33ms`. Genuine slow focused frames (`> 33.333 ms`) are retained and counted—never silently dropped. A run is accepted (`PASS`) only if not cancelled, `unfocusedFrameCount == 0`, `validDuration >= 0.90 * T`, `validSampleCoverage >= 95%`, and `validSampleCount >= max(30, floor(10 * T))`. All raw frame CSVs are preserved regardless of acceptance outcome.

### 2.4 Schedule Equivalence & Configuration Provenance
- **Schedule Hash:** `BenchmarkCareSchedule` canonically serializes `(id, species, duration, dt, totalTicks, initialState, light, sorted 1-based tick actions)` and computes its SHA-256 hex digest. Paired comparisons enforce matching species, `PlantConfig` parameter fingerprint, initial conditions, requested action sequences, and hashes, propagating any mismatch to `controlledComparisonStatus = "FAIL"`.
- **Configuration Provenance:** `PlantConfigProvenance.Inspect(cfg, speciesId)` hashes all 37 scalar floats + `timeScalePresets` and classifies `configSourceType` (`runtime_embedded` vs. `persistent_asset` vs. `species_asset`).

---

## 3. Code Summary & Architecture

1. **Cold-Start Runtime Initialization (`Member5RuntimeBootstrap`):**
   - Original tracked `MainGarden.unity` contains `GardenHUD` and `BenchmarkRunner` but does not yet contain `RuntimeProfiler` or `SplitViewportController` until `GardenSceneBuilder` is run post-merge. `Member5RuntimeBootstrap` runs idempotently on `AfterSceneLoad` (and on `GardenHUD.Start()` fallback), attaching missing services to a regular Play-Mode host `__Member5RuntimeServices__` (auto-destroyed on Play-Mode exit with zero Edit-Mode leaks) while reusing pre-wired components cleanly on newly built scenes.
2. **Isolated Evaluation Harness (`BenchmarkIsolationRig` + `BenchmarkRunner` + `BenchmarkExporter`):**
   - Runs completely hidden, inactive simulation instances without mutating live player state, FSM hysteresis, time scale, audio, or geometry. Two-phase transactional export prevents corrupt partial files on mid-batch I/O failure.
3. **Focus-Aware Profiler & Runtime 60x Harness (`RuntimeProfiler` + `RuntimeProfilerStats`):**
   - Pre-allocates ring, scratch sort, and `FrameTiming[2]` buffers; distinguishes genuine slow focused frames from unfocused interruptions; checks camera frustum visibility for every active scaling plant; performs a 3-frame paused warmup before real-time `1x` vs. `60x` wall-clock alignment; dispatches scheduled care directly inside `OnSimulationTicked` to bound care timing overshoot to `<= maxStep = 0.25 s` at `60x`.
4. **Synchronized Split Viewport (`SplitViewportController`):**
   - Spawns a spatially offset (`+40 m` X) right-viewport rig with cloned pot/pedestal/soil/Grow-Lamp meshes, synced Grow Lamp `SpotLight`, and independent baseline soil wetness `MaterialPropertyBlock`. Synchronizes HUD care buttons, same-frame direct `GardenInteractionController` clicks/Spacebar (via public `TotalInteractionAttempts` + `LastFeedbackMessage` mirroring with zero duplicated audio/VFX), Right-viewport direct clicks (`TryHandleRightViewportClick`), and Grow Lamp `TargetExternalLight`, recording every care event into `SplitCareSyncEvent`.
5. **Responsive uGUI Canvas Dashboard (`GardenHUD`):**
   - Programmatic `ScreenSpaceOverlay` Canvas with `CanvasScaler`, collapsible scrollable Telemetry/Controls drawers, dynamic Split-View top offset (`0` overlaps even when panels are expanded), `1.0/0.5/0.0`-labeled `192 × 56` `Texture2D` `M(t)/H(t)` chart, visibly disabled M1/M4 controls with pending notes, accurate `IsPointerOverHUD(Vector2)` hit testing, and built-in `RunLayoutValidationJson(...)`.
6. **Asset-Safe Scene Auto-Builder (`GardenSceneBuilder`):**
   - Removes broad `AssetDatabase.SaveAssets()` calls (using targeted `AssetDatabase.SaveAssetIfDirty(created)` only on newly created assets), ensures every created root object belongs strictly to the target additive scene, preserves active scene dirty state, and provides `BuildIsolatedVerificationScene(..., saveToDisk)` to prevent Unity `6000.7.0f1` URP `17.7.0` scene-save reserialization from mutating tracked `Assets/Materials/*.mat` files during automated tests.
7. **Data-Driven IEEE Plotting (`Results/generate_plots.py`):**
   - Computes every figure title, caption, status count, pruning delta, low-light drought interval, sensitivity ratio, and multi-dimensional FPS scaling group directly from actual input CSV/JSON files, with zero hardcoded conclusions.

---

## 4. Integration Contract (How Other Members Connect to My Work)

### Public APIs Exposed by Member 5
- `BaselinePlantModel`: implements Member 1's `IPlantDynamicsModel` (`Step(...)`, `ModelName`).
- `Member5RuntimeBootstrap`: `EnsureInitialized()`, `CaptureSnapshot(...)`.
- `BenchmarkRunner`: `RunAllScenarios()` (backward-compatible parameterless Legacy 6), `RunAllScenarios(BenchmarkRunOptions)`, `RunScientific10Suite(...)`, `RunLegacyRegressionSuite(...)`, `RunTimestepSensitivityStudy(...)`, `RunMatchedControlExperiments(...)`, `RunCustomScenarioForTesting(...)`, `RunCustomControlledPairForTesting(...)`, `RegisterInteractionAdapter(IInteractionBenchmarkAdapter)`.
- `RuntimeProfiler`: `CurrentFps`, `RollingMeanFps`, `MeanFrameTimeMs`, `MedianFrameTimeMs`, `P95FrameTimeMs`, `P99FrameTimeMs`, `OnePercentLowFps`, `CpuTimingAvailable`, `GpuTimingAvailable`, `MeanGpuFrameTimeMs`, `ActiveProceduralPlantCount`, `TotalActiveVertices`, `TotalActiveTriangles`, `RegisterLodAdapter(ILodControlAdapter)`, `StartScalingBenchmark(...)`, `StartRealTime60xBenchmark(...)`, `CreateExtended180sOptimalSchedule()`, `CancelBenchmark()`.
- `SplitViewportController`: `EnableSplitView()`, `DisableSplitView()`, `ToggleSplitView()`, `IsSplitActive`, `ApplySynchronizedCare(CareTool, ...)`, `ApplySynchronizedWater/Fertilize/Prune/GrowLampToggle`, `TryHandleRightViewportClick(Vector2, ...)`, `SynchronizeDirectInteractionMirror(...)`, `CareEventLog`, `OnSplitViewChanged`, `OnSynchronizedCareLogged`.
- `GardenHUD`: `ConfigureLinks(...)` (6-arg legacy signature preserved), `ConfigureExtendedLinks(RuntimeProfiler, SplitViewportController)`, `IsPointerOverHUD(Vector2)` (exact `Func<Vector2, bool>` signature for Member 3's `RegisterPointerOverUICheck`), `SetPanelsCollapsed(bool, bool)`, `ApplyResponsiveLayoutForResolution(int, int)`, `RunLayoutValidationJson(...)`.
- `GardenSceneBuilder`: `BuildCompleteGardenScene()`, `RunAutomatedBenchmarkFromMenu()` (Legacy 6 CI entry point logging `6/6 verified` strictly when all 6 pass), `RunScientificBenchmarkFromMenu()` (separate Scientific 10 Editor menu), `BuildGardenSceneToPath(...)`, `BuildIsolatedVerificationScene(...)`.

### Inputs Consumed From Teammates (Verified Against Active & Remote Branches)
- **From Member 1 (`PlantSimulation`, `PlantConfig`):** Active branch public properties, `TransitionLog`, `OnStateChanged`, `OnSimulationTicked`, `SetConfig`, `SetBaselineMode`, `SetTimeScale`, `SetPaused`, `SetExternalLight`, `ResetSimulation`, `ConfigureScenarioState`, `StepSimulation`, `ApplyWater`, `ApplyFertilizer`, `ApplyPrune`. *(Pending M1 merge: `Herb/Succulent/Orchid` `PlantConfig` assets, `RK4` solver, `PlantSaveSystem`.)*
- **From Member 2 (`ProceduralPlantMesh`):** Active branch uses `VertexCount`, `TriangleCount`, `ActiveLeafCount`, `SetSimulation`, `RebuildMeshNow`. *(Verified read-only on `origin/feat/m2-geometry`: `ActiveVertexCount`, `ActiveTriangleCount`, `CurrentLodLevel`, `LastMeshRebuildMs`, `AverageMeshRebuildMs`, `SetLodOverride(int)`, `SetSpeciesProfile(SpeciesGeometryProfile)`, `PlantVisualController.ConfigureLinks(...)`, `PlantVisualController.ApplyFoliageShaderMaterials(Material, Material, Material)`, `Foliage{Stem,Leaf,Petal}URP.mat`, `{Herb,Succulent,Orchid}GeometryProfile.asset`.)*
- **From Member 3 (`GardenInteractionController`):** Active branch uses `ActiveTool`, `TotalInteractionAttempts`, `LastFeedbackMessage`, `SelectTool`, `PerformToolAction`, `RegisterPointerOverUICheck(Func<Vector2, bool>)`, `ConfigureLinks`. *(Verified read-only on `origin/feat/m3-interaction`: `SimulateInteraction(CareTool, Vector2, bool, bool)`, `InteractionEvent`, `OnPlantSelected`, `OnInteractionLogged`, `ConfigureFeedbackVfx(CareFeedbackVFX)`, `InteractionFeedbackRig.prefab`.)*
- **From Member 4 (`DayNightCycle`, `GardenAudioManager`):** Active branch uses `GrowLampEnabled`, `GetFormattedTime()`, `ToggleGrowLamp()`, `ConfigureLinks`. *(Pending M4 merge: `WeatherMode`, `SoilWetnessController`.)*

---

## 5. Verification, Edge Cases & Quantitative Results

All Unity tests were executed programmatically via live `unity-mcp` on **Unity `6000.7.0f1` LTS** (`0` compiler errors, `0` Member 5 warnings) on an **Intel Core i7-1255U (12 logical cores, 16 GB RAM)** with **Intel Iris Xe Graphics (Direct3D 11, URP `PC_RPAsset`, `1100 × 506`, VSync OFF)** and independently cross-checked in Python `3.13.2`.

> **Evidence Scope Distinction:** Results below explicitly distinguish: (a) clean original tracked `MainGarden.unity` cold-start runtime behavior vs. temporary isolated scene-builder tests; (b) programmatic `ExecuteEvents` / API interaction verification vs. manual human input (pending student review); (c) Unity Editor Play-Mode `PRE-INTEGRATION` current-geometry performance vs. post-merge Member 2 LOD & standalone Windows IL2CPP player performance (`BLOCKED` / `UNVERIFIED`); (d) current single `DefaultPlantConfig` vs. future 3-species matrix (`BLOCKED`); and (e) genuine live Game View rendering (`1100 × 506`) vs. offscreen `RenderTexture` simulated resolution layouts (`586×501`, `1024×768`, `1366×768`, `1920×1080`).

### 5.1 Original `MainGarden.unity` Cold-Start, Geometry-Derived Stem-Base & Open-Pot Verification (Phase 10.3 — `PASS`)
- **3/3 Independent Ordinary Play Mode Cold Starts (Zero Manual Injection):** Verified across three separate Edit -> Play -> Edit cycles on untouched tracked `MainGarden.unity`. Every cold start automatically initialized `RuntimeProfiler = 1`, `SplitViewportController = 1`, `GardenHUD = 1`, `hudReferencesValid = true`, `AudioListener = 1`, `state = Seedling`, `originY = 0.7300 m`, `stemBaseY = 0.7300 m` (`Submesh0StemBaseRingCentroid`, `8` ring vertices, `dev = 0.0000 m`), `soilSurfaceY = 0.7300 m`, `wholeRendererMinY = 0.7274 m`, `checksPassed = true`, and left **0 leaked runtime objects** on all three Edit-Mode returns (`__Member5RuntimeServices__`, split rig, and scaling rigs all absent).
- **Root Cause & Resolution of Historical Phase 10.2 `coldStart3Pass = false`:** Phase 10.2's `OpenPotPresentation.cs` (line 588) and `GardenSceneBuilder.cs` (line 308) read whole-renderer `bounds.min.y` as `stemBaseY`, which includes submesh 1 leaves and petals. During severe Wilting droop (`droopAngleRad -> +0.95 rad` in `ProceduralPlantMesh.cs`), leaf tips dip below the soil surface (reported `0.6350 m` in Phase 10.2 against `0.7300 m` soil), falsely tripping the `[-0.015, +0.008] m` contact tolerance even though `spine[0]` remains anchored at `(0, 0, 0)`. Phase 10.2's historical failure is preserved; Phase 10.3 replaces both call sites with shared `OpenPotPresentation.MeasureStemBase(...)` (preferring explicit planting anchor, else computing the world-space centroid of the submesh-0 main-stem base ring via `localToWorldMatrix` while keeping `wholeRendererMinY` as a separate diagnostic).
- **Full Lifecycle, Split Left/Right, 1/3/9 Scaling & Negative Stem-Validation Matrix (`23/23` Positive PASS, `3/3` Negative Rejected):**
  - *Lifecycle States (`MainGarden` Open Pot, `soil = 0.7300 m`, `rim = 0.7600 m`, `recess = 3.0 cm`):* `Seedling` (`stemY = 0.7300 m`, `wholeMinY = 0.7274 m`, `PASS`), `Vegetative` (`0.7300 m`, `0.7255 m`, `PASS`), `Blooming` (`0.7300 m`, `0.7235 m`, `PASS`), **Genuine Wilting with drooping geometry** (`stemY = 0.7300 m`, `dev = 0.0000 m`, `wholeMinY = 0.6733 m`, `foliage_below_stem_base_by = 0.0567 m`, `PASS`), and **Recovery from Wilting** (`Budding`, `stemY = 0.7300 m`, `wholeMinY = 0.7244 m`, `PASS`).
  - *Split View Presentation (BOTH Sides Explicitly Verified):* `Split_Left_Proposed` (`Budding`, `originY = 0.7300 m`, `stemY = 0.7300 m`, `soilY = 0.7300 m`, `PASS`) and `Split_Right_Baseline` (`Budding`, `originY = 0.7300 m`, `stemY = 0.7300 m`, `soilY = 0.7300 m`, `PASS`), `AudioListener = 1`, `leftRect = (0, 0, 0.5, 1)`, `rightRect = (0.5, 0, 0.5, 1)`, symmetric open pots & Grow Lamps.
  - *`1 / 3 / 9` Potted Scaling (`13/13` PASS) & Scene Builder (`PASS`):* All `1 + 3 + 9` scaling plants verified `PotBottom = 0.0000 m` on `GardenGround`, `SoilTop = 0.5700 m`, `RimTop = 0.6000 m`, `stemY = 0.5700 m` (`dev = 0.0000 m`, `0.330 m` inter-rim clearance); `GardenSceneBuilder` verified `stemY = 0.7300 m`, `soilY = 0.7300 m`, `wholeMinY = 0.7274 m`, `StemBaseVerified = true`.
  - *Negative Stem Tests (`3/3` Properly Rejected):* Isolated test plants deliberately placed floating (`+8 cm`, `dev = +0.0800 m`), buried (`-8 cm`, `dev = -0.0800 m`), or with local mesh vertices offset (`+5 cm` while `transform.position` remained at exact `soilY = 0.7300 m`, yielding `stemY = 0.7800 m`, `dev = +0.0500 m`) were all rejected (`checksPassed = false`), confirming real geometry inspection rather than transform substitution.
  - *Real Physics Raycast Audit (`5/5 PASS`) & Geometry Budget:* `CenterPlant -> VirtualPlant`, `RecessedSoil -> PlantSoil @ y = 0.730 m`, `AnnularRim -> PotBody @ y = 0.760 m`, `PotSide -> PotBody`, `OpenAirMiss -> MISS`; `GardenInteractionController`'s serialized `PlantSoil` binding preserved (zero duplicate soil wetness writer). Per potted Blooming plant: Plant `837 v / 1,544 t` + Hollow Pot `594 v / 704 t` + Recessed Soil `133 v / 160 t` = **`1,564 v / 2,408 t`** (`21,672 t` for 9 potted plants).

### 5.2 Scientific Benchmark Suite (`DefaultPlantConfig`, `dt = 0.05 s`, 3× Reproducible Runs — `PASS`)
Summary: **9 PASS, 1 PARTIAL (`08_Accelerated_60x_Stability_Proposed`), 0 FAIL**, `0.000E+00` max diff across 3 runs, `2/2` matched schedule SHA-256 pairs `VALID`, Legacy 6 regression `6/6 PASS`.

| Scenario ID | Model | Duration (s) | Final M | Final L | Final N | Final H | Final G | Final State | Trans. | Status |
|---|---|---:|---:|---:|---:|---:|---:|---|---:|---|
| `01_Optimal_Care_Proposed` | Proposed | 260 | 0.7008 | 0.7200 | 0.6975 | 1.0000 | 1.2218 | Blooming | 3 | **PASS** |
| `02_Drought_Neglect_Proposed` | Proposed | 240 | 0.0000 | 0.8600 | 0.3370 | 0.0000 | 0.5415 | Dormant | 3 | **PASS** |
| `03_Drought_Recovery_Proposed` | Proposed | 260 | 0.2550 | 0.8000 | 0.3832 | 1.0000 | 0.9602 | Blooming | 5 | **PASS** |
| `04_Overwatering_Stress_Proposed` | Proposed | 180 | 0.9850 | 0.6500 | 0.2549 | 0.0000 | 0.1657 | Dormant | 2 | **PASS** |
| `05_Low_Light_Stress_Proposed` | Proposed | 220 | 0.6961 | 0.0400 | 0.5006 | 0.0000 | 0.0850 | Dormant | 2 | **PASS** *(matched `CTRL_05`)* |
| `06_Nutrient_Depletion_Proposed` | Proposed | 320 | 0.3788 | 0.7200 | 0.0000 | 0.0000 | 0.9533 | Dormant | 5 | **PASS** |
| `07_Pruning_Recovery_Proposed` | Proposed | 200 | 0.4108 | 0.6500 | 0.3918 | 1.0000 | 0.9840 | Blooming | 3 | **PASS** *(7/9 eff; 2/2 Prune eff)* |
| `08_Accelerated_60x_Stability_Proposed` | Proposed | 180 | 0.6982 | 0.7200 | 0.6893 | 1.0000 | 1.0146 | Blooming | 3 | **PARTIAL** *(RK4 BLOCKED)* |
| `09_Optimal_Care_Baseline` | Baseline | 260 | 0.9440 | 0.7200 | 0.9280 | 1.0000 | 1.2500 | Blooming | 3 | **PASS** *(hash = 01)* |
| `10_Overwatering_Stress_Baseline` | Baseline | 180 | 0.9888 | 0.6500 | 0.2960 | 1.0000 | 0.9381 | Blooming | 3 | **PASS** *(hash = 04)* |

- **Matched Controls, Hysteresis & Negative Tests:** Low-Light control (`05` vs `CTRL_05`, 220 s) cleanly distinguishes pre-drought `t = 120 s` illumination suppression (`G = 0.0850` vs `0.7492`) from secondary `CTRL_05` moisture stress (`138–158 s`, `184–220 s`). Nutrient control (`06` vs `CTRL_06`, 320 s) maintains `M ∈ [0.29, 0.69]`. Pruning (`07` vs `CTRL_07`, 200 s) lifts final `G` by `+33.9%` (`0.9840` vs `0.7348`; `2/2` Prune actions effective, `2` flooding waterings saturated at `M >= 0.98`). Genuine Wilting hysteresis preservation (`H = 0.455171 ∈ (0.42, 0.50)`, `Wilting`), deliberate schedule mismatch rejection (`FAIL`), and missing low-light control rejection (`FAIL`) all passed in Phase 10.1 regression.

### 5.3 Controlled Play-Mode Performance Scaling — Historical Unpotted (Phase 10.1) vs. New Potted (Phase 10.2) (`PRE-INTEGRATION`)
All campaigns ran in **Unity Editor Play Mode (`1100 × 506`, Direct3D 11, Intel Iris Xe, URP `PC_RPAsset`, VSync OFF, Expanded uGUI HUD)** with `3 balanced repetitions × (5 s warmup + 30 s measurement)` per plant count (`1, 3, 9` active Blooming plants, `100%` visible in camera frustum). Phase 10.1 historical unpotted data (**`27,218` valid frames**—corrected from the earlier `27,219` typographical count—`9/9 PASS`, `0` unfocused frames) is kept strictly separate from the **Phase 10.2 Potted campaign** (**`45,672` valid frame measurements**, `9/9 PASS`, **`0` unfocused or invalid frame measurements**, **`1` genuine focused slow frame** [`33.52 ms` in `P3_Rep2`] retained, **`3` missing GPU timing samples** across the campaign [`45,669` valid GPU samples: `1` missing in `P1_Rep2`, `2` missing in `P1_Rep3`—distinct from invalid frame timing and never converted to zero], independent Python recomputation max diff = **`6.0e-06` FPS / `5.0e-06` ms**):

| Active Potted Plants | Geometry Breakdown (Plant + Pot + Soil = Total Tris) | **Phase 10.2 Condition Avg Mean FPS** | **Phase 10.2 Condition Avg 1% Low FPS** | **Phase 10.2 Condition Avg Mean / P95 / P99 (ms)** | **Phase 10.2 Condition Avg GPU (ms)** | Historical Phase 10.1 Unpotted Avg Mean FPS *(Separate Baseline)* |
|---|---|---:|---:|---:|---:|---:|
| **1 Potted Plant** | `1,544 + 704 + 160 = 2,408 t` | **`187.90 ± 6.09`** | **`104.17 ± 3.74`** | `5.326 / 6.369 / 7.528` | **`3.321`** | `114.29 ± 5.42` *(1,544 t)* |
| **3 Potted Plants** | `4,632 + 2,112 + 480 = 7,224 t` | **`173.78 ± 4.67`** | **`98.75 ± 6.58`** | `5.757 / 6.855 / 8.003` | **`3.542`** | `106.80 ± 0.65` *(4,632 t)* |
| **9 Potted Plants** | `13,896 + 6,336 + 1,440 = 21,672 t` | **`145.72 ± 3.21`** | **`82.13 ± 1.12`** | `6.865 / 8.007 / 9.550` | **`4.262`** | `81.27 ± 3.47` *(13,896 t)* |

- **Condition Averages vs. Individual Run Observations (Phase 10.2 Potted Campaign):**
  - *Condition averages (`n = 3` per plant count):* Mean FPS `187.90` (`1p`), `173.78` (`3p`), `145.72` (`9p`); 1% Low FPS `104.17`, `98.75`, `82.13`; P99 `7.528`, `8.003`, `9.550 ms`; Mean GPU `3.321`, `3.542`, `4.262 ms`.
  - *Individual run ranges across all 9 repetitions:* Mean FPS spanned **`142.186 FPS` (`P9_Rep3`) to `193.872 FPS` (`P1_Rep1`)**; 1% Low FPS spanned **`80.975 FPS` (`P9_Rep1`) to `106.681 FPS` (`P1_Rep3`)**; P95 frame time spanned **`6.1528 ms` (`P1_Rep1`) to `8.2403 ms` (`P9_Rep3`)**; P99 frame time spanned **`7.4104 ms` (`P1_Rep1`) to `9.7352 ms` (`P9_Rep1`)**; Mean GPU time spanned **`3.2791 ms` (`P1_Rep1`) to `4.4146 ms` (`P9_Rep3`)**.
- **Cross-Campaign Note:** Although Phase 10.2 achieved higher mean FPS than historical Phase 10.1 despite rendering `+56%` more triangles per plant (`2,408` vs. `1,544`), the two campaigns differed in camera placement (`(0, 3.75, -6.15)` common framing), scene presentation (open terracotta pots with legacy pedestal/lamp hidden vs. unpotted plants), and rendered environment; **the exact cause of the FPS difference between the two campaigns has not been experimentally isolated**. The two campaigns are archived separately and never pooled. Member 2 `LOD_Auto` vs `LOD0_Forced` remains **`BLOCKED`**, and standalone `.exe` performance remains **`UNVERIFIED`**.

### 5.4 Genuine `PlantSimulation.Update()` `1x` vs. `60x` Stability — Event-Aware Discontinuity Correction (Phase 10.2)
- **Root Cause Fixed (Phase 10.1 -> Phase 10.2):** In Phase 10.1, `RunSingleRealTimePass` applied scheduled care *before* recording the tick's trajectory sample, and `ResampleToCanonicalGrid` linearly interpolated across the resulting step jump—producing a false `MaxAbsError = 0.169480` (`RMSE = 0.010647`) solely at the 6 care timestamps (`35, 60, 85, 115, 135, 165 s`, while the other 175 timestamps were `<= 0.004264`). Phase 10.2 records explicit `pre_care` and `post_care` snapshots at the exact care simulation timestamp (exported at `F7` precision), applies event-aware piecewise resampling (`ResampleToCanonicalGridEventAware`: right-continuous càdlàg at exact event timestamps, never linearly interpolating across impulses, left-continuous FSM step function), enforces 5-variable bounds (`M,L,N,H ∈ [0,1]`, `G ∈ [0, 1.25]`), enforces genuine rates (`1x ∈ [0.85, 1.15]`, `60x ∈ [45, 75]`), and **retains the strict `maxAbsError < 0.05` threshold**.
- **7/7 Synthetic Edge Cases (`PASS` in both C# and independent Python):** Verified (1) impulse strictly between measurements, (2) exact canonical timestamp càdlàg convention, (3) multiple simultaneous actions, (4) rejected care continuity, (5) no-care linear interpolation, (6) missing event snapshot rejection, and (7) deliberate `> 0.05` violation detection.
- **Real Unity Play-Mode Verification (All Independently Confirmed in Python `< 2e-6` Agreement; RK4 remains `BLOCKED`):**

| Run (Play Mode `Update()`) | Duration (s) | Grid / Scalars | `1x` Rate | `60x` Rate | Care Applied (`1x` / `60x`) | `MaxAbsError` (`< 0.05`) | Aggregate `RMSE` | Unity vs. Python Max Diff | FSM Sequence Parity | Status |
|---|---:|---|---:|---:|---|---:|---:|---:|---|---|
| **Phase 10.1 Historical *(Naive Interp.)*** | 180 | 181 / 905 | `1.000x` | `60.00x` | `6/6` / `6/6` | `0.169480` | `0.0106468` | `1.2e-06` | 4 stages match | `FAIL` *(artifact)* |
| **Phase 10.2 Short 20 s Regression** | 20 | 21 / 105 | `1.000x` | `60.08x` | `0/0` / `0/0` | **`0.004351`** | **`0.0004574`** | `1.3e-06` | Seedling | **`PASS` *(RK4 BLOCKED)*** |
| **Phase 10.2 Extended 180 s — Rep 1** | 180 | 181 / 905 | `1.000x` | `60.00x` | `6/6` / `6/6` | **`0.003991`** | **`0.0002148`** | `1.0e-06` | `Seedling->Veg->Bud->Bloom` | **`PASS` *(RK4 BLOCKED)*** |
| **Phase 10.2 Extended 180 s — Rep 2 (`F7`)** | 180 | 181 / 905 | `1.000x` | `60.00x` | `6/6` / `6/6` | **`0.004060`** | **`0.0002010`** | `1.1e-06` | `Seedling->Veg->Bud->Bloom` | **`PASS` *(RK4 BLOCKED)*** |

### 5.5 Split-Screen Input Fairness, Scene Builder Disk-Save/Reload Safety, Per-Button HUD & Data-Driven Plots
- **Split-Screen Input Fairness & 20-Cycle Audit (`PASS` programmatically):** All 11 tested paths (`HUD Water/Fertilize/Prune`, `Grow Lamp` + cloned right-viewport Grow Lamp mesh/SpotLight + open terracotta pot, `Left-Viewport Direct Click`, `Spacebar` mirror, `Tool Shortcuts`, `Camera Orbit/Zoom`, `Left/Right Viewport Clicks`, and `UI-Blocked Click`) applied identical requested inputs at matched simulation timestamps with zero duplicated audio/VFX; `20/20` rapid enable/disable cycles cleanly restored `Camera.rect = (0,0,1,1)`, `AudioListenerCount = 1`, and null baseline teardown with zero exceptions. *(Human OS mouse/keyboard verification remains pending student interactive testing.)*
- **Scene Builder Asset Safety — In-Memory 3× AND Real Disk Save/Close/Reload (`PASS`):**
  - *In-Memory Verification (`3/3 PASS`):* `BuildIsolatedVerificationScene(..., saveToDisk: false)` explicitly reports `BuildSucceeded = true`, `SaveRequested = false`, `SaveAttempted = false`, `SavedSuccessfully = false`, `ReloadAttempted = false`, `ReloadVerified = false`, `OpenPotVerified = true`, `SoilRecessedInsideOpenLip = true` (`PotBottom = 0.1600 m`, `SoilTop = 0.7300 m`, `RimTop = 0.7600 m`, `StemBase = 0.7274 m`), and **`0/28` protected repository file SHA-256 changes**.
  - *Genuine Disk Save + Close + Reload Verification (Disposable Copy Outside Repo — `PASS`):* Executed `GardenSceneBuilder.BuildIsolatedVerificationScene(..., saveToDisk: true)` via Unity `6000.7.0f1` batchmode inside a temporary disposable project copy (`_DisposableCopy`, deleted after archiving logs), followed by explicit `OpenScene(..., OpenSceneMode.Single)` reload from disk: `BuildSucceeded = true`, `SavedSuccessfully = true`, `ReloadVerified = true`, `PersistentConfigBound = true`, `OpenPotVerified = true`, `openPotMeshPresentAfterReload = true`, `soilMeshPresentAfterReload = true`, `pinkShaderCountAfterReload = 0`, `missingScriptsAfterReload = 0`, and `0/8` shared `.mat` files changed.
- **Responsive Multi-Resolution HUD (`PASS` — `20` Tested Configurations, `210` Total Per-Button Rows = `180` Enabled `PASS` + `30` `DISABLED_NOT_APPLICABLE`, `10/10` Screenshots):** Compact vertical layout adaptation eliminated `RECENT FSM TRANSITIONS` clipping at `1100×506` (`leftTelemetryFitsWithoutScroll = true` across all 5 resolutions). Genuine `EventSystem` + `GraphicRaycaster` per-button validation across all 5 resolutions (`1100×506` `RealGameView` + `586×501`, `1024×768`, `1366×768`, `1920×1080` `OffscreenRenderTexture`) in BOTH Single and Split modes (Expanded & Collapsed) achieved **`0` overlaps, `0` panel clipping, `0` text clipping, `100%` unobstructed 3D center, `0` enabled button failures (`180/180` enabled PASS rows: `16/16` enabled buttons × 10 Expanded configs + `2/2` enabled buttons × 10 Collapsed configs)**, while the `30` disabled rows (`3` controls: `BtnWeatherNA`, `BtnSaveNA`, `BtnCancelBench` × 10 Expanded configs) were explicitly classified `DISABLED_NOT_APPLICABLE`. All 10 paired Single + Split PNG screenshots were captured and visually inspected.
- **Data-Driven Plotting Pipeline & Cross-Campaign Deduplication (`PASS` — `8/8` Regression Tests):** Phase 10.3 fixed `deduplicate_and_group_scaling` in `Results/generate_plots.py` to deduplicate by composite experimental identity `(campaign_id, lod_mode, integration_stage, execution_mode, resolution, species_config_id, pot_mode, plant_count, run_id)` AFTER excluding invalid/rejected rows and with conflicting-duplicate detection. Verified `8/8` regression tests on the **real** Phase 10.1 (`114.29 / 106.80 / 81.27 FPS`) and Phase 10.2 (`187.90 / 173.78 / 145.72 FPS`) CSVs: (A) historical-then-current retains all `18` valid records in 2 series; (B) current-then-historical yields identical `18` records and means; (C) exact duplicate campaign drops `9` exact duplicates with `0` double-counting; (C2) conflicting duplicate is detected and logged; (D) rejected row before valid colliding row preserves valid evidence; (E) multiple LOD modes separate cleanly; (F) missing GPU readings remain `N/A` (never plotted as `0`); (G) distinct `campaign_id` values under otherwise identical settings retain both campaigns. All 8 paired 300-DPI PNG + Vector PDF IEEE figures plus `FIGURE_INDEX.md` are cleanly reproducible directly from the self-contained review archive via portable CLI commands (zero machine-specific paths).

### 5.6 Team CI Compatibility & Backward-Compatibility Verification (Phase 10.4 — `PASS`)
- **Unchanged Team CI Validated Against Current `origin/main` (`b32d0dd`):** Tested in an isolated disposable clone of `origin/main` overlaid strictly with Member 5's 23 files (zero edits to CI scripts, teammate files, or our real working tree):
  - `Tools/ci_guardrails.py` (full-repo and `--base-ref origin/main --branch feat/m5-eval-ui`, `ChangedFiles: 23`): **`PASS` (`Exit=0`, 0 errors across all 7 guardrails)**.
  - `Tools/run_unity_ci.ps1 -UnityPath "...\6000.7.0f1\Editor\Unity.exe"`: **`OVERALL CI STATUS: PASS` (`Exit=0`)** — `Tier-1 Static Guardrails: PASS`, `Unity 6000.7 Compile & Shaders: PASS (Exit=0, Issues=0)`, `M5 BenchmarkRunner Regression: PASS (Exit=0, 6/6=True)`, and `0` protected asset changes (`MainGarden.unity`, shared `.mat`, `DefaultPlantConfig.asset`, `Results/metrics.csv`, `Results/benchmark_summary.json` untouched).
- **MPB Coexistence (`SplitViewportController.cs`):** Added `baselineSoilRenderer.GetPropertyBlock(baselineSoilMpb)` and `baselineLampBulbRenderer.GetPropertyBlock(baselineLampBulbMpb)` prior to property updates. Verified in live Unity Play Mode that unrelated custom properties (`_M4CoexistFloatTest = 0.777` on soil, `0.888` on lamp bulb, plus custom `Vector4`) survive `SyncBaselineVisuals()` across Water + Grow Lamp toggles with zero clobbering (`soilCoexistPass = true`, `bulbCoexistPass = true`, `splitCleanTeardown = true`).
- **Benchmark Backward Compatibility & Multi-Species Guard (`BenchmarkRunner.cs`, `GardenSceneBuilder.cs`):** Parameterless `RunAllScenarios()` executes strictly the original `6` legacy regression scenarios (`6/6 PASS`, `0` untracked trajectory file created, `liveStatePreserved = true`) and remains locked to `6` scenarios on a single default config even when `3` species configs (`Herb`, `Succulent`, `Orchid`) are configured on `BenchmarkRunner` (while explicit `Scientific10` executes all `30` (`10 × 3`) scenarios). `GardenSceneBuilder.RunAutomatedBenchmarkFromMenu()` logs `"6/6 verified"` strictly when `total == 6 && passed == 6 && failed == 0 && partial == 0`; `Scientific10` remains accessible via explicit `BenchmarkRunOptions`, `RunScientific10Suite()`, `GardenHUD` (`BtnRunSciBench`), and the separate `Tools > Virtual Plant Caretaker > Run Scientific 10 Benchmark (Export Results)` Editor menu. Live Unity Console confirmed `0` errors and `0` warnings.

---

## 6. Limitations & Future Improvements

1. **Unmerged Teammate Dependencies (`BLOCKED`):**
   - *Member 1:* `HerbConfig`, `SucculentConfig`, `OrchidConfig`, `RK4` solver, and `PlantSaveSystem` (`10 × 3 = 30` matrix & `Euler vs. RK4` blocked).
   - *Member 2 (`origin/feat/m2-geometry`):* `SetLodOverride`, `CurrentLodLevel`, `LastMeshRebuildMs`, `PlantVisualController`, and `FoliageWindURP` materials (`LOD_Auto vs. LOD0_Forced` blocked).
   - *Member 3 (`origin/feat/m3-interaction`):* `SimulateInteraction(...)` and `InteractionFeedbackRig.prefab` (live raycast accuracy/latency exported explicitly as `false / N/A`).
   - *Member 4:* `WeatherMode` and `SoilWetnessController` (visibly disabled in HUD).
2. **Care-Impulse Quantization at `60x` (`<= 0.25 s`):** Without altering Member 1's `PlantSimulation.Update()` `maxStep = 0.25 s` sub-stepping loop, scheduled external care triggers in Play Mode still lag by up to `0.25 s` at `60x` (observed max `0.2484 s`); event-aware pre/post snapshotting eliminates the false interpolation discontinuity while preserving true overshoot telemetry honestly in `realtime_60x_care_log.csv`.
3. **Replaceable M5 Open-Pot Fallback:** Until Member 4 merges final terracotta planter prefabs, `OpenPotPresentation` renders `M5_OpenTerracottaPlanter_Fallback` using existing shared materials (zero new shared materials/textures/shaders/wetness writers). Once Member 4 merges pot prefabs, supply the prefab via `optionalM4PotPrefab` in `OpenPotPresentation.CreateOpenPotAssembly(...)` to switch all 4 contexts (builder, runtime, split, scaling) cleanly.
4. **Editor vs. Standalone Build:** Performance figures were collected in Unity Editor Play Mode (`1100 × 506`, DX11). Standalone Windows IL2CPP `.exe` FPS benchmarks and URP foliage shader inclusion remain **`UNVERIFIED`** until post-merge build testing.
5. **Evaluation Scope & Rubric:** Comparisons against `BaselinePlantModel` verify engineering behavior and controlled divergence—not biological realism—and no clinical/psychological claims are made. `Final_Project.pdf` was absent from the repository (`UNVERIFIED` exact professor rubric; work follows `docs/PROJECT_EXECUTION_PLAN.md`).

---

## Appendix A — PR Handoff Notes for Teammates

> **Note:** The snippets below target verified public APIs on `origin/feat/m2-geometry`, `origin/feat/m3-interaction`, and planned M1/M4 contracts. They are intentionally excluded from `feat/m5-eval-ui` to keep every branch independently compilable until team integration.

### A.1 Post-Merge Member 2 Wiring (`GardenSceneBuilder.cs` & `RuntimeProfiler.cs`)
```csharp
// 1. In GardenSceneBuilder.cs (on each plantObj after adding ProceduralPlantMesh):
PlantVisualController visualCtrl = plantObj.AddComponent<PlantVisualController>();
visualCtrl.ConfigureLinks(plantSim, proceduralPlant, dayNight, sunLight);
visualCtrl.ApplyFoliageShaderMaterials(
    AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliageStemURP.mat"),
    AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliageLeafURP.mat"),
    AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliagePetalURP.mat"));
proceduralPlant.SetSpeciesProfile(
    AssetDatabase.LoadAssetAtPath<SpeciesGeometryProfile>("Assets/Scripts/Geometry/Profiles/HerbGeometryProfile.asset"));

// 2. Post-merge ILodControlAdapter for RuntimeProfiler (unlocks LOD_Auto vs LOD0_Forced matrix):
public sealed class Member2LodAdapter : ILodControlAdapter
{
    public string AdapterName => "Member2_ProceduralLOD";
    public bool SupportsLodControl => true;
    public void SetLodOverride(Component c, int lodOverride) => ((ProceduralPlantMesh)c).SetLodOverride(lodOverride);
    public int GetCurrentLodLevel(Component c) => ((ProceduralPlantMesh)c).CurrentLodLevel;
    public bool TryGetLastMeshRebuildMs(Component c, out float ms)
    {
        ms = ((ProceduralPlantMesh)c).LastMeshRebuildMs;
        return ms >= 0f;
    }
}
// Wire at startup: runtimeProfiler.RegisterLodAdapter(new Member2LodAdapter());
```

### A.2 Post-Merge Member 3 Wiring (`GardenSceneBuilder.cs` & `BenchmarkRunner.cs`)
```csharp
// 1. In GardenSceneBuilder.cs (explicit InteractionFeedbackRig prefab + exact Func<Vector2, bool> UI guard):
GameObject vfxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Interaction/InteractionFeedbackRig.prefab");
if (vfxPrefab != null)
{
    GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(vfxPrefab, systemsObj.transform);
    interactionCtrl.ConfigureFeedbackVfx(rig.GetComponent<CareFeedbackVFX>());
}
// Exact verified signature: RegisterPointerOverUICheck(Func<Vector2, bool>)
interactionCtrl.RegisterPointerOverUICheck(screenPos => hud.IsPointerOverHUD(screenPos));

// 2. Post-merge IInteractionBenchmarkAdapter for BenchmarkRunner:
public sealed class Member3InteractionAdapter : IInteractionBenchmarkAdapter
{
    private readonly GardenInteractionController ctrl;
    private readonly Camera cam;
    private readonly PlantSimulation plant;
    public string AdapterName => "Member3_SimulateInteraction";
    public Member3InteractionAdapter(GardenInteractionController c, Camera cam, PlantSimulation p) { ctrl = c; this.cam = cam; plant = p; }
    public InteractionBenchmarkSummary RunInteractionSuite(string scenarioName)
    {
        ctrl.ResetTelemetry();
        Vector2 plantPt = cam.WorldToScreenPoint(plant.transform.TransformPoint(new Vector3(0f, 0.55f, 0f)));
        InteractionEvent validEvt = ctrl.SimulateInteraction(CareTool.Water, plantPt, bypassCooldown: true);
        InteractionEvent missEvt = ctrl.SimulateInteraction(CareTool.Water, new Vector2(8f, 8f), bypassCooldown: true);
        int okApps = validEvt.applied ? 1 : 0;
        int okRej = !missEvt.hitSuccess ? 1 : 0;
        float avgLat = (validEvt.latencyMs + missEvt.latencyMs) * 0.5f;
        return new InteractionBenchmarkSummary
        {
            measured = true, attempts = 2, successfulApplications = okApps, correctRejections = okRej,
            accuracy = (okApps + okRej) / 2f, latencyAvailable = avgLat > 0f, avgLatencyMs = avgLat
        };
    }
}
```

### A.3 Post-Merge Member 1 & Member 4 Hooks
- **Member 1 (`10 × 3 = 30` Matrix & RK4):** Once `Assets/Config/{Herb,Succulent,Orchid}Config.asset` are merged, `BenchmarkRunner` executes all 3 species cleanly; when `SetSolverMode(SolverType.RK4)` is exposed, pair Euler vs. RK4 on Scenario 08 to replace `PARTIAL` with `PASS`.
- **Member 4 (`SoilWetnessController`, Terracotta Pot Prefab & `WeatherMode`):** Pass Member 4's final pot prefab to `OpenPotPresentation.CreateOpenPotAssembly(..., optionalM4PotPrefab: m4PotPrefab)` to replace `M5_OpenTerracottaPlanter_Fallback` across builder, runtime, split, and scaling with zero schema changes; pass `soilRenderer: null` to `interactionCtrl.ConfigureLinks(...)` once `SoilWetnessController` owns soil visuals, and bind `GardenHUD`'s `Weather` button to `EnvironmentController`/`DayNightCycle`.

### A.4 Reproduction Steps (Repository Cold Start vs. Post-Merge Deployment)
1. **Repository Cold Start (Original Tracked `MainGarden.unity`, Zero Scene Edits):** Open `Unity_Project` in Unity `6000.7.0f1` -> Open `Assets/Scenes/MainGarden.unity` -> Press **Play**. `Member5RuntimeBootstrap` automatically initializes `RuntimeProfiler` and `SplitViewportController` and binds them to `GardenHUD` so **Split View**, **FPS Scaling**, and **Run Scientific 10** work immediately out of the box.
2. **Post-Merge Full Scene Deployment:** After merging M1–M4, execute `Tools > Virtual Plant Caretaker > Build Complete Garden Scene` to regenerate `MainGarden.unity` with persistent `DefaultPlantConfig.asset`, exposed soil geometry, flat `BoxCollider`s, and integrated M2/M3 assets.
3. **Regenerate All 300-DPI IEEE Figures & `FIGURE_INDEX.md` (Portable CLI — Zero Hardcoded Machine Paths):**
```bash
# From the repository root (or inside an extracted review archive via reproduce_all_figures.py):
python Results/generate_plots.py \
  --input-dir <scientific_dir> \
  --sensitivity-dir <sensitivity_dir> \
  --controls-dir <controls_dir> \
  --scaling-dir <scaling_dir> \
  --rt60x-dir <rt60x_dir> \
  --output-dir <output_figures_dir> \
  --dpi 300
```
*(Inside the self-contained Phase 10.3 review archive, run `python reproduce_all_figures.py` from the extracted archive root to regenerate all 8 paired 300-DPI PNG + Vector PDF figures solely from packaged inputs.)*

---

## AI-Assisted Development Disclosure

In accordance with the AASTMT ECE5702 academic integrity requirements (`docs/PROJECT_EXECUTION_PLAN.md` Section 2A, referencing `Final_Project.pdf` Section 08; note that `Final_Project.pdf` itself was not present in the repository), AI coding assistance (Google Antigravity) was used extensively across architecture design, C# implementation (`BenchmarkContracts.cs`, `BenchmarkIsolationRig.cs`, `BenchmarkScenarioDefinitions.cs`, `BenchmarkExporter.cs`, `BenchmarkRunner.cs`, `Member5RuntimeBootstrap.cs`, `OpenPotPresentation.cs`, `RuntimeProfilerStats.cs`, `RuntimeProfiler.cs`, `SplitViewportController.cs`, `GardenHUD.cs`, `GardenSceneBuilder.cs`), Python data-driven plotting and independent numerical validation scripts (`Results/generate_plots.py` and external verification scripts), debugging, automated live Unity `6000.7.0f1` MCP test execution, visual screenshot inspection, and technical report drafting. Automated Unity Play-Mode, Edit-Mode, and Python verification tests reported here were executed programmatically via live Unity MCP and Python CLI rather than manually clicked by the student; final human interactive review, post-merge integration with teammates' branches, standalone `.exe` build verification, and Git commit/PR submission remain pending Bassel Adel's review.
