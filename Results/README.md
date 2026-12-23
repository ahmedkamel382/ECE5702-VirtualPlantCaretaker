# Evaluation Results — Virtual Plant Caretaker

This directory stores canonical scientific evaluation datasets, procedural geometry & LOD verification metrics, publication-ready IEEE figures (`300 DPI PNG` + vector `PDF`), Full HD runtime screenshots, and portable figure-reproduction scripts.

## Directory Layout

### Top-Level Canonical Scientific 30 Outputs (`30/30 PASS`)
- `metrics.csv` — Complete 30-scenario (`10 scenarios × 3 species`: Sunburst Herb, Desert Succulent, Shade Orchid) quantitative evaluation metrics (`30 PASS, 0 PARTIAL, 0 FAIL`, `0.0` reproducibility drift, `6/6` SHA-256 hash-matched Proposed vs. Baseline schedule pairs).
- `benchmark_summary.json` — Structured JSON summary with species configuration provenance, schedule equivalence proofs, and scenario verdicts.
- `timeseries_trajectories.csv` — Canonical 2-second grid state trajectories (`M, L, N, H, G`, FSM state) across all 30 scenarios.
- `member2_geometry_metrics.csv` — Procedural FSPM geometry & 3-level LOD verification table (`54/54 PASS`, `0.000000` max normal error).

### Canonical Integrated Sub-Experiments (`Results/integrated/`)
- `scientific30_fixed_herb_metrics.csv` — Preserved cross-species control applying Herb's schedule unchanged to all three species (`21 PASS / 3 PARTIAL / 6 FAIL`), proving genuine `PlantConfig` physiological divergence.
- `legacy6_metrics.csv` & `legacy6_benchmark_summary.json` — Backward-compatible Legacy 6 regression (`6/6 PASS` on genuine `DefaultPlantConfig` even with `ShadeOrchid` selected).
- `euler_vs_rk4_comparison.csv` & `euler_vs_rk4_summary.json` — Controlled 60× Explicit Euler vs. RK4 accuracy study (`12` runs = `3` species × `{0.05 s, 0.25 s}` × `{Euler, RK4}` vs. `dt = 0.01 s` RK4 numerical reference: **`805×–101,739×`** SSE reduction, `100%` FSM parity).
- `interaction_accuracy_latency.csv` & `interaction_accuracy_latency.json` — Live `SimulateInteraction` real 3D raycast & UI-guard audit (`14/14 = 100.0%` accuracy, `0.0808 ms` mean latency, `0.259 ms` P95).
- `fps_scaling.csv` & `fps_scaling_summary.json` — Validated 18-run native Windows x64 IL2CPP Direct3D 11 scaling campaign (`1/3/9` blooming potted plants × `LOD_Auto` vs. `LOD0_Forced` × `3` reps = `147,488` valid focused frames, `246.23–296.26 FPS`; standalone non-dev GPU timing honestly reported as `N/A`; multi-megabyte raw per-frame CSVs are archived externally rather than committed to Git).
- `rt60x_3species_{herb,succulent,orchid}_summary.json` — Integrated real-time `PlantSimulation.Update()` `1×` vs. `60×` stability (`3/3 PASS`, event-aware `pre_care`/`post_care` resampling, max error `0.000017`–`0.000798` vs. `< 0.05` strict threshold).
- `stem_placement_matrix.csv` — Shared geometry-derived stem-base root-ring validation (`-0.015 m <= stemDev <= +0.008 m`: `37/37` positive PASS across `3` species × `4` stages × `3` LODs + Split View, `2/2` negative float/bury tests rejected).
- `camera_framing_{1280x720,1366x768,1600x900}.json` — Multi-resolution Overview camera framing audits verifying all three pots and Grow Lamp stand sit unobstructed inside the HUD safe zone.

### Historical Pre-Integration Reference Inputs (`Results/historical_pre_integration/`)
Clearly separated pre-integration datasets (`DefaultPlantConfig`, Unity Editor Play Mode) required for Figures 03–07 and cross-campaign deduplication verification:
- `timestep_sensitivity.csv` (Canonical Euler timestep sensitivity)
- `matched_controls_trajectories.csv` (Equal-duration Low-Light, Nutrient Depletion & Unpruned matched controls)
- `phase10_1_fps_scaling_unpotted.csv` & `phase10_2_fps_scaling_potted.csv` (Editor DX11 Play-Mode baselines with hardware GPU timings)
- `realtime_60x_stability.json` & `realtime_60x_trajectories.csv` (`180 s` 6-impulse event-aware real-time `1×` vs. `60×` study)

### Publication-Grade Figures & Runtime Screenshots
- `Results/plots/` — All **12 paired 300-DPI PNG + Vector PDF IEEE figures** (`fig01`–`fig12`) plus `FIGURE_INDEX.md`.
- `Results/screenshots/` — 6 Full HD (`1920×1080`) live runtime screenshots covering Main Menu, Cold Start Overview, Blooming 3-Species Greenhouse, Shade Orchid Close-Up, Midnight Overcast + Grow Lamp, and Split-View Comparison.

## One-Command Figure Reproduction

```bash
pip install -r Results/requirements.txt
python Results/reproduce_all_figures.py
```
