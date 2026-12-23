# External Asset Credits & Provenance

> **Folder Scope Note:** `VirtualPlantCaretaker/Assets/` is strictly reserved for external-asset credits, licenses, and provenance documentation. All Unity runtime assets (scripts, scenes, shaders, materials, prefabs, configs, and audio clips) live exclusively inside `VirtualPlantCaretaker/Unity_Project/Assets/`.

All core 3D plant geometry, procedural materials, synthesized audio cues, runtime UI overlays, and evaluation visuals in **Virtual Plant Caretaker `v1.0.2`** are **100% procedurally generated in C# and HLSL** within **Unity 6.7 LTS (`6000.7.0f1`)** using the Universal Render Pipeline (URP `17.7.0` Forward+), with **zero downloaded or third-party 3D plant models, textures, or audio assets**.

---

## Original Procedural Assets (Team Implementation — `v1.0.2`)

| Asset | Subsystem & Author | Description | License |
| :--- | :--- | :--- | :--- |
| Coupled ODE/RK4 Plant Physiology, Species Configurations & Hysteresis FSM (`PlantSimulation`, `PlantStateMachine`, `PlantSaveSystem`, `HerbConfig`, `SucculentConfig`, `OrchidConfig`) | **Physiology & ODE Engine** — Roaa Ahmed Omran (`Unity_Project/Assets/Scripts/Simulation/`, `Unity_Project/Assets/Config/`) | Continuous 5-variable physiological ODE solver (RK4 & Forward Euler), 3 distinct botanical species profiles, 6-state hysteresis FSM, and atomic JSON serialization. | Original (Academic Submission) |
| Procedural 3D Multi-Species Plant Geometry & 4-Pass URP 17.7 Forward+ Foliage Shader (`SunburstHerb`, `DesertSucculent` volumetric rosette, `ShadeOrchid` bilateral blossoms, 3-level LOD, `FoliageWindURP.shader` & `.mat` presets) | **Procedural FSPM Geometry & URP Shader** — Ahmed Khalid (`Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/`) | 100% custom C# `UnityEngine.Mesh` synthesis (parallel-transport quaternion tubes, golden-angle phyllotaxis) and custom URP HLSL wind/subsurface shader driven by $G(t), M(t), N(t), H(t)$. | Original (Academic Submission) |
| Procedural Care Feedback Particle Systems, Highlight Rings & Procedural Particle Textures (`SoftCircleParticle`, `SparkleStarParticle`, `LeafParticle`, `InteractionRingGlow` PNGs + URP particle/ring materials & prefabs) | **Interactive Care Mechanics & Camera** — Omar Abdel Nasser (`Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/`) | 100% procedurally synthesized particle textures (`CareFeedbackVFX.Create*Texture`), URP transparent/additive materials, burst/ring prefabs, and damped orbit camera controller. | Original (Academic Submission) |
| Procedural Greenhouse Environment Prefabs, PBR Textures, Soft-Bokeh Dust Motes & 3D Spatial Day/Night PCM Audio (`GreenhouseBench`, `TerracottaPot`, `GrowLampRig`, `GreenhouseEnvironmentRig`, `Proc_*_Albedo.png`, `Env_*.mat`, `GreenhouseAtmosphereVFX`, `GardenAudioManager`) | **Dynamic Environment & Spatial Audio** — Hazem Taha (`Unity_Project/Assets/Scripts/Environment/`, `Unity_Project/Assets/Prefabs/Environment/`) | 100% procedurally generated Perlin/grain PBR textures, URP Lit materials, 3-slot greenhouse bench/pot/lamp prefabs, soft-disc sunbeam dust motes, and 44.1 kHz equal-power spatial PCM audio synthesis. | Original (Academic Submission) |
| Procedural Open Terracotta Planter & Recessed Soil Meshes, Responsive Botanical uGUI Dashboard & Full HD Main Menu (`OpenPotPresentation`, `GardenHUD`, `MainMenuOverlay`, `SplitViewportController`, `GardenSceneBuilder`) | **Evaluation, Split-View & UI** — Bassel Adel (`Unity_Project/Assets/Scripts/Evaluation/`, `UI/`, `Editor/`) | Watertight hollow terracotta planter (`594 v / 704 t`), recessed soil disk (`133 v / 160 t`), Lecture-6 Split-Viewport ablation rig, scientific benchmarks, and Full HD programmatic uGUI overlays built entirely in C#. | Original (Academic Submission) |

---

## Third-Party CC0 Assets

No third-party 3D models, textures, or audio files were imported into the `v1.0.2` release:

| Asset Name | Author / Source | Direct URL | License | Usage in Project |
| :--- | :--- | :--- | :--- | :--- |
| *(None — 100% procedural release)* | — | — | — | — |
