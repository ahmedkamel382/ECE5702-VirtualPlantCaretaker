# Member 3 Technical Implementation Report — [Full Name] ([Student ID])

- **Subsystem:** Interactive Care Mechanics, 3D Raycasting, Particle Feedback & Camera Controller
- **Git Branch:** `feat/m3-environment` *(or `feat/m3-interaction`)*
- **Owned Paths:** `Unity_Project/Assets/Scripts/Environment/GardenInteractionController.cs`, `Unity_Project/Assets/Scripts/Interaction/`, `Unity_Project/Assets/Prefabs/Interaction/`

---

## 1. Overview & Scope
- Summarize the Unity 6 New Input System 3D raycasting care tools (Water, Fertilize, Prune, Grow Lamp), multi-plant selection, smooth orbit/focus camera, procedural URP particle bursts, and interaction validation telemetry.

## 2. Implemented Files & Equations/Logic
- **Files Created / Modified:**
  - `Unity_Project/Assets/Scripts/Environment/GardenInteractionController.cs`
  - `Unity_Project/Assets/Scripts/Interaction/CameraOrbitController.cs` *(planned / added)*
  - `Unity_Project/Assets/Scripts/Interaction/CareFeedbackVFX.cs` *(planned / added)*
- **Interaction Algorithms & Course Theory Links (Lectures 3, 8):**
  - 3D-to-2D inverse projection raycasting (`Camera.ScreenPointToRay`) with HUD pointer-occlusion guard (`IsPointerOverHUD`).
  - Damped spherical orbit & LookAt camera framing with pitch/distance clamping.
  - Action validation & cooldown logic tracking `TotalInteractionAttempts`, `SuccessfulInteractions`, `FailedInteractions`, and `InteractionSuccessRate`.

## 3. Integration Contract for Other Members
- **Public Properties & Methods Exposed:**
  - `ActiveTool`, `SelectTool(CareTool)`, `PerformToolAction(CareTool, Vector3?)`, `RegisterPointerOverUICheck(Func<Vector2, bool>)`
  - Telemetry: `TotalInteractionAttempts`, `SuccessfulInteractions`, `FailedInteractions`, `InteractionSuccessRate`, `LastFeedbackMessage`
- **Inputs Required from Teammates:**
  - Invokes Member 1 care APIs (`ApplyWater`, `ApplyFertilizer`, `ApplyPrune`).
  - Toggles Grow Lamp on Member 4 (`DayNightCycle`) and triggers SFX on `GardenAudioManager`.
  - Receives HUD pointer-over checks from Member 5 (`GardenHUD`).

## 4. Verification & Test Output
- Unity `6000.7.0f1` compilation status (`0 errors, 0 warnings`).
- Raycast hit-accuracy tests (plant/pot/lamp clicks vs. off-target misses and HUD click blocking).
- Particle burst and camera orbit smoothness verification.

## 5. Known Limitations
- Document honest interaction limitations (e.g., mouse/keyboard desktop focus rather than VR hand-tracking controllers, simplified collider envelope around dynamic canopy).
