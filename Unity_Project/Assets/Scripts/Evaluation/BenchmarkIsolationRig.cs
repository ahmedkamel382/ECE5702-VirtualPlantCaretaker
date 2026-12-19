using System;
using UnityEngine;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Self-contained, inactive, hidden simulation rig for running deterministic benchmarks
    /// without mutating or touching the live player PlantSimulation, live audio, live
    /// lighting, live interaction controller, or visible scene geometry.
    /// Hardened in Phase 2B:
    /// - Never destroys live scene meshes or persistent project assets.
    /// - Uses lifecycle-appropriate Object.Destroy in Play Mode and DestroyImmediate in Edit Mode.
    /// - Ensures zero live simulation object references are retained on cloned components.
    /// Owned by Member 5 (Evaluation, Baselines, Benchmarks &amp; HUD).
    /// </summary>
    public sealed class BenchmarkIsolationRig : IDisposable
    {
        public const string RigObjectName = "__BenchmarkIsolationRig__";

        private GameObject rootObject;
        private PlantConfig clonedConfig;
        private Mesh sourceLiveMeshRef;
        private bool disposed;

        public PlantSimulation Simulation { get; private set; }
        public BaselinePlantModel BaselineModel { get; private set; }
        public ProceduralPlantMesh ProceduralMesh { get; private set; }
        public bool IsDisposed => disposed;

        private BenchmarkIsolationRig()
        {
        }

        /// <summary>
        /// Constructs an isolated inactive GameObject with independent PlantSimulation,
        /// BaselinePlantModel, cloned PlantConfig, and optional ProceduralPlantMesh.
        /// Never subscribes live audio/UI/lighting listeners and is invisible to active
        /// FindAnyObjectByType&lt;T&gt;() queries.
        /// </summary>
        public static BenchmarkIsolationRig Create(
            PlantConfig sourceConfig,
            BaselinePlantModel sourceBaseline,
            ProceduralPlantMesh sourceMesh,
            bool includeProceduralMesh)
        {
            BenchmarkIsolationRig rig = new BenchmarkIsolationRig();
            try
            {
                rig.rootObject = new GameObject(RigObjectName);
                // Keep inactive BEFORE adding MonoBehaviours so Awake/OnEnable/Update never fire
                // and runtime gameplay systems cannot discover it via active scene queries.
                rig.rootObject.SetActive(false);
                rig.rootObject.hideFlags = HideFlags.HideAndDontSave;

                if (sourceConfig != null)
                {
                    rig.clonedConfig = Object.Instantiate(sourceConfig);
                    rig.clonedConfig.name = $"{sourceConfig.name}_BenchmarkClone";
                }
                else
                {
                    rig.clonedConfig = PlantConfig.CreateRuntimeDefault();
                }
                rig.clonedConfig.hideFlags = HideFlags.HideAndDontSave;

                rig.Simulation = rig.rootObject.AddComponent<PlantSimulation>();
                rig.Simulation.SetPaused(true);
                rig.Simulation.SetConfig(rig.clonedConfig, resetState: true);

                rig.BaselineModel = rig.rootObject.AddComponent<BaselinePlantModel>();
                if (sourceBaseline != null)
                {
                    // Copy serialized baseline float constants via Unity JsonUtility (no object refs, zero reflection).
                    string baselineJson = JsonUtility.ToJson(sourceBaseline);
                    JsonUtility.FromJsonOverwrite(baselineJson, rig.BaselineModel);
                }
                rig.Simulation.RegisterBaselineModel(rig.BaselineModel);

                if (includeProceduralMesh)
                {
                    if (sourceMesh != null)
                    {
                        MeshFilter sourceMf = sourceMesh.GetComponent<MeshFilter>();
                        rig.sourceLiveMeshRef = sourceMf != null ? sourceMf.sharedMesh : null;
                    }

                    rig.rootObject.AddComponent<MeshFilter>();
                    MeshRenderer mr = rig.rootObject.AddComponent<MeshRenderer>();
                    mr.enabled = false;

                    rig.ProceduralMesh = rig.rootObject.AddComponent<ProceduralPlantMesh>();
                    if (sourceMesh != null)
                    {
                        // Copy geometry numeric/color fields via JsonUtility, then immediately
                        // rebind Simulation to our isolated clone so no live reference survives.
                        string meshJson = JsonUtility.ToJson(sourceMesh);
                        JsonUtility.FromJsonOverwrite(meshJson, rig.ProceduralMesh);
                    }
                    rig.ProceduralMesh.SetSimulation(rig.Simulation);
                }

                return rig;
            }
            catch
            {
                rig.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Safely destroys only temporary runtime objects owned by this rig.
        /// Explicitly verifies any runtime Mesh is neither the live scene mesh nor a persistent
        /// project asset before releasing it. Uses Object.Destroy in Play Mode and
        /// Object.DestroyImmediate in Edit Mode.
        /// </summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;

            if (rootObject != null)
            {
                MeshFilter mf = rootObject.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Mesh candidateMesh = mf.sharedMesh;
                    mf.sharedMesh = null;

                    if (IsOwnedTemporaryMesh(candidateMesh, sourceLiveMeshRef))
                    {
                        ReleaseTemporaryObject(candidateMesh);
                    }
                }
            }

            if (clonedConfig != null)
            {
                if (!IsPersistentProjectAsset(clonedConfig))
                {
                    ReleaseTemporaryObject(clonedConfig);
                }
                clonedConfig = null;
            }

            if (rootObject != null)
            {
                ReleaseTemporaryObject(rootObject);
                rootObject = null;
            }

            sourceLiveMeshRef = null;
            Simulation = null;
            BaselineModel = null;
            ProceduralMesh = null;
        }

        private static bool IsOwnedTemporaryMesh(Mesh mesh, Mesh liveSceneMesh)
        {
            if (mesh == null)
            {
                return false;
            }

            if (liveSceneMesh != null && ReferenceEquals(mesh, liveSceneMesh))
            {
                return false;
            }

            if (IsPersistentProjectAsset(mesh))
            {
                return false;
            }

            return true;
        }

        private static bool IsPersistentProjectAsset(Object obj)
        {
            if (obj == null)
            {
                return false;
            }

#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.Contains(obj);
#else
            return false;
#endif
        }

        private static void ReleaseTemporaryObject(Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(obj);
            }
            else
            {
                Object.DestroyImmediate(obj);
            }
        }
    }
}
