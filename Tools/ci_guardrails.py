#!/usr/bin/env python3
"""
AASTMT ECE5702 — Virtual Plant Caretaker (Topic 02)
Tier-1 Repository Guardrails Validator (GitHub Actions & Local Pre-PR CI)

Checks:
  (a) Zero banned Unity/IDE artifacts tracked in Git
  (b) Unity .meta pairing integrity (no missing asset/folder .meta, no orphan .meta)
  (c) Unity 6000.7.0f1 version lock + URP 17.7 Forward+ renderer & shader loop lock
  (d) Unity 6.7 LTS C# API hygiene (no FindFirstObjectByType, no FindObjectsSortMode, no user paths)
  (e) MaterialPropertyBlock GetPropertyBlock safety check
  (f) Final_Project.pdf Section 08 compliance (no clinical claims; Student ID + AI disclosure on PRs)
  (g) Protected scene guard (non-M5 feature branches must not modify MainGarden.unity)
"""

from __future__ import annotations

import argparse
import os
import re
import subprocess
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
UNITY_ASSETS = REPO_ROOT / "Unity_Project" / "Assets"

BANNED_PREFIXES = (
    "Library/",
    "Temp/",
    "Obj/",
    "Logs/",
    "UserSettings/",
    ".vs/",
    "Unity_Project/Library/",
    "Unity_Project/Temp/",
    "Unity_Project/Obj/",
    "Unity_Project/Logs/",
    "Unity_Project/UserSettings/",
    "Unity_Project/.vs/",
)

BANNED_EXTENSIONS = (".csproj", ".sln", ".slnx", ".log")

TRACKED_ASSET_EXTENSIONS = {
    ".cs", ".shader", ".shadergraph", ".asset", ".mat", ".prefab",
    ".png", ".jpg", ".jpeg", ".tga", ".unity", ".wav", ".ogg", ".mp3", ".inputactions",
}

LEGACY_SCAFFOLD_MPB_FILES = {
    "Unity_Project/Assets/Scripts/Environment/DayNightCycle.cs",
    "Unity_Project/Assets/Scripts/Interaction/GardenInteractionController.cs",
    "Unity_Project/Assets/Scripts/Geometry/ProceduralPlantMesh.cs",
}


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
    # Remove /* ... */ block comments and // line comments
    no_block = re.sub(r"/\*.*?\*/", "", source, flags=re.DOTALL)
    no_line = re.sub(r"//.*", "", no_block)
    return no_line


def check_a_banned_artifacts(errors: list[str]) -> None:
    tracked = run_git(["ls-files"])
    for rel in tracked:
        norm = rel.replace("\\", "/")
        if any(norm.startswith(prefix) for prefix in BANNED_PREFIXES):
            errors.append(f"[A-BannedArtifact] Tracked banned directory file: {norm}")
        if norm.lower().endswith(BANNED_EXTENSIONS):
            errors.append(f"[A-BannedArtifact] Tracked banned extension file: {norm}")


def check_b_meta_integrity(errors: list[str]) -> None:
    tracked = set(p.replace("\\", "/") for p in run_git(["ls-files", "Unity_Project/Assets"]))
    if not tracked:
        # Fallback to filesystem walk if git index is unavailable
        tracked = {
            str(p.relative_to(REPO_ROOT)).replace("\\", "/")
            for p in UNITY_ASSETS.rglob("*")
            if p.is_file()
        }

    # 1. Every asset file must have its companion .meta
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

        # Track parent directories inside Unity_Project/Assets/
        parent = Path(rel).parent
        while str(parent).replace("\\", "/") != "Unity_Project/Assets" and len(parent.parts) > 2:
            dirs_with_tracked_files.add(str(parent).replace("\\", "/"))
            parent = parent.parent

    # 2. Every subfolder under Unity_Project/Assets/ containing tracked files must have a folder .meta
    for d in sorted(dirs_with_tracked_files):
        folder_meta = f"{d}.meta"
        if folder_meta not in tracked and not (REPO_ROOT / folder_meta).exists():
            errors.append(f"[B-MetaIntegrity] Missing folder .meta for directory: {d}/")


def check_c_unity_version_and_forward_plus(errors: list[str]) -> None:
    version_file = REPO_ROOT / "Unity_Project" / "ProjectSettings" / "ProjectVersion.txt"
    if not version_file.exists():
        errors.append("[C-VersionLock] Missing Unity_Project/ProjectSettings/ProjectVersion.txt")
    else:
        txt = version_file.read_text(encoding="utf-8", errors="ignore")
        if "6000.7.0f1" not in txt or "ea2b73bb28cf" not in txt:
            errors.append(
                "[C-VersionLock] ProjectVersion.txt must stay locked to Unity 6000.7.0f1 (ea2b73bb28cf)."
            )

    renderer_file = REPO_ROOT / "Unity_Project" / "Assets" / "Settings" / "PC_Renderer.asset"
    if not renderer_file.exists():
        errors.append("[C-ForwardPlus] Missing Unity_Project/Assets/Settings/PC_Renderer.asset")
    else:
        rtxt = renderer_file.read_text(encoding="utf-8", errors="ignore")
        if "m_RenderingMode: 2" not in rtxt:
            errors.append(
                "[C-ForwardPlus] PC_Renderer.asset must keep m_RenderingMode: 2 (URP Forward+)."
            )

    # Check any custom .shader files with _ADDITIONAL_LIGHTS also implement URP 17.7 Forward+ clustering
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

    # Matches .SetPropertyBlock(<non-null-arg>)
    non_null_set_mpb_re = re.compile(r"\.SetPropertyBlock\s*\(\s*(?!null\b)[A-Za-z_]")

    for cs_path in sorted(scripts_dir.rglob("*.cs")):
        rel = str(cs_path.relative_to(REPO_ROOT)).replace("\\", "/")
        code = strip_csharp_comments(cs_path.read_text(encoding="utf-8", errors="ignore"))
        if non_null_set_mpb_re.search(code) and ".GetPropertyBlock(" not in code:
            if rel in LEGACY_SCAFFOLD_MPB_FILES and rel not in changed_files:
                warnings.append(
                    f"[E-MPB] Pre-upgrade scaffold file {rel} calls SetPropertyBlock without GetPropertyBlock "
                    "(will be resolved when teammate feature PR merges)."
                )
            else:
                errors.append(
                    f"[E-MPB] {rel} calls SetPropertyBlock(...) without calling GetPropertyBlock(...) first."
                )


def check_f_course_compliance(
    errors: list[str],
    branch_name: str,
    changed_files: set[str],
) -> None:
    docs_dir = REPO_ROOT / "docs"
    if not docs_dir.exists():
        return

    # Positive clinical claims check (explicitly allowing "no/zero/not ... clinical" disclaimers)
    positive_claim_re = re.compile(
        r"(?<!no )(?<!zero )(?<!not )(?<!non-)(?<!without )"
        r"\b(?:clinically proven|clinical stress[- ]reduction|treats anxiety|therapeutic efficacy|reduces cortisol)\b",
        re.IGNORECASE,
    )

    for report_path in sorted(docs_dir.glob("Member*_Report.md")):
        rel = str(report_path.relative_to(REPO_ROOT)).replace("\\", "/")
        text = report_path.read_text(encoding="utf-8", errors="ignore")
        for line_no, line in enumerate(text.splitlines(), start=1):
            lower = line.lower()
            if any(neg in lower for neg in ("no clinical", "zero clinical", "non-clinical", "not clinical", "no therapeutic")):
                continue
            if positive_claim_re.search(line):
                errors.append(
                    f"[F-CourseCompliance] {rel}:{line_no} contains a disallowed clinical/therapeutic claim."
                )

    # On feature branches / PRs (feat/m1-* .. feat/m5-*), validate the corresponding MemberX_Report.md
    m = re.match(r"^(?:origin/)?feat/m([1-5])-", branch_name or "")
    target_reports: set[str] = set()
    if m:
        target_reports.add(f"docs/Member{m.group(1)}_Report.md")
    for f in changed_files:
        if re.match(r"^docs/Member[1-5]_Report\.md$", f):
            target_reports.add(f)

    for rel in sorted(target_reports):
        report_file = REPO_ROOT / rel
        if not report_file.exists():
            errors.append(f"[F-CourseCompliance] Expected report missing: {rel}")
            continue
        text = report_file.read_text(encoding="utf-8", errors="ignore")
        if "[Student ID]" in text:
            errors.append(
                f"[F-CourseCompliance] {rel} still contains '[Student ID]' placeholder — fill in your real student ID."
            )
        if not re.search(r"AI[- ]Assisted Development Disclosure|AI Usage Disclosure|AI Disclosure", text, re.IGNORECASE):
            errors.append(
                f"[F-CourseCompliance] {rel} is missing an 'AI-Assisted Development Disclosure' section (Final_Project.pdf Section 08)."
            )


def check_g_protected_scene(errors: list[str], branch_name: str, changed_files: set[str]) -> None:
    if not changed_files:
        return
    if re.match(r"^(?:origin/)?feat/m[1-4]-", branch_name or ""):
        if "Unity_Project/Assets/Scenes/MainGarden.unity" in changed_files:
            errors.append(
                f"[G-ProtectedScene] Non-M5 branch '{branch_name}' must NOT modify "
                "Unity_Project/Assets/Scenes/MainGarden.unity (Member 5 owns scene wiring via GardenSceneBuilder.cs)."
            )


def main() -> int:
    parser = argparse.ArgumentParser(description="Virtual Plant Caretaker Tier-1 CI Guardrails")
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
    check_c_unity_version_and_forward_plus(errors)
    check_d_csharp_hygiene(errors)
    check_e_mpb_safety(errors, warnings, changed_files)
    check_f_course_compliance(errors, branch, changed_files)
    check_g_protected_scene(errors, branch, changed_files)

    print("=== Virtual Plant Caretaker — Tier-1 CI Guardrails ===")
    print(f"Branch: {branch or '(detached)'} | BaseRef: {base_ref or '(full-repo)'} | ChangedFiles: {len(changed_files)}")

    for w in warnings:
        print(f"WARN  {w}")

    if errors:
        print(f"\nFAILED with {len(errors)} guardrail violation(s):")
        for e in errors:
            print(f"FAIL  {e}")
        return 1

    print("PASS  All 7 CI guardrail checks passed (0 errors).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
