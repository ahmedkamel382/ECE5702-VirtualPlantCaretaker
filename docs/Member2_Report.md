# Member 2 Technical Implementation Report — Ahmed Khalid (GitHub: ahmedkamel382)

- **Subsystem:** Procedural FSPM Geometry, Dynamic Mesh Optimization & URP Foliage Shader
- **Course:** AASTMT ECE5702 — Multimedia & Virtual Reality (Topic 02: *Virtual Plant Caretaker*)
- **Engine & Pipeline:** Unity 6.7 LTS (`6000.7.0f1`), Universal Render Pipeline (URP `17.7.0`), C#
- **Git Branch:** `feat/m2-geometry` (branched cleanly from `main` at `6d1a5e0`)
- **Owned Paths:** `Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/`, `Results/member2_geometry_metrics.csv`, `docs/Member2_Report.md`

---

## 1. Module Overview & Owned Files

Member 2 delivers the complete **100% custom procedural 3D botanical geometry and URP foliage rendering pipeline** for the *Virtual Plant Caretaker* Functional–Structural Plant Model (FSPM). Zero downloaded or pre-made 3D plant models are used anywhere in the system. Instead, every stem, lateral branch, arched leaf blade, closed 3D volumetric succulent wedge leaf, arching orchid inflorescence, and radial/bilateral blossom is synthesized dynamically in C# via Unity's `Mesh` API and animated on the GPU by a custom 4-pass URP 17.7.0 HLSL shader.

### Exact File Inventory (`feat/m2-geometry`)

| Path | Type | Role |
| :--- | :--- | :--- |
| `Unity_Project/Assets/Scripts/Geometry/SpeciesGeometryProfile.cs` | Created | `PlantSpeciesArchetype` enum, `PlantLodResolution` struct, `SpeciesGeometryProfile` `ScriptableObject` with `OnValidate()` bounds clamping, camera-calibrated LOD thresholds, and zero-friction `CreateRuntimePreset(...)` factory. |
| `Unity_Project/Assets/Scripts/Geometry/ProceduralPlantMesh.cs` | Modified (Upgraded) | Zero-GC FSPM procedural mesh engine supporting 3 distinct botanical silhouettes, parallel-transport quaternion tubes, golden-angle phyllotaxis, turgor droop, phototropism, chlorophyll/chlorosis/drought/root-rot vertex colors, `UV3` wind-anchor encoding, 3-level LOD, stopwatch profiling, and M3 canopy anchor properties/events. |
| `Unity_Project/Assets/Scripts/Geometry/PlantVisualController.cs` | Created | Runtime bridge applying frame-rate-independent EMA smoothing, conflict-safe `MaterialPropertyBlock` updates (`GetPropertyBlock` before write), decaying `TriggerCareImpulse(...)` foliage rustle, live solar phototropism direction tracking, and automatic runtime URP foliage material provisioning. |
| `Unity_Project/Assets/Shaders/FoliageWindURP.shader` | Created | Custom 4-pass URP 17.7.0 HLSL shader (`VirtualPlantCaretaker/URP/FoliageWindLit`) with shared `UV3`-weighted wind/flutter/care-impulse vertex displacement, analytical finite-difference normal perturbation, main + additional URP lights (Grow Lamp compatible), backlit subsurface translucency, double-sided normal flipping, and synchronized `ShadowCaster`, `DepthOnly`, and `DepthNormals` passes. |
| `Unity_Project/Assets/Scripts/Geometry/Editor/GeometryVerificationUtility.cs` | Created | Editor menu asset builder (`Tools > Virtual Plant Caretaker > Member 2 > ...`) and batchmode-callable 5-suite verification harness (assets/shader, 54-config geometry matrix, EMA/MPB preservation, read-only `MainGarden.unity` smoke test, and 6/6 team `BenchmarkRunner` regression check). |
| `Unity_Project/Assets/Scripts/Geometry/Profiles/HerbGeometryProfile.asset` | Generated | Canonical serialized geometry & LOD profile for **Sunburst Herb**. |
| `Unity_Project/Assets/Scripts/Geometry/Profiles/SucculentGeometryProfile.asset` | Generated | Canonical serialized geometry & LOD profile for **Desert Succulent**. |
| `Unity_Project/Assets/Scripts/Geometry/Profiles/OrchidGeometryProfile.asset` | Generated | Canonical serialized geometry & LOD profile for **Shade Orchid**. |
| `Unity_Project/Assets/Shaders/Materials/FoliageStemURP.mat` | Generated | URP `FoliageWindLit` material for Submesh 0 (Stem/Caudex/Inflorescence). |
| `Unity_Project/Assets/Shaders/Materials/FoliageLeafURP.mat` | Generated | URP `FoliageWindLit` material for Submesh 1 (Leaves/Volumetric Rosette/Strap Leaves). |
| `Unity_Project/Assets/Shaders/Materials/FoliagePetalURP.mat` | Generated | URP `FoliageWindLit` material for Submesh 2 (Flower Receptacle, Petals & Orchid Labellum). |
| `Results/member2_geometry_metrics.csv` | Generated | Complete verified 54-row quantitative matrix (3 species $\times$ 6 FSM states $\times$ 3 LODs) with vertex/triangle counts, canopy dimensions, rebuild latency, normal error, and anchor checks. |
| `docs/Member2_Report.md` | Modified | This technical report, integration contract, verified metrics, limitations, and AI disclosure. |

### Explicitly Not Modified
- `Unity_Project/Assets/Scenes/MainGarden.unity` (zero edits; verified read-only during Suite 4).
- Member 1 (`Assets/Scripts/Simulation/`), Member 3 (`Assets/Scripts/Interaction/`, `Assets/Prefabs/Interaction/`, `docs/Member3_Report.md`), Member 4 (`Assets/Scripts/Environment/`), and Member 5 (`Assets/Scripts/Evaluation/`, `Assets/Scripts/UI/`, `Assets/Scripts/Editor/GardenSceneBuilder.cs`, `Results/metrics.csv`, `Results/benchmark_summary.json`, `Assets/Materials/Plant*Mat.mat`).

---

## 2. Technical Design, Equations & Course Theory Links

### 2.1 Golden-Angle Phyllotaxis & Multi-Species Botanical Silhouettes (Lectures 2 & 3)

All three species distribute lateral organs (branches, stem leaves, fleshy rosette wedges, and basal strap leaves) using canonical botanical spiral phyllotaxis:

$$\theta_i = i \cdot \phi_{\text{gold}}, \qquad \phi_{\text{gold}} = 360^\circ\!\left(1 - \frac{1}{\varphi}\right) \approx 137.508^\circ \approx 2.39996\text{ rad}$$

Each `PlantSpeciesArchetype` produces a distinct procedural topology using the same 3-submesh contract (`0 = Stem`, `1 = Leaves`, `2 = Petals`):
1. **Sunburst Herb (`SunburstHerb`):** Upright monopodial cubic Bézier main stem, phyllotactic quadratic Bézier lateral branches, arched lanceolate V-folded leaf blades (with separate back-face vertex buffers so `RecalculateNormals()` produces strictly unit-length normals on both sides), and a terminal radial flower crown emerging across `Budding` $\rightarrow$ `Blooming`.
2. **Desert Succulent (`DesertSucculent`):** Short thick basal caudex surrounded by a Fibonacci rosette of **closed 3D volumetric fleshy wedge leaves** (6-vertex hexagonal cross-section rings with slightly concave upper face, rounded convex keel underside, closed pointed apex, and closed basal cap—never paper-thin planes) that plump and spread when hydrated and curl inward under drought, topped by an emerging central bloom spire during `Budding` $\rightarrow$ `Blooming`.
3. **Shade Orchid (`ShadeOrchid`):** Compact basal crown with broad arching strap leaves, a slender arching cubic Bézier inflorescence stalk curving toward `DominantLightDir`, and **bilateral symmetrical orchid blossoms** along upper floral nodes consisting of 3 outer sepals ($90^\circ, -142^\circ, -38^\circ$), 2 broad lateral petals ($18^\circ, 162^\circ$), and 1 contrasting forward-curved labellum lip (`LabellumAccentColor`).

### 2.2 Bézier Spines & Parallel-Transport Quaternion Tube Frames (Lectures 3 & 7)

Main stems, arching orchid stalks, and lateral branches are evaluated along cubic or quadratic Bézier curves:

$$\mathbf{B}_3(t) = (1-t)^3 \mathbf{P}_0 + 3(1-t)^2 t \mathbf{P}_1 + 3(1-t) t^2 \mathbf{P}_2 + t^3 \mathbf{P}_3, \quad t \in [0, 1]$$

To sweep circular cross-sections along curved 3D spines without Euler gimbal lock or Frenet–Serret torsion flips (Lecture 7), an orthonormal frame $(\mathbf{T}_i, \mathbf{N}_i, \mathbf{B}_i)$ is propagated incrementally using minimum-arc quaternion rotations:

$$\mathbf{q}_i = \operatorname{FromToRotation}(\mathbf{T}_{i-1}, \mathbf{T}_i), \qquad \mathbf{N}_i = \operatorname{normalize}\!\Big(\mathbf{q}_i \mathbf{N}_{i-1} - \big((\mathbf{q}_i \mathbf{N}_{i-1}) \cdot \mathbf{T}_i\big)\mathbf{T}_i\Big), \qquad \mathbf{B}_i = \mathbf{T}_i \times \mathbf{N}_i$$

Each ring vertex $s \in \{0, \dots, S\}$ at radial angle $\psi_s = 2\pi s / S$ is placed at $\mathbf{P}_i + r(t_i)(\cos\psi_s\,\mathbf{N}_i + \sin\psi_s\,\mathbf{B}_i)$ where $r(t_i)$ follows the species `AnimationCurve` taper profile.

### 2.3 Physiological Coupling: Turgor Droop, Phototropism & Stress Pigmentation (Lectures 2 & 5)

- **Turgor Droop Angle:** Driven continuously by moisture $M \in [0, 1]$ and health $H \in [0, 1]$, plus a hypoxia sag term when waterlogged ($M > 0.85$):
  $$\alpha_{\text{droop}}(M, H) = \alpha_{\max}\,\operatorname{clip}\!\Big(1 - 0.65\,M - 0.35\,H + 0.25\,\operatorname{invLerp}(0.85, 1.0, M),\; 0,\; 1\Big)$$
- **Phototropism Curvature:** Upper stem Bézier control points $\mathbf{P}_1, \mathbf{P}_2, \mathbf{P}_3$ deflect horizontally toward local-space `DominantLightDir` scaled by `PhototropismBendStrength`.
- **Physiological Vertex Tinting:** Per-vertex `Color` blends four distinct biological states so visual depth and health cues remain immediately legible (Lecture 5):
  - Healthy emerald chlorophyll (`HealthyLeafColor`)
  - Chlorosis yellowing under nutrient deficit ($N < 0.45$, `ChlorosisLeafColor`)
  - Drought browning under low moisture/health (`DroughtLeafColor`)
  - Overwatering root-rot olive-brown ($M > 0.85$, `RootRotLeafColor`)

### 2.4 Custom 4-Pass URP 17.7.0 Wind Shader & Normal Perturbation (Lectures 3 & 5)

`FoliageWindURP.shader` (`VirtualPlantCaretaker/URP/FoliageWindLit`) reads per-vertex `UV3` (`TEXCOORD3`):
- `UV3.x` $= w \in [0, 1]$: strict anchor weight (`0.0` at soil root and stem–branch junctions, ramping smoothly to `1.0` at leaf and petal tips, with exact continuity at branch-to-leaf and stalk-to-blossom joints so organs never detach).
- `UV3.y` $= \phi_{\text{organ}} \in [0, 1)$: per-organ phase offset for asynchronous breeze motion.

In object space, shared function `ComputeWindDisplacementOS` applies a primary low-frequency gust, secondary high-frequency tip flutter, arc-length-preserving vertical dip, and decaying care-impulse rustle (`_CareImpulseStrength`):

$$\Delta \mathbf{p}_{\text{OS}}(\mathbf{p}, w, \phi) = w^2 A_{\text{wind}}\big(\sin(\Omega)\,\hat{\mathbf{d}}_{\text{wind}} + \beta\cos(\Omega_{\perp})\,\hat{\mathbf{d}}_{\perp}\big) + w\,I_{\text{care}}\,\mathbf{r}(t, \phi)$$

To preserve crisp specular and diffuse shading under bending (Lecture 3), object-space normals are perturbed via finite-difference shear gradient $\partial \Delta \mathbf{p}_{\text{OS}} / \partial y$:

$$\mathbf{n}'_{\text{OS}} = \operatorname{normalize}\!\left(\mathbf{n}_{\text{OS}} - 0.35\,w\,\left[\frac{\partial \Delta p_x}{\partial y},\; 0,\; \frac{\partial \Delta p_z}{\partial y}\right]^T\right)$$

All four URP passes—`UniversalForward` (main directional light + URP shadows + additional lights for M4's Grow Lamp + spherical harmonics ambient + backlit subsurface translucency + `IS_FRONT_VFACE` double-sided normal flip), `ShadowCaster`, `DepthOnly`, and `DepthNormals`—invoke the identical `ComputeWindDisplacementOS` function so foliage, cast shadows, and Unity 6 URP depth/normal prepasses remain 100% synchronized.

### 2.5 Exponential Moving Average (EMA) Visual Smoothing (Lecture 1)

`PlantVisualController` filters sudden care impulses and `60x` simulation ticks via frame-rate-independent exponential smoothing with time constant $\tau = 0.35\text{ s}$:

$$x_{\text{disp}}(t + \Delta t) = x_{\text{disp}}(t) + \left(1 - e^{-\Delta t / \tau}\right)\big(x_{\text{sim}}(t) - x_{\text{disp}}(t)\big)$$

Care-action rustle impulses decay exponentially ($I(t+\Delta t) = I(t)e^{-\lambda \Delta t}$ with $\lambda = 3.2\text{ s}^{-1}$).

---

## 3. Code Summary, Zero-GC Optimization & Camera-Calibrated LOD

- **`SpeciesGeometryProfile`:** Data-driven `ScriptableObject` with `OnValidate()` range clamping and monotonic LOD enforcement. Distance thresholds were calibrated directly against Member 3's audited `CameraOrbitController.cs` (`minDistance = 1.6 m`, Close-Up `defaultDistance = 3.2 m`, Overview `2.0–5.5 m`, `maxDistance = 5.5 m`):
  - **LOD0 (High):** $d \le 6.5\text{ m}$ — guarantees full botanical detail across **both** Close-Up and Overview modes.
  - **LOD1 (Medium):** $6.5\text{ m} < d \le 12.0\text{ m}$ — mid-far greenhouse framing.
  - **LOD2 (Low):** $d > 12.0\text{ m}$ — distant / multi-plant stress testing.
- **Zero-GC Dynamic GPU Buffers (`ProceduralPlantMesh`):** Calls `proceduralMesh.MarkDynamic()` once at initialization; reuses pre-allocated `List<Vector3>`, `List<Vector2>`, `List<Vector4>`, `List<Color>`, `List<int>`, and spine scratch lists via `.Clear()` (zero per-rebuild array allocations). Uploads with `SetVertices`, `SetUVs(0, ...)`, `SetUVs(3, ...)`, `SetColors`, `SetTriangles(..., calculateBounds: false)`, `RecalculateNormals()`, `RecalculateBounds()`. Dirty-threshold throttling (`rebuildEpsilon = 0.004`) eliminates redundant CPU rebuilds in steady state while GPU wind runs every frame at near-zero CPU cost.
- **Conflict-Safe `MaterialPropertyBlock` (`PlantVisualController`):** Always calls `meshRenderer.GetPropertyBlock(propertyBlock)` prior to setting shader uniforms (`_WindStrength`, `_WindDirection`, `_WindFrequency`, `_WindTurbulence`, `_CareImpulseStrength`, `_CareImpulseDirection`, `_HealthFactor`, `_MoistureFactor`, `_SubsurfaceIntensity`), preserving any external properties written by teammates. Legacy `URP/Lit` materials in unmodified `MainGarden.unity` remain fully supported via fallback submesh color blocks when `FoliageWindLit` is not bound.

---

## 4. Integration Contract (How Other Members Connect to Member 2)

### Public API Exposed by Member 2

| Class | Member / Signature | Consumer(s) | Purpose |
| :--- | :--- | :--- | :--- |
| `ProceduralPlantMesh` | `VertexCount`, `TriangleCount`, `ActiveLeafCount`, `ActiveBranchCount`, `CurrentBloomFactor`, `RebuildMeshNow()`, `SetSimulation(PlantSimulation)` | M3, M5 (`GardenHUD`, `BenchmarkRunner`, `GardenSceneBuilder`) | 100% backwards-compatible baseline API; 3 submeshes (`0=Stem`, `1=Leaves`, `2=Petals`). |
| `ProceduralPlantMesh` | `ActiveVertexCount`, `ActiveTriangleCount`, `CurrentLodLevel`, `LodOverride`, `SetLodOverride(int)`, `LastMeshRebuildMs`, `AverageMeshRebuildMs`, `TotalMeshRebuilds` | M5 (`RuntimeProfiler`, `BenchmarkRunner`, `GardenHUD`) | Live LOD control (`-1` auto, `0/1/2` manual) and stopwatch-measured rebuild latency (ms). |
| `ProceduralPlantMesh` | `SpeciesArchetype`, `SpeciesProfile`, `SetSpecies(PlantSpeciesArchetype)`, `SetSpeciesProfile(SpeciesGeometryProfile)`, `SetPhototropismDirection(Vector3)` | M1, M4, M5 | Runtime species switching and solar/grow-lamp phototropism vector input. |
| `ProceduralPlantMesh` | `CanopyBoundsLocal`, `CanopyBoundsWorld`, `CanopyTopLocal`, `CanopyTopWorld`, `CanopyCenterWorld`, `PotFootprintRadius`, `event Action<ProceduralPlantMesh> OnMeshRebuilt` | M3 (`GardenInteractionController`, `CareFeedbackVFX`, `CameraOrbitController`) | Exact species-aware canopy heights, centers, and footprints for raycast colliders, burst VFX anchors, and Close-Up camera framing. |
| `PlantVisualController` | `ConfigureLinks(PlantSimulation, ProceduralPlantMesh, DayNightCycle, Light)`, `ApplyFoliageShaderMaterials(Material, Material, Material)`, `EnsureFoliageMaterialsApplied()` | M5 (`GardenSceneBuilder`) | Explicit scene wiring OR automatic Play-mode provisioning of `FoliageWindURP` materials with zero scene edits. |
| `PlantVisualController` | `TriggerCareImpulse(float intensity, Vector3 worldDirection)` | M3 (`GardenInteractionController` / `OnCareFeedbackTriggered`) | Triggers a decaying organic foliage rustle when Water, Fertilize, or Prune is applied (also auto-triggers on simulation moisture/nutrient/health spikes). |
| `PlantVisualController` | `SetWindParameters(float strength, Vector3 direction)`, `SetPhototropismOverride(Vector3?)`, `SnapVisualsToSimulation()`, `StepVisuals(float dt)` | M1, M4, M5 | Wind/weather coupling from M4 and deterministic stepping for automated tests. |

### Teammate Handoff Notes (Aligned with Audited `origin/feat/m3-interaction`)

- **Member 1 (Roaa — `feat/m1-simulation`):** Member 2 reads `NormalizedGrowth`, `Growth`, `Moisture`, `Nutrients`, `Health`, `CurrentState`, `Config.buddingGrowthThreshold`, `Config.bloomingGrowthThreshold`, and subscribes to `OnSimulationTicked`. When M1 adds `DominantLightDir` or multi-species configs, pass the vector into `visualController.SetPhototropismOverride(...)` and pair each species with `HerbGeometryProfile.asset`, `SucculentGeometryProfile.asset`, or `OrchidGeometryProfile.asset`.
- **Member 3 (Omar — `feat/m3-interaction`, audited against Appendix A):**
  - **Zero MPB conflict:** Confirmed Omar's `GardenInteractionController.UpdateSoilVisuals()` writes `_BaseColor`/`_Color` exclusively to `soilRenderer`, and `CareFeedbackVFX` writes exclusively to its ring renderers; Member 2's `PlantVisualController` operates exclusively on the plant `MeshRenderer` with `GetPropertyBlock` preservation.
  - **Camera-LOD alignment:** M2's `lod0MaxDistance = 6.5 m` strictly encloses Omar's `CameraOrbitController` Close-Up (`1.6–3.2 m`) and Overview (`2.0–5.5 m`) bounds so interactive viewing always renders at `LOD0`.
  - **Optional M3 hook:** Subscribe `OnCareFeedbackTriggered` (or call `selectedPlant.GetComponent<PlantVisualController>()?.TriggerCareImpulse(0.75f, hitNormal)`) for instant directional rustle on click; M2 already auto-triggers rustles on moisture/nutrient/health spikes even before explicit wiring.
  - **Canopy anchors:** `CareFeedbackVFX` and `CameraOrbitController` can read `ProceduralPlantMesh.CanopyTopWorld` and `CanopyCenterWorld` to adapt burst spawn heights cleanly between low `DesertSucculent` (`0.11–0.63 m`) and tall `SunburstHerb` (`1.29 m`) / `ShadeOrchid` (`1.13 m`).
- **Member 4 (Hazem — `feat/m4-environment`):** Call `visualController.SetWindParameters(windStrength, windDir)` from `DayNightCycle`/weather updates. `FoliageWindURP.shader` compiles `#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS`, so M4's overhead `GrowLampSpotLight` illuminates foliage automatically.
- **Member 5 (Bassel — `feat/m5-eval-ui`):**
  - Existing `MainGarden.unity` runs out of the box with zero required changes.
  - To wire Member 2 explicitly in `GardenSceneBuilder.cs` (1–3 lines on `plantObj`):
    ```csharp
    PlantVisualController visualCtrl = plantObj.AddComponent<PlantVisualController>();
    visualCtrl.ConfigureLinks(plantSim, proceduralPlant, dayNight, sunLight);
    visualCtrl.ApplyFoliageShaderMaterials(
        AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliageStemURP.mat"),
        AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliageLeafURP.mat"),
        AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliagePetalURP.mat"));
    ```
  - Read `proceduralPlant.ActiveVertexCount`, `ActiveTriangleCount`, `CurrentLodLevel`, `LastMeshRebuildMs`, and `AverageMeshRebuildMs` in `GardenHUD` and `RuntimeProfiler`.

---

## 5. Verification, Edge Cases & Quantitative Results

### Verification Environment & 5-Suite Automated Harness
Executed in Unity `6000.7.0f1` (`-batchmode -nographics -quit -executeMethod VirtualPlantCaretaker.Geometry.Editor.GeometryVerificationUtility.RunBatchVerification`), URP `17.7.0`, Windows:

| Suite | Scope Verified | Result |
| :--- | :--- | :--- |
| **Compilation & Shader Gate** | All M2 C# scripts + `FoliageWindURP.shader` compiled in Unity `6000.7.0f1` | **PASS** — `0` C# errors, `0` C# warnings, `0` shader errors |
| **Suite 1 — Asset & Shader Integrity** | Reloaded 3 `.asset` profiles & 3 `.mat` files by GUID; verified `ShaderUtil.ShaderHasError == false` & all 4 URP passes (`UniversalForward`, `ShadowCaster`, `DepthOnly`, `DepthNormals`); verified LOD0 covers `[1.6 m..5.5 m]` | **PASS** |
| **Suite 2 — 54-Config Geometry Matrix** | 3 species $\times$ 6 FSM states $\times$ 3 LODs: non-empty 3-submesh mesh, 0 `NaN`/`Inf`, valid indices, unit-length normals ($\max|1-\|\mathbf{n}\|| \le 0.05$), `UV3.x` $\in [0,1]$, soil-base stem `UV3.x == 0`, valid canopy bounds, monotonic LOD reduction | **PASS — 54 / 54** (observed $\max|1-\|\mathbf{n}\|| = 0.000000$) |
| **Suite 3 — Visual Controller & MPB** | EMA step convergence with 0 `NaN`s, `TriggerCareImpulse` peak + monotonic decay to `0`, sentinel MPB property (`42.125`) 100% preserved after updates | **PASS** |
| **Suite 4 — Read-Only `MainGarden.unity` Smoke Test** | Opened `MainGarden.unity` read-only (never saved); 0 missing scripts across all GameObjects; attached `PlantVisualController` + `FoliageWindURP` materials on cloned plant across all 3 species at `1x` & `60x` ticks | **PASS** — `0` missing scripts, `0` runtime errors/exceptions |
| **Suite 5 — Team `BenchmarkRunner` Regression** | Executed existing team `BenchmarkRunner.RunAllScenarios()` and restored M5 result files byte-for-byte | **PASS — 6 / 6** scenarios verified |

### Measured Quantitative Summary (Blooming Peak Maturity — Verbatim from `Results/member2_geometry_metrics.csv`)

| Species Archetype | LOD0 Verts / Tris | LOD1 Verts / Tris (% Tri Reduction) | LOD2 Verts / Tris (% Tri Reduction) | Canopy Height / Width (LOD0) | Warm Rebuild Mean / Max (LOD0, 20 runs) | Max Normal Error |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Sunburst Herb** | `2,242` / `2,966` | `1,325` / `1,598` (`-46.1%`) | `428` / `420` (`-85.8%`) | `1.291 m` / `1.514 m` | **`0.9268 ms`** / `1.1812 ms` | `0.000000` |
| **Desert Succulent** | `1,161` / `1,782` | `724` / `1,066` (`-40.2%`) | `452` / `632` (`-64.5%`) | `0.625 m` / `0.478 m` | **`0.8069 ms`** / `1.7958 ms` | `0.000000` |
| **Shade Orchid** | `1,199` / `1,467` | `691` / `778` (`-47.0%`) | `327` / `320` (`-78.2%`) | `1.127 m` / `1.026 m` | **`0.7056 ms`** / `2.3577 ms` | `0.000000` |

### Measured Growth-Stage Progression at LOD0 (Verbatim from `Results/member2_geometry_metrics.csv`)

| FSM State | Sunburst Herb (Verts / Tris / Leaves / Height) | Desert Succulent (Verts / Tris / Leaves / Height) | Shade Orchid (Verts / Tris / Leaves / Height) |
| :--- | :---: | :---: | :---: |
| **Seedling** | `336` / `488` / `4` / `0.325 m` | `351` / `568` / `8` / `0.107 m` | `299` / `459` / `2` / `0.309 m` |
| **Vegetative** | `822` / `1,132` / `12` / `0.624 m` | `573` / `928` / `14` / `0.146 m` | `359` / `539` / `3` / `0.540 m` |
| **Budding** | `1,520` / `1,998` / `19` / `1.006 m` | `976` / `1,482` / `19` / `0.490 m` | `959` / `1,195` / `4` / `0.797 m` |
| **Blooming** | `2,242` / `2,966` / `30` / `1.291 m` | `1,161` / `1,782` / `24` / `0.625 m` | `1,199` / `1,467` / `5` / `1.127 m` |
| **Wilting** | `1,470` / `1,934` / `18` / `0.875 m` | `939` / `1,422` / `18` / `0.441 m` | `779` / `1,003` / `4` / `0.676 m` |
| **Dormant** | `1,277` / `1,676` / `15` / `0.716 m` | `865` / `1,302` / `16` / `0.319 m` | `599` / `811` / `4` / `0.588 m` |

*Edge case caught and resolved during automated verification:* During the initial Suite 2 run, `DesertSucculent`'s volumetric wedge taper evaluated `Mathf.Pow(Mathf.Sin(Mathf.PI), 0.70f)`, which produced `NaN` in IEEE-754 arithmetic when `Mathf.Sin(Mathf.PI)` returned `-8.74e-8f`. Clamping the sine profile non-negative before `Mathf.Pow(...)` resolved all 18 succulent configurations cleanly (`54/54 PASS`, `0.000000` normal error).

---

## 6. Known Limitations & Future Improvements

1. **No Inter-Leaf Self-Collision Solver:** Phyllotaxis angular separation ($137.508^\circ$) minimizes overlap naturally, but extreme drought droop or tight succulent rosette tiers can allow neighboring leaf tips to interpenetrate slightly; resolving exact pairwise mesh intersections at runtime would exceed real-time CPU budgets.
2. **Analytical Backlit Translucency vs. Physical Subsurface Scattering:** `FoliageWindURP.shader` computes a view-dependent backlit subsurface approximation rather than ray-traced or thickness-map diffusion subsurface scattering, trading physical light transport accuracy for deterministic URP performance.
3. **Single-Order Procedural Branching Depth Cap:** `SunburstHerb` models primary stem + secondary phyllotactic lateral branches (order 1) and `ShadeOrchid` models a single arching inflorescence stalk; higher-order recursive woody branching (e.g., L-system trees) is out of scope for potted desktop houseplants.
4. **CPU Mesh Rebuilds Remain Synchronous on the Main Thread:** Although warm LOD0 rebuilds average only `0.71–0.93 ms` and are dirty-throttled, scaling to hundreds of simultaneously growing plants would benefit from Unity's `Mesh.AllocateWritableMeshData` with Burst/Job System parallelization.
5. **No Clinical Claims:** Consistent with AASTMT ECE5702 Topic 02 guidelines, visual smoothness, organic wind motion, and botanical coloration are evaluated purely on technical correctness, visual legibility, and frame-time cost—no clinical stress-reduction claims are made.

---

## 7. AI-Assisted Development Disclosure (Per `Final_Project.pdf` Section 08)

In accordance with the AASTMT ECE5702 Academic Integrity guidelines (`Final_Project.pdf`, Section 08), AI coding assistance (Google Antigravity) was used to help draft, structure, and refactor the C# procedural geometry modules (`SpeciesGeometryProfile.cs`, `ProceduralPlantMesh.cs`, `PlantVisualController.cs`, `GeometryVerificationUtility.cs`), the custom 4-pass URP HLSL foliage shader (`FoliageWindURP.shader`), and this technical report. All botanical equations, shader passes, integration contracts, and edge-case fixes were reviewed and verified directly inside Unity `6000.7.0f1` via automated batchmode compilation, 54-configuration geometric assertions, `MainGarden.unity` smoke testing, and the team `BenchmarkRunner` regression suite. All reported quantitative metrics are verbatim outputs measured directly from `Results/member2_geometry_metrics.csv`.
