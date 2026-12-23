#!/usr/bin/env python3
"""
Virtual Plant Caretaker — Tier-1 Repository Guardrails Validator
(GitHub Actions & Local Pre-PR / Pre-Release CI)

Checks (A–I):
  (A) Zero banned Unity/IDE/build artifacts or local-only deliverables tracked in Git
  (B) Unity .meta pairing integrity (no missing asset/folder .meta, no orphan .meta)
  (C) Unity 6000.7.0f1 lock + URP 17.7 Forward+ lock + Full HD 1920x1080 4x MSAA quality lock
  (D) Unity 6.7 LTS C# API hygiene (no FindFirstObjectByType, no FindObjectsSortMode, no user paths)
  (E) MaterialPropertyBlock GetPropertyBlock safety check
  (F) Academic scope, department name, terminology & subtitle-policy compliance
  (G) Protected scene guard (feature branches outside scene-integration must not edit MainGarden.unity)
  (H) Evaluation data, 12 IEEE figures, screenshots & 3-4 page IEEE Paper.pdf integrity
  (I) Privacy / Student-ID scope gate (Student IDs allowed ONLY in Paper/Paper.tex & Paper/Paper.pdf)
"""

from __future__ import annotations

import argparse
import csv
import json
import math
import os
import re
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
UNITY_ASSETS = REPO_ROOT / "Unity_Project" / "Assets"

BANNED_PREFIXES = (
    "Builds/",
    "Deliverables_Package/",
    "Library/",
    "Temp/",
    "Obj/",
    "Logs/",
    "UserSettings/",
    ".vs/",
    "Unity_Project/Builds/",
    "Unity_Project/Library/",
    "Unity_Project/Temp/",
    "Unity_Project/Obj/",
    "Unity_Project/Logs/",
    "Unity_Project/UserSettings/",
    "Unity_Project/.vs/",
)

BANNED_EXACT_FILES = {
    "Presentation.pptx",
    "Paper/generate_ieee_paper.py",
    "Tools/generate_presentation.py",
}

BANNED_EXTENSIONS = (".csproj", ".sln", ".slnx", ".log", ".exe", ".pyc")

TRACKED_ASSET_EXTENSIONS = {
    ".cs", ".shader", ".shadergraph", ".asset", ".mat", ".prefab",
    ".png", ".jpg", ".jpeg", ".tga", ".unity", ".wav", ".ogg", ".mp3", ".inputactions",
}

LEGACY_SCAFFOLD_MPB_FILES = {
    "Unity_Project/Assets/Scripts/Environment/DayNightCycle.cs",
    "Unity_Project/Assets/Scripts/Interaction/GardenInteractionController.cs",
    "Unity_Project/Assets/Scripts/Geometry/ProceduralPlantMesh.cs",
}

EXPECTED_AUTHORS = (
    "Roaa Ahmed Omran",
    "Ahmed Khalid",
    "Omar Abdel Nasser",
    "Hazem Taha",
    "Bassel Adel",
)

STUDENT_ID_PATTERN = re.compile(r"\b2[23]100\d{4}\b")


def run_git(args: list[str]) -> list[str]:
    result = subprocess.run(
        ["git", *args],
        cwd=REPO_ROOT,
        capture_output=True,
        text=True,
        check=False,
    )
    if result.returncode != 0:
        return []
    return [line.strip() for line in result.stdout.splitlines() if line.strip()]


def get_changed_files(base_ref: str | None) -> set[str]:
    if not base_ref:
        return set()
    files = run_git(["diff", "--name-only", f"{base_ref}...HEAD"])
    if not files:
        files = run_git(["diff", "--name-only", base_ref, "HEAD"])
    return set(files)


def strip_csharp_comments(source: str) -> str:
    no_block = re.sub(r"/\*.*?\*/", "", source, flags=re.DOTALL)
    no_line = re.sub(r"//.*", "", no_block)
    return no_line


def is_text_file(path: Path) -> bool:
    binary_exts = {
        ".png", ".jpg", ".jpeg", ".tga", ".gif", ".ico", ".pdf", ".pptx",
        ".zip", ".wav", ".ogg", ".mp3", ".mp4", ".exe", ".dll", ".so",
    }
    return path.suffix.lower() not in binary_exts


def check_a_banned_artifacts(errors: list[str]) -> None:
    tracked = run_git(["ls-files"])
    for rel in tracked:
        norm = rel.replace("\\", "/")
        if norm in BANNED_EXACT_FILES:
            errors.append(f"[A-BannedArtifact] Forbidden local/builder file tracked in Git: {norm}")
        if any(norm.startswith(prefix) for prefix in BANNED_PREFIXES) or "/__pycache__/" in f"/{norm}":
            errors.append(f"[A-BannedArtifact] Tracked banned directory file: {norm}")
        if norm.lower().endswith(BANNED_EXTENSIONS):
            errors.append(f"[A-BannedArtifact] Tracked banned extension file: {norm}")


def check_b_meta_integrity(errors: list[str]) -> None:
    tracked = set(p.replace("\\", "/") for p in run_git(["ls-files", "Unity_Project/Assets"]))
    if not tracked:
        tracked = {
            str(p.relative_to(REPO_ROOT)).replace("\\", "/")
            for p in UNITY_ASSETS.rglob("*")
            if p.is_file()
        }

    dirs_with_tracked_files: set[str] = set()
    for rel in sorted(tracked):
        if rel.endswith(".meta"):
            target = rel[:-5]
            target_path = REPO_ROOT / target
            if target not in tracked and not target_path.exists():
                errors.append(f"[B-MetaIntegrity] Orphan .meta with missing target: {rel}")
            continue

        ext = Path(rel).suffix.lower()
        if ext in TRACKED_ASSET_EXTENSIONS:
            meta_rel = f"{rel}.meta"
            if meta_rel not in tracked and not (REPO_ROOT / meta_rel).exists():
                errors.append(f"[B-MetaIntegrity] Missing companion .meta for asset: {rel}")

        parent = Path(rel).parent
        while str(parent).replace("\\", "/") != "Unity_Project/Assets" and len(parent.parts) > 2:
            dirs_with_tracked_files.add(str(parent).replace("\\", "/"))
            parent = parent.parent

    for d in sorted(dirs_with_tracked_files):
        folder_meta = f"{d}.meta"
        if folder_meta not in tracked and not (REPO_ROOT / folder_meta).exists():
            errors.append(f"[B-MetaIntegrity] Missing folder .meta for directory: {d}/")


def check_c_unity_version_forward_plus_and_fullhd(errors: list[str]) -> None:
    # 1. Unity 6000.7.0f1 lock
    version_file = REPO_ROOT / "Unity_Project" / "ProjectSettings" / "ProjectVersion.txt"
    if not version_file.exists():
        errors.append("[C-VersionLock] Missing Unity_Project/ProjectSettings/ProjectVersion.txt")
    else:
        txt = version_file.read_text(encoding="utf-8", errors="ignore")
        if "6000.7.0f1" not in txt or "ea2b73bb28cf" not in txt:
            errors.append(
                "[C-VersionLock] ProjectVersion.txt must stay locked to Unity 6000.7.0f1 (ea2b73bb28cf)."
            )

    # 2. URP 17.7 Forward+ lock
    renderer_file = REPO_ROOT / "Unity_Project" / "Assets" / "Settings" / "PC_Renderer.asset"
    if not renderer_file.exists():
        errors.append("[C-ForwardPlus] Missing Unity_Project/Assets/Settings/PC_Renderer.asset")
    else:
        rtxt = renderer_file.read_text(encoding="utf-8", errors="ignore")
        if "m_RenderingMode: 2" not in rtxt:
            errors.append(
                "[C-ForwardPlus] PC_Renderer.asset must keep m_RenderingMode: 2 (URP Forward+)."
            )

    for shader_path in UNITY_ASSETS.rglob("*.shader"):
        rel = str(shader_path.relative_to(REPO_ROOT)).replace("\\", "/")
        stxt = shader_path.read_text(encoding="utf-8", errors="ignore")
        if "_ADDITIONAL_LIGHTS" in stxt:
            missing = [
                tok for tok in ("_CLUSTER_LIGHT_LOOP", "LIGHT_LOOP_BEGIN", "LIGHT_LOOP_END")
                if tok not in stxt
            ]
            if missing:
                errors.append(
                    f"[C-ForwardPlus] Custom shader {rel} uses _ADDITIONAL_LIGHTS but is missing "
                    f"URP 17.7 Forward+ tokens: {', '.join(missing)}"
                )

    # 3. Full HD 1920x1080 + 4x MSAA + Anisotropic quality lock
    proj_settings = REPO_ROOT / "Unity_Project" / "ProjectSettings" / "ProjectSettings.asset"
    if proj_settings.exists():
        ptxt = proj_settings.read_text(encoding="utf-8", errors="ignore")
        for token in ("defaultScreenWidth: 1920", "defaultScreenHeight: 1080", "resizableWindow: 1"):
            if token not in ptxt:
                errors.append(f"[C-FullHDLock] ProjectSettings.asset missing required setting: '{token}'.")
    else:
        errors.append("[C-FullHDLock] Missing Unity_Project/ProjectSettings/ProjectSettings.asset")

    pc_rp = REPO_ROOT / "Unity_Project" / "Assets" / "Settings" / "PC_RPAsset.asset"
    if pc_rp.exists():
        rp_txt = pc_rp.read_text(encoding="utf-8", errors="ignore")
        if not re.search(r"m_RenderScale:\s*1(?:\.0+)?\b", rp_txt):
            errors.append("[C-FullHDLock] PC_RPAsset.asset must keep m_RenderScale: 1.")
        if not re.search(r"m_MSAA:\s*4\b", rp_txt):
            errors.append("[C-FullHDLock] PC_RPAsset.asset must keep m_MSAA: 4.")
        if not re.search(r"m_RequireOpaqueTexture:\s*0\b", rp_txt):
            errors.append("[C-FullHDLock] PC_RPAsset.asset must keep m_RequireOpaqueTexture: 0 (unused full-screen copy pass disabled).")
    else:
        errors.append("[C-FullHDLock] Missing Unity_Project/Assets/Settings/PC_RPAsset.asset")

    qual_settings = REPO_ROOT / "Unity_Project" / "ProjectSettings" / "QualitySettings.asset"
    if qual_settings.exists():
        qtxt = qual_settings.read_text(encoding="utf-8", errors="ignore")
        if "antiAliasing: 4" not in qtxt:
            errors.append("[C-FullHDLock] QualitySettings.asset must keep antiAliasing: 4.")
        if "anisotropicTextures: 2" not in qtxt:
            errors.append("[C-FullHDLock] QualitySettings.asset must keep anisotropicTextures: 2.")
    else:
        errors.append("[C-FullHDLock] Missing Unity_Project/ProjectSettings/QualitySettings.asset")

    # 4. In-game subtitle overlay must stay removed (captions are strictly external for Demo.mp4)
    for bad_cs in UNITY_ASSETS.rglob("DemoCaptionOverlay.cs"):
        rel = str(bad_cs.relative_to(REPO_ROOT)).replace("\\", "/")
        errors.append(f"[C-SubtitlePolicy] Removed in-game subtitle script reappeared: {rel}")


def check_d_csharp_hygiene(errors: list[str]) -> None:
    scripts_dir = UNITY_ASSETS / "Scripts"
    if not scripts_dir.exists():
        return

    sort_mode_re = re.compile(r"FindObjectsByType\s*<[^>]+>\s*\(\s*FindObjectsSortMode")
    hardcoded_path_re = re.compile(r"(?:[A-Za-z]:\\\\Users\\\\|[A-Za-z]:\\Users\\|/Users/[A-Za-z0-9._-]+/)")

    for cs_path in sorted(scripts_dir.rglob("*.cs")):
        rel = str(cs_path.relative_to(REPO_ROOT)).replace("\\", "/")
        raw = cs_path.read_text(encoding="utf-8", errors="ignore")
        code = strip_csharp_comments(raw)

        if "FindFirstObjectByType" in code:
            errors.append(
                f"[D-CSharpHygiene] {rel} calls deprecated FindFirstObjectByType — use FindAnyObjectByType<T>()."
            )

        if sort_mode_re.search(code):
            errors.append(
                f"[D-CSharpHygiene] {rel} calls deprecated FindObjectsByType<T>(FindObjectsSortMode...) — "
                "use Unity 6.7 parameterless FindObjectsByType<T>()."
            )

        if hardcoded_path_re.search(code):
            errors.append(
                f"[D-CSharpHygiene] {rel} contains a hardcoded local user directory path."
            )


def check_e_mpb_safety(errors: list[str], warnings: list[str], changed_files: set[str]) -> None:
    scripts_dir = UNITY_ASSETS / "Scripts"
    if not scripts_dir.exists():
        return

    non_null_set_mpb_re = re.compile(r"\.SetPropertyBlock\s*\(\s*(?!null\b)[A-Za-z_]")

    for cs_path in sorted(scripts_dir.rglob("*.cs")):
        rel = str(cs_path.relative_to(REPO_ROOT)).replace("\\", "/")
        code = strip_csharp_comments(cs_path.read_text(encoding="utf-8", errors="ignore"))
        if non_null_set_mpb_re.search(code) and ".GetPropertyBlock(" not in code:
            if rel in LEGACY_SCAFFOLD_MPB_FILES and rel not in changed_files:
                warnings.append(
                    f"[E-MPB] Pre-upgrade scaffold file {rel} calls SetPropertyBlock without GetPropertyBlock."
                )
            else:
                errors.append(
                    f"[E-MPB] {rel} calls SetPropertyBlock(...) without calling GetPropertyBlock(...) first."
                )


def check_f_course_terminology_and_department(errors: list[str]) -> None:
    # 1. Zero clinical/therapeutic claims across core documentation
    positive_claim_re = re.compile(
        r"(?<!no )(?<!zero )(?<!not )(?<!non-)(?<!without )"
        r"\b(?:clinically proven|clinical stress[- ]reduction|treats anxiety|therapeutic efficacy|reduces cortisol)\b",
        re.IGNORECASE,
    )
    clinical_scan_paths = [
        REPO_ROOT / "README.md",
        REPO_ROOT / "Assets" / "CREDITS.md",
        REPO_ROOT / "Paper" / "Paper.tex",
        REPO_ROOT / "Results" / "README.md",
    ]
    for path in clinical_scan_paths:
        if not path.exists():
            continue
        rel = str(path.relative_to(REPO_ROOT)).replace("\\", "/")
        text = path.read_text(encoding="utf-8", errors="ignore")
        for line_no, line in enumerate(text.splitlines(), start=1):
            lower = line.lower()
            if any(neg in lower for neg in ("no clinical", "zero clinical", "non-clinical", "not clinical", "no therapeutic")):
                continue
            if positive_claim_re.search(line):
                errors.append(
                    f"[F-Compliance] {rel}:{line_no} contains a disallowed clinical/therapeutic claim."
                )

    # 2. Zero outdated department string anywhere in tracked text files (excluding this validator's regex literal)
    old_dept_re = re.compile(r"Electronics\s*(?:&|&amp;|\\&|and)\s*Communications", re.IGNORECASE)
    for rel in run_git(["ls-files"]):
        norm = rel.replace("\\", "/")
        if norm == "Tools/ci_guardrails.py":
            continue
        p = REPO_ROOT / norm
        if not p.exists() or not is_text_file(p):
            continue
        txt = p.read_text(encoding="utf-8", errors="ignore")
        if old_dept_re.search(txt):
            errors.append(
                f"[F-Department] {norm} still references outdated department name — must be 'Department of Computer Engineering'."
            )

    # 3. Zero user-facing internal team numbering labels across public docs, plots, UI & release workflow
    member_label_re = re.compile(r"(?:Member\s+[1-5]|5-Member|\bM[1-5]\b)")
    public_label_files = [
        "README.md",
        "Assets/CREDITS.md",
        "Paper/Paper.tex",
        "Results/README.md",
        "Results/plots/FIGURE_INDEX.md",
        "Results/generate_plots.py",
        "Unity_Project/Assets/Scripts/UI/MainMenuOverlay.cs",
        ".github/workflows/release-cd.yml",
    ]
    for norm in public_label_files:
        p = REPO_ROOT / norm
        if not p.exists():
            continue
        txt = p.read_text(encoding="utf-8", errors="ignore")
        for line_no, line in enumerate(txt.splitlines(), start=1):
            # Allow canonical tracked filenames (e.g. member2_geometry_metrics.csv, fig11_m3_...) & internal CLI flags (-m5AutoVerify)
            cleaned = re.sub(r"member2_geometry_metrics\.csv|fig11_m3_[A-Za-z0-9_.-]+|-m5[A-Za-z0-9_]+|INTEGRATED_M2_LOD", "", line)
            m = member_label_re.search(cleaned)
            if m:
                errors.append(
                    f"[F-CleanLabels] {norm}:{line_no} contains forbidden team label '{m.group(0)}'."
                )

    # 4. Zero stale F9 / DemoCaptionOverlay in-game subtitle references
    stale_sub_re = re.compile(r"\bF9\b|DemoCaptionOverlay")
    for norm in (
        "README.md",
        "Unity_Project/Assets/Scripts/UI/MainMenuOverlay.cs",
        "Unity_Project/Assets/Scripts/UI/GardenHUD.cs",
        ".github/workflows/release-cd.yml",
    ):
        p = REPO_ROOT / norm
        if not p.exists():
            continue
        txt = p.read_text(encoding="utf-8", errors="ignore")
        m = stale_sub_re.search(txt)
        if m:
            errors.append(
                f"[F-SubtitlePolicy] {norm} contains stale in-game subtitle reference '{m.group(0)}'."
            )


def check_g_protected_scene(errors: list[str], branch_name: str, changed_files: set[str]) -> None:
    if not changed_files:
        return
    if re.match(r"^(?:origin/)?feat/m[1-4]-", branch_name or ""):
        if "Unity_Project/Assets/Scenes/MainGarden.unity" in changed_files:
            errors.append(
                f"[G-ProtectedScene] Feature branch '{branch_name}' must NOT modify "
                "Unity_Project/Assets/Scenes/MainGarden.unity directly."
            )


def _check_json_finite(obj: object, path: str, bad: list[str]) -> None:
    if isinstance(obj, float):
        if math.isnan(obj) or math.isinf(obj):
            bad.append(f"{path}={obj}")
    elif isinstance(obj, dict):
        for k, v in obj.items():
            _check_json_finite(v, f"{path}.{k}", bad)
    elif isinstance(obj, list):
        for i, v in enumerate(obj):
            _check_json_finite(v, f"{path}[{i}]", bad)


def check_h_data_figures_and_paper(errors: list[str]) -> None:
    results_dir = REPO_ROOT / "Results"
    if not results_dir.exists():
        errors.append("[H-DataFiguresPaper] Missing Results/ directory.")
        return

    # 1. Validate every CSV under Results/
    csv_files = sorted(results_dir.rglob("*.csv"))
    if not csv_files:
        errors.append("[H-DataFiguresPaper] No CSV files found under Results/.")
    for csv_path in csv_files:
        rel = str(csv_path.relative_to(REPO_ROOT)).replace("\\", "/")
        try:
            with csv_path.open("r", encoding="utf-8", newline="") as fp:
                rows = list(csv.reader(fp))
            if len(rows) < 2:
                errors.append(f"[H-DataFiguresPaper] CSV has no data rows: {rel}")
                continue
            cols = len(rows[0])
            for r_idx, row in enumerate(rows[1:], start=2):
                if len(row) != cols:
                    errors.append(f"[H-DataFiguresPaper] {rel}:{r_idx} column count {len(row)} != header {cols}")
                    break
                for cell in row:
                    if cell.strip().lower() in ("nan", "inf", "-inf", "+inf", "infinity", "-infinity"):
                        errors.append(f"[H-DataFiguresPaper] {rel}:{r_idx} contains non-finite value '{cell}'")
                        break
        except Exception as exc:
            errors.append(f"[H-DataFiguresPaper] Failed to parse CSV {rel}: {exc}")

    # 2. Validate every JSON under Results/
    json_files = sorted(results_dir.rglob("*.json"))
    if not json_files:
        errors.append("[H-DataFiguresPaper] No JSON files found under Results/.")
    for json_path in json_files:
        rel = str(json_path.relative_to(REPO_ROOT)).replace("\\", "/")
        try:
            data = json.loads(json_path.read_text(encoding="utf-8"))
            bad: list[str] = []
            _check_json_finite(data, "$", bad)
            if bad:
                errors.append(f"[H-DataFiguresPaper] {rel} contains non-finite JSON values: {bad[:3]}")
        except Exception as exc:
            errors.append(f"[H-DataFiguresPaper] Failed to parse JSON {rel}: {exc}")

    # 3. Validate all 12 PNG + 12 PDF IEEE figures + FIGURE_INDEX.md + Results/screenshots/
    plots_dir = results_dir / "plots"
    pngs = sorted(plots_dir.glob("fig*.png")) if plots_dir.exists() else []
    pdfs = sorted(plots_dir.glob("fig*.pdf")) if plots_dir.exists() else []
    fig_idx = plots_dir / "FIGURE_INDEX.md"
    if len(pngs) != 12 or len(pdfs) != 12 or not fig_idx.exists():
        errors.append(
            f"[H-DataFiguresPaper] Expected 12 PNG + 12 PDF + FIGURE_INDEX.md in Results/plots/, "
            f"found {len(pngs)} PNG, {len(pdfs)} PDF, index={fig_idx.exists()}."
        )
    for fig in pngs + pdfs:
        if fig.stat().st_size < 1000:
            errors.append(f"[H-DataFiguresPaper] Figure file is unexpectedly empty/small: {fig.name}")

    shots_dir = results_dir / "screenshots"
    shot_pngs = sorted(shots_dir.glob("*.png")) if shots_dir.exists() else []
    if len(shot_pngs) < 4:
        errors.append(f"[H-DataFiguresPaper] Expected >= 4 runtime PNG screenshots in Results/screenshots/, found {len(shot_pngs)}.")

    # 4. Validate required docs & Paper.pdf / Paper.tex
    placeholder_re = re.compile(r"\[Student ID\]|\[TODO\]|\[TBD\]|\bTODO\b|\bTBD\b")
    for rel in ("README.md", "Assets/CREDITS.md", "Paper/Paper.tex"):
        p = REPO_ROOT / rel
        if not p.exists():
            errors.append(f"[H-DataFiguresPaper] Missing required file: {rel}")
            continue
        text = p.read_text(encoding="utf-8", errors="ignore")
        m_ph = placeholder_re.search(text)
        if m_ph:
            errors.append(f"[H-DataFiguresPaper] {rel} contains unresolved placeholder '{m_ph.group(0)}'.")

    paper_pdf = REPO_ROOT / "Paper" / "Paper.pdf"
    if not paper_pdf.exists() or paper_pdf.stat().st_size < 10000:
        errors.append("[H-DataFiguresPaper] Missing or empty Paper/Paper.pdf.")
    else:
        try:
            from pypdf import PdfReader  # type: ignore

            reader = PdfReader(str(paper_pdf))
            num_pages = len(reader.pages)
            if not (3 <= num_pages <= 4):
                errors.append(f"[H-DataFiguresPaper] Paper/Paper.pdf must be 3-4 pages, got {num_pages}.")
            full_text = re.sub(r"\s+", " ", " ".join((pg.extract_text() or "") for pg in reader.pages))
            if "Department of Computer Engineer" not in full_text:
                errors.append("[H-DataFiguresPaper] Paper/Paper.pdf missing 'Department of Computer Engineering' affiliation.")
            for author in EXPECTED_AUTHORS:
                if author not in full_text:
                    errors.append(f"[H-DataFiguresPaper] Paper/Paper.pdf missing author '{author}'.")
            found_ids = set(STUDENT_ID_PATTERN.findall(full_text))
            if len(found_ids) < 5:
                errors.append(f"[H-DataFiguresPaper] Paper/Paper.pdf must include all 5 Student IDs (found {len(found_ids)}).")
        except ImportError:
            pass
        except Exception as exc:
            errors.append(f"[H-DataFiguresPaper] Failed inspecting Paper/Paper.pdf: {exc}")


def check_i_student_id_privacy(errors: list[str]) -> None:
    allowed_id_files = {"Paper/Paper.tex", "Paper/Paper.pdf"}
    for rel in run_git(["ls-files"]):
        norm = rel.replace("\\", "/")
        if norm in allowed_id_files:
            continue
        p = REPO_ROOT / norm
        if not p.exists() or not is_text_file(p):
            continue
        txt = p.read_text(encoding="utf-8", errors="ignore")
        m = STUDENT_ID_PATTERN.search(txt)
        if m:
            errors.append(
                f"[I-PrivacyScope] Student ID leaked outside Paper/: {norm} (match '{m.group(0)}')."
            )


def main() -> int:
    parser = argparse.ArgumentParser(description="Virtual Plant Caretaker Tier-1 CI Guardrails (A–I)")
    parser.add_argument("--base-ref", default=os.environ.get("GITHUB_BASE_REF", ""), help="Base git ref for PR diff checks")
    parser.add_argument("--branch", default="", help="Head branch name (defaults to GITHUB_HEAD_REF or current git branch)")
    args = parser.parse_args()

    branch = args.branch or os.environ.get("GITHUB_HEAD_REF") or ""
    if not branch:
        b = run_git(["branch", "--show-current"])
        branch = b[0] if b else ""

    base_ref = args.base_ref.strip()
    if base_ref and not base_ref.startswith("origin/") and run_git(["rev-parse", "--verify", f"origin/{base_ref}"]):
        base_ref = f"origin/{base_ref}"

    changed_files = get_changed_files(base_ref) if base_ref else set()

    errors: list[str] = []
    warnings: list[str] = []

    check_a_banned_artifacts(errors)
    check_b_meta_integrity(errors)
    check_c_unity_version_forward_plus_and_fullhd(errors)
    check_d_csharp_hygiene(errors)
    check_e_mpb_safety(errors, warnings, changed_files)
    check_f_course_terminology_and_department(errors)
    check_g_protected_scene(errors, branch, changed_files)
    check_h_data_figures_and_paper(errors)
    check_i_student_id_privacy(errors)

    print("=== Virtual Plant Caretaker — Tier-1 CI Guardrails (A–I) ===")
    print(f"Branch: {branch or '(detached)'} | BaseRef: {base_ref or '(full-repo)'} | ChangedFiles: {len(changed_files)}")

    for w in warnings:
        print(f"WARN  {w}")

    if errors:
        print(f"\nFAILED with {len(errors)} guardrail violation(s):")
        for e in errors:
            print(f"FAIL  {e}")
        return 1

    print("PASS  All 9 CI guardrail checks (A–I) passed (0 errors).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
