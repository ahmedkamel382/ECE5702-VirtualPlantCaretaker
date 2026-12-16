# External Asset Credits & Provenance (Section 08)

> **Folder Scope Note:** `VirtualPlantCaretaker/Assets/` is strictly reserved for **Section 08 external-asset credits, licenses, and provenance documentation**. All Unity runtime assets (scripts, scenes, shaders, materials, prefabs, configs, and audio clips) live exclusively inside `VirtualPlantCaretaker/Unity_Project/Assets/`.

All core 3D plant geometry, procedural materials, synthesized audio cues, and runtime HUD elements in **Virtual Plant Caretaker (Topic 02)** are procedurally generated in C# within **Unity 6.7 LTS (`6000.7.0f1`)** using the Universal Render Pipeline (URP `17.7.0`), with zero reliance on pre-made plant models.

---

## Original Procedural Assets (Team Implementation)

| Asset | Module | Description | License |
| --- | --- | --- | --- |
| Procedural 3D Plant Mesh (stem, phyllotactic branches, articulated leaf blades, blooming flower crown) | `Unity_Project/Assets/Scripts/Geometry/ProceduralPlantMesh.cs` | Dynamically constructed `UnityEngine.Mesh` driven by growth $G(t)$, turgor/moisture $M(t)$, and health $H(t)$. | Original (Academic Submission) |
| Procedural Garden Environment (ground, pedestal, terracotta pot, soil disc, grow-lamp rig) | `Unity_Project/Assets/Scripts/Editor/GardenSceneBuilder.cs` | Unity primitives configured with URP Lit materials. | Original |
| Synthesized Audio Clips (ambient wind, water splash, fertilizer chime, prune snip, lamp click, FSM chimes) | `Unity_Project/Assets/Scripts/Environment/GardenAudioManager.cs` | Runtime 44.1 kHz PCM waveform synthesis via `AudioClip.Create`. | Original |
| Care Feedback Particle Systems (water droplets, nutrient sparkles, prune flecks) | `Unity_Project/Assets/Scripts/Environment/GardenInteractionController.cs` | Procedural URP `ParticleSystem` bursts. | Original |

---

## Third-Party CC0 Assets (Background Dressing / Optional Audio)

Whenever a teammate adds any optional CC0 background texture (e.g., Poly Haven PBR clay/wood/soil), exterior prop (e.g., Kenney Nature Kit), or CC0 audio loop (e.g., Freesound) into `Unity_Project/Assets/`, record every asset below before merging to `main`:

| Asset Name | Author / Source | Direct URL | License | Usage in Project |
| --- | --- | --- | --- | --- |
| *(None added yet — 100% procedural baseline)* | — | — | — | — |
