# Member 2 Technical Implementation Report — Ahmed Khalid (GitHub: ahmedkamel382 | ID: 231005397)

- **Subsystem:** Procedural FSPM Geometry, Dynamic Mesh Optimization & URP Foliage Shader
- **Course:** AASTMT ECE5702 — Multimedia & Virtual Reality (Topic 02: *Virtual Plant Caretaker*)
- **Engine & Pipeline:** Unity 6.7 LTS (`6000.7.0f1`), Universal Render Pipeline (URP `17.7.0`, `PC_Renderer.asset` Forward+ `m_RenderingMode: 2`), C#
- **Git Branch:** `feat/m2-geometry` (branched cleanly from `main` at `6d1a5e0`)
- **Owned Paths:** `Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/`, `Results/member2_geometry_metrics.csv`, `docs/Member2_Report.md`

---

## 1. Module Overview & Owned Files

Member 2 delivers the complete **100% custom procedural 3D botanical geometry and URP foliage rendering pipeline** for the *Virtual Plant Caretaker* Functional–Structural Plant Model (FSPM). Zero downloaded or pre-made 3D plant models are used anywhere in the system. Instead, every stem, lateral branch, arched leaf blade, closed 3D volumetric succulent wedge leaf, arching orchid inflorescence, and radial/bilateral blossom is synthesized dynamically in C# via Unity's `Mesh` API and animated on the GPU by a custom 4-pass URP 17.7.0 HLSL shader supporting both Forward and Forward+ (`_CLUSTER_LIGHT_LOOP`) rendering paths.

### Exact File Inventory (`feat/m2-geometry`)

| Path | Type | Role |
| :--- | :--- | :--- |
| `Unity_Project/Assets/Scripts/Geometry/SpeciesGeometryProfile.cs` | Created | `PlantSpeciesArchetype` enum, `PlantLodResolution` struct, `SpeciesGeometryProfile` `ScriptableObject` with `OnValidate()` bounds clamping, camera-calibrated LOD thresholds, and zero-friction `CreateRuntimePreset(...)` factory. |
| `Unity_Project/Assets/Scripts/Geometry/ProceduralPlantMesh.cs` | Modified (Upgraded) | Zero-GC FSPM procedural mesh engine supporting 3 distinct botanical silhouettes, parallel-transport quaternion tubes, golden-angle phyllotaxis, turgor droop with outer pot-rim ring clearance (`>= 0.062 m`), phototropism, chlorophyll/chlorosis/drought/root-rot vertex colors, `UV3` wind-anchor encoding, separate exact canopy anchors vs. wind-padded `Mesh.bounds`, smart `CapsuleCollider` sync, Play-Mode `PlantVisualController` auto-provisioning, 3-level LOD, and stopwatch profiling. |
| `Unity_Project/Assets/Scripts/Geometry/PlantVisualController.cs` | Created | Runtime bridge applying frame-rate-independent EMA smoothing, conflict-safe `MaterialPropertyBlock` updates (`GetPropertyBlock` before write), decaying `TriggerCareImpulse(...)` + 1-line `HandleExternalCareImpulse(...)` foliage rustle, live solar phototropism direction tracking, and idempotent runtime URP foliage material provisioning. |
| `Unity_Project/Assets/Shaders/FoliageWindURP.shader` | Created | Custom 4-pass URP 17.7.0 HLSL shader (`VirtualPlantCaretaker/URP/FoliageWindLit`) with shared `UV3`-weighted wind/flutter/care-impulse vertex displacement, analytical finite-difference normal perturbation, Forward & Forward+ (`_CLUSTER_LIGHT_LOOP` + `LIGHT_LOOP_BEGIN`/`LIGHT_LOOP_END`) additional lights (Grow Lamp compatible on `PC_Renderer.asset`), backlit subsurface translucency, `Cull Back` single-pass backface efficiency across all 4 passes, and synchronized `ShadowCaster`, `DepthOnly`, and `DepthNormals` passes. |
| `Unity_Project/Assets/Scripts/Geometry/Editor/GeometryVerificationUtility.cs` | Created | Editor menu asset builder (`Tools > Virtual Plant Caretaker > Member 2 > ...`) and batchmode-callable 5-suite verification harness (assets/shader/Forward+/`Cull Back`, 54-config geometry matrix + wind bounds + droop clearance + collider sync, EMA/MPB preservation, read-only `MainGarden.unity` smoke test + auto-provisioning, and 6/6 team `BenchmarkRunner` regression check). |
| `Unity_Project/Assets/Scripts/Geometry/Profiles/HerbGeometryProfile.asset` | Generated | Canonical serialized geometry & LOD profile for **Sunburst Herb**. |
| `Unity_Project/Assets/Scripts/Geometry/Profiles/SucculentGeometryProfile.asset` | Generated | Canonical serialized geometry & LOD profile for **Desert Succulent**. |
| `Unity_Project/Assets/Scripts/Geometry/Profiles/OrchidGeometryProfile.asset` | Generated | Canonical serialized geometry & LOD profile for **Shade Orchid**. |
| `Unity_Project/Assets/Shaders/Materials/FoliageStemURP.mat` | Generated | URP `FoliageWindLit` material for Submesh 0 (Stem/Caudex/Inflorescence). |
| `Unity_Project/Assets/Shaders/Materials/FoliageLeafURP.mat` | Generated | URP `FoliageWindLit` material for Submesh 1 (Leaves/Volumetric Rosette/Strap Leaves). |
| `Unity_Project/Assets/Shaders/Materials/FoliagePetalURP.mat` | Generated | URP `FoliageWindLit` material for Submesh 2 (Flower Receptacle, Petals & Orchid Labellum). |
| `Results/member2_geometry_metrics.csv` | Generated | Complete verified 54-row quantitative matrix (3 species $\times$ 6 FSM states $\times$ 3 LODs) with vertex/triangle counts, canopy dimensions, rebuild latency, normal error, and anchor checks. |
| `docs/Member2_Report.md` | Modified | This technical report, integration contract, verified metrics, limitations, AI disclosure, and Appendix A PR handoff notes. |

### Explicitly Not Modified
- `Unity_Project/Assets/Scenes/MainGarden.unity` (zero edits; verified read-only during Suite 4).
- Member 1 (`Assets/Scripts/Simulation/`), Member 3 (`Assets/Scripts/Interaction/`, `Assets/Prefabs/Interaction/`, `docs/Member3_Report.md`), Member 4 (`Assets/Scripts/Environment/`), and Member 5 (`Assets/Scripts/Evaluation/`, `Assets/Scripts/UI/`, `Assets/Scripts/Editor/GardenSceneBuilder.cs`, `Results/metrics.csv`, `Results/benchmark_summary.json`, `Assets/Materials/Plant*Mat.mat`).

---

## 2. Technical Design, Equations & Course Theory Links

### 2.1 Golden-Angle Phyllotaxis & Multi-Species Botanical Silhouettes (Lectures 2 & 3)

All three species distribute lateral organs (branches, stem leaves, fleshy rosette wedges, and basal strap leaves) using canonical botanical spiral phyllotaxis:

$$\theta_i = i \cdot \phi_{\text{gold}}, \qquad \phi_{\text{gold}} = 360^\circ\!\left(1 - \frac{1}{\varphi}\right) \approx 137.508^\circ \approx 2.39996\text{ rad}$$

Each `PlantSpeciesArchetype` produces a distinct procedural topology using the same 3-submesh contract (`0 = Stem`, `1 = Leaves`, `2 = Petals`):
1. **Sunburst Herb (`SunburstHerb`):** Upright monopodial cubic Bézier main stem, phyllotactic quadratic Bézier lateral branches, arched lanceolate V-folded leaf blades (with separate back-face vertex buffers having distinct outward normals and $0.90\times$ underside shading so `RecalculateNormals()` produces strictly unit-length normals on both sides and `Cull Back` eliminates double-rendering and coplanar z-fighting), and a terminal radial flower crown emerging across `Budding` $\rightarrow$ `Blooming`.
2. **Desert Succulent (`DesertSucculent`):** Short thick basal caudex surrounded by a Fibonacci rosette of **closed 3D volumetric fleshy wedge leaves** (6-vertex hexagonal cross-section rings with slightly concave upper face, rounded convex keel underside, closed pointed apex, and closed basal cap—never paper-thin planes) that plump and spread when hydrated and curl inward under drought, topped by an emerging central bloom spire during `Budding` $\rightarrow$ `Blooming`.
3. **Shade Orchid (`ShadeOrchid`):** Compact basal crown with broad arching strap leaves, a slender arching cubic Bézier inflorescence stalk curving toward `DominantLightDir`, and **bilateral symmetrical orchid blossoms** along upper floral nodes consisting of 3 outer sepals ($90^\circ, -142^\circ, -38^\circ$), 2 broad lateral petals ($18^\circ, 162^\circ$), and 1 contrasting forward-curved labellum lip (`LabellumAccentColor`).

### 2.2 Bézier Spines & Parallel-Transport Quaternion Tube Frames (Lectures 3 & 7)

Main stems, arching orchid stalks, and lateral branches are evaluated along cubic or quadratic Bézier curves:

$$\mathbf{B}_3(t) = (1-t)^3 \mathbf{P}_0 + 3(1-t)^2 t \mathbf{P}_1 + 3(1-t) t^2 \mathbf{P}_2 + t^3 \mathbf{P}_3, \quad t \in [0, 1]$$

To sweep circular cross-sections along curved 3D spines without Euler gimbal lock or Frenet–Serret torsion flips (Lecture 7), an orthonormal frame $(\mathbf{T}_i, \mathbf{N}_i, \mathbf{B}_i)$ is propagated incrementally using minimum-arc quaternion rotations:

$$\mathbf{q}_i = \operatorname{FromToRotation}(\mathbf{T}_{i-1}, \mathbf{T}_i), \qquad \mathbf{N}_i = \operatorname{normalize}\!\Big(\mathbf{q}_i \mathbf{N}_{i-1} - \big((\mathbf{q}_i \mathbf{N}_{i-1}) \cdot \mathbf{T}_i\big)\mathbf{T}_i\Big), \qquad \mathbf{B}_i = \mathbf{T}_i \times \mathbf{N}_i$$

Each ring vertex $s \in \{0, \dots, S\}$ at radial angle $\psi_s = 2\pi s / S$ is placed at $\mathbf{P}_i + r(t_i)(\cos\psi_s\,\mathbf{N}_i + \sin\psi_s\,\mathbf{B}_i)$ where $r(t_i)$ follows the species `AnimationCurve` taper profile.

### 2.3 Physiological Coupling: Turgor Droop, Pot-Rim Clearance, Phototropism & Stress Pigmentation (Lectures 2 & 5)

- **Turgor Droop Angle:** Driven continuously by moisture $M \in [0, 1]$ and health $H \in [0, 1]$, plus a hypoxia sag term when waterlogged ($M > 0.85$):
  $$\alpha_{\text{droop}}(M, H) = \alpha_{\max}\,\operatorname{clip}\!\Big(1 - 0.65\,M - 0.35\,H + 0.25\,\operatorname{invLerp}(0.85, 1.0, M),\; 0,\; 1\Big)$$
- **Outer Pot-Rim Ring Clearance:** Outer drooping leaf, petal, and branch vertices with horizontal radius $r > 0.28\text{ m}$ smoothly clamp above local $y_{\min} = 0.062\text{ m}$ (front/back separation preserved), clearing Member 3's additive `PotRim` selection and hover rings (`local y = 0.033–0.051 m`) even under extreme drought/dormancy while keeping compact succulent rosettes tucked naturally inside the pot radius.
- **Phototropism Curvature:** Upper stem Bézier control points $\mathbf{P}_1, \mathbf{P}_2, \mathbf{P}_3$ deflect horizontally toward local-space `DominantLightDir` scaled by `PhototropismBendStrength`.
- **Physiological Vertex Tinting:** Per-vertex `Color` blends four distinct biological states so visual depth and health cues remain immediately legible (Lecture 5): healthy emerald (`HealthyLeafColor`), chlorosis yellowing under nutrient deficit ($N < 0.45$, `ChlorosisLeafColor`), drought browning (`DroughtLeafColor`), and overwatering root-rot olive-brown ($M > 0.85$, `RootRotLeafColor`).

### 2.4 Custom 4-Pass URP 17.7.0 Forward+ Wind Shader & Normal Perturbation (Lectures 3 & 5)

`FoliageWindURP.shader` (`VirtualPlantCaretaker/URP/FoliageWindLit`) reads per-vertex `UV3` (`TEXCOORD3`):
- `UV3.x` $= w \in [0, 1]$: strict anchor weight (`0.0` at soil root and stem–branch junctions, ramping smoothly to `1.0` at leaf and petal tips, with exact continuity at branch-to-leaf and stalk-to-blossom joints so organs never detach).
- `UV3.y` $= \phi_{\text{organ}} \in [0, 1)$: per-organ phase offset for asynchronous breeze motion.

In object space, shared function `ComputeWindDisplacementOS` applies a primary low-frequency gust, secondary high-frequency tip flutter, arc-length-preserving vertical dip, and decaying care-impulse rustle (`_CareImpulseStrength`):

$$\Delta \mathbf{p}_{\text{OS}}(\mathbf{p}, w, \phi) = w^2 A_{\text{wind}}\big(\sin(\Omega)\,\hat{\mathbf{d}}_{\text{wind}} + \beta\cos(\Omega_{\perp})\,\hat{\mathbf{d}}_{\perp}\big) + w\,I_{\text{care}}\,\mathbf{r}(t, \phi)$$

To preserve crisp shading under bending (Lecture 3), object-space normals are perturbed via finite-difference shear gradient $\partial \Delta \mathbf{p}_{\text{OS}} / \partial y$:

$$\mathbf{n}'_{\text{OS}} = \operatorname{normalize}\!\left(\mathbf{n}_{\text{OS}} - 0.35\,w\,\left[\frac{\partial \Delta p_x}{\partial y},\; 0,\; \frac{\partial \Delta p_z}{\partial y}\right]^T\right)$$

- **URP 17.7.0 Forward+ Additional Lights (`PC_Renderer.asset`, `m_RenderingMode: 2`):** Compiles `#pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP` alongside `_ADDITIONAL_LIGHTS` and populates `InputData` (`positionWS`, `normalWS`, `viewDirectionWS`, `normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS)`). Uses URP 17.7.0's `LIGHT_LOOP_BEGIN(pixelLightCount)` ... `LIGHT_LOOP_END` and non-deprecated `GetAdditionalLight(lightIndex, inputData.positionWS, half4(1, 1, 1, 1), true)` (plus clustered additional directional lights under `#if USE_CLUSTER_LIGHT_LOOP`) so Member 4's overhead `GrowLampSpotLight` illuminates foliage identically in **both Forward and Forward+** pipelines.
- **Single-Pass `Cull Back` Across All 4 Passes:** Because `ProceduralPlantMesh` emits distinct front and back leaf/petal surfaces with unit outward normals, all four passes (`UniversalForward`, `ShadowCaster`, `DepthOnly`, `DepthNormals`) use `Cull Back`, cutting foliage overdraw in half and eliminating $0.8\text{ mm}$ coplanar z-fighting under wind sway at orbit distances.

### 2.5 Exponential Moving Average (EMA) Visual Smoothing (Lecture 1)

`PlantVisualController` filters sudden care impulses and `60x` simulation ticks via frame-rate-independent exponential smoothing with time constant $\tau = 0.35\text{ s}$:

$$x_{\text{disp}}(t + \Delta t) = x_{\text{disp}}(t) + \left(1 - e^{-\Delta t / \tau}\right)\big(x_{\text{sim}}(t) - x_{\text{disp}}(t)\big)$$

Care-action rustle impulses decay exponentially ($I(t+\Delta t) = I(t)e^{-\lambda \Delta t}$ with $\lambda = 3.2\text{ s}^{-1}$).

---

## 3. Code Summary, Zero-GC Optimization, Bounds & Runtime Auto-Provisioning

- **Camera-Calibrated 3-Level LOD (`SpeciesGeometryProfile`):** Distance thresholds were calibrated directly against Member 3's audited `CameraOrbitController.cs` (Close-Up `1.6–3.2 m`, Overview `2.0–5.5 m`, `maxDistance = 5.5 m`):
  - **LOD0 (High):** $d \le 6.5\text{ m}$ — full botanical detail across **both** Close-Up and Overview modes.
  - **LOD1 (Medium):** $6.5\text{ m} < d \le 12.0\text{ m}$ — mid-far greenhouse framing.
  - **LOD2 (Low):** $d > 12.0\text{ m}$ — distant / multi-plant stress testing.
- **Separate Exact Canopy Bounds vs. Wind-Padded GPU Render Bounds:** `CanopyBoundsLocal`, `CanopyBoundsWorld`, `CanopyTopLocal`, `CanopyTopWorld`, and `CanopyCenterWorld` record the exact unpadded geometry AABB for accurate metrics and M3 VFX anchors, while `proceduralMesh.bounds` is expanded by `(±0.16 m XZ, ±0.10 m Y)` so GPU wind displacement and care-impulse rustles never trigger frustum-culling pops at screen edges in Omar's `1.6 m` Close-Up camera.
- **Smart Species-Aware `CapsuleCollider` Sync:** When a `CapsuleCollider` is present on the plant root, `UpdateCanopyAnchors()` smoothly synchronizes `radius ∈ [0.34, 0.74] m`, `height >= 0.85 m`, and `center` to encompass both `CanopyBoundsLocal` and the canonical M3/M5 picking target `(0, 0.55, 0)`—ensuring reliable clicks on wide `1.51 m` blooming `SunburstHerb` canopies and tiny `0.11 m` `DesertSucculent` seedlings alike while staying strictly clear of `GrowLampBase` (`r = 0.79 m`).
- **Zero-Friction Play-Mode Auto-Provisioning:** Matching Member 3's runtime ergonomics, `ProceduralPlantMesh.Start()` automatically attaches `PlantVisualController` when `Application.isPlaying && autoAttachVisualControllerInPlayMode` is true (never mutating edit-mode scenes), which idempotently binds `FoliageWindURP` shader materials, EMA smoothing, phototropism, and care rustle impulses on unmodified `MainGarden.unity`.
- **Zero-GC Dynamic GPU Buffers & Conflict-Safe MPB:** `proceduralMesh.MarkDynamic()` + pre-allocated reusable buffers + dirty-threshold throttling (`rebuildEpsilon = 0.004`) eliminate per-frame allocations in steady state, and `PlantVisualController` always calls `meshRenderer.GetPropertyBlock(propertyBlock)` before writing shader uniforms so teammate properties are never clobbered.

---

## 4. Integration Contract (How Other Members Connect to Member 2)

| Class | Member / Signature | Consumer(s) | Purpose |
| :--- | :--- | :--- | :--- |
| `ProceduralPlantMesh` | `VertexCount`, `TriangleCount`, `ActiveLeafCount`, `ActiveBranchCount`, `CurrentBloomFactor`, `RebuildMeshNow()`, `SetSimulation(PlantSimulation)` | M3, M5 (`GardenHUD`, `BenchmarkRunner`, `GardenSceneBuilder`) | 100% backwards-compatible baseline API; 3 submeshes (`0=Stem`, `1=Leaves`, `2=Petals`). |
| `ProceduralPlantMesh` | `ActiveVertexCount`, `ActiveTriangleCount`, `CurrentLodLevel`, `LodOverride`, `SetLodOverride(int)`, `LastMeshRebuildMs`, `AverageMeshRebuildMs`, `TotalMeshRebuilds` | M5 (`RuntimeProfiler`, `BenchmarkRunner`, `GardenHUD`) | Live LOD control (`-1` auto, `0/1/2` manual) and stopwatch-measured rebuild latency (ms). |
| `ProceduralPlantMesh` | `SpeciesArchetype`, `SpeciesProfile`, `SetSpecies(PlantSpeciesArchetype)`, `SetSpeciesProfile(SpeciesGeometryProfile)`, `SetPhototropismDirection(Vector3)` | M1, M4, M5 | Runtime species switching and solar/grow-lamp phototropism vector input. |
| `ProceduralPlantMesh` | `CanopyBoundsLocal`, `CanopyBoundsWorld`, `CanopyTopLocal`, `CanopyTopWorld`, `CanopyCenterWorld`, `PotFootprintRadius`, `EnsureVisualControllerForRuntime()`, `event Action<ProceduralPlantMesh> OnMeshRebuilt` | M3 (`GardenInteractionController`, `CareFeedbackVFX`, `CameraOrbitController`), M5 | Species-aware canopy anchors, collider sync, runtime visual provisioning, and rebuild notifications. |
| `PlantVisualController` | `ConfigureLinks(...)`, `ApplyFoliageShaderMaterials(Material, Material, Material)`, `EnsureFoliageMaterialsApplied()` | M5 (`GardenSceneBuilder`) | Explicit scene wiring OR idempotent Play-Mode provisioning of `FoliageWindURP` materials. |
| `PlantVisualController` | `TriggerCareImpulse(float intensity, Vector3 worldDirection)`, `HandleExternalCareImpulse(Vector3 worldHitOrDir, float intensity = 0.75f)` | M3 (`GardenInteractionController` / `OnCareFeedbackTriggered`) | Decaying organic foliage rustle on Water/Fertilize/Prune (also auto-triggers on simulation moisture/nutrient/health spikes). |
| `PlantVisualController` | `SetWindParameters(float strength, Vector3 direction)`, `SetPhototropismOverride(Vector3?)`, `SnapVisualsToSimulation()`, `StepVisuals(float dt)` | M1, M4, M5 | Wind/weather coupling from M4 and deterministic stepping for automated tests. |

See **Appendix A** below for copy-pasteable PR handoff notes for Members 1, 3, 4, and 5.

---

## 5. Verification, Edge Cases & Quantitative Results

### Verification Environment & 5-Suite Automated Harness
Executed in Unity `6000.7.0f1` (`-batchmode -nographics -quit -executeMethod VirtualPlantCaretaker.Geometry.Editor.GeometryVerificationUtility.RunBatchVerification`), URP `17.7.0` (`PC_Renderer.asset` Forward+), Windows:

| Suite | Scope Verified | Result |
| :--- | :--- | :--- |
| **Compilation & Shader Gate** | All M2 C# scripts + `FoliageWindURP.shader` compiled in Unity `6000.7.0f1` | **PASS** — `0` C# errors, `0` C# warnings, `0` shader errors |
| **Suite 1 — Asset, Forward+ Shader & `Cull Back` Integrity** | Reloaded 3 `.asset` profiles & 3 `.mat` files by GUID; verified `ShaderUtil.ShaderHasError == false`, all 4 URP passes (`UniversalForward`, `ShadowCaster`, `DepthOnly`, `DepthNormals`), URP 17.7 Forward+ `_CLUSTER_LIGHT_LOOP` / `LIGHT_LOOP_BEGIN` / `LIGHT_LOOP_END`, 4× `Cull Back` (0 `Cull Off`), and LOD0 coverage across `[1.6 m..5.5 m]` | **PASS** |
| **Suite 2 — 54-Config Geometry Matrix + Bounds/Rim/Collider** | 3 species $\times$ 6 FSM states $\times$ 3 LODs: non-empty 3-submesh mesh, 0 `NaN`/`Inf`, valid indices, unit-length normals ($\max|1-\|\mathbf{n}\|| \le 0.05$), `UV3.x` $\in [0,1]$, soil-base stem `UV3.x == 0`, wind-padded `mesh.bounds >= CanopyBoundsLocal + 0.25 m`, outer foliage droop clearance `>= 0.055 m` in Wilting/Dormant, Blooming Herb `CapsuleCollider.radius ∈ [0.65, 0.75] m`, Succulent Seedling `(0, 0.55, 0)` collider containment, monotonic LOD reduction | **PASS — 54 / 54** (observed $\max|1-\|\mathbf{n}\|| = 0.000000$) |
| **Suite 3 — Visual Controller & MPB** | EMA step convergence with 0 `NaN`s, `TriggerCareImpulse` peak + monotonic decay to `0`, sentinel MPB property (`42.125`) 100% preserved after updates | **PASS** |
| **Suite 4 — Read-Only `MainGarden.unity` Smoke Test** | Opened `MainGarden.unity` read-only (never saved); 0 missing scripts across all GameObjects; verified `EnsureVisualControllerForRuntime()` + `EnsureFoliageMaterialsApplied()` binds `FoliageWindLit` cleanly across all 3 species at `1x` & `60x` ticks | **PASS** — `0` missing scripts, `0` runtime errors/exceptions |
| **Suite 5 — Team `BenchmarkRunner` Regression** | Executed existing team `BenchmarkRunner.RunAllScenarios()` and restored M5 result files byte-for-byte | **PASS — 6 / 6** scenarios verified |

### Measured Quantitative Summary (Blooming Peak Maturity — Verbatim from `Results/member2_geometry_metrics.csv`)

| Species Archetype | LOD0 Verts / Tris | LOD1 Verts / Tris (% Tri Reduction) | LOD2 Verts / Tris (% Tri Reduction) | Canopy Height / Width (LOD0) | Warm Rebuild Mean / Max (LOD0, 20 runs) | Max Normal Error |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Sunburst Herb** | `2,242` / `2,966` | `1,325` / `1,598` (`-46.1%`) | `428` / `420` (`-85.8%`) | `1.291 m` / `1.514 m` | **`2.1048 ms`** / `3.2295 ms` | `0.000000` |
| **Desert Succulent** | `1,161` / `1,782` | `724` / `1,066` (`-40.2%`) | `452` / `632` (`-64.5%`) | `0.625 m` / `0.478 m` | **`0.9750 ms`** / `1.3084 ms` | `0.000000` |
| **Shade Orchid** | `1,199` / `1,467` | `691` / `778` (`-47.0%`) | `327` / `320` (`-78.2%`) | `1.127 m` / `1.026 m` | **`0.9616 ms`** / `1.2330 ms` | `0.000000` |

### Measured Growth-Stage Progression at LOD0 (Verbatim from `Results/member2_geometry_metrics.csv`)

| FSM State | Sunburst Herb (Verts / Tris / Leaves / Height) | Desert Succulent (Verts / Tris / Leaves / Height) | Shade Orchid (Verts / Tris / Leaves / Height) |
| :--- | :---: | :---: | :---: |
| **Seedling** | `336` / `488` / `4` / `0.325 m` | `351` / `568` / `8` / `0.107 m` | `299` / `459` / `2` / `0.309 m` |
| **Vegetative** | `822` / `1,132` / `12` / `0.624 m` | `573` / `928` / `14` / `0.146 m` | `359` / `539` / `3` / `0.540 m` |
| **Budding** | `1,520` / `1,998` / `19` / `1.006 m` | `976` / `1,482` / `19` / `0.490 m` | `959` / `1,195` / `4` / `0.797 m` |
| **Blooming** | `2,242` / `2,966` / `30` / `1.291 m` | `1,161` / `1,782` / `24` / `0.625 m` | `1,199` / `1,467` / `5` / `1.127 m` |
| **Wilting** | `1,470` / `1,934` / `18` / `0.875 m` | `939` / `1,422` / `18` / `0.441 m` | `779` / `1,003` / `4` / `0.676 m` |
| **Dormant** | `1,277` / `1,676` / `15` / `0.716 m` | `865` / `1,302` / `16` / `0.319 m` | `599` / `811` / `4` / `0.588 m` |

*Edge cases caught and resolved during automated verification:*
1. IEEE-754 `Mathf.Pow(Mathf.Sin(Mathf.PI), 0.70f)` produced `NaN` at `t = 1` on `DesertSucculent` wedge tips because `Mathf.Sin(Mathf.PI)` returned `-8.74e-8f`; clamping `Mathf.Max(0f, Mathf.Sin(...))` resolved all 18 succulent rows cleanly (`0.000000` normal error).
2. `PC_Renderer.asset` runs URP `17.7.0` in **Forward+** (`m_RenderingMode: 2`), where legacy `for (uint i = 0; i < GetAdditionalLightsCount(); ++i)` skips clustered spotlights; migrating `FoliageWindURP.shader` to `#pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP` + `LIGHT_LOOP_BEGIN`/`LIGHT_LOOP_END` guarantees M4's Grow Lamp illuminates foliage on PC.

---

## 6. Known Limitations & Future Improvements

1. **No Inter-Leaf Self-Collision Solver:** Phyllotaxis angular separation ($137.508^\circ$) minimizes overlap naturally, but extreme drought droop or tight succulent rosette tiers can allow neighboring leaf tips to interpenetrate slightly; resolving exact pairwise mesh intersections at runtime would exceed real-time CPU budgets.
2. **Analytical Backlit Translucency vs. Physical Subsurface Scattering:** `FoliageWindURP.shader` computes a view-dependent backlit subsurface approximation rather than ray-traced or thickness-map diffusion subsurface scattering, trading physical light transport accuracy for deterministic URP performance.
3. **Single-Order Procedural Branching Depth Cap:** `SunburstHerb` models primary stem + secondary phyllotactic lateral branches (order 1) and `ShadeOrchid` models a single arching inflorescence stalk; higher-order recursive woody branching (e.g., L-system trees) is out of scope for potted desktop houseplants.
4. **CPU Mesh Rebuilds Remain Synchronous on the Main Thread:** Although warm LOD0 rebuilds average `0.96–2.10 ms` and are dirty-throttled (`rebuildEpsilon = 0.004`), scaling to hundreds of simultaneously growing plants would benefit from Unity's `Mesh.AllocateWritableMeshData` with Burst/Job System parallelization.
5. **No Clinical Claims:** Consistent with AASTMT ECE5702 Topic 02 guidelines, visual smoothness, organic wind motion, and botanical coloration are evaluated purely on technical correctness, visual legibility, and frame-time cost—no clinical stress-reduction claims are made.

---

## 7. AI-Assisted Development Disclosure (Per `Final_Project.pdf` Section 08)

In accordance with the AASTMT ECE5702 Academic Integrity guidelines (`Final_Project.pdf`, Section 08), AI coding assistance (Google Antigravity) was used to help draft, structure, and refactor the C# procedural geometry modules (`SpeciesGeometryProfile.cs`, `ProceduralPlantMesh.cs`, `PlantVisualController.cs`, `GeometryVerificationUtility.cs`), the custom 4-pass URP HLSL foliage shader (`FoliageWindURP.shader`), and this technical report. All botanical equations, Forward+ shader passes, integration contracts, and edge-case fixes were reviewed and verified directly inside Unity `6000.7.0f1` via automated batchmode compilation, 54-configuration geometric assertions, `MainGarden.unity` smoke testing, cross-branch M2+M3 integration testing, and the team `BenchmarkRunner` regression suite. All reported quantitative metrics are verbatim outputs measured directly from `Results/member2_geometry_metrics.csv`.

---

## Appendix A — PR Handoff Notes for Teammates

### For Member 5 (`GardenSceneBuilder.cs`, `GardenHUD.cs`, `RuntimeProfiler.cs`, `BenchmarkRunner.cs`)
- **Zero scene edits from M2:** `Assets/Scenes/MainGarden.unity` was never modified. Pressing Play already auto-attaches `PlantVisualController` via `ProceduralPlantMesh.Start()` and binds `FoliageWindURP` shader materials automatically.
- **Optional explicit wiring in `GardenSceneBuilder.cs` (3 lines on `plantObj`):**
  ```csharp
  PlantVisualController visualCtrl = plantObj.AddComponent<PlantVisualController>();
  visualCtrl.ConfigureLinks(plantSim, proceduralPlant, dayNight, sunLight);
  visualCtrl.ApplyFoliageShaderMaterials(
      AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliageStemURP.mat"),
      AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliageLeafURP.mat"),
      AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/Materials/FoliagePetalURP.mat"));
  ```
- **Multi-species wiring:** Assign `Assets/Scripts/Geometry/Profiles/{Herb,Succulent,Orchid}GeometryProfile.asset` via `proceduralPlant.SetSpeciesProfile(profile)` or call `proceduralPlant.SetSpecies(PlantSpeciesArchetype.DesertSucculent)`.
- **HUD & Profiler hooks:** Read `proceduralPlant.ActiveVertexCount`, `ActiveTriangleCount`, `CurrentLodLevel`, `LastMeshRebuildMs`, and `AverageMeshRebuildMs`; toggle LOD stress tests with `proceduralPlant.SetLodOverride(-1 | 0 | 1 | 2)`.

### For Member 4 (`DayNightCycle.cs`, `SoilWetnessController.cs`, `GardenAudioManager.cs`)
- **Grow Lamp illumination on Forward+:** `FoliageWindURP.shader` compiles URP `17.7.0` Forward+ `_CLUSTER_LIGHT_LOOP` (`LIGHT_LOOP_BEGIN`/`LIGHT_LOOP_END`), so `GrowLampSpotLight` illuminates foliage automatically on `PC_Renderer.asset`.
- **Wind coupling:** Call `visualCtrl.SetWindParameters(windStrength, windDirection)` whenever weather/breeze intensity changes.
- **Zero MPB conflict:** M2's `PlantVisualController` touches only the plant `MeshRenderer` (using `GetPropertyBlock` before write) and never touches soil or lamp renderers.

### For Member 3 (`GardenInteractionController.cs`, `CareFeedbackVFX.cs`, `CameraOrbitController.cs`)
- **1-line care rustle hook (optional—auto-spike detection already active):**
  ```csharp
  interactionController.OnCareFeedbackTriggered += evt =>
      interactionController.SelectedPlant?.GetComponent<PlantVisualController>()
          ?.HandleExternalCareImpulse(Vector3.down * 0.5f + Vector3.forward * 0.5f, 0.75f);
  ```
- **Canopy anchors & collider sync:** `ProceduralPlantMesh` keeps the `CapsuleCollider` synced cleanly (`radius ∈ [0.34, 0.74] m`, preserving `(0, 0.55, 0)` picking on tiny succulent seedlings while expanding for `1.51 m` blooming herbs and staying clear of `GrowLampBase` at `r = 0.79 m`). Outer drooping foliage clears `PotRim` selection/hover rings (`local y >= 0.062 m` vs. hover ring `0.051 m`), and `LOD0` (`<= 6.5 m`) encloses both Close-Up (`1.6–3.2 m`) and Overview (`2.0–5.5 m`).

### For Member 1 (`PlantSimulation.cs`, `PlantConfig.cs`) — no changes required
- M2 consumes `NormalizedGrowth`, `Growth`, `Moisture`, `Nutrients`, `Health`, `CurrentState`, `Config.buddingGrowthThreshold`, `Config.bloomingGrowthThreshold`, and `OnSimulationTicked`. When M1 introduces `DominantLightDir`, forward it via `visualCtrl.SetPhototropismOverride(sim.DominantLightDir)`.
