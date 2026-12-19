using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using VirtualPlantCaretaker.UI;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Machine-readable snapshot describing Member 5 runtime service discovery and
    /// cold-start initialization state on both original tracked MainGarden.unity and
    /// newly built GardenSceneBuilder scenes.
    /// </summary>
    [Serializable]
    public struct Member5BootstrapSnapshot
    {
        public string sceneName;
        public bool isPlaying;
        public bool runtimeProfilerPresent;
        public bool splitViewportPresent;
        public bool gardenHudPresent;
        public bool runtimeProfilerCreatedByBootstrap;
        public bool splitViewportCreatedByBootstrap;
        public int runtimeProfilerCount;
        public int splitViewportCount;
        public int gardenHudCount;
        public bool hudReferencesValid;
        public string runtimeHostName;
        public bool runtimeHostPresent;
    }

    /// <summary>
    /// Safe, idempotent Member 5 runtime bootstrapper.
    /// Automatically initializes missing RuntimeProfiler and SplitViewportController instances
    /// at Play-Mode startup on the original tracked MainGarden.unity without modifying persistent
    /// scene files, while reusing pre-wired components cleanly on newly generated garden scenes.
    /// Owned by Member 5 (Evaluation, Profiling, Split-Viewport &amp; UI).
    /// </summary>
    public static class Member5RuntimeBootstrap
    {
        public const string RuntimeHostObjectName = "__Member5RuntimeServices__";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnAfterSceneLoad()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// Idempotently guarantees RuntimeProfiler and SplitViewportController exist and are wired
        /// to the active garden scene and GardenHUD during Play Mode. Never mutates Edit-Mode scenes.
        /// </summary>
        public static Member5BootstrapSnapshot EnsureInitialized()
        {
            if (!Application.isPlaying)
            {
                return CaptureSnapshot(false, false);
            }

            PlantSimulation sim = UnityEngine.Object.FindAnyObjectByType<PlantSimulation>();
            GardenHUD hud = UnityEngine.Object.FindAnyObjectByType<GardenHUD>();
            if (sim == null && hud == null)
            {
                return CaptureSnapshot(false, false);
            }

            // Upgrade legacy capped cylinder pot ONLY on untouched legacy single-plant MainGarden.unity
            // (when the 3-plant GreenhouseEnvironmentRig scene has NOT already built open pots).
            if (UnityEngine.Object.FindObjectsByType<OpenPotRuntimeMeshBinder>().Length == 0)
            {
                OpenPotPresentation.UpgradeLegacyMainGardenPotAtRuntime();
            }

            ProceduralPlantMesh mesh = UnityEngine.Object.FindAnyObjectByType<ProceduralPlantMesh>();
            DayNightCycle dayNight = UnityEngine.Object.FindAnyObjectByType<DayNightCycle>();
            GardenInteractionController interaction = UnityEngine.Object.FindAnyObjectByType<GardenInteractionController>();
            GardenAudioManager audio = UnityEngine.Object.FindAnyObjectByType<GardenAudioManager>();
            BenchmarkRunner bench = UnityEngine.Object.FindAnyObjectByType<BenchmarkRunner>();
            Camera mainCam = Camera.main != null ? Camera.main : UnityEngine.Object.FindAnyObjectByType<Camera>();

            RuntimeProfiler profiler = UnityEngine.Object.FindAnyObjectByType<RuntimeProfiler>();
            SplitViewportController split = UnityEngine.Object.FindAnyObjectByType<SplitViewportController>();

            bool createdProfiler = false;
            bool createdSplit = false;

            if (profiler == null || split == null)
            {
                GameObject host = FindOrCreateRuntimeHost();
                if (profiler == null)
                {
                    profiler = host.GetComponent<RuntimeProfiler>();
                    if (profiler == null)
                    {
                        profiler = host.AddComponent<RuntimeProfiler>();
                        createdProfiler = true;
                    }
                }

                if (split == null)
                {
                    split = host.GetComponent<SplitViewportController>();
                    if (split == null)
                    {
                        split = host.AddComponent<SplitViewportController>();
                        createdSplit = true;
                    }
                }
            }

            if (profiler != null)
            {
                profiler.ConfigureLinks(sim, mesh, mainCam);
                profiler.RegisterLodAdapter(new Member2LodAdapter());
            }

            if (bench != null && interaction != null)
            {
                bench.RegisterInteractionAdapter(new Member3InteractionAdapter(interaction, mainCam));
            }

            if (split != null)
            {
                split.ConfigureLinks(sim, mesh, mainCam, dayNight);
                split.ConfigureInteractionLinks(interaction, audio);
            }

            if (hud != null)
            {
                hud.ConfigureExtendedLinks(profiler, split);
            }

            // In a multi-species greenhouse, boot CameraOrbitController cleanly into symmetrical
            // Overview mode framing all plants AND their open terracotta pots unobstructed between HUD panels.
            PlantSimulation[] allSims = UnityEngine.Object.FindObjectsByType<PlantSimulation>();
            if (allSims.Length >= 2 && interaction != null && interaction.OrbitController != null)
            {
                CameraOrbitController orbit = interaction.OrbitController;
                var overviewTargets = new System.Collections.Generic.List<Transform>(allSims.Length * 2);
                for (int i = 0; i < allSims.Length; i++)
                {
                    if (allSims[i] != null) overviewTargets.Add(allSims[i].transform);
                }
                OpenPotRuntimeMeshBinder[] potBinders = UnityEngine.Object.FindObjectsByType<OpenPotRuntimeMeshBinder>();
                for (int i = 0; i < potBinders.Length; i++)
                {
                    Transform pRoot = potBinders[i] != null && potBinders[i].transform.parent != null
                        ? potBinders[i].transform.parent
                        : null;
                    if (pRoot != null && !overviewTargets.Contains(pRoot))
                    {
                        overviewTargets.Add(pRoot);
                    }
                }

                Transform centerTarget = interaction.SelectedPlant != null ? interaction.SelectedPlant.transform : sim.transform;
                orbit.SetOverviewTargets(overviewTargets);
                orbit.Configure(mainCam, centerTarget, yawDegrees: 0f, pitchDegrees: 18f, initialDistance: 2.55f, minDistanceOverride: 1.6f, maxDistanceOverride: 8.0f);
                orbit.SetMode(CameraViewMode.Overview);
                orbit.SnapImmediate();
            }

            return CaptureSnapshot(createdProfiler, createdSplit);
        }

        public static Member5BootstrapSnapshot CaptureSnapshot(
            bool profilerCreatedByBootstrap = false,
            bool splitCreatedByBootstrap = false)
        {
            Scene active = SceneManager.GetActiveScene();
            RuntimeProfiler[] profilers = UnityEngine.Object.FindObjectsByType<RuntimeProfiler>();
            SplitViewportController[] splits = UnityEngine.Object.FindObjectsByType<SplitViewportController>();
            GardenHUD[] huds = UnityEngine.Object.FindObjectsByType<GardenHUD>();
            GameObject host = GameObject.Find(RuntimeHostObjectName);

            bool hudValid = huds.Length > 0 && huds[0].HasValidRuntimeServices;

            return new Member5BootstrapSnapshot
            {
                sceneName = active.IsValid() ? active.name : string.Empty,
                isPlaying = Application.isPlaying,
                runtimeProfilerPresent = profilers.Length > 0,
                splitViewportPresent = splits.Length > 0,
                gardenHudPresent = huds.Length > 0,
                runtimeProfilerCreatedByBootstrap = profilerCreatedByBootstrap,
                splitViewportCreatedByBootstrap = splitCreatedByBootstrap,
                runtimeProfilerCount = profilers.Length,
                splitViewportCount = splits.Length,
                gardenHudCount = huds.Length,
                hudReferencesValid = hudValid,
                runtimeHostName = host != null ? host.name : string.Empty,
                runtimeHostPresent = host != null
            };
        }

        private static GameObject FindOrCreateRuntimeHost()
        {
            GameObject existing = GameObject.Find(RuntimeHostObjectName);
            if (existing != null)
            {
                return existing;
            }

            // Regular Play-Mode GameObject (NO HideFlags.DontSave) so Unity automatically destroys it
            // cleanly when exiting Play Mode, preventing any ghost object leak into Edit Mode.
            GameObject host = new GameObject(RuntimeHostObjectName);
            return host;
        }
    }
}
