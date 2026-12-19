# External Asset Credits & Provenance (Section 08)

> **Folder Scope Note:** `VirtualPlantCaretaker/Assets/` is strictly reserved for **Section 08 external-asset credits, licenses, and provenance documentation**. All Unity runtime assets (scripts, scenes, shaders, materials, prefabs, configs, and audio clips) live exclusively inside `VirtualPlantCaretaker/Unity_Project/Assets/`.

All core 3D plant geometry, procedural materials, synthesized audio cues, and runtime HUD elements in **Virtual Plant Caretaker (Topic 02)** are procedurally generated in C# within **Unity 6.7 LTS (`6000.7.0f1`)** using the Universal Render Pipeline (URP `17.7.0`), with zero reliance on pre-made plant models.

---

## Original Procedural Assets (Team Implementation)

| Asset | Module / Branch | Description | License |
| --- | --- | --- | --- |
| Procedural 3D Multi-Species Plant Geometry & 4-Pass URP 17.7 Forward+ Foliage Shader (Sunburst Herb, Desert Succulent volumetric rosette, Shade Orchid bilateral blossoms, 3-level LOD, `FoliageWindURP.shader` & `.mat` presets) | Member 2 — `Unity_Project/Assets/Scripts/Geometry/`, `Unity_Project/Assets/Shaders/` (`feat/m2-geometry`, zero external plant 3D models) | 100% custom C# `UnityEngine.Mesh` synthesis and custom URP HLSL wind/subsurface shader driven by $G(t), M(t), N(t), H(t)$. | Original (Academic Submission) |
| Procedural Care Feedback Particle Systems, Highlight Rings & Procedural Particle Textures (`SoftCircleParticle`, `SparkleStarParticle`, `LeafParticle`, `InteractionRingGlow` PNGs + URP particle/ring materials & prefabs) | Member 3 — `Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/` (`feat/m3-interaction`, zero external VFX art assets) | 100% procedurally synthesized textures (`CareFeedbackVFX.Create*Texture`), URP transparent/additive materials, and burst/ring prefabs generated in C#. | Original (Academic Submission) |
| Procedural Greenhouse Environment Prefabs, PBR Textures, Atmosphere Dust VFX & 3D Spatial Day/Night PCM Audio (`GreenhouseBench`, `TerracottaPot`, `GrowLampRig`, `GreenhouseEnvironmentRig`, `Proc_*_Albedo.png`, `Env_*.mat`, `GreenhouseAtmosphereVFX`, `GardenAudioManager`) | Member 4 — `Unity_Project/Assets/Scripts/Environment/`, `Unity_Project/Assets/Prefabs/Environment/` (`feat/m4-environment`, zero external 3D/audio assets required) | 100% procedurally generated Perlin/grain PBR textures, URP Lit materials, 3-slot greenhouse bench/pot/lamp prefabs, soft-disc sunbeam dust motes, and 44.1 kHz PCM day/night/care audio synthesis with optional CC0 override slots. | Original (Academic Submission) |
| Procedural Garden Environment (ground, pedestal, terracotta pot, soil disc, grow-lamp rig) | `Unity_Project/Assets/Scripts/Editor/GardenSceneBuilder.cs` | Unity primitives configured with URP Lit materials. | Original |

---

## Third-Party CC0 Assets (Member 4 Optional Greenhouse Dressing / Audio Only)

External CC0 credit slots below are strictly reserved for Member 4's optional greenhouse background PBR textures (e.g., Poly Haven clay/wood/soil), distant exterior props (e.g., Kenney Nature Kit), or ambient audio loops (e.g., Freesound). **Never import external plant 3D models or non-CC0 assets.** Record every added external asset below before merging to `main`:

| Asset Name | Author / Source | Direct URL | License | Usage in Project |
| --- | --- | --- | --- | --- |
| *(None added yet — 100% procedural baseline)* | — | — | — | — |
