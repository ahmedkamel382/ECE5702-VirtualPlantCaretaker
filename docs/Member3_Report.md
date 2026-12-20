# Member 3 Technical Implementation Report — Omar Abdel Nasser Omar (GitHub: amorycr | ID: 221006892)

- **Subsystem:** Interactive Care Mechanics, 3D Raycasting, Particle Feedback & Camera Controller
- **Git Branch:** `feat/m3-interaction`
- **Owned Paths:** `Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/`
- **Commits:** `da541cb` (Phases A–B: orbit camera + multi-plant interaction controller), `61bc68f` (Phase C: procedural VFX, rings, prefabs + editor builder)

---

## 1. Module Overview & Owned Files

This module implements the complete player-to-plant interaction layer for the AASTMT ECE5702 *Virtual Plant Caretaker* (Unity `6000.7.0f1`, URP `17.7.0`, Input System `6.7.0`):

1. **3D raycast care tools** via the Unity New Input System (`1` Water, `2` Fertilize, `3` Prune, `4` Grow Lamp, `Space` apply active tool, left-click raycast, right-drag orbit, `Q`/`E` yaw, scroll zoom).
2. **Multi-plant selection & validation** through a generic plant registry (1 plant today, N plants ready), per-tool cooldowns, growth-stage/saturation checks, structured `InteractionEvent` telemetry, and deterministic `SimulateInteraction(...)` for Member 5's benchmark harness.
3. **Smooth damped orbit/focus camera** (`CameraOrbitController`) with spherical coordinates, exponential smoothing, Overview Mode (frames all registered plants) and Close-Up Mode (frames the selected plant).
4. **Polished procedural URP feedback** (`CareFeedbackVFX`): water droplet arc, rising golden nutrient sparkles, leaf-snip prune burst, pulsing selection ring on the active pot rim, and an A+ diegetic tool-colored hover ring on the pot rim.
5. **One-click reproducible prefab/asset pipeline** (`InteractionPrefabBuilder`) generating URP textures, transparent/additive materials, burst prefabs, a highlight-ring prefab, and a combined `InteractionFeedbackRig.prefab`.

### Files Created / Modified (all committed on `feat/m3-interaction`)

| Path | Type | Role |
|---|---|---|
| `Unity_Project/Assets/Scripts/Interaction/GardenInteractionController.cs` | Modified | Raycast care controller, multi-plant registry, validation/cooldowns, telemetry, HUD/audio/lighting/dialog integration, VFX delegation |
| `Unity_Project/Assets/Scripts/Interaction/CameraOrbitController.cs` | Created | New Input System orbit/zoom camera with damped Close-Up and Overview framing |
| `Unity_Project/Assets/Scripts/Interaction/CareFeedbackVFX.cs` | Created | Procedural URP particle bursts + procedural textures/materials + selection/hover ring tracking + runtime auto-provisioning |
| `Unity_Project/Assets/Scripts/Interaction/Editor/InteractionPrefabBuilder.cs` | Created | Editor menu generator/validator for persistent textures, materials and prefabs |
| `Unity_Project/Assets/Prefabs/Interaction/WaterFeedbackVFX.prefab` | Generated | Downward water droplet stretch-billboard burst (URP transparent) |
| `Unity_Project/Assets/Prefabs/Interaction/FertilizerFeedbackVFX.prefab` | Generated | Upward rising golden nutrient sparkles (URP additive) |
| `Unity_Project/Assets/Prefabs/Interaction/PruneFeedbackVFX.prefab` | Generated | Spinning leaf-snip burst (URP transparent) |
| `Unity_Project/Assets/Prefabs/Interaction/SelectionHighlightRing.prefab` | Generated | Flat additive ring-glow quad for pot-rim selection/hover highlight |
| `Unity_Project/Assets/Prefabs/Interaction/InteractionFeedbackRig.prefab` | Generated | Combined rig: root `CareFeedbackVFX` + 3 burst systems + selection & hover rings |
| `Unity_Project/Assets/Prefabs/Interaction/Materials/*.mat` | Generated | `WaterBurstMat`, `FertilizerBurstMat`, `PruneBurstMat`, `InteractionRingGlowMat` (URP transparent/additive) |
| `Unity_Project/Assets/Prefabs/Interaction/Textures/*.png` | Generated | `SoftCircleParticle`, `SparkleStarParticle`, `LeafParticle` (64×64), `InteractionRingGlow` (128×128) |

All new scripts/assets have Unity `.meta` files committed alongside them. The generated prefab root is `Assets/Prefabs/Interaction/`; `Assets/Prefabs/` was created as part of this phase.

### Explicitly Not Modified

- `Unity_Project/Assets/Scenes/MainGarden.unity` — **never edited** (Member 5 owns scene wiring through `GardenSceneBuilder.cs`; `git diff` on the scene remained empty throughout verification).
- Member 1's `PlantSimulation.cs` / configs — consumed only through public APIs.
- Member 4's `DayNightCycle.cs` / `GardenAudioManager.cs` — consumed only through public APIs (`ToggleGrowLamp()`, `PlayWaterSfx()`, etc.).
- Member 5's `GardenHUD.cs`, `BenchmarkRunner.cs`, `GardenSceneBuilder.cs` — integration notes are in Section 4 / Appendix A.

---

## 2. Technical Design, Equations & Course Theory Links

### 2.1 Input & Inverse-Projection Raycasting (Lecture 3 — 3D transforms, projection, raycasting)

- **Input source:** Unity New Input System (`UnityEngine.InputSystem`) in the project's Input System-only mode (`activeInputHandler: 1`):
  - `Keyboard.current.digit1Key..digit4Key` select Water/Fertilize/Prune and immediately toggle Grow Lamp; `spaceKey` applies the active tool to the selected plant.
  - `Mouse.current.leftButton.wasPressedThisFrame` triggers the care tool at the pointer; `rightButton` + `delta` orbits; `scroll` zooms; `Keyboard.current.qKey/eKey` yaw.
  - Every pointer check first queries the M5 HUD guard (`RegisterPointerOverUICheck(Func<Vector2, bool>)`, typically wired to `GardenHUD.IsPointerOverHUD`); UI hits never reach raycasts, camera orbit, or hover feedback.
- **3D-to-2D inverse projection:** For screen point $\mathbf{s} = (u, v)$, `Camera.ScreenPointToRay(s)` yields the world-space ray
  $$\mathbf{o} = \mathbf{C}, \qquad \mathbf{d} = \text{normalize}\!\left(\mathbf{R}_c \begin{bmatrix} x \tan(\tfrac{FOV_v}{2}) \cdot a \\ y \tan(\tfrac{FOV_v}{2}) \\ 1 \end{bmatrix}\right),$$
  where $(x, y) = \left(\tfrac{2u}{W}-1, \tfrac{2v}{H}-1\right)$ are normalized device coordinates, $a = W/H$ is aspect ratio, $\mathbf{R}_c$ is the camera basis, and $\mathbf{C}$ is the camera position.
- **Ray–scene query:** `Physics.SyncTransforms()` is called immediately before `Physics.Raycast(ray, out hit, maxRayDistance)` ($d_{\max} = 25\,\text{m}$) so colliders created or moved earlier in the same edit-mode/benchmark frame are up to date.
- **Target resolution hierarchy:**
  1. **Grow lamp:** walk up to 5 ancestors of the hit collider; if any name contains `"Lamp"` (case-insensitive), treat the hit as `CareTool.ToggleGrowLamp` regardless of the active tool (so clicking the lamp base works even though the plant capsule occludes the bulb from the default close-up camera).
  2. **Direct plant:** `hit.collider.GetComponentInParent<PlantSimulation>()`.
  3. **Pot/soil/proxy hit:** walk up to 4 ancestors looking for `"Plant"`, `"Pot"`, or `"Soil"` in the object name. With $N$ registered plants (current scene has the pot as a sibling of the plant, not a child), pick the horizontally nearest plant:
     $$j^\* = \arg\min_{j \in \{1..N\}} \|\mathbf{p}_j - \mathbf{p}_{\text{hit}}\|^2 \quad \text{subject to} \quad \|\mathbf{p}_j - \mathbf{p}_{\text{hit}}\| \le 3.0\,\text{m},$$
     where $\mathbf{p}_j$ is `plant.transform.position`; if only one plant is registered it is selected directly; otherwise the hit is rejected as `InvalidTarget`.

### 2.2 Validation, Cooldowns & Telemetry (state machine rules)

| Tool | Validation before applying | Rejection reason on failure |
|---|---|---|
| **Water** | `plant.Moisture < 0.98` and `plant.ApplyWater()` returns `true` | `NoEffect` |
| **Fertilize** | `plant.Nutrients < 0.98` and `plant.ApplyFertilizer()` returns `true` | `NoEffect` |
| **Prune** | If `rejectPruningSeedling` and `CurrentState == PlantState.Seedling` → reject; beneficial only if `Health < 0.96` or `Moisture > Config.moistureOptimalMax` (fallback `0.75`) or `ApplyPrune()` fails | `InvalidStage` (Seedling), `NoEffect` (already healthy/well-aerated) |
| **Toggle Grow Lamp** | `DayNightCycle != null`; calls `dayNightCycle.ToggleGrowLamp()` | `ToolUnavailable` |

- **Per-tool cooldown:** Each tool index $t \in [0,3]$ (the `CareTool` enum order) stores a ready timestamp $T_t$. On a successful, non-bypassed action:
  $$T_t \leftarrow t_{\text{unscaled}} + \tau_c, \qquad \tau_c = 0.35\,\text{s}.$$
  An attempt is rejected with `Cooldown` if $t_{\text{unscaled}} < T_t$; `GetRemainingCooldown(t)` returns $\max(0, T_t - t_{\text{unscaled}})$. `SimulateInteraction(..., bypassCooldown: true)` bypasses the check **and** does not start a cooldown, so M5's benchmark sequences are deterministic.
- **Structured telemetry:** `InteractionEvent` (`[Serializable] struct`) records `tool`, `targetPlantName`, `hitObjectName`, `screenPosition`, `hitSuccess`, `applied`, `rejectionReason`, `latencyMs`, `unscaledTime`, `feedbackMessage`.
  - Latency is measured in-process around the raycast + validation + simulation call using `Time.realtimeSinceStartupAsDouble`:
    $$\text{latencyMs} = \left(t_{\text{after}} - t_{\text{before}}\right) \times 1000.$$
  - Aggregate counters: `TotalInteractionAttempts`, `SuccessfulInteractions`, `FailedInteractions`, and
    $$\text{InteractionSuccessRate} = \begin{cases} \dfrac{\text{SuccessfulInteractions}}{\text{TotalInteractionAttempts}}, & \text{Total} > 0 \\[4pt] 1.0, & \text{Total} = 0 \end{cases}$$
  - **Pointer-over-UI guard** (`SimulateInteraction(tool, screenPos, bypassCooldown, ignoreUiGuard: false)` or mouse input): returns immediately with `PointerOverUI`, `latencyMs = 0` and **does not count** as a care attempt (UI clicks are not care attempts). The default 3-argument overload ignores the UI guard and is a pure world raycast for benchmarks/tests.
- **Rejection taxonomy (`InteractionRejectionReason`):** `None`, `PointerOverUI`, `NoTargetHit`, `InvalidTarget`, `NoPlantSelected`, `Cooldown`, `InvalidStage`, `NoEffect`, `ToolUnavailable`; each maps to a user-facing feedback string via `DescribeRejection(...)` (e.g., "Soil is already fully saturated (overwatering risk)!").
- **Feedback & side effects on success:** updates `LastFeedbackMessage`/`LastFeedbackTime`, emits `OnInteractionLogged` (every counted attempt, including rejections) and `OnCareFeedbackTriggered` (applied only), starts VFX burst in `CareFeedbackVFX`, calls M4 audio (`PlayWaterSfx`, `PlayFertilizeSfx`, `PlayPruneSfx`, `PlayLampToggleSfx(lampOn)`), and applies the M1 care impulse.

### 2.3 `CameraOrbitController` — Spherical Orbit, Damping & Framing (Lecture 3 / camera control)

- **Spherical pose:** With target pivot $\mathbf{p}$, yaw $\theta$, pitch $\phi$, distance $d$:
  $$\mathbf{R}(\phi,\theta) = R_y(\theta)\,R_x(\phi), \qquad \mathbf{C} = \mathbf{p} + \mathbf{R}(\phi,\theta)\,(0,0,-d)^T, \qquad \mathbf{R}_c = \text{LookRotation}(\mathbf{p}-\mathbf{C}, \mathbf{U}).$$
  Implemented as `position = smoothedPivot + Quaternion.Euler(pitch, yaw, 0) * new Vector3(0, 0, -distance)` and `LookRotation(smoothedPivot - position, Vector3.up)`.
- **Clamps:** pitch $[8^\circ, 68^\circ]$, close-up distance $[1.6, 5.5]\,\text{m}$ (defaults: yaw $32^\circ$, pitch $22^\circ$, distance $3.2\,\text{m}$). Close-up pivot offset `closeUpHeightOffset = 0.55 m`.
- **Exponential smoothing** (frame-rate independent, unscaled time): for damping constant $\lambda$ and frame time $\Delta t$,
  $$\alpha = 1 - e^{-\lambda \Delta t}, \qquad \lambda_{\text{orbit}} = 9.0\,\text{s}^{-1}, \quad \lambda_{\text{focus}} = 5.5\,\text{s}^{-1}.$$
  Yaw/pitch are interpolated with `Mathf.LerpAngle`; pivot and distance use `Vector3.Lerp`/`Mathf.Lerp`. `SnapImmediate()` skips smoothing and places the camera at the exact target pose.
- **Overview Mode framing:** `SetOverviewTargets(...)` receives all registered plants' transforms (auto-pushed by the controller on `RegisterPlant` / `ClearRegisteredPlants`). Combined world-space renderer bounds are recomputed every `0.5 s` (`combined.Encapsulate(renderer.bounds)` over enabled renderers). With vertical FOV and aspect $a$:
  $$\text{halfV} = \tfrac{FOV_v}{2}\cdot\tfrac{\pi}{180}, \qquad \text{halfH} = \arctan(\tan(\text{halfV}) \cdot a),$$
  $$d_v = \frac{e_y}{\tan(\text{halfV})}, \qquad d_h = \frac{e_x}{\tan(\text{halfH})}, \qquad d_{\text{overview}} = \text{clamp}\!\left(\left(\max(d_v, d_h)\cdot 1.30 + e_z\right)\cdot z_{\text{overview}},\ d_{\min}, d_{\max}\right),$$
  where $(e_x,e_y,e_z)$ are the combined bounds extents and $z_{\text{overview}} \in [0.75, 1.4]$ is the overview scroll-zoom factor. Pivot = combined bounds center.
- **Controls:** right-drag yaw/pitch (`0.25°/px`, `0.20°/px`), `Q`/`E` yaw at $65^\circ/\text{s}$, scroll zoom (`0.002 m/scroll` close-up or `0.25 × 0.002` overview zoom scale); all input is ignored while the pointer is over M5's HUD.

### 2.4 `CareFeedbackVFX` — Procedural URP Particle Bursts, Rings & Diegetic Hover Cursor

#### Particle burst presets (`ConfigureWaterBurst` / `ConfigureFertilizerBurst` / `ConfigurePruneBurst`)

All systems are burst-only (`emission.enabled = false`, `loop = false`, `playOnAwake = false`, `prewarm = false`), world simulation space, `maxParticles = 128`, and are fired with `ps.transform.position = origin; ps.Play(false); ps.Emit(count);`. Particles follow Unity's discrete simulation $\mathbf{p}_{k+1} = \mathbf{p}_k + \mathbf{v}_k \Delta t + \tfrac{1}{2}\mathbf{g}\,\Delta t^2$ with $\mathbf{g} = \text{gravityModifier} \times (0,-9.81,0)\,\text{m/s}^2$.

| Burst | Count | Speed (m/s) | Lifetime (s) | Size | Cone / orientation | Gravity modifier | Color / render mode | Material |
|---|---|---|---|---|---|---|---|---|
| **Water droplets** | 28 | 0.85–1.45 | 0.65–0.95 | 0.05–0.095 | Cone 20°, radius 0.18, rotation `(90,0,0)` → downward arc | 1.85 (≈18.15 m/s² down) | `(0.42, 0.82, 1.0, 0.95)` → cyan; Stretch billboard (`velocityScale = 0.105`, `lengthScale = 1.7`) | `WaterBurstMat` alpha-blend, `SoftCircleParticle` |
| **Nutrient sparkles** | 24 | 0.55–1.05 | 0.80–1.25 | 0.045–0.09 | Cone 26°, radius 0.20, rotation `(-90,0,0)` → rising | −0.22 (≈2.16 m/s² up) | `(1.0, 0.84, 0.35, 0.95)` → golden; Billboard, random start rotation | `FertilizerBurstMat` additive, `SparkleStarParticle` |
| **Prune leaf snips** | 18 | 1.05–1.75 | 0.70–1.10 | 0.065–0.105 | Cone 40°, radius 0.18, rotation `(-90,0,0)` → upward/outward | 0.90 (≈8.83 m/s² down) | `(0.42, 0.85, 0.42, 0.96)` → green; Billboard, random start rotation, `rotationOverLifetime.z ∈ [−3.2, 3.2] rad/s` | `PruneBurstMat` alpha-blend, `LeafParticle` |

Burst origins: water `hitPoint + (0, 0.38, 0)`, fertilizer `hitPoint + (0, 0.05, 0)`, prune `hitPoint + (0, 0.12, 0)`. Color-over-lifetime and size-over-lifetime gradients fade/shrink particles smoothly and fade alpha to 0 at end of life. (The controller's legacy edit-mode/no-VFX fallback still uses the old counts 26/24/16 and simple offsets, preserving backward compatibility when `CareFeedbackVFX` is absent.)

#### Procedural texture equations (all generated in code, start white RGB + alpha)

- **Soft circle (64×64):** $r = \sqrt{x^2+y^2}$ in $[-1,1]^2$; $\alpha = \text{clamp}_{01}\!\left(1.15\,(1-r)^{1.6}\right)$.
- **Sparkle star (64×64):** $r^2 = x^2+y^2$; core $e^{-26r^2}$, horizontal ray $e^{-22|y|}e^{-2.2|x|}$, vertical ray $e^{-22|x|}e^{-2.2|y|}$; $\alpha = \text{clamp}_{01}(\text{core} + \text{rays}) \cdot (1 - \text{smoothstep}(0.72, 1, r))$.
- **Leaf (64×64):** tapered blade half-width $w(y) = 0.46\sqrt{\max(0, 1 - 1.05 y^2)}\,(1 - 0.25|y|)$; smooth edge $\alpha = \text{smoothstep}_{0 \to 1}(\text{clamp}_{01}(-(|x|-w)/0.09 + 0.55))$; grayscale central vein darkening $1 - 0.5 e^{-26|x|}$.
- **Ring glow (128×128):** band centre at normalized radius $r_0 = 0.84$; Gaussian band + halo:
  $$\alpha(r) = \text{clamp}_{01}\!\left(e^{-\frac{(r-r_0)^2}{2(0.030)^2}} + 0.42\,e^{-\frac{(r-r_0)^2}{2(0.085)^2}} + 0.14\,e^{-\frac{(r-r_0)^2}{2(0.16)^2}}\right)\cdot\left(1 - \text{smoothstep}(0.95, 1, r)\right).$$

#### Selection highlight ring & A+ diegetic hover ring

- Both rings are flat unit-quad meshes (`CreateQuadMesh()`, lying in the XZ plane via `Quaternion.Euler(90, 0, 0)`), rendered with `InteractionRingGlowMat` (URP Unlit additive, `_Cull = Off`, `_ZWrite = 0`, queue 3000, double-sided), `shadowCastingMode = Off`, tinted per renderer through a reused `MaterialPropertyBlock` (`_BaseColor` and `_Color`).
- **Pot-rim anchor:** for a plant, find the nearest renderer whose GameObject name contains `"Rim"` (fallback `"Soil"`, then `"Pot"`) within 3.5 m horizontally of the plant; anchor centre = `(bounds.center.x, bounds.max.y, bounds.center.z)`, pot radius $R_{\text{pot}} = \text{clamp}(\max(\text{extents}.x, \text{extents}.z), 0.15, 1.5)\,\text{m}$. Fallback when no named renderer exists: plant position with $R = 0.45\,\text{m}$. Anchors are cached per `PlantSimulation` (`InvalidateRingAnchors()` available if the pot moves/resizes).
- **Quad scale:** so the glowing band centre lands at physical radius $R$, with margin $m$:
  $$s = \frac{2\,(R_{\text{pot}} + m)}{r_0}, \qquad r_0 = 0.84.$$
  Selection margin $m_s = 0.055\,\text{m}$, height offset $+0.018\,\text{m}$ above rim top; hover margin $m_h = 0.012\,\text{m}$, height offset $+0.036\,\text{m}$ (hover ring sits just inside/above the selection ring). For the current `PotRim` bounds radius $\approx 0.46\,\text{m}$, measured ring positions matched the expected anchor to `0.0000 m` and scales matched to `0.0000` in Play mode.
- **Smoothing & pulse:** position/radius use exponential smoothing $\alpha_{\text{ring}} = 1 - e^{-14\Delta t}$; visibility alpha lerps toward target 1/0 and disables the renderer when faded out (`<= 0.002`). Selection ring pulses subtly:
  $$p(t) = 0.5 + 0.5\sin(2.4\,t), \qquad \alpha_{\text{pulse}} = 1 - 0.22\,(1 - p(t)),$$
  base selection color `(0.64, 1.0, 0.76, 0.62)` (soft green glow).
- **Diegetic tool cursor (A+ upgrade):** when the mouse hovers a plant/pot (and not the HUD/lamp), `UpdateHoverFeedback()` raycasts and calls `SetHoveredPlant(plant, activeTool)`; the hover ring is tinted by the active tool: Water `(0.38, 0.78, 1.0, 0.55)`, Fertilize `(1.0, 0.83, 0.35, 0.55)`, Prune `(0.45, 0.88, 0.52, 0.55)`, ToggleGrowLamp `(1.0, 0.68, 0.45, 0.55)`.
- **URP material configuration:** `CreateParticleMaterial` / `CreateRingMaterial` use `Universal Render Pipeline/Particles/Unlit` (particles) or `Universal Render Pipeline/Unlit` (rings), falling back to URP Unlit / `Sprites/Default` if unavailable. Transparent setup: `_Surface = 1`, keyword `_SURFACE_TYPE_TRANSPARENT`, `_SrcBlend = SrcAlpha (5)`, `_DstBlend = OneMinusSrcAlpha (10)` for alpha or `One (1)` for additive, `_SrcBlendAlpha = One`, `_DstBlendAlpha = OneMinusSrcAlpha` (alpha) / `One` (additive), `_ZWrite = 0`, `_Cull = Off`, RenderType override `Transparent`, queue 3000; `_ALPHATEST_ON` and `_ALPHAPREMULTIPLY_ON` disabled.
- **Runtime auto-provisioning:** `EnsureInitialized()` lazily creates any missing burst systems/rings under the component's transform using runtime-generated textures, materials, meshes and quad renderers; runtime-owned assets are tracked and destroyed in `OnDestroy()`. `ConfigureExternalEffects(...)` replaces references (destroying runtime-created replacements) so prefab-wired objects or legacy scene particle refs take precedence. `CareFeedbackVFX` is only auto-added by the controller in Play mode; edit-mode tooling never mutates the scene.
- **Performance optimizations:** no per-frame managed allocations in steady state (cached `Shader.PropertyToID`, reused `MaterialPropertyBlock`, struct/color math, no LINQ, no per-frame `new` arrays), `maxParticles = 128`, emission disabled, runtime initialization happens once, anchors/renderer search cached per plant, `UpdateRings` skipped if ring renderer null. `UpdateHoverFeedback` runs a single raycast per frame in Play mode.

### 2.5 Course Theory Links

- **Lecture 3 (3D graphics / interaction geometry):** homogeneous transforms and camera view/projection matrices, inverse screen-to-world ray construction, ray–object intersection tests, LookAt and spherical camera parameterization, pointer-over-UI occlusion checks, perspective framing math for overview auto-fit.
- **Lecture 8 (real-time effects & interaction):** GPU particle system simulation (velocity, acceleration/gravity, lifetime gradients, billboard/stretch rendering), additive vs. alpha-blended URP transparent materials, procedural texture generation, material property blocks, and camera motion damping via exponential smoothing (critically damped-like discrete filter $\alpha = 1 - e^{-\lambda\Delta t}$).
- **Simulation/control link to Member 1:** care actions are validated *before* invoking the M1 state machine, preventing invalid-stage pruning (`Seedling`), saturated over-watering/over-fertilizing, and cooldown spam; every accepted action flows through M1's public `Apply*` APIs so M1's Liebig-minimum/toxicity dynamics update consistently.

---

## 3. Code Summary & Architecture

### Data Flow

```
 New Input System (Mouse/Keyboard) / HUD buttons / SimulateInteraction(...)
                         │
                         ▼
           GardenInteractionController
   ┌─────────────────────┼───────────────────────────────┐
   │ pointer-over-UI     │ Physics.SyncTransforms()      │
   │ guard (M5 HUD)      │ ScreenPointToRay + Raycast    │
   │                     ▼                               ▼
   │            target resolution               CareTool + cooldown +
   │     (Lamp / PlantSimulation / Pot-Soil)    stage/saturation validation
   │                     │                               │
   │                     ▼                               ▼
   │        M1 PlantSimulation.Apply*        M4 DayNightCycle / GardenAudioManager
   │                     │                               │
   │                     ▼                               ▼
   │            CareFeedbackVFX bursts & rings   InteractionEvent telemetry
   │                     │                               │
   ▼                     ▼                               ▼
 UI guard / Camera  URP particle + additive    OnInteractionLogged → M5 HUD/Benchmark
 (CameraOrbitController)  quads rendering      OnCareFeedbackTriggered (M4 hooks)
```

### Class Summaries

#### `GardenInteractionController` (namespace `VirtualPlantCaretaker.Environment`, `MonoBehaviour`)

- **Preserved public surface:** class name/namespace, `CareTool` enum (`Water=0, Fertilize=1, Prune=2, ToggleGrowLamp=3`), `ConfigureLinks(simulation, dayNightCycle, audioManager, camera, orbitCenter, soilRenderer)` signature, legacy serialized particle fields (`waterDropletParticles`, `nutrientSparkleParticles`, `pruneLeafParticles`).
- **Lifecycle:** `Awake()` resolves serialized refs, ensures orbit controller/VFX, auto-registers scene plants, configures camera; `Update()` ensures runtime links, updates soil MPB tint, checks keyboard shortcuts, updates hover feedback, handles mouse click raycast. `EnsureRuntimeLinks()` addresses components created later or missing serialized refs.
- **Multi-plant registry:** `RegisterPlant`, `RegisterPlants`, `ClearRegisteredPlants`; `RegisterPlant` de-duplicates and pushes overview targets to the camera controller. `SelectPlant(plant, focusCamera)` makes a plant active, focuses close-up (or retargets orbit), and updates soil renderer + VFX selection ring; `OnPlantSelected` fires for HUD refresh.
- **`SimulateInteraction` overloads:** 3-arg `(tool, screenPos, bypassCooldown = false)` ignores the UI guard (pure world raycast); 4-arg adds `ignoreUiGuard` for deterministic UI-guard tests. Returns `InteractionEvent`. Handles lamp override, target resolution, selection, validation, VFX/audio, and telemetry in one synchronous call.
- **`PerformToolAction(tool, effectWorldPos?)`:** direct action for HUD buttons / keyboard / tests on `SelectedPlant` (or lamp), still validated and logged.
- **VFX delegation:** `TriggerWaterFeedback`, `TriggerFertilizerFeedback`, `TriggerPruneFeedback` call `feedbackVfx.Play*Burst(hitPos)` when playing; `EnsureFeedbackVfx()` resolves `feedbackVfx` via `GetComponent`/`FindAnyObjectByType`, or adds `CareFeedbackVFX` at runtime if absent, forwards legacy particle refs via `ConfigureExternalEffects`, initializes, and restores selection ring target. Legacy `PlayBurst` remains as edit-mode fallback.
- **Soil visual:** `UpdateSoilVisuals()` uses a `MaterialPropertyBlock` to lerp `_BaseColor`/`_Color` between dry `(0.49, 0.37, 0.25)` and wet `(0.18, 0.12, 0.08)` by `Moisture`.
- **Telemetry:** `ResetTelemetry()`, counters, `InteractionSuccessRate`, `LastInteraction`, `LastFeedbackMessage`, `LastFeedbackTime`, events `OnPlantSelected`, `OnInteractionLogged`, `OnCareFeedbackTriggered`.

#### `CameraOrbitController` (namespace `VirtualPlantCaretaker.Environment`, `MonoBehaviour`)

- `CameraViewMode { Overview = 0, CloseUp = 1 }`; `CurrentMode`, `IsCloseUp`, `IsInitialized`, `TargetCamera`, `OrbitTarget`, `OrbitYawDegrees`, `OrbitPitchDegrees`, `OrbitDistance`, min/max accessors.
- `Configure(cameraRef, focusTarget, yaw, pitch, initialDistance, minOverride = -1, maxOverride = -1)`, `SetPointerOverUICheck`, `SetOrbitTarget`, `SetOverviewTargets`, `FocusOn(target, closeUp = true)`, `SetMode`, `ToggleViewMode`, `SnapImmediate`.
- `LateUpdate()` applies `HandleInput(dt)` then smoothly interpolates toward desired spherical pose; `ComputeDesiredPose` computes Close-Up pivot/distance or Overview auto-framing from combined renderer bounds; `ApplyCameraTransform` sets position and `LookRotation`.

#### `CareFeedbackVFX` (namespace `VirtualPlantCaretaker.Environment`, `MonoBehaviour`)

- Serialized refs/defaults: `waterDropletParticles`, `nutrientSparkleParticles`, `pruneLeafParticles`, `selectionRingRenderer`, `hoverRingRenderer`, burst counts 28/24/18, selection ring color `(0.64, 1, 0.76, 0.62)`, margins 0.055/0.012, height offsets 0.018/0.036, smoothing 14, pulse speed 2.4, pulse amount 0.22, `autoCreateMissingEffects = true`.
- Public state/events: `IsInitialized`, `SelectedPlant`, `HoveredPlant`, `ActiveTool`, `WaterBurstCount`, `FertilizerBurstCount`, `PruneBurstCount`, `OnBurstEmitted(CareTool, Vector3)`, particle/ring accessors, `IsSelectionRingVisible`, `IsHoverRingVisible`.
- Public methods: `ConfigureExternalEffects(...)`, `EnsureInitialized()`, `AdvanceEffects(deltaTime)` (deterministic test/preview stepping), `PlayWaterBurst(hitPoint, plant?)`, `PlayFertilizerBurst`, `PlayPruneBurst`, `SetSelectedPlant`, `SetHoveredPlant(plant, tool)`, `ClearSelection`, `ClearHover`, `InvalidateRingAnchors`, `GetToolRingColor(tool)`.
- Static shared builders used by runtime and editor: `ConfigureWaterBurst`, `ConfigureFertilizerBurst`, `ConfigurePruneBurst`, `CreateParticleMaterial`, `CreateRingMaterial`, `CreateSoftCircleTexture`, `CreateSparkleStarTexture`, `CreateLeafTexture`, `CreateRingGlowTexture`, `CreateQuadMesh`, `GetRingQuadScale`.
- `Update()` does nothing outside Play mode; in Play mode calls `EnsureInitialized()` and `UpdateRings(Time.unscaledDeltaTime)`.

#### `InteractionPrefabBuilder` (`VirtualPlantCaretaker.Editor`, static editor utility)

- Menu **`Tools > Virtual Plant Caretaker > Build Interaction Feedback Prefabs`** (`BuildAll()`): ensures folders `Assets/Prefabs/Interaction/{Materials,Textures}`, generates PNGs via `CareFeedbackVFX.Create*Texture` + `EncodeToPNG`, imports with `TextureImporter` (`alphaIsTransparency`, clamp, bilinear, uncompressed, max size 128, mipmaps), creates/reuses persistent material assets with `AssetDatabase.CreateAsset`/`EditorUtility.CopySerialized`, saves burst prefabs, the ring prefab (primitive Quad, collider removed, rotated X=90, ring material, shadows off, disabled), and `InteractionFeedbackRig.prefab` (root `CareFeedbackVFX`, children wired via `ConfigureExternalEffects`). Does not open or save any scene.
- Menu **`Tools > Virtual Plant Caretaker > Validate Interaction Feedback Prefabs`** (`ValidatePrefabs(out report)`): checks all five prefabs load, burst prefabs have `ParticleSystem`, ring has `MeshRenderer`, rig has `CareFeedbackVFX` with 3 particle systems + 2 ring renderers and >=5 children.

---

## 4. Integration Contract (How Other Members Connect to My Work)

### Public API Exposed by Member 3

#### `GardenInteractionController` (namespace `VirtualPlantCaretaker.Environment`)

| Member | Signature / Type | Purpose |
|---|---|---|
| `ActiveTool` | `CareTool` (get) | Current care tool selected via keys 1–3 / HUD |
| `SelectedPlant` | `PlantSimulation` (get) | Active plant (falls back to serialized `simulation`) |
| `RegisteredPlants` / `RegisteredPlantCount` | `IReadOnlyList<PlantSimulation>` / `int` | Multi-plant registry view |
| `OrbitController` / `FeedbackVfx` | `CameraOrbitController` / `CareFeedbackVFX` | Access to camera/VFX subcomponents (auto-resolved) |
| `CameraMode` | `CameraViewMode` | Current camera mode (`CloseUp`/`Overview`) |
| `LastInteraction` | `InteractionEvent` | Most recent telemetry record |
| `TotalInteractionAttempts`, `SuccessfulInteractions`, `FailedInteractions`, `InteractionSuccessRate` | `int` / `float` | Telemetry counters and fraction (1.0 if no attempts) |
| `LastFeedbackMessage`, `LastFeedbackTime` | `string` / `float` | HUD status message + timestamp |
| `OnPlantSelected` | `event Action<PlantSimulation>` | Fired when active plant changes (M5 HUD refresh) |
| `OnInteractionLogged` | `event Action<InteractionEvent>` | Every counted attempt incl. rejections (M5 metrics) |
| `OnCareFeedbackTriggered` | `event Action<InteractionEvent>` | Successful care action only (M4 audio/VFX hook) |
| `ConfigureLinks(PlantSimulation, DayNightCycle, GardenAudioManager, Camera, Transform, Renderer)` | `void` | Existing M5 `GardenSceneBuilder` wiring method (unchanged signature) |
| `ConfigureFeedbackVfx(CareFeedbackVFX)` | `void` | Explicitly assign rig/prefab instance; wires legacy particle refs through |
| `RegisterPointerOverUICheck(Func<Vector2, bool>)` | `void` | HUD occlusion guard (returns true when pointer over UI) |
| `SelectTool(CareTool)` | `void` | Set active tool (updates hover ring color) |
| `RegisterPlant` / `RegisterPlants` / `ClearRegisteredPlants` | `void` | Generic N-plant registry |
| `SelectPlant(PlantSimulation plant, bool focusCamera = true)` | `void` | Select/focus plant; updates soil renderer, ring, camera |
| `SetCameraMode(CameraViewMode)` / `ToggleCameraMode()` | `void` | Overview ↔ Close-Up switching |
| `IsToolOnCooldown(CareTool)` / `GetRemainingCooldown(CareTool)` | `bool` / `float` | Cooldown introspection for HUD/tests |
| `PerformToolAction(CareTool tool, Vector3? effectWorldPos = null)` | `bool` | Direct action on selected plant / lamp (HUD buttons, Spacebar, tests) |
| `SimulateInteraction(CareTool tool, Vector2 screenPos, bool bypassCooldown = false)` | `InteractionEvent` | Deterministic world-raycast call (M5 benchmark; ignores UI guard) |
| `SimulateInteraction(CareTool tool, Vector2 screenPos, bool bypassCooldown, bool ignoreUiGuard)` | `InteractionEvent` | Full overload; pass `ignoreUiGuard: false` to exercise HUD guard (early return, not counted) |
| `ResetTelemetry()` | `void` | Zero counters/telemetry state between benchmark scenarios |

#### `CameraOrbitController` / `CameraViewMode` public API

- `CameraViewMode { Overview = 0, CloseUp = 1 }` enum; `Configure(...)`, `SetPointerOverUICheck`, `SetOrbitTarget`, `SetOverviewTargets`, `FocusOn`, `SetMode`, `ToggleViewMode`, `SnapImmediate`, properties listed in Section 3. M5 can place a `CameraOrbitController` explicitly on `GardenSystems` or rely on the controller's Play-mode auto-creation; `OrbitController` property exposes it for HUD/tests.

#### `CareFeedbackVFX` / Prefab Hooks

- Instantiate **`Assets/Prefabs/Interaction/InteractionFeedbackRig.prefab`** in the scene (or via M5's `GardenSceneBuilder`) and call `controller.ConfigureFeedbackVfx(rig.GetComponent<CareFeedbackVFX>())`, **or** leave the controller's `feedbackVfx` field empty: in Play mode it automatically finds/creates `CareFeedbackVFX` and provisions all particle systems and rings at runtime.
- Individual burst prefabs (`WaterFeedbackVFX.prefab`, `FertilizerFeedbackVFX.prefab`, `PruneFeedbackVFX.prefab`) and `SelectionHighlightRing.prefab` are reusable standalone assets; assign them via `CareFeedbackVFX.ConfigureExternalEffects(water, nutrient, prune, selectionRing, hoverRing)` if custom scene instances are preferred.
- Runtime public API for tests: `PlayWaterBurst/PlayFertilizerBurst/PlayPruneBurst(Vector3 hitPoint, PlantSimulation plant = null)`, `SetSelectedPlant`, `SetHoveredPlant(plant, CareTool)`, `ClearSelection`, `ClearHover`, `AdvanceEffects(deltaTime)`, `OnBurstEmitted(CareTool, Vector3)`, burst counters, `WaterParticles/NutrientParticles/PruneParticles`, `SelectionRingRenderer/HoverRingRenderer`.

### Inputs Required from Teammates

| Teammate | Required public API / wiring | How M3 consumes it |
|---|---|---|
| **M1** (`PlantSimulation`, `PlantState`, `PlantConfig`) | `ApplyWater() : bool`, `ApplyFertilizer() : bool`, `ApplyPrune() : bool`; `Moisture`, `Nutrients`, `Health`, `CurrentState`, `Config.moistureOptimalMax`, `transform` | Care impulses + validation thresholds; optional `ConfigureScenarioState(...)` / `ResetSimulation(...)` used in tests/benchmark |
| **M4** (`DayNightCycle`, `GardenAudioManager`) | `bool ToggleGrowLamp()`; `PlayWaterSfx()`, `PlayFertilizeSfx()`, `PlayPruneSfx()`, `PlayLampToggleSfx(bool)` | Grow Lamp tool + audio feedback |
| **M5** (`GardenHUD`, `GardenSceneBuilder`, `BenchmarkRunner`) | `GardenHUD.IsPointerOverHUD(Vector2)` registered via `RegisterPointerOverUICheck`; serialized links set via `ConfigureLinks(...)`; optional instantiate `InteractionFeedbackRig.prefab` and call `ConfigureFeedbackVfx(...)`; benchmark calls `SimulateInteraction(CareTool, screenPos, bypassCooldown: true)` | HUD occlusion guard, scene wiring, deterministic interaction benchmark, HUD reads telemetry/events |

### Key Behavior Notes for Integrators

- **Scene wiring is optional at runtime:** if `mainCamera`, `dayNightCycle`, `audioManager`, `orbitController`, or `feedbackVfx` are unassigned, Play mode auto-resolves/adds them (`EnsureRuntimeLinks`, `EnsureOrbitController`, `EnsureFeedbackVfx`). For edit-mode/tooling reliability, M5's builder should still assign serialized links via `ConfigureLinks`.
- **Legacy compatibility:** `ConfigureLinks` signature and serialized particle fields are unchanged. If a scene has old particle references assigned, `EnsureFeedbackVfx()` forwards them to `CareFeedbackVFX.ConfigureExternalEffects(...)` instead of auto-provisioning replacements.
- **Telemetry semantics:** `OnInteractionLogged` fires for every counted attempt (success and rejection); `OnCareFeedbackTriggered` fires only on `applied == true`. Pointer-over-UI returns early and is **not** counted in totals. `bypassCooldown: true` also skips cooldown start for deterministic benchmark scenarios.
- **Events for M4:** M4 may either let the controller call `GardenAudioManager.Play*` directly (current implementation, zero-latency) or subscribe to `OnCareFeedbackTriggered` for additional spatial/SFX reactions; avoid double-playing the same clip.
- **Soil wetness ownership:** the controller currently tints the selected soil renderer via `MaterialPropertyBlock` dry→wet by `Moisture`. This overlaps M4's planned `SoilWetnessController`; M4 should own final soil wetness (or M3's tint should be disabled in the builder wiring) so material/visual behavior is not double-driven. Because M3 uses `MaterialPropertyBlock`, no `.mat` assets are mutated.
- **Full PR handoff notes:** see Appendix A (copy-pasteable for M4/M5 PR descriptions).

---

## 5. Verification, Edge Cases & Quantitative Results

### Environment & Method

- **Editor:** Unity `6000.7.0f1`, URP `17.7.0`, Input System `6.7.0`, Windows DX11, scene `Assets/Scenes/MainGarden.unity` loaded, branch `feat/m3-interaction`.
- **Method:** automated assertions executed inside the running Unity Editor via the Unity MCP `Unity_RunCommand` harness (edit-mode tests and a real Play-mode smoke test). Test temp objects were destroyed in `finally` blocks; scene `isDirty` was checked before/after each run. No scene or teammate file was saved/modified.

### Compilation

- `EditorUtility.scriptCompilationFailed == False`, `isCompiling == False`; `compilationLogs: ""` (0 C# errors / 0 C# warnings; Unity console showed only unrelated Unity AI account network messages, no script/asset errors).
- Play-mode runtime console after exit: `errorCount = 0`, `warningCount = 0`.

### Edit-Mode Interaction Tests (Phases A–B, `da541cb`)

Covered `T1–T15`, `N1–N7`, `U1–U2` scenarios (multi-plant registry, raycast validation, camera, telemetry, UI guard):

| Check | Observed result |
|---|---|
| Click empty air (off-target) | Rejected with `NoTargetHit`, not applied, counted as failure |
| Click plant → Water | Applied, moisture increase $\Delta M = +0.260$ (matches M1 `ApplyWater` impulse) |
| Click plant → Fertilize | Applied, nutrients increase $\Delta N = +0.280$ |
| Click pot / soil (sibling of plant) | Resolves to nearest registered plant and applies tool |
| Prune on `Seedling` | Rejected with `InvalidStage`; state unchanged |
| Prune on `Vegetative` | Applied, health increase $\Delta H = +0.120$ (M1 additionally applies overwatering moisture relief when $M > M_{\text{opt,max}}$) |
| Water at saturation ($M \ge 0.98$) | Rejected with `NoEffect`, no state change |
| Immediate repeat action (within 0.35 s) | Rejected with `Cooldown`; second call with `bypassCooldown: true` succeeds |
| Click grow lamp base | Tool overridden to `ToggleGrowLamp`; lamp toggled ON then OFF via `DayNightCycle.ToggleGrowLamp()` |
| HUD guard / `PointerOverUI` | Rejected with `PointerOverUI`; not counted in `TotalInteractionAttempts` |
| Telemetry counters & events | `TotalInteractionAttempts`, `SuccessfulInteractions`, `FailedInteractions`, `LastInteraction`, `OnInteractionLogged`, `OnCareFeedbackTriggered` increment/fire correctly |
| 3-arg `SimulateInteraction(tool, screenPos, bypassCooldown)` overload | Works (delegates to 4-arg with UI guard ignored) |
| Close-Up camera focus (`FocusOn`, snap) | Position error `0`, `LookRotation`/look-dot `1` toward focus |
| Overview camera (`SetOverviewTargets`, `SnapImmediate`) | Framed distance `2.026 m`, within `[1.6, 5.5] m` clamp |
| Scene integrity | `isDirty` before = `False`, after = `False`; `MainGarden.unity` diff empty |

### Edit-Mode VFX / Prefab Tests (Phase C, `61bc68f`)

| Check | Observed result |
|---|---|
| Material assets shader/blend setup | All 4 use URP shaders (`Particles/Unlit` ×3, `Unlit` ring); `_Surface=1`, `_SURFACE_TYPE_TRANSPARENT=True`, `_SrcBlend=5`, queue `3000`; Water/Prune `_DstBlend=10` (alpha), Fertilizer/Ring `_DstBlend=1` (additive); expected procedural textures wired |
| `WaterFeedbackVFX.prefab` burst direction | Emitted `24`, $\overline{v}_y = -3.314\,\text{m/s}$ (downward droplet arc), avg speed `3.323 m/s`, `playOnAwake=False`, `loop=False`, gravity `1.85`, renderMode `Stretch`, material `WaterBurstMat` |
| `FertilizerFeedbackVFX.prefab` burst direction | Emitted `24`, $\overline{v}_y = +1.046\,\text{m/s}$ (rising sparkles), avg speed `1.063 m/s`, gravity `-0.22`, renderMode `Billboard`, material `FertilizerBurstMat` |
| `PruneFeedbackVFX.prefab` burst direction | Emitted `24`, $\overline{v}_y = +0.180\,\text{m/s}$ after 0.12 s sim (upward launch then gravity), `playOnAwake=False`, gravity `0.90`, renderMode `Billboard`, material `PruneBurstMat` |
| Runtime auto-provision (`EnsureInitialized` on empty component) | `IsInitialized=True`, 5 children (3 particle systems + 2 rings), all refs non-null; burst counts `1/1/1`; `OnBurstEmitted` fired 3 times |
| Selection/hover ring placement vs. `PotRim` | Selection position error `0.018 m` offset applied (anchor error `0.0000 m`), scale error `0.0000`; rings visible when targets set, hidden (`enabled=False`) after clear/fade; hover ring y > selection ring y |
| `InteractionFeedbackRig.prefab` wiring | `GetComponent<CareFeedbackVFX>()` present, 5 children, all particle/ring refs assigned, shared ring material valid; rings initially disabled |
| `InteractionPrefabBuilder.ValidatePrefabs` | **PASS 6/6**: Water/Fertilizer/Prune burst prefabs, SelectionHighlightRing, rig component+effects; `Rig children=5 waterMaterial=True rings=True` |

### Play-Mode Smoke Test (existing scene, no scene edits)

| Check | Observed result |
|---|---|
| Enter Play mode | `isPlaying=True`; `GardenInteractionController.FeedbackVfx` auto-created on controller GO (`vfxFound=True`, `vfxOnControllerGO=True`, 5 children, all refs); `OrbitController` found and initialized |
| Selection ring tracks `PotRim` at runtime | Ring enabled at `(0.000, 0.763, 0.000)`; expected rim top `0.745 + 0.018 = 0.763`; anchor error `0.0000` |
| Controller → VFX feedback delegation via `SimulateInteraction` | Fertilize: `applied=True`, `FertilizerBurstCount` +1, `OnBurstEmitted` fired; Water: `applied=True`, `WaterBurstCount` +1, total emitted events 2 |
| Live particles after injection | Water `28` alive, Nutrient `24` alive (matches configured burst counts) |
| Diegetic hover ring | `SetHoveredPlant(sim, Prune)` → hover ring enabled, scale `1.124` (`2*(0.46+0.012)/0.84 ≈ 1.124`); `ClearHover()` + fade → hidden |
| Scene integrity after Play mode exit | `isDirty=False`; `MainGarden.unity` untouched; no runtime console errors/warnings |

### Edge Cases Handled

- Empty-air miss (`NoTargetHit`), invalid non-care object hit (`InvalidTarget`), HUD click blocking (`PointerOverUI`, not counted), null camera (`ToolUnavailable`), null `DayNightCycle` (`ToolUnavailable`), null `AudioManager` (null-conditional safe), null `soilRenderer` (skip soil tint).
- Lamp hit from any child collider/transform (`GrowLampBase`, `GrowLampShade`, etc.) walks up the hierarchy to `"Lamp"`; plant capsule does not block clicking the base in close-up; lamp click always toggles regardless of active tool.
- Pot/soil click with pot as sibling of plant resolves via registered-plant nearest-distance fallback (≤3.0 m) rather than requiring `PlantSimulation` in parent.
- Pruning `Seedling` rejected (`InvalidStage`); pruning already healthy/well-aerated plant rejected (`NoEffect`); overwatering/over-fertilizing rejected (`NoEffect`) at saturation threshold 0.98.
- Cooldown is per-tool (not global), unscaled-time based; `bypassCooldown` skips both checking and setting for deterministic benchmarks.
- Legacy serialized particle refs null → auto-provisioning in Play mode; legacy legacy-player fallback works in edit-mode when VFX not initialized; repeated `EnsureInitialized()` idempotent; `ConfigureExternalEffects` replaces runtime-owned objects and destroys orphaned runtime objects; `OnDestroy` cleans up runtime-generated textures/materials/meshes; `AdvanceEffects`/`UpdateRings` exposed for deterministic edit-mode verification.
- Rings: anchor cache invalidation available; fallback anchor `(plant pos, radius 0.45 m)` for future plant prefabs without named pot/soil renderers; ring renderers disabled when faded; material double-sided (`Cull Off`) and no shadows; `OnBurstEmitted`, burst counters, and `Is*RingVisible` expose state for automated tests.
- Multi-plant: registry supports N plants; overview targets auto-refreshed on register/clear; `Switch`/`SelectPlant` updates selected soil renderer & camera target; hover feedback restricted to care targets (lamp excluded from hover ring).

---

## 6. Limitations & Future Improvements

> **Scope note:** This subsystem makes no clinical, medical, or therapeutic claims; it is an interactive virtual-plant simulation for the course project.

1. **Desktop mouse/keyboard only:** The module uses the New Input System for desktop mouse/keyboard; VR hand-tracking controllers, touch gestures, and gamepad/rebindable input maps are not implemented (out of scope for the current desktop build).
2. **Simplified collider picking:** Plant selection relies on the existing `CapsuleCollider` around the plant canopy and name/nearest-distance heuristics for pot/soil meshes. Dense multi-plant layouts where pots are closer than 3 m to multiple plants could mis-assign a pot click; future work should add explicit per-plant pot/soil colliders or a `CareTarget` component carrying the owning `PlantSimulation`.
3. **Hover feedback cost:** `UpdateHoverFeedback()` performs one `Physics.Raycast` every frame in Play mode even when the mouse hasn't moved and resolves the plant from the hit. It can be throttled to pointer movement or to a fixed cadence for lower CPU cost when many plants/objects are added.
4. **Anchor discovery cost & heuristic:** `CareFeedbackVFX` finds pot rim anchors via `FindObjectsByType<Renderer>()` name search (`"Rim"` → `"Soil"` → `"Pot"`) once per plant and caches it; this is fine for a handful of plants, but large scenes should expose direct anchor transforms or a `CareTarget` component instead of scene-wide searches and string matching. The fallback anchor (0.45 m at plant root) is approximate for prefabs lacking named pot renderers; non-circular pots use the max horizontal renderer extents so the ring is axis-agnostic but visually circular.
5. **Runtime-auto-provisioned assets are per-instance:** If multiple `CareFeedbackVFX` components exist without prefab refs, each generates its own runtime textures/materials (destroyed on `OnDestroy`). For multi-instance scenes, use the generated `InteractionFeedbackRig.prefab`/material assets so assets are shared.
6. **Soil wetness overlap with Member 4:** The controller's selected-soil `MaterialPropertyBlock` tint (dry `(0.49,0.37,0.25)` → wet `(0.18,0.12,0.08)` by moisture) duplicates M4's planned `SoilWetnessController`. Coordinate ownership so only one system drives final soil color/smoothness; M3's tint intentionally uses MPBs so it never dirties material assets.
7. **Selection/hover rings are single-target:** Only the selected plant gets a pulsing selection ring and only the hovered plant gets the tool-colored hover preview ring; per-plant simultaneous highlights (e.g., overview of all pots) are not implemented. Rings are unlit additive quads at fixed height offsets; on unusually shaped pots/rims they could intersect or float slightly — tuneable via serialized margins/offsets.
8. **Particle burst tuning is procedural rather than photorealistic:** Textures are generated procedurally (soft circle, 4-point sparkle star, leaf blade, Gaussian ring) for zero external art dependencies; results are stylized URP effects without collision, splashes, or fluid simulation. The legacy controller fallback path (no `CareFeedbackVFX`) uses the old smaller bursts (26/24/16), so edit-mode-only visual behavior differs slightly from runtime.
9. **HUD guard depends on Member 5:** If `GardenHUD` never calls `RegisterPointerOverUICheck` (or provides an incorrect `IsPointerOverHUD`), clicks over the HUD can pass through to raycasts/camera; `SimulateInteraction`'s 3-arg overload deliberately ignores UI for benchmarks, so HUD occlusion testing must use the 4-arg overload with `ignoreUiGuard: false`.
10. **Benchmark/FPS delta not yet measured in this branch:** This report verifies compile, interaction correctness, VFX behavior, and Play-mode integration, but does not claim a final FPS number — M5's benchmark/profiler harness owns FPS scaling measurements after wiring `SimulateInteraction` and the VFX rig. VFX is designed to stay lightweight (burst-only, max 128 particles/system, no per-frame allocations in steady state).
11. **Grow Lamp visual feedback:** M3 only toggles the M4 `DayNightCycle` lamp and emits feedback text/audio; bulb emissive, spotlight transitions, and lamp-specific VFX remain M4's responsibility.

---

## 7. AI-Assisted Development Disclosure

AI coding assistance was used for drafting and refactoring Member 3's C# scripts and report text, as disclosed under the project's Section 08 documentation requirements. All generated code, prefabs/materials/textures, and quantitative results in this report were reviewed, executed, and verified by the author inside Unity `6000.7.0f1` (0 C# errors/warnings, `InteractionPrefabBuilder.ValidatePrefabs` PASS 6/6, edit-mode interaction tests, and Play-mode smoke test); no metrics were fabricated and no teammate-owned files or `MainGarden.unity` were modified.

---

## Appendix A — PR Handoff Notes for Teammates

### For Member 5 (`GardenSceneBuilder.cs`, `GardenHUD.cs`, `BenchmarkRunner.cs`)

- **No scene edits from M3:** `Assets/Scenes/MainGarden.unity` was never modified. Play mode already auto-provisions `CameraOrbitController` and `CareFeedbackVFX` on the controller object if fields are unassigned. In `GardenSceneBuilder.cs`, optionally make wiring explicit without changing the `MainGarden.unity` hand-edit rule:
  - Keep the existing `controller.ConfigureLinks(simulation, dayNightCycle, audioManager, mainCamera, orbitTarget, soilRenderer)` call (signature unchanged).
  - To use the committed prefab rig: instantiate `Assets/Prefabs/Interaction/InteractionFeedbackRig.prefab` under the systems object (or scene root) and call `controller.ConfigureFeedbackVfx(rig.GetComponent<CareFeedbackVFX>())`; set the controller's serialized `feedbackVfx` field in the builder if preferred.
  - Alternatively leave `feedbackVfx` empty — `EnsureFeedbackVfx()` finds/creates `CareFeedbackVFX` in Play mode and generates bursts/rings automatically.
  - For the diegetic hover ring, ensure `GardenHUD` calls `controller.RegisterPointerOverUICheck(IsPointerOverHUD)` (or equivalent) in the builder; M3 already forwards this guard to both orbit input and hover/interaction raycasts.
- **BenchmarkRunner integration:** replace direct state validation checks with deterministic calls such as:
  ```csharp
  Vector2 screen = mainCamera.WorldToScreenPoint(plant.transform.TransformPoint(new Vector3(0f, 0.55f, 0f)));
  InteractionEvent evt = controller.SimulateInteraction(CareTool.Water, screen, bypassCooldown: true);
  // evt.hitSuccess, evt.applied, evt.rejectionReason, evt.latencyMs
  ```
  - Valid sample: aim at the plant capsule / pot / soil. Off-target sample: a screen point with no collider → `NoTargetHit`. Invalid-stage sample: `CareTool.Prune` on a `Seedling` → `InvalidStage` (set up via `ConfigureScenarioState` or scenario state). HUD-blocking test: call the 4-arg overload with `ignoreUiGuard: false` and verify `PointerOverUI` (early return, not counted).
  - Read telemetry from `OnInteractionLogged`/`LastInteraction`/`TotalInteractionAttempts`/`SuccessfulInteractions`/`FailedInteractions`/`InteractionSuccessRate`; call `ResetTelemetry()` between scenarios.
  - `SimulateInteraction` calls `Physics.SyncTransforms()` internally, so it works in edit-mode benchmark runs too.
- **HUD hooks:** `ActiveTool`, `SelectedPlant`, `CameraMode`, `SelectTool`, `PerformToolAction`, `SelectPlant`, `ToggleCameraMode`, `IsToolOnCooldown`, `GetRemainingCooldown`, `LastFeedbackMessage`, `OnPlantSelected`, `OnInteractionLogged` are all public and stable.
- **Note:** `OnInteractionLogged` fires for every counted attempt; `OnCareFeedbackTriggered` only for applied actions. M4 audio calls happen directly in the controller today, so don't double-trigger identical SFX from the event unless intentionally layering.

### For Member 4 (`DayNightCycle.cs`, `GardenAudioManager.cs`, `SoilWetnessController.cs`)

- **APIs used by M3 unchanged:** `dayNightCycle.ToggleGrowLamp()` (returns `bool` lamp ON state) and `audioManager.PlayWaterSfx()`, `PlayFertilizeSfx()`, `PlayPruneSfx()`, `PlayLampToggleSfx(bool lampOn)`. Null-safe when components are missing.
- **SFX hook:** M3 already invokes those audio calls on successful actions. `OnCareFeedbackTriggered(InteractionEvent)` is also emitted for applied actions if M4 prefers event-driven SFX/spatial one-shots; avoid double playback.
- **Soil wetness ownership:** M3's controller currently updates `soilRenderer` `_BaseColor`/`_Color` via `MaterialPropertyBlock` each frame for the selected plant (dry `(0.49,0.37,0.25)` → wet `(0.18,0.12,0.08)` by `Moisture`). This overlaps the planned `SoilWetnessController`; M4 should own final wetness (including smoothness/specularity) and M3's tint can be left as a fallback or the soil renderer reference can be left null in wiring when M4's controller takes over. No material assets are mutated by M3.
- **Grow Lamp:** clicking the lamp base (or pressing `4`) calls `ToggleGrowLamp()`; M3 displays feedback text + plays `PlayLampToggleSfx`. Bulb emissive/spotlight transition visuals remain in M4.

### For Member 1 (`PlantSimulation.cs`) — no changes requested

- M3 consumes `ApplyWater()`, `ApplyFertilizer()`, `ApplyPrune()`, `Moisture`, `Nutrients`, `Health`, `CurrentState`, `Config.moistureOptimalMax`, and `transform`. Validation thresholds in M3 match the observed M1 impulses ($\Delta M = 0.260$, $\Delta N = 0.280$, $\Delta H = 0.120$ in tests); if M1 changes care impulse magnitudes or saturation behavior, update the optional `SaturatedThreshold = 0.98` / prune threshold comments in `GardenInteractionController` accordingly.
