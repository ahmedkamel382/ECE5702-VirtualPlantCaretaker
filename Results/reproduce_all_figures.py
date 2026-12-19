#!/usr/bin/env python3
"""
Portable 12-Figure Reproduction & Verification Script (Results/).
ECE5702 Virtual Plant Caretaker — Member 5 (Bassel Adel, 221004095, @Basselad).

Run directly from repository root or Results/:
    python Results/reproduce_all_figures.py

Regenerates all 12 paired 300-DPI PNG + vector PDF IEEE figures and FIGURE_INDEX.md
into Results/plots/ using ONLY canonical integrated and historical datasets tracked
inside Results/, and verifies summary consistency and cross-campaign deduplication.
"""

import argparse
import csv
import json
import os
import subprocess
import sys
from collections import Counter

EXPECTED_FIGURES = [
    "fig01_biological_state_trajectories",
    "fig02_proposed_vs_baseline_ablation",
    "fig03_drought_and_pruning_recovery",
    "fig04_low_light_and_nutrient_controls",
    "fig05_euler_timestep_sensitivity",
    "fig06_realtime_60x_stability",
    "fig07_fps_and_frametime_scaling",
    "fig08_benchmark_summary_matrix",
    "fig09_three_species_comparison",
    "fig10_euler_vs_rk4_sse",
    "fig11_m3_interaction_accuracy_latency",
    "fig12_standalone_lod_scaling",
]


def load_csv(path):
    with open(path, "r", encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def main():
    res_dir = os.path.dirname(os.path.abspath(__file__))
    parser = argparse.ArgumentParser(description="Regenerate all 12 IEEE figures from Results/ inputs.")
    parser.add_argument("--output-dir", default=os.path.join(res_dir, "plots"))
    parser.add_argument("--dpi", type=int, default=300)
    args = parser.parse_args()

    integ = os.path.join(res_dir, "integrated")
    hist = os.path.join(res_dir, "historical_pre_integration")
    gen_py = os.path.join(res_dir, "generate_plots.py")

    cmd = [
        sys.executable,
        gen_py,
        "--input-dir", res_dir,
        "--sensitivity-dir", hist,
        "--controls-dir", hist,
        "--rt60x-dir", hist,
        "--scaling-dir", integ,
        "--extra-scaling-csv", os.path.join(hist, "phase10_2_fps_scaling_potted.csv"),
        "--euler-rk4-csv", os.path.join(integ, "euler_vs_rk4_comparison.csv"),
        "--interaction-csv", os.path.join(integ, "interaction_accuracy_latency.csv"),
        "--fixed-herb-metrics-csv", os.path.join(integ, "scientific30_fixed_herb_metrics.csv"),
        "--output-dir", args.output_dir,
        "--dpi", str(args.dpi),
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True)
    if proc.returncode != 0:
        print(proc.stdout)
        print(proc.stderr, file=sys.stderr)
        return proc.returncode

    missing = []
    for stem in EXPECTED_FIGURES:
        for ext in (".png", ".pdf"):
            p = os.path.join(args.output_dir, stem + ext)
            if not os.path.isfile(p) or os.path.getsize(p) < 1024:
                missing.append(stem + ext)
    if not os.path.isfile(os.path.join(args.output_dir, "FIGURE_INDEX.md")):
        missing.append("FIGURE_INDEX.md")

    # Quick consistency & deduplication verification
    sci30 = load_csv(os.path.join(res_dir, "metrics.csv"))
    sci30_counts = Counter(r["verification_status"] for r in sci30)
    fh = load_csv(os.path.join(integ, "scientific30_fixed_herb_metrics.csv"))
    fh_counts = Counter(r["verification_status"] for r in fh)

    sys.path.insert(0, res_dir)
    import generate_plots as gp
    r101 = load_csv(os.path.join(hist, "phase10_1_fps_scaling_unpotted.csv"))
    r102 = load_csv(os.path.join(hist, "phase10_2_fps_scaling_potted.csv"))
    s_ab, _, _, conf_ab = gp.deduplicate_and_group_scaling(r101 + r102, return_conflicts=True)
    n_ab = sum(len(v) for cd in s_ab.values() for v in cd.values())

    ok = (
        len(missing) == 0
        and len(sci30) == 30 and sci30_counts.get("PASS", 0) == 30
        and len(fh) == 30 and fh_counts.get("FAIL", 0) == 6
        and n_ab == 18 and len(s_ab) == 2 and len(conf_ab) == 0
    )

    print(json.dumps({
        "figuresGenerated": len(EXPECTED_FIGURES),
        "missingFiles": missing,
        "scientific30": dict(sci30_counts),
        "fixedHerbControl": dict(fh_counts),
        "crossCampaignDedup18of18": n_ab == 18 and len(s_ab) == 2,
        "overallPassed": ok,
    }, indent=2))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
