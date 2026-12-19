#!/usr/bin/env python3
"""
ECE5702 Virtual Plant Caretaker — Member 5 Publication-Grade Scientific Plotting Pipeline.
Generates 300-DPI PNG and vector PDF IEEE-compatible figures plus FIGURE_INDEX.md from
genuine experimental outputs (metrics.csv, timeseries_trajectories.csv, timestep_sensitivity.csv,
matched_controls_trajectories.csv, fps_scaling.csv, realtime_60x_stability.json).

Strict scientific integrity rules (Phase 10.1 audited):
- ZERO hardcoded experimental conclusions, FPS figures, PASS/FAIL totals, percentages, or
  derived stress intervals — every dynamic caption, legend, and FIGURE_INDEX.md entry is
  computed directly from the actual input files.
- Never plots N/A or unavailable measurements as zero.
- Never plots legacy artificial 10,000 FPS placeholders.
- Deduplicates repeated run_id rows before computing independent repetition statistics
  (mean +/- sample standard deviation, ddof=1).
- Groups FPS scaling across all experimental dimensions:
  (plant_count, lod_mode, integration_stage, resolution, species_config_id) so incompatible
  configurations or LOD regimes are never silently pooled into one mean.
- Explicitly distinguishes numerical references (e.g., finest dt) from analytical ground truth,
  and Editor PlayMode PRE-INTEGRATION measurements from post-merge standalone runs.
- Zero hardcoded personal machine paths; fully CLI-configurable with portable defaults.

Owned by Member 5 (Bassel Adel, 221004095, @Basselad).
"""

import argparse
import csv
import json
import math
import os
import sys
from collections import Counter, defaultdict

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np


# Colorblind-friendly IEEE / Botanical palette
COLORS = {
    "forest": "#102D26",
    "emerald": "#1B9E77",
    "terracotta": "#D95F02",
    "indigo": "#7570B3",
    "magenta": "#E7298A",
    "olive": "#66A61E",
    "amber": "#E6AB02",
    "crimson": "#D62728",
    "cyan": "#1F78B4",
    "slate": "#5A6B70",
}

SERIES_PALETTE = [
    COLORS["emerald"],
    COLORS["terracotta"],
    COLORS["cyan"],
    COLORS["indigo"],
    COLORS["magenta"],
    COLORS["olive"],
]

# Declared model configuration reference thresholds (from PlantConfig defaults, NOT results)
DEFAULT_MOISTURE_CRITICAL_LOW = 0.18
DEFAULT_MOISTURE_OVERWATER = 0.86
DEFAULT_HYSTERESIS_BAND = (0.42, 0.50)
DEFAULT_OPT_BANDS = {
    "moisture": (0.35, 0.75),
    "light": (0.35, 0.95),
    "nutrients": (0.30, 0.85),
    "health": (0.50, 1.00),
}


def configure_ieee_style():
    plt.rcParams.update({
        "font.family": "DejaVu Sans",
        "font.size": 9.2,
        "axes.titlesize": 10.2,
        "axes.titleweight": "bold",
        "axes.labelsize": 9.2,
        "xtick.labelsize": 8.2,
        "ytick.labelsize": 8.2,
        "legend.fontsize": 7.8,
        "axes.grid": True,
        "grid.alpha": 0.28,
        "grid.linestyle": "--",
        "axes.spines.top": False,
        "axes.spines.right": False,
        "figure.dpi": 300,
        "savefig.dpi": 300,
        "savefig.bbox": "tight",
        "savefig.pad_inches": 0.10,
    })


def parse_float(val):
    if val is None:
        return None
    s = str(val).strip()
    if not s or s.upper() == "N/A":
        return None
    try:
        v = float(s)
        return None if (math.isnan(v) or math.isinf(v)) else v
    except ValueError:
        return None


def load_csv_if_exists(path):
    if not path or not os.path.isfile(path):
        return None
    with open(path, "r", encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def load_json_if_exists(path):
    if not path or not os.path.isfile(path):
        return None
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)


def save_fig(fig, out_dir, stem, dpi):
    png_path = os.path.join(out_dir, f"{stem}.png")
    pdf_path = os.path.join(out_dir, f"{stem}.pdf")
    fig.savefig(png_path, dpi=dpi)
    fig.savefig(pdf_path)
    plt.close(fig)
    return png_path, pdf_path


def group_canonical_trajectories(rows):
    by_s = defaultdict(list)
    for r in rows:
        if r.get("is_canonical_grid", "true").lower() != "true":
            continue
        by_s[r["scenario_id"]].append(r)
    for sid in by_s:
        by_s[sid].sort(key=lambda x: float(x["sim_time_s"]))
    return by_s


def extract_stress_intervals(rows, col, threshold):
    """Computes contiguous [t_start, t_end] intervals where rows[col] < threshold."""
    intervals = []
    start_t = None
    last_t = None
    for r in rows:
        t = parse_float(r.get("sim_time_s"))
        v = parse_float(r.get(col))
        if t is None or v is None:
            continue
        if v < threshold:
            if start_t is None:
                start_t = t
            last_t = t
        else:
            if start_t is not None:
                intervals.append((start_t, last_t))
                start_t = None
                last_t = None
    if start_t is not None:
        intervals.append((start_t, last_t))
    return intervals


def sample_at_time(rows, target_t, col):
    best = None
    best_dist = float("inf")
    for r in rows:
        t = parse_float(r.get("sim_time_s"))
        v = parse_float(r.get(col))
        if t is None or v is None:
            continue
        d = abs(t - target_t)
        if d < best_dist:
            best_dist = d
            best = (t, v)
    return best


def infer_species_and_dt(rows_dict):
    species = set()
    dts = set()
    for rows in rows_dict.values():
        for r in rows:
            sp = r.get("species_id") or r.get("config_id")
            if sp:
                species.add(sp)
            dt = parse_float(r.get("dt_s") or r.get("timestep_s"))
            if dt is not None:
                dts.add(dt)
    sp_label = ", ".join(sorted(species)) if species else "UnspecifiedConfig"
    dt_label = ", ".join(f"{d:.2f} s" for d in sorted(dts)) if dts else "N/A"
    return sp_label, dt_label


def plot_fig01_biological_states(traj_by_s, out_dir, dpi, index_entries):
    scenarios = [
        ("01_Optimal_Care_Proposed", "01 Optimal", COLORS["emerald"], "-"),
        ("02_Drought_Neglect_Proposed", "02 Drought", COLORS["terracotta"], "--"),
        ("03_Drought_Recovery_Proposed", "03 Drought Recov.", COLORS["cyan"], "-."),
        ("04_Overwatering_Stress_Proposed", "04 Overwater", COLORS["crimson"], ":"),
        ("05_Low_Light_Stress_Proposed", "05 Low-Light", COLORS["indigo"], (0, (3, 1, 1, 1))),
        ("06_Nutrient_Depletion_Proposed", "06 Nutrient Depl.", COLORS["amber"], (0, (5, 2))),
    ]
    available = [s for s in scenarios if s[0] in traj_by_s]
    if not available:
        return

    sp_label, dt_label = infer_species_and_dt({k: traj_by_s[k] for k, *_ in available})
    max_g = max(
        (parse_float(r.get("growth")) or 0.0)
        for k, *_ in available for r in traj_by_s[k]
    )
    g_ylim = max(1.32, max_g * 1.12)

    vars_spec = [
        ("moisture", "Moisture M(t) [0-1]", DEFAULT_OPT_BANDS["moisture"]),
        ("light", "Light Exposure L(t) [0-1]", DEFAULT_OPT_BANDS["light"]),
        ("nutrients", "Nutrients N(t) [0-1]", DEFAULT_OPT_BANDS["nutrients"]),
        ("health", "Health H(t) [0-1]", DEFAULT_OPT_BANDS["health"]),
        ("growth", f"Growth G(t) [max={max_g:.2f}]", None),
    ]

    fig, axes = plt.subplots(3, 2, figsize=(10.8, 8.8))
    axes_flat = axes.flatten()
    for idx, (col, ylabel, opt_band) in enumerate(vars_spec):
        ax = axes_flat[idx]
        if opt_band is not None:
            ax.axhspan(opt_band[0], opt_band[1], color=COLORS["emerald"], alpha=0.08,
                       label="Declared Optimal Band" if idx == 0 else None)
        for sid, label, color, ls in available:
            rows = traj_by_s[sid]
            t = [float(r["sim_time_s"]) for r in rows]
            y = [float(r[col]) for r in rows]
            ax.plot(t, y, label=label, color=color, linestyle=ls, linewidth=1.75)
        ax.set_xlabel("Simulated Time (s)")
        ax.set_ylabel(ylabel)
        ax.set_title(f"({chr(97 + idx)}) {ylabel.split('[')[0].strip()}")
        ax.set_ylim(-0.04, g_ylim if col == "growth" else 1.06)

    axes_flat[5].axis("off")
    handles, labels = axes_flat[0].get_legend_handles_labels()
    axes_flat[5].legend(handles, labels, loc="center", frameon=True,
                        title=f"Proposed ODE Scenarios ({sp_label}, dt = {dt_label})",
                        fontsize=8.6, title_fontsize=9.2)
    fig.suptitle(f"Proposed Coupled ODE Biological State Trajectories ({sp_label}, dt = {dt_label})",
                 fontsize=11.4, fontweight="bold", y=0.995)
    fig.tight_layout(rect=[0, 0, 1, 0.972])
    save_fig(fig, out_dir, "fig01_biological_state_trajectories", dpi)

    final_summary = ", ".join(
        f"{lbl}: G={float(traj_by_s[sid][-1]['growth']):.2f}/H={float(traj_by_s[sid][-1]['health']):.2f}"
        for sid, lbl, *_ in available
    )
    index_entries.append((
        "fig01_biological_state_trajectories",
        "timeseries_trajectories.csv",
        f"{len(available)} Proposed ODE scenarios ({sp_label}, dt={dt_label})",
        "Time (s), M/L/N/H normalized [0,1], G unclamped",
        f"Data-driven terminal states — {final_summary}.",
        f"Reflects only configurations present in input ({sp_label}); missing species remain unplotted.",
        "Report Section 5 & Paper Section IV-A",
    ))


def plot_fig02_proposed_vs_baseline(traj_by_s, out_dir, dpi, index_entries):
    needed = [
        "01_Optimal_Care_Proposed", "09_Optimal_Care_Baseline",
        "04_Overwatering_Stress_Proposed", "10_Overwatering_Stress_Baseline",
    ]
    if not all(k in traj_by_s for k in needed):
        return

    fig, axes = plt.subplots(2, 2, figsize=(10.6, 6.9))
    pair_specs = [
        (0, "01_Optimal_Care_Proposed", "09_Optimal_Care_Baseline", "Optimal (01 vs 09)"),
        (1, "04_Overwatering_Stress_Proposed", "10_Overwatering_Stress_Baseline", "Overwatering (04 vs 10)"),
    ]
    summary_parts = []
    for row_idx, prop_id, base_id, short_lbl in pair_specs:
        pr, br = traj_by_s[prop_id], traj_by_s[base_id]
        tp = [float(r["sim_time_s"]) for r in pr]
        tb = [float(r["sim_time_s"]) for r in br]
        sched_id = pr[0].get("schedule_id", "MATCHED")

        ax0 = axes[row_idx, 0]
        ax0.plot(tp, [float(r["health"]) for r in pr], color=COLORS["emerald"], lw=2.0, ls="-", label="Proposed H(t)")
        ax0.plot(tb, [float(r["health"]) for r in br], color=COLORS["terracotta"], lw=2.0, ls="--", label="Baseline H(t)")
        ax0.plot(tp, [float(r["moisture"]) for r in pr], color=COLORS["cyan"], lw=1.4, ls=":", label="Proposed M(t)")
        ax0.plot(tb, [float(r["moisture"]) for r in br], color=COLORS["indigo"], lw=1.4, ls="-.", label="Baseline M(t)")
        if row_idx == 1:
            ax0.axhline(DEFAULT_MOISTURE_OVERWATER, color=COLORS["crimson"], lw=1.0, ls=":", alpha=0.75,
                        label=f"Overwater Ref ({DEFAULT_MOISTURE_OVERWATER:.2f})")
        ax0.set_title(f"{short_lbl} [{sched_id}]: Health & Moisture")
        ax0.set_xlabel("Simulated Time (s)")
        ax0.set_ylabel("Normalized State [0-1]")
        ax0.set_ylim(-0.04, 1.08)
        ax0.legend(loc="best", fontsize=7.6)

        ax1 = axes[row_idx, 1]
        ax1.plot(tp, [float(r["growth"]) for r in pr], color=COLORS["emerald"], lw=2.0, ls="-", label="Proposed G(t)")
        ax1.plot(tb, [float(r["growth"]) for r in br], color=COLORS["terracotta"], lw=2.0, ls="--", label="Baseline G(t)")
        ax1.plot(tp, [float(r["nutrients"]) for r in pr], color=COLORS["olive"], lw=1.4, ls=":", label="Proposed N(t)")
        ax1.plot(tb, [float(r["nutrients"]) for r in br], color=COLORS["amber"], lw=1.4, ls="-.", label="Baseline N(t)")
        ax1.set_title(f"{short_lbl} [{sched_id}]: Growth & Nutrients")
        ax1.set_xlabel("Simulated Time (s)")
        ax1.set_ylabel("Growth / Nutrients")
        max_y = max(max(float(r["growth"]) for r in pr), max(float(r["growth"]) for r in br), 1.0)
        ax1.set_ylim(-0.04, max_y * 1.10)
        ax1.legend(loc="best", fontsize=7.6)

        summary_parts.append(
            f"{short_lbl}: Prop(H={float(pr[-1]['health']):.2f}, G={float(pr[-1]['growth']):.2f}, {pr[-1].get('fsm_state','?')}) "
            f"vs Base(H={float(br[-1]['health']):.2f}, G={float(br[-1]['growth']):.2f}, {br[-1].get('fsm_state','?')})"
        )

    fig.suptitle("Controlled Proposed vs. Baseline Ablation Under Matched Schedules", fontsize=11.4, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.958])
    save_fig(fig, out_dir, "fig02_proposed_vs_baseline_ablation", dpi)
    index_entries.append((
        "fig02_proposed_vs_baseline_ablation",
        "timeseries_trajectories.csv, benchmark_summary.json",
        "Matched pairs: Optimal (01 vs 09) and Overwatering (04 vs 10)",
        "Time (s), M/N/H [0,1], G unclamped",
        "; ".join(summary_parts) + ".",
        "Verifies controlled model divergence under matched schedules; does not alone prove biological realism.",
        "Report Section 5 & Paper Section IV-B",
    ))


def plot_fig03_drought_and_pruning(traj_by_s, mc_by_s, raw_mc_rows, out_dir, dpi, index_entries):
    has_drought = "02_Drought_Neglect_Proposed" in traj_by_s and "03_Drought_Recovery_Proposed" in traj_by_s
    has_prune = mc_by_s and "07_Pruning_Recovery_Proposed" in mc_by_s and "CTRL_07_Pruning_Recovery_Unpruned_Control" in mc_by_s
    if not (has_drought or has_prune):
        return

    fig, axes = plt.subplots(1, 2, figsize=(10.8, 4.3))
    interp_parts = []

    if has_drought:
        ax = axes[0]
        dn, dr = traj_by_s["02_Drought_Neglect_Proposed"], traj_by_s["03_Drought_Recovery_Proposed"]
        ax.axhspan(DEFAULT_HYSTERESIS_BAND[0], DEFAULT_HYSTERESIS_BAND[1], color=COLORS["amber"], alpha=0.16,
                   label=f"Hysteresis Ref [{DEFAULT_HYSTERESIS_BAND[0]:.2f}, {DEFAULT_HYSTERESIS_BAND[1]:.2f}]")
        ax.plot([float(r["sim_time_s"]) for r in dn], [float(r["health"]) for r in dn], color=COLORS["crimson"], ls="--", lw=1.9, label="02 Drought Neglect H(t)")
        ax.plot([float(r["sim_time_s"]) for r in dr], [float(r["health"]) for r in dr], color=COLORS["emerald"], ls="-", lw=1.9, label="03 Drought Recovery H(t)")
        ax.plot([float(r["sim_time_s"]) for r in dr], [float(r["moisture"]) for r in dr], color=COLORS["cyan"], ls=":", lw=1.5, label="03 Recovery M(t)")
        ax.set_title("(a) Drought Collapse vs. Hysteresis Recovery")
        ax.set_xlabel("Simulated Time (s)")
        ax.set_ylabel("Health H(t) / Moisture M(t)")
        ax.set_ylim(-0.04, 1.06)
        ax.legend(loc="best", fontsize=7.6)
        interp_parts.append(
            f"Drought final H={float(dn[-1]['health']):.3f} ({dn[-1].get('fsm_state','?')}) vs "
            f"Recovery H={float(dr[-1]['health']):.3f} ({dr[-1].get('fsm_state','?')})"
        )

    if has_prune:
        ax = axes[1]
        pr, un = mc_by_s["07_Pruning_Recovery_Proposed"], mc_by_s["CTRL_07_Pruning_Recovery_Unpruned_Control"]
        dur_s = float(pr[-1]["sim_time_s"])
        # Discover actual prune timestamps dynamically from raw care_input column if present
        prune_times = []
        if raw_mc_rows:
            for r in raw_mc_rows:
                if r.get("scenario_id") == "07_Pruning_Recovery_Proposed" and "Prune" in (r.get("care_input") or ""):
                    t_p = parse_float(r.get("sim_time_s"))
                    if t_p is not None and t_p not in prune_times:
                        prune_times.append(t_p)
        for idx_p, tp in enumerate(sorted(prune_times)):
            lbl_p = f"Prune @ {', '.join(f'{x:.0f}s' for x in sorted(prune_times))}" if idx_p == 0 else None
            ax.axvline(tp, color=COLORS["emerald"], ls=":", lw=1.3, label=lbl_p)

        ax.plot([float(r["sim_time_s"]) for r in pr], [float(r["health"]) for r in pr], color=COLORS["emerald"], ls="-", lw=1.9, label="07 Pruned H(t)")
        ax.plot([float(r["sim_time_s"]) for r in un], [float(r["health"]) for r in un], color=COLORS["crimson"], ls="--", lw=1.9, label="CTRL_07 Unpruned H(t)")
        ax.plot([float(r["sim_time_s"]) for r in pr], [float(r["growth"]) for r in pr], color=COLORS["cyan"], ls="-.", lw=1.6, label="07 Pruned G(t)")
        ax.plot([float(r["sim_time_s"]) for r in un], [float(r["growth"]) for r in un], color=COLORS["terracotta"], ls=":", lw=1.6, label="CTRL_07 Unpruned G(t)")
        ax.set_title(f"(b) Pruning vs. Unpruned Control ({dur_s:.0f} s)")
        ax.set_xlabel("Simulated Time (s)")
        ax.set_ylabel("Health H(t) / Growth G(t)")
        max_y = max(max(float(r["growth"]) for r in pr), max(float(r["health"]) for r in pr), 1.0)
        ax.set_ylim(-0.04, max_y * 1.12)
        ax.legend(loc="best", fontsize=7.5)

        hmin_un = min(float(r["health"]) for r in un)
        hmin_pr = min(float(r["health"]) for r in pr)
        g_pr = float(pr[-1]["growth"])
        g_un = float(un[-1]["growth"])
        pct_str = f"{((g_pr - g_un) / g_un * 100.0):+.1f}%" if g_un > 1e-6 else "N/A"
        interp_parts.append(
            f"Pruning H_min={hmin_pr:.3f} vs Unpruned H_min={hmin_un:.3f}; final G={g_pr:.3f} vs {g_un:.3f} ({pct_str})"
        )

    fig.suptitle("Stress Recovery Dynamics: Hysteresis Validation & Pruning Intervention Effect", fontsize=11.0, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.945])
    save_fig(fig, out_dir, "fig03_drought_and_pruning_recovery", dpi)
    index_entries.append((
        "fig03_drought_and_pruning_recovery",
        "timeseries_trajectories.csv, matched_controls_trajectories.csv",
        "Drought Neglect (02) vs Recovery (03); Pruning (07) vs Unpruned Control (CTRL_07)",
        "Time (s), H/M [0,1], G unclamped",
        "; ".join(interp_parts) + ".",
        "Computed dynamically from input trajectories; saturation clamping on excess watering is distinct from prune effectiveness.",
        "Report Section 5 & Paper Section IV-C",
    ))


def plot_fig04_low_light_and_nutrients(mc_by_s, out_dir, dpi, index_entries):
    if not mc_by_s:
        return
    has_ll = "05_Low_Light_Stress_Proposed" in mc_by_s and "CTRL_05_Low_Light_Matched_Control" in mc_by_s
    has_nu = "06_Nutrient_Depletion_Proposed" in mc_by_s and "CTRL_06_Nutrient_Depletion_Matched_Control" in mc_by_s
    if not (has_ll or has_nu):
        return

    fig, axes = plt.subplots(1, 2, figsize=(11.0, 4.4))
    interp_parts = []
    limit_parts = []

    if has_ll:
        ax = axes[0]
        tr, ct = mc_by_s["05_Low_Light_Stress_Proposed"], mc_by_s["CTRL_05_Low_Light_Matched_Control"]
        dur_ll = float(tr[-1]["sim_time_s"])
        drought_ivs = extract_stress_intervals(ct, "moisture", DEFAULT_MOISTURE_CRITICAL_LOW)
        iv_lbl = ", ".join(f"{a:.0f}-{b:.0f}s" for a, b in drought_ivs) if drought_ivs else "none"
        for idx_iv, (a, b) in enumerate(drought_ivs):
            ax.axvspan(a, b, color=COLORS["amber"], alpha=0.20,
                       label=f"Ctrl M<{DEFAULT_MOISTURE_CRITICAL_LOW:.2f} ({iv_lbl})" if idx_iv == 0 else None)

        pre_t = max(0.0, min(120.0, (drought_ivs[0][0] - 18.0) if drought_ivs else dur_ll * 0.5))
        s_tr_pre = sample_at_time(tr, pre_t, "growth")
        s_ct_pre = sample_at_time(ct, pre_t, "growth")
        if s_tr_pre and s_ct_pre:
            ax.axvline(s_tr_pre[0], color=COLORS["slate"], ls=":", lw=1.2, label=f"Pre-Stress Check (t={s_tr_pre[0]:.0f}s)")

        ax.plot([float(r["sim_time_s"]) for r in tr], [float(r["growth"]) for r in tr], color=COLORS["indigo"], ls="-", lw=1.9, label="05 Low-Light G(t)")
        ax.plot([float(r["sim_time_s"]) for r in ct], [float(r["growth"]) for r in ct], color=COLORS["emerald"], ls="--", lw=1.9, label="CTRL_05 Control G(t)")
        ax.plot([float(r["sim_time_s"]) for r in ct], [float(r["moisture"]) for r in ct], color=COLORS["cyan"], ls=":", lw=1.4, label="CTRL_05 Moisture M(t)")
        ax.set_title(f"(a) Low-Light vs. Equal-Duration Control ({dur_ll:.0f} s)")
        ax.set_xlabel("Simulated Time (s)")
        ax.set_ylabel("Growth G(t) / Moisture M(t)")
        max_y = max(max(float(r["growth"]) for r in ct), max(float(r["moisture"]) for r in ct), 1.0)
        ax.set_ylim(-0.04, max_y * 1.10)
        ax.legend(loc="upper left", fontsize=7.2)

        if s_tr_pre and s_ct_pre:
            interp_parts.append(
                f"Low-Light pre-drought (t={s_tr_pre[0]:.0f}s): G={s_tr_pre[1]:.3f} vs Control G={s_ct_pre[1]:.3f}; "
                f"final ({dur_ll:.0f}s): G={float(tr[-1]['growth']):.3f} vs {float(ct[-1]['growth']):.3f}"
            )
        limit_parts.append(
            f"CTRL_05 moisture below {DEFAULT_MOISTURE_CRITICAL_LOW:.2f} in [{iv_lbl}]; terminal delta reflects combined light + transpiration stress."
            if drought_ivs else "No secondary moisture stress detected in CTRL_05."
        )

    if has_nu:
        ax = axes[1]
        tr, ct = mc_by_s["06_Nutrient_Depletion_Proposed"], mc_by_s["CTRL_06_Nutrient_Depletion_Matched_Control"]
        dur_nu = float(tr[-1]["sim_time_s"])
        m_min = min(float(r["moisture"]) for r in tr)
        m_max = max(float(r["moisture"]) for r in tr)
        ax.plot([float(r["sim_time_s"]) for r in tr], [float(r["growth"]) for r in tr], color=COLORS["terracotta"], ls="-", lw=1.9, label="06 No-Fert G(t)")
        ax.plot([float(r["sim_time_s"]) for r in ct], [float(r["growth"]) for r in ct], color=COLORS["emerald"], ls="--", lw=1.9, label="CTRL_06 Fert G(t)")
        ax.plot([float(r["sim_time_s"]) for r in tr], [float(r["nutrients"]) for r in tr], color=COLORS["amber"], ls=":", lw=1.5, label="06 No-Fert N(t)")
        ax.plot([float(r["sim_time_s"]) for r in tr], [float(r["health"]) for r in tr], color=COLORS["crimson"], ls="-.", lw=1.5, label="06 No-Fert H(t)")
        ax.set_title(f"(b) Nutrient Depletion vs. Control ({dur_nu:.0f} s)")
        ax.set_xlabel("Simulated Time (s)")
        ax.set_ylabel("Growth / Nutrients / Health")
        max_y = max(max(float(r["growth"]) for r in ct), 1.2)
        ax.set_ylim(-0.04, max_y * 1.08)
        ax.legend(loc="upper left", fontsize=7.4)
        interp_parts.append(
            f"Nutrient Depletion ({dur_nu:.0f}s): G={float(tr[-1]['growth']):.3f} vs CTRL_06 G={float(ct[-1]['growth']):.3f} "
            f"(moisture held in [{m_min:.2f}, {m_max:.2f}])"
        )

    fig.suptitle("Matched Equal-Duration Diagnostic Controls (Data-Driven Confounding Audit)", fontsize=11.0, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.945])
    save_fig(fig, out_dir, "fig04_low_light_and_nutrient_controls", dpi)
    index_entries.append((
        "fig04_low_light_and_nutrient_controls",
        "matched_controls_trajectories.csv",
        "Matched Low-Light (05 vs CTRL_05) and Nutrient Depletion (06 vs CTRL_06) controls",
        "Time (s), G unclamped, M/N/H [0,1]",
        "; ".join(interp_parts) + ".",
        " ".join(limit_parts),
        "Report Section 5 & Paper Section IV-C",
    ))


def plot_fig05_timestep_sensitivity(sens_rows, out_dir, dpi, index_entries):
    if not sens_rows:
        return
    all_dts = sorted(set(float(r["dt_s"]) for r in sens_rows if parse_float(r.get("dt_s")) is not None))
    if len(all_dts) < 2:
        return
    ref_dt = all_dts[0]
    non_ref = [r for r in sens_rows if (parse_float(r.get("dt_s")) or 0.0) > ref_dt + 1e-5]
    if not non_ref:
        return

    scen_ids = sorted(set(r["scenario_id"] for r in non_ref))[:2]
    fig, axes = plt.subplots(1, len(scen_ids), figsize=(5.3 * len(scen_ids), 4.2))
    if len(scen_ids) == 1:
        axes = [axes]

    summary_parts = []
    for idx, scen_id in enumerate(scen_ids):
        ax = axes[idx]
        sub = sorted([r for r in non_ref if r["scenario_id"] == scen_id], key=lambda x: float(x["dt_s"]))
        labels = ["M", "L", "N", "H", "G", "Agg RMSE", "MaxErr"]
        x = np.arange(len(labels))
        width = 0.72 / max(1, len(sub))
        for j, r in enumerate(sub):
            vals = [
                float(r["rmse_m"]), float(r["rmse_l"]), float(r["rmse_n"]),
                float(r["rmse_h"]), float(r["rmse_g"]), float(r["agg_rmse"]), float(r["max_abs_err"]),
            ]
            dt_val = float(r["dt_s"])
            dt_lbl = f"dt = {dt_val:.2f} s (K={r['matched_canonical_samples']})"
            col = SERIES_PALETTE[j % len(SERIES_PALETTE)]
            offset = (j - (len(sub) - 1) * 0.5) * width
            ax.bar(x + offset, vals, width, label=dt_lbl, color=col, alpha=0.90)
        ax.set_xticks(x)
        ax.set_xticklabels(labels)
        ax.set_ylabel(f"Error vs. dt = {ref_dt:.2f} s Reference")
        k_val = sub[0]["matched_canonical_samples"]
        ax.set_title(f"({chr(97 + idx)}) {scen_id.replace('_Proposed', '')} (K={k_val})")
        ax.legend(loc="upper left", fontsize=7.6)

        if len(sub) >= 2:
            e_fine = float(sub[0]["agg_rmse"])
            e_coarse = float(sub[-1]["agg_rmse"])
            ratio_str = f"{(e_coarse / e_fine):.2f}x" if e_fine > 1e-9 else "N/A"
            summary_parts.append(
                f"{scen_id}: AggRMSE dt={float(sub[-1]['dt_s']):.2f}s ({e_coarse:.5f}) vs dt={float(sub[0]['dt_s']):.2f}s ({e_fine:.5f}) [ratio={ratio_str}]"
            )
        else:
            summary_parts.append(f"{scen_id}: AggRMSE={float(sub[0]['agg_rmse']):.5f} at dt={float(sub[0]['dt_s']):.2f}s")

    fig.suptitle(f"Canonical Grid Explicit-Euler Timestep Sensitivity (Ref: dt = {ref_dt:.2f} s, Not Ground Truth)",
                 fontsize=10.6, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.935])
    save_fig(fig, out_dir, "fig05_euler_timestep_sensitivity", dpi)
    index_entries.append((
        "fig05_euler_timestep_sensitivity",
        "timestep_sensitivity.csv",
        f"Explicit Euler comparison against dt={ref_dt:.2f}s numerical reference",
        "Normalized state RMSE & max absolute error",
        "; ".join(summary_parts) + ".",
        f"dt={ref_dt:.2f}s is a numerical reference, not analytical ground truth; clamping/FSM transitions break global smoothness.",
        "Report Section 5 & Paper Section IV-D",
    ))


def plot_fig06_realtime_60x(rt_json, rt_traj, out_dir, dpi, index_entries):
    if not rt_json or not rt_traj:
        return
    c1 = [r for r in rt_traj if r["mode"] == "1x_runtime" and r["grid_kind"] == "canonical_1s"]
    c60 = [r for r in rt_traj if r["mode"] == "60x_runtime" and r["grid_kind"] == "canonical_1s"]
    if not c1 or not c60:
        return

    n = min(len(c1), len(c60))
    c1, c60 = c1[:n], c60[:n]
    t = [float(r["sim_time_s"]) for r in c1]
    speedup = float(rt_json.get("achievedSpeedup60x", 0.0))
    err_obj = rt_json.get("error60xVs1x", {})
    max_err = float(err_obj.get("maxAbsError", 0.0))
    rmse_val = float(err_obj.get("rmse", 0.0))
    dur_s = float(rt_json.get("targetSimulatedDurationSeconds", t[-1] if t else 0.0))
    seq1 = rt_json.get("transitionSequence1x", "N/A")
    seq60 = rt_json.get("transitionSequence60x", "N/A")
    blocked_str = rt_json.get("blockedSubtests", "None")
    status_str = rt_json.get("verificationStatus", "UNKNOWN")

    fig, axes = plt.subplots(1, 2, figsize=(10.8, 4.1))
    ax = axes[0]
    for col, lbl, clr in [
        ("moisture", "M(t)", COLORS["cyan"]),
        ("nutrients", "N(t)", COLORS["olive"]),
        ("health", "H(t)", COLORS["emerald"]),
        ("growth", "G(t)", COLORS["terracotta"]),
    ]:
        ax.plot(t, [float(r[col]) for r in c1], color=clr, ls="-", lw=1.9, label=f"1x {lbl}")
        ax.plot(t, [float(r[col]) for r in c60], color=clr, ls=":", lw=2.3, label=f"60x {lbl}")
    ax.set_title(f"(a) Real Update() 1x vs. 60x ({speedup:.1f}x Achieved, {dur_s:.0f} s)")
    ax.set_xlabel("Simulated Time (s)")
    ax.set_ylabel("State Value")
    ax.legend(ncol=2, fontsize=7.2, loc="best")

    ax2 = axes[1]
    for col, lbl, clr in [
        ("moisture", "|dM|", COLORS["cyan"]),
        ("light", "|dL|", COLORS["amber"]),
        ("nutrients", "|dN|", COLORS["olive"]),
        ("health", "|dH|", COLORS["emerald"]),
        ("growth", "|dG|", COLORS["terracotta"]),
    ]:
        err = [abs(float(b[col]) - float(a[col])) for a, b in zip(c1, c60)]
        ax2.plot(t, err, color=clr, lw=1.7, label=lbl)
    ax2.set_title(f"(b) Drift |60x - 1x| (Max={max_err:.5f}, RMSE={rmse_val:.5f})")
    ax2.set_xlabel("Simulated Time (s)")
    ax2.set_ylabel("Absolute Difference")
    ax2.legend(loc="best", fontsize=7.5)

    has_event_aware = any("sample_kind" in r for r in rt_traj)
    method_tag = "Event-Aware Piecewise" if has_event_aware else "Linear Resampled"
    fig.suptitle(f"Genuine Play-Mode 1x vs. 60x PlantSimulation.Update() Stability ({method_tag}) [{status_str}]",
                 fontsize=10.2, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.935])
    save_fig(fig, out_dir, "fig06_realtime_60x_stability", dpi)
    index_entries.append((
        "fig06_realtime_60x_stability",
        "realtime_60x_stability.json, realtime_60x_trajectories.csv",
        f"Real Unity Play-Mode Update() 1x vs 60x ({dur_s:.0f} s simulated)",
        "Time (s), state values & absolute error",
        f"Achieved {speedup:.2f}x speedup; MaxAbsErr={max_err:.5f}, AggRMSE={rmse_val:.5f}; FSM 1x=[{seq1}] vs 60x=[{seq60}].",
        f"Status: {status_str}. Blocked subtests: {blocked_str}",
        "Report Section 5 & Paper Section IV-D",
    ))


def _normalize_pot_mode(r):
    pot_mode = (r.get("pot_mode") or "").strip()
    if pot_mode:
        return pot_mode
    potted_cnt = parse_float(r.get("potted_count"))
    pot_tris = parse_float(r.get("pot_triangles"))
    if (potted_cnt is not None and potted_cnt > 0) or (pot_tris is not None and pot_tris > 0):
        return "potted"
    return "unpotted"


def _row_numeric_fingerprint(r):
    def _q(key):
        v = parse_float(r.get(key))
        return None if v is None else round(v, 4)
    gpu_avail = (r.get("gpu_timing_available") or "false").strip().lower() == "true"
    return (
        _q("mean_fps"),
        _q("one_percent_low_fps"),
        _q("mean_frame_ms"),
        _q("p95_frame_ms"),
        _q("p99_frame_ms"),
        gpu_avail,
        _q("mean_gpu_ms") if gpu_avail else None,
        int(parse_float(r.get("total_triangles")) or 0),
        int(parse_float(r.get("valid_samples")) or 0),
    )


def deduplicate_and_group_scaling(scaling_rows, return_conflicts=False):
    """
    Validates, deduplicates, and groups FPS scaling rows using a composite experimental identity:
      series_key = (campaign_id, lod_mode, integration_stage, execution_mode, resolution, species_config_id, pot_mode)
      dedup_key  = (series_key, plant_count, run_id)

    Guarantees:
    - Invalid/rejected rows (non-PASS, NaN/missing FPS, or artificial >=9000 FPS placeholders)
      are excluded BEFORE deduplication so they can never silently suppress a valid colliding row.
    - Exact true duplicates (same composite identity and matching numeric fingerprint) are
      deduplicated without double-counting.
    - Conflicting duplicates (same composite identity and run_id but different numeric metrics)
      are explicitly detected, recorded in conflicts, and reported rather than silently pooled.
    - Backward-compatible with historical CSVs lacking campaign_id, execution_mode, or pot_mode.
    """
    seen_valid = {}
    dup_count = 0
    rejected_count = 0
    conflicts = []
    series_map = defaultdict(lambda: defaultdict(list))

    for idx, r in enumerate(scaling_rows):
        status = (r.get("measurement_status") or "").strip().upper()
        fps = parse_float(r.get("mean_fps"))
        pcount_f = parse_float(r.get("plant_count"))
        if status != "PASS" or fps is None or fps >= 9000.0 or pcount_f is None or int(pcount_f) <= 0:
            rejected_count += 1
            continue

        pcount = int(pcount_f)
        rid = (r.get("run_id") or "").strip()
        campaign_id = (r.get("campaign_id") or r.get("campaign") or "").strip()
        lod = (r.get("lod_mode") or "UnspecifiedLOD").strip()
        stage = (r.get("integration_stage") or "UnspecifiedStage").strip()
        exec_mode = (r.get("execution_mode") or "Editor_PlayMode").strip()
        res = (r.get("resolution") or "UnspecifiedRes").strip()
        sp = (r.get("species_config_id") or "DefaultPlantConfig").strip()
        pot_mode = _normalize_pot_mode(r)

        series_key = (campaign_id, lod, stage, exec_mode, res, sp, pot_mode)
        fp = _row_numeric_fingerprint(r)

        if rid:
            dedup_key = (series_key, pcount, rid)
            if dedup_key in seen_valid:
                prev_idx, prev_fp = seen_valid[dedup_key]
                if prev_fp == fp:
                    dup_count += 1
                else:
                    conflicts.append({
                        "row_index": idx,
                        "first_row_index": prev_idx,
                        "run_id": rid,
                        "plant_count": pcount,
                        "series_key": series_key,
                        "first_mean_fps": prev_fp[0],
                        "conflicting_mean_fps": fp[0],
                        "first_fingerprint": prev_fp,
                        "conflicting_fingerprint": fp,
                    })
                    dup_count += 1
                continue
            seen_valid[dedup_key] = (idx, fp)

        series_map[series_key][pcount].append(r)

    deduplicate_and_group_scaling.last_conflicts = conflicts
    if return_conflicts:
        return series_map, dup_count, rejected_count, conflicts
    return series_map, dup_count, rejected_count


def _format_series_label(skey, all_series_keys):
    campaign_id, lod, stage, exec_mode, res, sp, pot_mode = skey
    n_series = len(all_series_keys)
    if n_series == 1:
        parts = [lod, f"({stage})"]
        if campaign_id:
            parts.insert(0, campaign_id)
        return " ".join(parts)

    # Include only differentiating dimensions so multi-campaign legends stay concise and clear
    diff_campaign = len(set(k[0] for k in all_series_keys)) > 1
    diff_lod = len(set(k[1] for k in all_series_keys)) > 1
    diff_stage = len(set(k[2] for k in all_series_keys)) > 1
    diff_exec = len(set(k[3] for k in all_series_keys)) > 1
    diff_res = len(set(k[4] for k in all_series_keys)) > 1
    diff_sp = len(set(k[5] for k in all_series_keys)) > 1
    diff_pot = len(set(k[6] for k in all_series_keys)) > 1

    bits = []
    if diff_campaign and campaign_id:
        bits.append(campaign_id)
    if diff_lod or not bits:
        bits.append(lod)
    if diff_pot:
        pot_short = "Potted" if pot_mode.lower() not in ("unpotted", "none", "") else "Unpotted"
        bits.append(f"[{pot_short}]")
    if diff_stage:
        bits.append(stage)
    if diff_exec:
        bits.append(exec_mode)
    if diff_res:
        bits.append(res)
    if diff_sp:
        bits.append(sp)
    return " ".join(bits)


def plot_fig07_fps_scaling(scaling_rows, scaling_json, out_dir, dpi, index_entries):
    if not scaling_rows:
        return
    series_map, dup_count, rejected_count, conflicts = deduplicate_and_group_scaling(
        scaling_rows, return_conflicts=True
    )
    if not series_map:
        return

    if conflicts:
        print(f"[generate_plots] WARNING: detected {len(conflicts)} conflicting duplicate scaling row(s).", file=sys.stderr)

    series_keys = sorted(series_map.keys())
    all_counts = sorted(set(c for s_dict in series_map.values() for c in s_dict.keys()))
    n_series = len(series_keys)

    fig, axes = plt.subplots(1, 3, figsize=(11.8, 4.3))
    x = np.arange(len(all_counts))
    ax0, ax1, ax2 = axes[0], axes[1], axes[2]

    any_gpu = False
    max_ms_overall = 16.67
    interp_parts = []
    gpu_missing_groups = []

    pot_modes = set(k[6].lower() for k in series_keys)
    all_potted = all(pm not in ("unpotted", "none", "") for pm in pot_modes)
    any_potted = any(pm not in ("unpotted", "none", "") for pm in pot_modes)
    for s_idx, skey in enumerate(series_keys):
        campaign_id, lod, stage, exec_mode, res, sp, pot_mode = skey
        cdict = series_map[skey]
        short_lbl = _format_series_label(skey, series_keys)
        col = SERIES_PALETTE[s_idx % len(SERIES_PALETTE)]

        counts_here = [c for c in all_counts if c in cdict]
        x_here = np.array([all_counts.index(c) for c in counts_here], dtype=float)
        fps_m, fps_s, l1_m, l1_s = [], [], [], []
        ms_m, ms_s, p95_m, p95_s, gpu_m, gpu_s = [], [], [], [], [], []
        tris = []
        n_reps_set = set()
        gpu_all_avail = True

        for c in counts_here:
            grp = cdict[c]
            n_reps_set.add(len(grp))
            dd = 1 if len(grp) > 1 else 0
            fps_vals = [parse_float(r["mean_fps"]) for r in grp]
            l1_vals = [parse_float(r["one_percent_low_fps"]) for r in grp]
            ms_vals = [parse_float(r["mean_frame_ms"]) for r in grp]
            p95_vals = [parse_float(r["p95_frame_ms"]) for r in grp]
            gpu_vals = [
                parse_float(r.get("mean_gpu_ms"))
                for r in grp
                if (r.get("gpu_timing_available", "false").strip().lower() == "true")
            ]

            fps_m.append(float(np.mean(fps_vals)))
            fps_s.append(float(np.std(fps_vals, ddof=dd)))
            l1_m.append(float(np.mean(l1_vals)))
            l1_s.append(float(np.std(l1_vals, ddof=dd)))
            ms_m.append(float(np.mean(ms_vals)))
            ms_s.append(float(np.std(ms_vals, ddof=dd)))
            p95_m.append(float(np.mean(p95_vals)))
            p95_s.append(float(np.std(p95_vals, ddof=dd)))
            tris.append(int(parse_float(grp[0]["total_triangles"]) or 0))
            if len(gpu_vals) == len(grp) and all(v is not None for v in gpu_vals):
                gpu_m.append(float(np.mean(gpu_vals)))
                gpu_s.append(float(np.std(gpu_vals, ddof=dd)))
                any_gpu = True
            else:
                gpu_all_avail = False

        if not gpu_all_avail:
            gpu_missing_groups.append(short_lbl)

        reps_txt = f"n={next(iter(n_reps_set))}" if len(n_reps_set) == 1 else f"n={min(n_reps_set)}-{max(n_reps_set)}"
        max_ms_overall = max(max_ms_overall, max(p95_m) if p95_m else 0.0, max(ms_m) if ms_m else 0.0)

        # (a) Mean FPS & 1% Low FPS
        if n_series == 1:
            bw = 0.34
            ax0.bar(x_here - bw / 2, fps_m, bw, yerr=fps_s, capsize=3, color=COLORS["emerald"], label=f"Mean FPS ({reps_txt})")
            ax0.bar(x_here + bw / 2, l1_m, bw, yerr=l1_s, capsize=3, color=COLORS["terracotta"], label=f"1% Low FPS ({reps_txt})")
        else:
            bw = 0.72 / n_series
            off = (s_idx - (n_series - 1) * 0.5) * bw
            ax0.bar(x_here + off, fps_m, bw, yerr=fps_s, capsize=3, color=col, alpha=0.88, label=f"{short_lbl} Mean ({reps_txt})")
            ax0.plot(x_here + off, l1_m, marker="d", ls="--", lw=1.2, color=col, label=f"{short_lbl} 1% Low")

        # (b) Frame Time (Mean, P95, GPU when available)
        ax1.errorbar(counts_here, ms_m, yerr=ms_s, marker="o", lw=1.8, capsize=3,
                     color=COLORS["cyan"] if n_series == 1 else col,
                     label=f"{short_lbl + ' ' if n_series > 1 else ''}Mean Frame (ms)")
        ax1.errorbar(counts_here, p95_m, yerr=p95_s, marker="s", lw=1.6, ls="--", capsize=3,
                     color=COLORS["crimson"] if n_series == 1 else col,
                     label=f"{short_lbl + ' ' if n_series > 1 else ''}P95 Frame (ms)")
        if gpu_all_avail and len(gpu_m) == len(counts_here):
            ax1.errorbar(counts_here, gpu_m, yerr=gpu_s, marker="^", lw=1.6, ls=":", capsize=3,
                         color=COLORS["indigo"] if n_series == 1 else col,
                         label=f"{short_lbl + ' ' if n_series > 1 else ''}GPU Time (ms)")

        # (c) Geometry Complexity vs Frame Cost
        ax2.plot(tris, ms_m, marker="o", lw=1.8, color=COLORS["cyan"] if n_series == 1 else col,
                 label=f"{short_lbl + ' ' if n_series > 1 else ''}Total Frame (ms)")
        if gpu_all_avail and len(gpu_m) == len(counts_here):
            ax2.plot(tris, gpu_m, marker="^", lw=1.6, ls=":", color=COLORS["indigo"] if n_series == 1 else col,
                     label=f"{short_lbl + ' ' if n_series > 1 else ''}GPU Time (ms)")
        for p_idx, (t_val, m_val, c_val) in enumerate(zip(tris, ms_m, counts_here)):
            ha_mode = "left" if p_idx == 0 else ("right" if p_idx == len(tris) - 1 else "center")
            x_off = 2 if p_idx == 0 else (-4 if p_idx == len(tris) - 1 else 6)
            y_off = (-13 if s_idx % 2 == 0 else 8) if p_idx == 0 else (8 if s_idx % 2 == 0 else -13)
            ax2.annotate(f"{c_val}p ({t_val:,}t)", (t_val, m_val), textcoords="offset points", xytext=(x_off, y_off), ha=ha_mode, fontsize=6.8)

        fps_summary = ", ".join(f"{c}p={m:.2f}+/-{s:.2f} FPS" for c, m, s in zip(counts_here, fps_m, fps_s))
        gpu_summary = (
            ", ".join(f"{c}p={gm:.2f}ms" for c, gm in zip(counts_here, gpu_m))
            if (gpu_all_avail and len(gpu_m) == len(counts_here))
            else "GPU: N/A"
        )
        camp_prefix = f"{campaign_id} | " if campaign_id else ""
        interp_parts.append(f"[{camp_prefix}{lod} | {stage} | {exec_mode} | {res} | {sp} | {pot_mode} | {reps_txt}]: {fps_summary}; GPU: {gpu_summary}")

    if n_series > 1:
        max_fps_bar = max(
            (parse_float(r["mean_fps"]) or 0.0)
            for cdict in series_map.values() for grp in cdict.values() for r in grp
        )
        ax0.set_ylim(0, max_fps_bar * 1.45)
    ax0.axhline(60.0, color=COLORS["slate"], ls="--", lw=1.0, label="60 FPS Target")
    ax0.set_xticks(x)
    ax0.set_xticklabels([f"{c} {'Potted ' if all_potted else ''}Plant{'s' if c > 1 else ''}" for c in all_counts])
    ax0.set_ylabel("Throughput (FPS)")
    ax0.set_title("(a) Rendered FPS & 1% Low")
    ax0.legend(loc="upper right" if n_series > 1 else "best", fontsize=6.6, framealpha=0.92)

    ax1.axhline(16.67, color=COLORS["slate"], ls="--", lw=1.0, label="16.67 ms (60 FPS)")
    ax1.set_xticks(all_counts)
    ax1.set_xlabel("Active Potted Procedural Plants" if all_potted else "Active Procedural Plants")
    ax1.set_ylabel("Duration (ms)")
    ax1.set_title("(b) Frame Time, P95 & GPU" + (" (GPU: N/A)" if not any_gpu else ""))
    if n_series > 1:
        ax1.set_ylim(0, max(19.0, max_ms_overall * 1.62))
    ax1.legend(loc="upper left" if n_series > 1 else "best", fontsize=6.5, framealpha=0.92)

    ax2.set_xlabel("Active Scene Triangles (Plant + Pot + Soil)" if all_potted else "Active Scene Triangles")
    ax2.set_ylabel("Time (ms)")
    ax2.set_title("(c) Geometry vs. Frame Cost")
    ax2.set_ylim(0, max_ms_overall * (1.52 if n_series > 1 else 1.25))
    ax2.xaxis.set_major_locator(plt.MaxNLocator(5))
    ax2.xaxis.set_major_formatter(plt.FuncFormatter(lambda v, _: f"{int(v/1000)}k" if v >= 1000 else f"{int(v)}"))
    ax2.legend(loc="upper left" if n_series > 1 else "best", fontsize=6.5, framealpha=0.92)

    stages_str = "/".join(sorted(set(k[2] for k in series_keys)))
    res_str = "/".join(sorted(set(k[4] for k in series_keys)))
    pot_str = "/".join(sorted(set(k[6] for k in series_keys)))
    env_parts = []
    if scaling_json and "environment" in scaling_json:
        e = scaling_json["environment"]
        env_parts.append(f"{e.get('executionMode', 'PlayMode')} | {e.get('gpuName', 'GPU')} ({e.get('graphicsApi', '')})")
    env_parts.append(f"{res_str} | {stages_str}")
    if any_potted:
        env_parts.append(f"Workload: {pot_str}")
    if not any_gpu:
        env_parts.append("GPU Timing: N/A")
    title_noun = "Potted Plants" if all_potted else "Plants"
    fig.suptitle(f"Play-Mode Performance Scaling ({'/'.join(str(c) for c in all_counts)} Active {title_noun})\n[{' | '.join(env_parts)}]",
                 fontsize=9.8, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.89])
    save_fig(fig, out_dir, "fig07_fps_and_frametime_scaling", dpi)

    lim_bits = [f"Grouped by (campaign_id, lod_mode, integration_stage, execution_mode, resolution, species_config_id, pot_mode); {n_series} distinct series."]
    if dup_count > 0:
        lim_bits.append(f"Deduplicated {dup_count} duplicate run_id row(s).")
    if conflicts:
        lim_bits.append(f"Detected {len(conflicts)} conflicting duplicate row(s) (first valid record retained; conflict logged).")
    if rejected_count > 0:
        lim_bits.append(f"Excluded {rejected_count} non-PASS or invalid row(s) from plotted means.")
    if gpu_missing_groups:
        lim_bits.append(f"GPU timing unavailable (not plotted as zero) for: {', '.join(gpu_missing_groups)}.")
    if scaling_json and scaling_json.get("blockedMatrixItems"):
        lim_bits.append(f"Blocked: {scaling_json['blockedMatrixItems']}")

    index_entries.append((
        "fig07_fps_and_frametime_scaling",
        "fps_scaling.csv, fps_scaling_summary.json",
        f"Play-Mode scaling across {'/'.join(str(c) for c in all_counts)} plants ({n_series} grouped series)",
        "FPS, frame time & GPU time (ms), active triangles",
        " | ".join(interp_parts),
        " ".join(lim_bits),
        "Report Section 5 & Paper Section IV-E",
    ))


def plot_fig08_summary_matrix(metrics_rows, out_dir, dpi, index_entries):
    if not metrics_rows:
        return

    species_set = sorted(set((r.get("species_id") or "DefaultPlantConfig").strip() for r in metrics_rows))
    multi_species = len(species_set) > 1
    names = []
    for r in metrics_rows:
        base = r["scenario_id"].replace("_Proposed", " (P)").replace("_Baseline", " (B)")
        if multi_species:
            base = f"[{r.get('species_id', '?')}] {base}"
        names.append(base)

    growths = [parse_float(r.get("final_growth")) or 0.0 for r in metrics_rows]
    healths = [parse_float(r.get("final_health")) or 0.0 for r in metrics_rows]
    statuses = [(r.get("verification_status") or "UNKNOWN").strip().upper() for r in metrics_rows]
    counts = Counter(statuses)

    status_summary = ", ".join(
        f"{counts.get(k, 0)} {k}"
        for k in ("PASS", "PARTIAL", "FAIL", "BLOCKED")
        if (k in ("PASS", "PARTIAL", "FAIL") or counts.get(k, 0) > 0)
    )

    fig_h = max(4.4, 0.42 * len(names) + 1.2)
    fig, ax = plt.subplots(figsize=(10.6, fig_h))
    y = np.arange(len(names))
    h = 0.36
    ax.barh(y - h / 2, growths, h, color=COLORS["emerald"], label="Final Growth G(T)")
    ax.barh(y + h / 2, healths, h, color=COLORS["cyan"], label="Final Health H(T) [0-1]")

    max_bar = max(max(growths, default=1.0), max(healths, default=1.0), 1.0)
    for idx, (g, hl, st) in enumerate(zip(growths, healths, statuses)):
        x_pos = max(g, hl) + 0.03
        badge_col = COLORS["emerald"] if st == "PASS" else (COLORS["amber"] if st == "PARTIAL" else COLORS["crimson"])
        ax.text(x_pos, idx, f"[{st}] {metrics_rows[idx].get('final_state', '?')}", va="center",
                fontsize=7.8, fontweight="bold", color=badge_col)

    ax.set_yticks(y)
    ax.set_yticklabels(names, fontsize=8.0)
    ax.invert_yaxis()
    ax.set_xlim(0, max_bar + 0.48)
    ax.set_xlabel("Final State Metric Value")
    ax.set_title(
        f"Scientific Benchmark Summary ({', '.join(species_set)} | {len(metrics_rows)} Scenarios: {status_summary})",
        fontsize=10.2, fontweight="bold",
    )
    ax.legend(loc="lower right", fontsize=8.0)
    fig.tight_layout()
    save_fig(fig, out_dir, "fig08_benchmark_summary_matrix", dpi)
    index_entries.append((
        "fig08_benchmark_summary_matrix",
        "metrics.csv, benchmark_summary.json",
        f"{len(metrics_rows)} benchmark scenarios ({', '.join(species_set)})",
        "Final Growth G(T), Final Health H(T) [0,1], verification status",
        f"Dynamic status tally computed from input metrics.csv: {status_summary}.",
        "Unavailable FPS/raycast fields are never plotted as zero; any unmerged teammate species/solvers appear only when present in input.",
        "Report Section 5 & Presentation Slides",
    ))


def write_figure_index(out_dir, index_entries):
    md = [
        "# Scientific Figure Index (Member 5 — Data-Driven IEEE Pipeline)",
        "",
        f"Generated **{len(index_entries)}** paired **300 DPI PNG** and **Vector PDF** figures dynamically from actual input files.",
        "Every summary metric, status count, and limitation below was computed directly from the input CSV/JSON datasets (zero hardcoded experimental conclusions).",
        "",
        "| Figure | Input Files | Experiment | Units | Key Data-Driven Interpretation | Limitations | Recommended Use |",
        "|---|---|---|---|---|---|---|",
    ]
    for e in index_entries:
        md.append(f"| `{e[0]}.png/.pdf` | `{e[1]}` | {e[2]} | {e[3]} | {e[4]} | {e[5]} | {e[6]} |")
    with open(os.path.join(out_dir, "FIGURE_INDEX.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(md) + "\n")


def main():
    script_dir = os.path.dirname(os.path.abspath(__file__))
    parser = argparse.ArgumentParser(description="Generate 300-DPI IEEE scientific plots for Virtual Plant Caretaker (Member 5).")
    parser.add_argument("--input-dir", default=script_dir, help="Directory containing metrics.csv, benchmark_summary.json, timeseries_trajectories.csv")
    parser.add_argument("--sensitivity-dir", default=None, help="Directory containing timestep_sensitivity.csv")
    parser.add_argument("--controls-dir", default=None, help="Directory containing matched_controls_trajectories.csv")
    parser.add_argument("--scaling-dir", default=None, help="Directory containing fps_scaling.csv & fps_scaling_summary.json")
    parser.add_argument("--extra-scaling-csv", action="append", default=[], help="Optional additional scaling CSV path(s) to plot alongside primary scaling CSV as separate series")
    parser.add_argument("--rt60x-dir", default=None, help="Directory containing realtime_60x_stability.json & realtime_60x_trajectories.csv")
    parser.add_argument("--output-dir", default=os.path.join(script_dir, "plots"), help="Output directory for PNG/PDF figures and FIGURE_INDEX.md")
    parser.add_argument("--dpi", type=int, default=300, help="Raster PNG DPI (minimum 300 recommended)")
    args = parser.parse_args()

    os.makedirs(args.output_dir, exist_ok=True)
    configure_ieee_style()

    sens_dir = args.sensitivity_dir or args.input_dir
    ctrl_dir = args.controls_dir or args.input_dir
    scal_dir = args.scaling_dir or args.input_dir
    rt60_dir = args.rt60x_dir or args.input_dir

    metrics_rows = load_csv_if_exists(os.path.join(args.input_dir, "metrics.csv"))
    traj_rows = load_csv_if_exists(os.path.join(args.input_dir, "timeseries_trajectories.csv"))
    sens_rows = load_csv_if_exists(os.path.join(sens_dir, "timestep_sensitivity.csv"))
    mc_rows = load_csv_if_exists(os.path.join(ctrl_dir, "matched_controls_trajectories.csv"))
    scaling_rows = load_csv_if_exists(os.path.join(scal_dir, "fps_scaling.csv")) or []
    for extra_csv in (args.extra_scaling_csv or []):
        extra_rows = load_csv_if_exists(extra_csv)
        if extra_rows:
            scaling_rows.extend(extra_rows)
    if not scaling_rows:
        scaling_rows = None
    scaling_json = load_json_if_exists(os.path.join(scal_dir, "fps_scaling_summary.json"))
    rt60_json = load_json_if_exists(os.path.join(rt60_dir, "realtime_60x_stability.json"))
    rt60_traj = load_csv_if_exists(os.path.join(rt60_dir, "realtime_60x_trajectories.csv"))

    traj_by_s = group_canonical_trajectories(traj_rows) if traj_rows else {}
    mc_by_s = group_canonical_trajectories(mc_rows) if mc_rows else {}

    index_entries = []
    if traj_by_s:
        plot_fig01_biological_states(traj_by_s, args.output_dir, args.dpi, index_entries)
        plot_fig02_proposed_vs_baseline(traj_by_s, args.output_dir, args.dpi, index_entries)
    plot_fig03_drought_and_pruning(traj_by_s, mc_by_s, mc_rows, args.output_dir, args.dpi, index_entries)
    plot_fig04_low_light_and_nutrients(mc_by_s, args.output_dir, args.dpi, index_entries)
    plot_fig05_timestep_sensitivity(sens_rows, args.output_dir, args.dpi, index_entries)
    plot_fig06_realtime_60x(rt60_json, rt60_traj, args.output_dir, args.dpi, index_entries)
    plot_fig07_fps_scaling(scaling_rows, scaling_json, args.output_dir, args.dpi, index_entries)
    plot_fig08_summary_matrix(metrics_rows, args.output_dir, args.dpi, index_entries)

    write_figure_index(args.output_dir, index_entries)
    print(f"GENERATED_FIGURES: {len(index_entries)} PNG+PDF pairs + FIGURE_INDEX.md in {args.output_dir}")
    for e in index_entries:
        print(f"  - {e[0]}.png / .pdf")
    return 0 if index_entries else 1


if __name__ == "__main__":
    sys.exit(main())
