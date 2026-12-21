using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Evaluation;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using VirtualPlantCaretaker.UI;

namespace VirtualPlantCaretaker.Editor
{
    /// <summary>
    /// Batchmode CI/CD utility for verifying M3/M4/M5 runtime assets &amp; suites and building
    /// the Windows x64 standalone release executable (VirtualPlantCaretaker.exe).
    /// </summary>
    public static class ReleaseBuildTool
    {
        private const string MainScenePath = "Assets/Scenes/MainGarden.unity";

        /// <summary>
        /// Batchmode Tier-2 CI gate verifying:
        /// - M3: InteractionPrefabBuilder.ValidatePrefabs (6/6)
        /// - M4: 4/4 environment prefabs (0 missing scripts, 0 error shaders)
        /// - M5: MainGarden.unity integrity (0 missing scripts, 0 error shaders, 1 AudioListener),
        ///       MainMenuOverlay bypass/types, Legacy 6/6, and Scientific 30/30.
        /// </summary>
        public static void VerifyM3M4M5Batch()
        {
            List<string> failures = new List<string>();
            string tempExportDir = Path.Combine(Path.GetTempPath(), "vpc_ci_m5_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempExportDir);

            try
            {
                Debug.Log("[ReleaseCI] ===== STARTING UNIFIED M3 / M4 / M5 VERIFICATION =====");

                // 1. M3 Prefab Validation (6/6)
                bool m3Ok = InteractionPrefabBuilder.ValidatePrefabs(out string m3Report);
                Debug.Log($"[ReleaseCI] [M3] ValidatePrefabs={m3Ok}\n{m3Report}");
                if (!m3Ok)
                    failures.Add("M3 InteractionPrefabBuilder.ValidatePrefabs failed.");

                // 2. M4 Environment Prefabs (4/4)
                string[] m4Prefabs =
                {
                    "Assets/Prefabs/Environment/GreenhouseBench.prefab",
                    "Assets/Prefabs/Environment/TerracottaPot.prefab",
                    "Assets/Prefabs/Environment/GrowLampRig.prefab",
                    "Assets/Prefabs/Environment/GreenhouseEnvironmentRig.prefab"
                };

                for (int i = 0; i < m4Prefabs.Length; i++)
                {
                    string path = m4Prefabs[i];
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null)
                    {
                        failures.Add($"M4 prefab missing: {path}");
                        continue;
                    }
                    int missingScripts = 0;
                    int badShaders = 0;
                    foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
                    {
                        foreach (Component c in t.GetComponents<Component>())
                            if (c == null) missingScripts++;
                        if (t.TryGetComponent<Renderer>(out Renderer r))
                        {
                            foreach (Material mat in r.sharedMaterials)
                                if (mat == null || mat.shader == null || mat.shader.name == "Hidden/InternalErrorShader")
                                    badShaders++;
                        }
                    }
                    Debug.Log($"[ReleaseCI] [M4] {Path.GetFileName(path)}: missingScripts={missingScripts}, badShaders={badShaders}");
                    if (missingScripts > 0) failures.Add($"M4 prefab {path} has {missingScripts} missing scripts.");
                    if (badShaders > 0) failures.Add($"M4 prefab {path} has {badShaders} error/pink shaders.");
                }

                // 3. M5 MainGarden.unity Integrity + MainMenuOverlay check
                var scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
                if (!scene.IsValid())
                {
                    failures.Add($"Failed to open {MainScenePath}");
                }
                else
                {
                    int missingScripts = 0;
                    int badShaders = 0;
                    int listeners = 0;
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                        {
                            foreach (Component c in t.GetComponents<Component>())
                            {
                                if (c == null) missingScripts++;
                                if (c is AudioListener) listeners++;
                            }
                            if (t.TryGetComponent<Renderer>(out Renderer r))
                            {
                                foreach (Material mat in r.sharedMaterials)
                                    if (mat == null || mat.shader == null || mat.shader.name == "Hidden/InternalErrorShader")
                                        badShaders++;
                            }
                        }
                    }

                    bool bypassWorksInBatch = MainMenuOverlay.ShouldBypassOverlay();
                    Debug.Log($"[ReleaseCI] [M5-Scene] missingScripts={missingScripts}, badShaders={badShaders}, AudioListeners={listeners}, MenuBatchBypass={bypassWorksInBatch}");
                    if (missingScripts > 0) failures.Add($"MainGarden.unity has {missingScripts} missing scripts.");
                    if (badShaders > 0) failures.Add($"MainGarden.unity has {badShaders} error/pink shaders.");
                    if (listeners != 1) failures.Add($"MainGarden.unity AudioListener count={listeners} (expected 1).");
                    if (!bypassWorksInBatch && Application.isBatchMode)
                        failures.Add("MainMenuOverlay.ShouldBypassOverlay() must return true in batchmode.");

                    // Verify Legacy 6 + Scientific 30 non-destructively
                    BenchmarkRunner runner = UnityEngine.Object.FindAnyObjectByType<BenchmarkRunner>();
                    if (runner == null)
                    {
                        failures.Add("BenchmarkRunner not found in MainGarden.unity.");
                    }
                    else
                    {
                        var leg = runner.RunLegacyRegressionSuite(tempExportDir, exportResults: false);
                        Debug.Log($"[ReleaseCI] [M5-Legacy6] pass={leg.passedScenarios}/{leg.totalScenarios}, partial={leg.partialScenarios}, fail={leg.failedScenarios}");
                        if (leg.passedScenarios != 6 || leg.failedScenarios != 0 || leg.partialScenarios != 0)
                            failures.Add($"Legacy 6 failed: {leg.passedScenarios}/{leg.totalScenarios}");

                        var sci = runner.RunScientific10Suite(tempExportDir, exportResults: false);
                        Debug.Log($"[ReleaseCI] [M5-Scientific30] pass={sci.passedScenarios}/{sci.totalScenarios}, partial={sci.partialScenarios}, fail={sci.failedScenarios}, validControls={sci.allControlledComparisonsValid}");
                        if (sci.passedScenarios != sci.totalScenarios || sci.totalScenarios < 30 || sci.failedScenarios != 0 || sci.partialScenarios != 0)
                            failures.Add($"Scientific 30 failed: {sci.passedScenarios}/{sci.totalScenarios}");
                    }
                }

                if (failures.Count > 0)
                {
                    foreach (string f in failures) Debug.LogError("[ReleaseCI] FAIL: " + f);
                    EditorApplication.Exit(1);
                    return;
                }

                Debug.Log("[ReleaseCI] ===== UNIFIED M3 / M4 / M5 VERIFICATION PASSED (0 FAILURES) =====");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (Directory.Exists(tempExportDir))
                {
                    try { Directory.Delete(tempExportDir, true); } catch { }
                }
            }
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Build Windows x64 Release (.exe)")]
        public static void BuildWindows64FromMenu()
        {
            BuildWindows64Internal(exitOnComplete: false);
        }

        /// <summary>
        /// Batchmode entry point invoked by Tools/build_release.ps1.
        /// Accepts optional CLI args: -buildVersion v1.0 -buildOutput &lt;dir&gt;
        /// </summary>
        public static void BuildWindows64Batch()
        {
            BuildWindows64Internal(exitOnComplete: true);
        }

        private static void BuildWindows64Internal(bool exitOnComplete)
        {
            string version = ParseCliArg("-buildVersion") ?? "v1.0";
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outputDir = ParseCliArg("-buildOutput")
                ?? Path.Combine(repoRoot, "Builds", $"VirtualPlantCaretaker_{version}_Win64");

            Directory.CreateDirectory(outputDir);
            string exePath = Path.Combine(outputDir, "VirtualPlantCaretaker.exe");

            NamedBuildTarget standaloneTarget = NamedBuildTarget.Standalone;
            ScriptingImplementation originalBackend = PlayerSettings.GetScriptingBackend(standaloneTarget);
            ScriptingImplementation chosenBackend = originalBackend;

            try
            {
                // Prefer IL2CPP when Windows IL2CPP playback variation is actually installed; fall back honestly to Mono otherwise
                string il2cppWinVariation = Path.Combine(
                    EditorApplication.applicationContentsPath,
                    "PlaybackEngines", "WindowsStandaloneSupport", "Variations", "win64_player_nondevelopment_il2cpp");
                if (Directory.Exists(il2cppWinVariation))
                {
                    PlayerSettings.SetScriptingBackend(standaloneTarget, ScriptingImplementation.IL2CPP);
                    chosenBackend = ScriptingImplementation.IL2CPP;
                    Debug.Log("[ReleaseBuildTool] Using ScriptingImplementation.IL2CPP for StandaloneWindows64.");
                }
                else
                {
                    PlayerSettings.SetScriptingBackend(standaloneTarget, ScriptingImplementation.Mono2x);
                    chosenBackend = ScriptingImplementation.Mono2x;
                    Debug.LogWarning("[ReleaseBuildTool] Windows IL2CPP playback engine not installed; building StandaloneWindows64 with Mono scripting backend.");
                }

                // Enforce crisp Full HD (1920x1080) Borderless Fullscreen + resizable 16:9 window defaults
                PlayerSettings.defaultScreenWidth = 1920;
                PlayerSettings.defaultScreenHeight = 1080;
                PlayerSettings.defaultIsNativeResolution = true;
                PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
                PlayerSettings.resizableWindow = true;
                PlayerSettings.allowFullscreenSwitch = true;

                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = new[] { MainScenePath },
                    locationPathName = exePath,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                };

                Debug.Log($"[ReleaseBuildTool] Building {version} ({chosenBackend}) -> {exePath}");
                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report.summary;

                // Restore ProjectSettings scripting backend cleanly so build never dirties ProjectSettings/ProjectSettings.asset
                PlayerSettings.SetScriptingBackend(standaloneTarget, originalBackend);

                if (summary.result == BuildResult.Succeeded && File.Exists(exePath))
                {
                    Debug.Log($"[ReleaseBuildTool] BUILD SUCCEEDED ({chosenBackend}): {exePath} | totalSize={summary.totalSize / (1024f * 1024f):F2} MB | time={summary.totalTime.TotalSeconds:F1}s | warnings={summary.totalWarnings} | errors={summary.totalErrors}");
                    if (exitOnComplete) EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[ReleaseBuildTool] BUILD FAILED: result={summary.result}, errors={summary.totalErrors}");
                    if (exitOnComplete) EditorApplication.Exit(1);
                }
            }
            catch (Exception ex)
            {
                PlayerSettings.SetScriptingBackend(standaloneTarget, originalBackend);
                Debug.LogException(ex);
                if (exitOnComplete) EditorApplication.Exit(1);
            }
        }

        private static string ParseCliArg(string flag)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
