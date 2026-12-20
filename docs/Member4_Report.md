# Member 4 Technical Implementation Report — Hazem Taha (GitHub: hazemt05 | ID: 221006723)

- **Subsystem:** Dynamic Environment, Day/Night URP Lighting, Soil Wetness & 3D Spatial Audio
- **Git Branch:** `feat/m4-environment`
- **Owned Paths:** `Unity_Project/Assets/Scripts/Environment/`, `Unity_Project/Assets/Prefabs/Environment/`

---

## 1. Module Overview & Owned Files

Member 4 delivers the complete **Dynamic Greenhouse Environment** subsystem for Unity 6.7 LTS (`6000.7.0f1`, URP `17.7.0`): a 24-hour directional solar/lunar lighting cycle with weather attenuation and wind output, dynamic PBR soil wetness shading driven by Member 1's moisture $M(t)$, 3D spatialized audio with equal-power day/night ambient crossfading, lightweight procedural sunbeam dust-mote particles, and reusable greenhouse environment prefabs with 100% original procedural PBR textures.

### Exact File Inventory
- **Runtime C# Scripts (`Unity_Project/Assets/Scripts/Environment/`):**
  - `DayNightCycle.cs` — 24-hour directional sun arc, sunrise/noon/sunset/night color-temperature gradients, soft URP shadows, nocturnal moonlight fill, `WeatherMode` (`Sunny`, `PartlyCloudy`, `Overcast`), wind vector field, Grow Lamp spotlight/emissive bulb, multi-plant $L(t)$ distribution, and zero-scene-edit auto-provisioning.
  - `SoilWetnessController.cs` — `MaterialPropertyBlock`-based (`GetPropertyBlock` safe) PBR soil albedo and URP `_Smoothness` wetness controller driven by `PlantSimulation.Moisture`.
  - `GardenAudioManager.cs` — 3D spatialized SFX emitter (`spatialBlend = 0.90`, logarithmic rolloff), equal-power day-to-night ambient crossfade (breeze + birdsong $\leftrightarrow$ night air + crickets), multi-plant FSM state chimes, and 44.1 kHz procedural PCM synthesis with optional CC0 override slots.
  - `GreenhouseAtmosphereVFX.cs` — Lightweight URP additive floating dust motes / sunbeam particles reactive to solar daylight, weather attenuation, Grow Lamp state, and wind drift.
- **Editor Prefab Generator (`Unity_Project/Assets/Scripts/Environment/Editor/`):**
  - `EnvironmentPrefabGenerator.cs` — Menu (`Tools/Virtual Plant Caretaker/Member 4/Generate Environment Prefabs & PBR Assets`) and batchmode (`GenerateAllAssetsBatch`) generator for all Member 4 textures, URP Lit materials, and prefabs.
- **Environment Prefabs (`Unity_Project/Assets/Prefabs/Environment/`):**
  - `GreenhouseBench.prefab` — Weathered timber potting bench with lower shelf, rear frame rail, and stone plinth.
  - `TerracottaPot.prefab` — Saucer, terracotta body, rim, and `PlantSoil` disc with `SoilWetnessController` pre-attached.
  - `GrowLampRig.prefab` — Articulated dark brushed-metal overhead grow lamp rig, emissive bulb, and URP `SpotLight`.
  - `GreenhouseEnvironmentRig.prefab` — Drop-in greenhouse assembly combining `GreenhouseBench`, `GrowLampRig`, 3-plant socket anchors (`PlantSlot_Left`, `PlantSlot_Center`, `PlantSlot_Right`), and `GreenhouseAtmosphereVFX`.
- **Procedural URP Materials & Textures (`Unity_Project/Assets/Prefabs/Environment/Materials/` & `Textures/`):**
  - `Env_GreenhouseWood.mat`, `Env_TerracottaClay.mat`, `Env_PottingSoil.mat`, `Env_GreenhouseStone.mat`, `Env_GrowLampMetal.mat`, `Env_GrowLampBulb.mat`
  - `Proc_WeatheredWood_Albedo.png`, `Proc_TerracottaClay_Albedo.png`, `Proc_OrganicSoil_Albedo.png`, `Proc_GreenhouseStone_Albedo.png`

---

## 2. Technical Design, Equations & Course Theory Links

### 2.1 Solar Elevation, Weather Attenuation & Effective Light $L(t)$ (Lectures 2, 3, 5, 7)
1. **Solar Arc & Directional Rotation (Lectures 3, 7):**
   Given simulated hour $h \in [0, 24)$, solar phase is:
   $$\phi(h) = \frac{2\pi(h - 6)}{24}, \qquad s(h) = \sin(\phi(h))$$
   so $s = 0$ at $06{:}00$ (sunrise) and $18{:}00$ (sunset), $s = +1$ at $12{:}00$ (zenith), and $s = -1$ at $00{:}00$ (midnight). The directional sun pitch rotates smoothly via quaternion orientation `Quaternion.Euler((h / 24) * 360 - 90, -32, 0)` (Lecture 7 gimbal-free rotation) while an opposite-azimuth shadowless moonlight fill illuminates the canopy during $s(h) < 0$.
2. **Weather / Cloud Cover Multiplier & Soft URP Shadows (Lecture 5 — Depth Cues):**
   `WeatherMode` sets target cloud transmission $\alpha_{\text{weather}} \in \{1.00\text{ (Sunny)},\; 0.65\text{ (PartlyCloudy)},\; 0.35\text{ (Overcast)}\}$, smoothed exponentially:
   $$\alpha(t + \Delta t) = \operatorname{Lerp}\!\left(\alpha(t),\; \alpha_{\text{target}},\; 1 - e^{-k_w \Delta t}\right)$$
   URP directional `shadowStrength` softens proportionally from $0.85$ (Sunny) to $0.28$ (Overcast), preserving soft depth cues on the bench and terracotta pot.
3. **Combined Photosynthetic Light Exposure $L(t)$ (Section 1.1):**
   $$L(t) = \operatorname{clip}\!\left(\max(0, s(h))\cdot \alpha(t) + L_{\text{night}} + L_{\text{lamp}}\cdot \mathbb{1}_{\text{lamp}},\; 0,\; 1\right)$$
   where $L_{\text{lamp}} = 0.58$ compensates at night or under overcast skies, making the interactive Grow Lamp strategically useful.

### 2.2 Exponential-Smoothed PBR Soil Wetness Shading (Lectures 1, 2)
`SoilWetnessController` filters live moisture $M(t)$ with a frame-rate-independent exponential smoothing filter (Lecture 1):
$$M_{\text{vis}}(t + \Delta t) = \operatorname{Lerp}\!\left(M_{\text{vis}}(t),\; M(t),\; 1 - e^{-k_s \Delta t}\right), \quad k_s = 6.0\text{ s}^{-1}$$
and maps $M_{\text{vis}}$ piecewise across dry ($[0, 0.55]$) and saturated ($[0.55, 1.0]$) bands onto URP Lit `_BaseColor` (light dry brown $\rightarrow$ rich loam $\rightarrow$ dark saturated earth) and `_Smoothness` ($0.06 \rightarrow 0.34 \rightarrow 0.78$ via a convex power curve $t^{1.35}$ so overwatered soil develops a wet specular sheen, Lecture 2 PBR lighting).

### 2.3 Equal-Power Day/Night Crossfade & 3D Spatial Audio (Lecture 1)
`GardenAudioManager` blends looping 44.1 kHz synthesized day ambience (low-pass breeze + birdsong chirps) and night ambience (deep night air + rhythmic cricket trills) using equal-power gains:
$$g_{\text{day}} = \sqrt{w_{\text{day}}}\,V_{\text{amb}}, \qquad g_{\text{night}} = \sqrt{1 - w_{\text{day}}}\,V_{\text{amb}}$$
where $w_{\text{day}}$ tracks `DayNightCycle.DaylightFactor` through an exponential smoothing filter, preventing loudness dips at dawn and dusk. Care SFX (`Water`, `Fertilize`, `Prune`, `ToggleGrowLamp`) and FSM chimes play from a dedicated child `SpatialSfxEmitter` (`spatialBlend = 0.90`, logarithmic rolloff, `minDistance = 1.2 m`, `maxDistance = 14 m`) positioned at the plant or grow-lamp world coordinates.

---

## 3. Code Summary & Architecture

- **Zero per-frame GC allocations:** `DayNightCycle` and `SoilWetnessController` reuse cached `MaterialPropertyBlock` instances (`GetPropertyBlock` called before every `SetPropertyBlock`) and pre-allocated `List<PlantSimulation>` buffers.
- **Zero `MainGarden.unity` merge conflicts:** `DayNightCycle.Start()` auto-provisions the nocturnal `MoonFillLight`, attaches `SoilWetnessController` onto `PlantSoil` (running in `LateUpdate()` to cleanly take visual authority over M3's legacy soil tint fallback), and creates `GreenhouseAtmosphereVFX` if absent — so everything works out-of-the-box in Play Mode while remaining explicitly wireable by Member 5 in `GardenSceneBuilder.cs`.
- **Clean resource lifecycle:** All procedurally synthesized `AudioClip`s, particle `Material`s, and `Texture2D`s are explicitly released in `OnDestroy()`.

---

## 4. Verification, Edge Cases & Quantitative Results

- **Unity `6000.7.0f1` Headless Compilation & Prefab Generation:**
  - Ran `Unity.exe -batchmode -nographics -quit -executeMethod VirtualPlantCaretaker.Environment.Editor.EnvironmentPrefabGenerator.GenerateAllAssetsBatch` — Exit Code `0`, generated all 4 prefabs, 6 URP Lit materials, and 4 procedural PBR `.png` textures under `Unity_Project/Assets/Prefabs/Environment/`.
  - Fixed Unity 6.7 `CS0618` deprecation warning on `FindObjectsByType<PlantSimulation>(FindObjectsSortMode.None)` $\rightarrow$ `FindObjectsByType<PlantSimulation>()`.
  - Clean re-verification pass (`verify_m4_clean.log`): **0 C# compiler errors (`error CS`) and 0 warnings (`warning CS`)**.
- **Edge Cases Handled:**
  - **Benchmark Determinism:** `DayNightCycle.SetBenchmarkOverride(true)` cleanly suppresses live light overwrites during Member 5's scripted benchmarks.
  - **No Double-Playing Care SFX:** Preserved all 0-arg `GardenAudioManager.Play*Sfx()` signatures called by Member 3's `GardenInteractionController` while adding world-position spatial overloads.
  - **Shared Material Safety:** Both `DayNightCycle` (grow-lamp bulb) and `SoilWetnessController` call `GetPropertyBlock` before writing properties.

---

## 5. Honest Technical Limitations

- **Sky & Atmosphere Model:** Sky transitions use camera background color + ambient gradient interpolation rather than a physically based Rayleigh/Mie procedural skybox or HDRI cubemap; there is no seasonal day-length variation or dynamic volumetric cloud shadow projection.
- **Procedural Audio & Textures:** Synthesized 44.1 kHz PCM loops (breeze, birdsong, crickets) and 256×256 procedural Perlin textures prioritize zero external dependencies and low memory footprint over studio-recorded audio fidelity or 2K photogrammetry PBR normal/roughness maps (optional CC0 drop-in slots are exposed in the Inspector for future replacement).
- **Non-Clinical Scope:** All ambient visuals and audio cues are designed strictly for interactive multimedia aesthetics and simulation feedback, with no clinical or therapeutic claims.

---

## 6. AI-Assisted Development Disclosure (Section 08)

- **Tools Used:** Antigravity (Google DeepMind agentic coding assistant) with Unity `6000.7.0f1` CLI batchmode verification.
- **Scope of Assistance:** Assisted with environment onboarding, implementing/upgrading Member 4's C# scripts (`DayNightCycle.cs`, `SoilWetnessController.cs`, `GardenAudioManager.cs`, `GreenhouseAtmosphereVFX.cs`, `EnvironmentPrefabGenerator.cs`), generating the procedural environment prefabs/textures, verifying 0-error/0-warning compilation in Unity `6000.7.0f1`, and structuring this technical report. All outputs were verified locally against Unity `6000.7.0f1` and the team's integration contracts in `docs/PROJECT_EXECUTION_PLAN.md`.

---

## Appendix A — PR Handoff Notes for Teammates

### Public APIs Exposed by Member 4
- **`DayNightCycle` (`VirtualPlantCaretaker.Environment`):**
  - Properties: `HourOfDay` / `TimeOfDayHours`, `DayCount`, `IsGrowLampOn` / `GrowLampEnabled`, `CurrentEffectiveLight`, `DaylightFactor`, `WeatherMode`, `WeatherLightMultiplier`, `WindStrength`, `WindDirection`, `SunDirection`, `DominantLightDirection`.
  - Methods: `ToggleGrowLamp()`, `SetGrowLamp(bool)`, `SetWeatherMode(WeatherMode, bool immediate = false)`, `CycleWeatherMode()`, `RegisterSimulation(PlantSimulation)`, `UnregisterSimulation(PlantSimulation)`, `SetBenchmarkOverride(bool)`, `ResetClock(float = 9.5f)`, `GetFormattedTime()`.
  - Events: `OnWeatherChanged(WeatherMode, float alpha)`, `OnGrowLampToggled(bool)`.
- **`SoilWetnessController` (`VirtualPlantCaretaker.Environment`):**
  - Methods: `ConfigureLinks(PlantSimulation, Renderer)`, `ForceRefresh()`.
  - Properties: `SmoothedMoisture`, `CurrentSmoothness`, `CurrentSoilColor`, `IsSaturatedVisual`.
- **`GardenAudioManager` (`VirtualPlantCaretaker.Environment`):**
  - Existing 0-arg API preserved: `PlayWaterSfx()`, `PlayFertilizeSfx()`, `PlayPruneSfx()`, `PlayLampToggleSfx(bool)`, `ToggleMute()`, `SetMuted(bool)`, `IsMuted`.
  - New 3D spatial API: `PlayCareSFX(CareTool, Vector3? worldPosition = null, bool lampTurnedOn = true)`, `PlayWaterSfx(Vector3)`, `PlayFertilizeSfx(Vector3)`, `PlayPruneSfx(Vector3)`, `PlayLampToggleSfx(bool, Vector3)`, `PlayBloomChime(Vector3?)`, `PlayWiltChime(Vector3?)`, `RegisterSimulation(PlantSimulation)`.

### Copy-Pasteable Wiring Snippets for Integration (Day 4 — `GardenSceneBuilder.cs` / Teammates)
```csharp
// Member 2 (PlantVisualController) — forward wind & dominant light each frame:
visualCtrl.SetWindParameters(dayNightCycle.WindStrength, dayNightCycle.WindDirection);

// Member 3 (GardenInteractionController) — optional spatial SFX at raycast hit point:
// (No change required; existing 0-arg calls already play spatially at the plant/lamp!)
audioManager.PlayCareSFX(CareTool.Water, hitPoint);

// Member 5 (GardenSceneBuilder / GardenHUD) — explicit multi-plant & weather wiring:
dayNightCycle.RegisterSimulation(plantSim);
audioManager.RegisterSimulation(plantSim);
soilWetness.ConfigureLinks(plantSim, soilRenderer);
// Leave M3's soilRenderer null once SoilWetnessController is explicitly wired.
// HUD Weather toggle button (uGUI Canvas — matches M5 GardenHUD.cs & ci_guardrails.py):
weatherButton.onClick.AddListener(() => { dayNightCycle.CycleWeatherMode(); UpdateWeatherLabel(); });
```

### Post-Merge Scene Integration Note (For `Paper.pdf`)
- In the merged `MainGarden.unity` scene (`4a31b52`), Member 5's `OpenPotPresentation` renders the open terracotta planters using Member 4's procedural PBR clay and soil materials (`Env_TerracottaClay.mat`, `Env_PottingSoil.mat`) and offsets `GrowLampRig` to `(0.32, 0.825, 0.68)` for clean camera framing across all 3 species.
