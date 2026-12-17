# Teammate AI Agent Onboarding & Unity 6.7 LTS Setup Guide

Welcome to **ECE5702 — Topic 02: Virtual Plant Caretaker**!  
This guide lets any teammate set up their local machine, exact Unity version (`6000.7.0f1`), personal Git feature branch, and live AI-agent-to-Unity bridge in minutes—whether you use **Claude Code**, **OpenAI Codex CLI**, **Antigravity**, **Cursor**, **Windsurf**, or **GitHub Copilot Agent**.

---

## Section A: Quick Instructions for Teammates

1. **Accept Your GitHub Collaborator Invite:**
   - Open your GitHub notifications or visit:  
     **https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker/invitations**
   - Click **Accept invitation** so you have `push` (write) access to feature branches.
2. **Confirm Your Assigned Role & Personal Feature Branch:**
   - Review [PROJECT_EXECUTION_PLAN.md](./PROJECT_EXECUTION_PLAN.md) and confirm your assigned role (`1`–`5`) below (all 5 members work directly in Unity 6.7 LTS + C# and maintain their own `docs/MemberX_Report.md`):
     - **Member 1 — Roaa Ahmed** (`@roaaahmed6677-bot`) → `feat/m1-simulation`: `Unity_Project/Assets/Scripts/Simulation/` & `Unity_Project/Assets/Config/` — Plant Physiology Engine, ODE/RK4 Solver & Multi-Species FSM
     - **Member 2 — Ahmed Khalid** (`@ahmedkamel382`) → `feat/m2-geometry`: `Unity_Project/Assets/Scripts/Geometry/` & `Unity_Project/Assets/Shaders/` — Procedural FSPM Geometry, Dynamic Mesh Optimization & URP Foliage Shader
     - **Member 3 — Omar Abdel Nasser** (`@amorycr`) → `feat/m3-interaction`: `Unity_Project/Assets/Scripts/Interaction/` & `Unity_Project/Assets/Prefabs/Interaction/` — Interactive Care Mechanics, 3D Raycasting, Particle Feedback & Camera Controller
     - **Member 4 — Hazem Taha** (`@hazemt05`) → `feat/m4-environment`: `Unity_Project/Assets/Scripts/Environment/` & `Unity_Project/Assets/Prefabs/Environment/` — Dynamic Environment, Day/Night URP Lighting, Soil Wetness & 3D Spatial Audio
     - **Member 5 — Bassel Adel** (`@Basselad`) → `feat/m5-eval-ui`: `Unity_Project/Assets/Scripts/Evaluation/`, `Unity_Project/Assets/Scripts/UI/`, `Unity_Project/Assets/Scripts/Editor/`, & `Results/generate_plots.py` — Controlled Baselines, Split-Viewport Mode, Automated Benchmarks, Runtime HUD & Scene Builder
3. **Copy & Paste the Prompt in Section B (Includes C# IDE Choice):**
   - Open your preferred AI coding agent (**Claude Code, Codex CLI, Antigravity, Cursor, Windsurf, or Copilot Agent**).
   - Copy the **entire fenced prompt block** in Section B below in one click and paste it into a new agent conversation.
   - During setup, your agent will check whether **Visual Studio 2026 / 2022** (with the Unity workload), **VS Code** (with C# / C# Dev Kit), or **JetBrains Rider** is installed. If Visual Studio is not installed, it will inspect your system and **explicitly ask you to choose** between:
     - **Alternative A:** Full **Visual Studio Community** (~10–25+ GB, best full IDE debugging/IntelliSense on strong hardware).
     - **Alternative B:** Lightweight **VS Code + C# extension** (fast & lighter on lower-spec laptops, paired with Unity `6000.7.0f1` + your AI agent).
     - **Alternative C:** **Agent-First / Unity Editor + CLI Workflow** (zero heavy IDE install if disk/RAM/bandwidth is tight; uses Unity `6000.7.0f1` + your AI coding agent + `-batchmode` compilation checks).
   - Follow any quick interactive prompts (your IDE choice, Member number `1`–`5`, or clicking **Accept** in Unity MCP).

---

## Section B: Complete Copy-Paste Prompt for Your AI Coding Agent

````text
You are onboarding me onto the AASTMT ECE5702 Final Project ("Topic 02: Virtual Plant Caretaker"), a Unity 6.7 LTS (6000.7.0f1, URP 17.7.0, C#) collaborative 5-member repository.

Execute all 5 phases below end-to-end on MY local machine. Always detect my actual OS and user home directory dynamically (e.g., %USERPROFILE% on Windows or $HOME on macOS/Linux) — NEVER hardcode another person's username or path. Pause and ask me only where an interactive login, GUI click, or role choice is required.

======================================================================
STEP 1 — SYSTEM & PREREQUISITE AUDIT
======================================================================
1. Detect my OS (Windows, macOS, or Linux) and user home directory.
2. Verify `git` is installed and check `git config --global user.name` and `git config --global user.email`. If either is missing, ask me for my name and GitHub email and configure them.
3. Check whether GitHub CLI (`gh`) is installed and authenticated (`gh auth status`) or whether HTTPS/SSH Git credentials work with GitHub. If not authenticated, give me the exact one-line login command (`gh auth login --hostname github.com --git-protocol https --web`) or credential setup step.
4. **Visual Studio & Alternative C# / Unity Setup Detection (Explicit Choice Required):**
   - First check which C# IDEs are already installed on my machine (and briefly inspect available free disk space and RAM so you can give a hardware-aware recommendation):
     * **Visual Studio 2026 / 2022** (check standard Visual Studio install paths or `vswhere.exe` on Windows, and check whether the **"Game development with Unity"** workload is present).
     * **VS Code** (`code --version` and whether C# / C# Dev Kit extensions are installed).
     * **JetBrains Rider** (standard install paths / `rider` on PATH).
   - **If Visual Studio (with the Unity workload) IS already installed:** Report it clearly and confirm I am ready to use it (or let me know if I prefer VS Code / Rider instead).
   - **If Visual Studio is NOT installed (or lacks the Unity workload):** Scan my machine for available alternatives (`winget`/`brew`, existing VS Code or Rider installs, free disk space, and RAM), then **STOP, explicitly notify me, present the three alternatives below with their trade-offs and a hardware-based recommendation, and ask me to choose which approach I want before proceeding** (NEVER silently install a heavy IDE or silently skip IDE setup without asking me):
     * **Alternative A — Full Visual Studio Community (Windows):**
       - Install command: `winget install --id Microsoft.VisualStudio.Community -e` (then enable the **"Game development with Unity"** workload in Visual Studio Installer).
       - Trade-offs: ~10–25+ GB download and heavier RAM/disk footprint; best choice if I have strong hardware, plenty of free disk space, and fast internet and want full Unity debugger/IntelliSense support.
     * **Alternative B — Lightweight Editor (VS Code + C# / C# Dev Kit):**
       - Install command: `winget install --id Microsoft.VisualStudioCode -e` (Windows) or `brew install --cask visual-studio-code` (macOS), plus installing the **C# / C# Dev Kit** extension (`code --install-extension ms-dotnettools.csdevkit` or `ms-dotnettools.csharp`).
       - Trade-offs: Much faster and lighter on lower-spec laptops, pairs smoothly with Unity `6000.7.0f1` + my AI coding agent, and provides syntax highlighting, navigation, and IntelliSense without a 20 GB install.
     * **Alternative C — Agent-First / Unity Editor + CLI Workflow (No Heavy IDE):**
       - Requires ZERO heavy IDE install — uses Unity `6000.7.0f1` directly + my AI coding agent (Claude Code, Codex CLI, Antigravity, Cursor, Windsurf, or Copilot) + Unity's `-batchmode` compilation verification.
       - Trade-offs: Best when disk space, RAM, or internet bandwidth is tight so I can start coding immediately; clearly note that I will not have full standalone IDE refactoring/IntelliSense until I later install Visual Studio or VS Code.
   - Wait for my explicit choice (A, B, or C) and execute/configure the approach I select before moving to Step 2.

======================================================================
STEP 2 — VERIFY & INSTALL EXACT UNITY VERSION (6000.7.0f1 — UNITY 6.7 LTS)
======================================================================
CRITICAL TEAM RULE: Everyone MUST use Unity 6.7 LTS exact build `6000.7.0f1` (changeset `ea2b73bb28cf`). NEVER open the project with any other Unity version.

1. Check if Unity `6000.7.0f1` is already installed at standard paths:
   - Windows: `C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe`
   - macOS: `/Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity`
   - Linux: `$HOME/Unity/Hub/Editor/6000.7.0f1/Editor/Unity`
2. Check if Unity Hub is installed:
   - Windows: `C:\Program Files\Unity Hub\Unity Hub.exe`
   - macOS: `/Applications/Unity Hub.app/Contents/MacOS/Unity Hub`
   - Linux: `unityhub` on PATH or `$HOME/Applications`
3. If Unity Hub is MISSING:
   - Provide the exact install command for my OS:
     * Windows: `winget install --id Unity.UnityHub -e` (or download from https://unity.com/download)
     * macOS: `brew install --cask unity-hub` (or download from https://unity.com/download)
   - Pause and wait until I install Unity Hub, sign into my Unity account, and activate my free Unity Personal or Unity Student license.
4. If Unity Hub is installed, but Unity `6000.7.0f1` is MISSING:
   - Attempt headless installation via Unity Hub CLI with the exact version and changeset, including platform build support:
     * Windows: `& "C:\Program Files\Unity Hub\Unity Hub.exe" -- --headless install --version 6000.7.0f1 --changeset ea2b73bb28cf --module windows-il2cpp`
     * macOS: `"/Applications/Unity Hub.app/Contents/MacOS/Unity Hub" -- --headless install --version 6000.7.0f1 --changeset ea2b73bb28cf --module mac-il2cpp`
   - If headless install fails or requires interactive sign-in, give me exact GUI steps:
     1) Open **Unity Hub** -> **Installs** -> **Install Editor**.
     2) Select **Unity 6.7 LTS (`6000.7.0f1`)** (or click **Archive -> Download archive** and locate `6000.7.0f1`, changeset `ea2b73bb28cf`).
     3) Check platform build support + Visual Studio / IDE tooling if needed, and click **Install**.
   - Pause until `6000.7.0f1` is confirmed installed.

======================================================================
STEP 3 — CLONE THE PUBLIC REPO & CONFIGURE MY PERSONAL FEATURE BRANCH
======================================================================
1. Clone the verified team repository into a clean local folder (prefer a short path with no spaces to avoid Windows MAX_PATH issues, e.g. `%USERPROFILE%\Projects\ECE5702-VirtualPlantCaretaker` on Windows or `$HOME/Projects/ECE5702-VirtualPlantCaretaker` on macOS/Linux):
   `git clone https://github.com/ahmedkamel382/ECE5702-VirtualPlantCaretaker.git`
2. Enter the cloned directory, verify the active branch is `main` (`git branch`), and verify `git pull origin main` succeeds cleanly.
3. Ask me which Member role (`1` through `5`) I am taking (all 5 members work directly in Unity 6.7 LTS + C#):
   - Member 1 (Roaa Ahmed, GitHub: `roaaahmed6677-bot`) -> `feat/m1-simulation` (owns `Unity_Project/Assets/Scripts/Simulation/` & `Unity_Project/Assets/Config/`)
   - Member 2 (Ahmed Khalid, GitHub: `ahmedkamel382`) -> `feat/m2-geometry` (owns `Unity_Project/Assets/Scripts/Geometry/` & `Unity_Project/Assets/Shaders/`)
   - Member 3 (Omar Abdel Nasser, GitHub: `amorycr`) -> `feat/m3-interaction` (owns `Unity_Project/Assets/Scripts/Interaction/` & `Unity_Project/Assets/Prefabs/Interaction/`)
   - Member 4 (Hazem Taha, GitHub: `hazemt05`) -> `feat/m4-environment` (owns `Unity_Project/Assets/Scripts/Environment/` & `Unity_Project/Assets/Prefabs/Environment/`)
   - Member 5 (Bassel Adel, GitHub: `Basselad`) -> `feat/m5-eval-ui` (owns `Unity_Project/Assets/Scripts/Evaluation/`, `Unity_Project/Assets/Scripts/UI/`, `Unity_Project/Assets/Scripts/Editor/`, & `Results/generate_plots.py`)
4. Once I answer, create and switch to my personal feature branch (`git checkout -b <my-branch>`) so I NEVER push unreviewed work directly to `main`.

======================================================================
STEP 4 — CONNECT YOU (MY AI AGENT) FULLY TO UNITY 6.7 LTS
======================================================================
Detect which AI coding agent environment you are running in (Antigravity, Claude Code, Codex CLI, Cursor, Windsurf, or Copilot Agent) and configure BOTH layers below:

Layer A — Unity CLI / Official Unity Agent Skills:
- Check whether Unity's official agent plugin or CLI skills are installed for this agent:
  * Antigravity: verify `%USERPROFILE%\.gemini\config\plugins\unity` (or `$HOME/.gemini/config/plugins/unity`); if missing, install via `agy plugin install https://github.com/Unity-Technologies/unity-agent-plugin` (or Customizations -> Plugins).
  * Claude Code / Codex / Cursor / Windsurf: check if the `unity` CLI is available (`unity --version`) and whether the project's `com.unity.pipeline` (`1.1.0`) skills are available; suggest `unity setup <client>` if applicable.

Layer B — Unity Live MCP Server (`unity-mcp`):
1. Check `Unity_Project/Packages/manifest.json` to confirm `com.unity.ai.assistant` is listed.
2. Check whether the Unity MCP relay binary exists on MY machine using dynamic home paths:
   - Windows: `%USERPROFILE%\.unity\relay\relay_win.exe`
   - macOS: `$HOME/.unity/relay/relay_mac`
   - Linux: `$HOME/.unity/relay/relay_linux`
3. If the relay binary does NOT exist yet:
   - Guide me to add `ECE5702-VirtualPlantCaretaker/Unity_Project` in **Unity Hub** using Editor **`6000.7.0f1`**, open the project, go to **Edit -> Project Settings -> AI -> Unity MCP**, and confirm **Unity Bridge** is **Running** (which automatically creates the relay binary). Wait for my confirmation, then re-verify the binary path.
4. Register `"unity-mcp"` pointing to my local `<relay_path>` with argument `--mcp` in the exact MCP config file for THIS AI agent (preserving all existing MCP entries, never overwriting other servers):
   - **Claude Code:** run `claude mcp add unity-mcp -- "<relay_path>" --mcp` (or add to `.mcp.json` / `$HOME/.claude.json`).
   - **Codex CLI:** add `[mcp_servers.unity-mcp]` with `command = "<relay_path>"` and `args = ["--mcp"]` in `$HOME/.codex/config.toml`.
   - **Antigravity:** locate existing `mcp_config.json` under `%USERPROFILE%\.gemini\config\mcp_config.json` or `%USERPROFILE%\.gemini\antigravity\mcp_config.json` (or `$HOME/.gemini/...` on macOS/Linux) and add `"unity-mcp": { "command": "<relay_path>", "args": ["--mcp"] }`.
   - **Cursor:** add `"unity-mcp"` to `.cursor/mcp.json` (or `$HOME/.cursor/mcp.json`).
   - **Windsurf:** add `"unity-mcp"` to `$HOME/.codeium/windsurf/mcp_config.json`.
5. Guide me to open Unity `Edit -> Project Settings -> AI -> Unity MCP` and click **Accept** under **Pending Connections** (reloading/restarting the agent session if required), then verify the live connection by reading the Unity Console.
6. **Fallback if Unity AI Assistant / MCP is unavailable on my Unity account:**
   - Configure and verify the **Direct Workspace + Unity Batchmode CLI workflow** so you can edit C# scripts directly inside `Unity_Project/Assets/Scripts/` and verify clean compilation with:
     `"<Unity_6000.7.0f1_Executable>" -batchmode -nographics -quit -projectPath "<repo>/Unity_Project" -logFile "<repo>/Unity_Project/Logs/verify_compile.log"`

======================================================================
STEP 5 — END-TO-END VERIFICATION & TEAM WORKFLOW GUARDRAILS
======================================================================
1. Verify `Unity_Project` compiles cleanly in Unity `6000.7.0f1` with **0 C# compiler errors and 0 warnings** (using either the live Unity MCP Console or a headless `-batchmode -quit` log scan for `error CS` and `warning CS`).
2. Guide me through a live smoke test inside Unity `6000.7.0f1`:
   - Open `Assets/Scenes/MainGarden.unity`.
   - Press **Play**.
   - Test care tools (`1` Water, `2` Fertilize, `3` Prune, `4` Grow Lamp), time scales (`1x`, `10x`, `60x`), and **Proposed vs. Baseline** toggle.
   - Click **Run Automated Benchmark (CSV + JSON)** in the right HUD panel and confirm all 6 scenarios pass and `Results/metrics.csv` + `Results/benchmark_summary.json` update cleanly.
3. Finally, print a concise summary of my verified setup AND remind me of these non-negotiable team guardrails:
   - Always work on my personal feature branch (`feat/mX-...`) and run `git pull origin main` (or merge `origin/main` into my branch) regularly before opening a Pull Request.
   - NEVER edit `Assets/Scenes/MainGarden.unity` concurrently — do all work inside my assigned `Unity_Project/Assets/Scripts/<Subsystem>/` folder and Prefabs; coordinate scene wiring through `GardenSceneBuilder.cs` and Pull Requests.
   - NEVER commit `Library/`, `Temp/`, `Obj/`, `Logs/`, `UserSettings/`, `.vs/`, `*.csproj`, `*.sln`, `*.slnx`, or `*.log` files (check `git status --short` before every commit).
   - Keep `docs/Member<X>_Report.md` continuously updated with my implemented files, equations/algorithms, public integration contracts for teammates, verification results, and honest limitations.
   - Read `docs/PROJECT_EXECUTION_PLAN.md` for my detailed daily milestones and integration interfaces.
````
