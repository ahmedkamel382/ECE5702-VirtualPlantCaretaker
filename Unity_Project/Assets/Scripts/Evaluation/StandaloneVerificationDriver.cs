using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Scripting.LifecycleManagement;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using VirtualPlantCaretaker.UI;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Opt-in standalone DX11 verification harness invoked ONLY when CLI argument
    /// <c>-m5AutoVerify &lt;outputDir&gt;</c> is supplied to the built Windows x64 IL2CPP executable.
    /// Completely inert during normal user gameplay.
    /// Owned by Member 5 (Evaluation, Profiling, Split-Viewport &amp; UI).
    /// </summary>
    [AutoStaticsCleanup]
    public partial class StandaloneVerificationDriver : MonoBehaviour
    {
        private const string FlagName = "-m5AutoVerify";
        private const string StartupShotFlag = "-m5StartupShot";
        private const string DemoRecordFlag = "-m5DemoRecord";
        private static bool initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoAttachIfRequested()
        {
            if (initialized) return;
            string outDir = ParseCliArg(FlagName);
            string startupShotPath = ParseCliArg(StartupShotFlag);
            string demoOutPath = ParseCliArg(DemoRecordFlag);
            if (string.IsNullOrWhiteSpace(outDir) && string.IsNullOrWhiteSpace(startupShotPath) && string.IsNullOrWhiteSpace(demoOutPath)) return;

            initialized = true;
            GameObject go = new GameObject("__M5_StandaloneVerificationDriver__");
            go.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(go);
            StandaloneVerificationDriver drv = go.AddComponent<StandaloneVerificationDriver>();
            drv.outputRoot = outDir;
            drv.startupShotPngPath = startupShotPath;
            drv.demoOutputMp4Path = demoOutPath;
        }

        private string outputRoot;
        private string startupShotPngPath;
        private string demoOutputMp4Path;

        private static string ParseCliArg(string flag)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static bool HasCliSwitch(string flag)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        [Serializable]
        private class PlantCheckEntry
        {
            public string plantName;
            public string speciesName;
            public string archetype;
            public string profileName;
            public int vertices;
            public int triangles;
            public int lodLevel;
            public float rebuildMs;
            public string stemMethod;
            public float stemDeltaMeters;
            public bool potPlacementPassed;
            public bool hasErrorShader;
            public string[] shaderNames;
        }

        [Serializable]
        private class SaveLoadCheckReport
        {
            public bool roundTripPassed;
            public bool duplicateNameCheckPassed;
            public int savedPlantCount;
            public float savedHour;
            public float loadedHour;
            public float maxStateDiffAfterReload;
            public string notes;
        }

        [Serializable]
        private class SplitAuditReport
        {
            public int cyclesExecuted;
            public int cyclesPassed;
            public bool mpbCoexistencePassed;
            public bool syncCareNoDoubleApplyPassed;
            public int careEventsRecorded;
            public string notes;
        }

        [Serializable]
        private class StandaloneSummaryReport
        {
            public string generatedUtc;
            public string unityVersion;
            public string graphicsDeviceName;
            public string graphicsDeviceType;
            public string scriptingBackend;
            public bool isBatchMode;
            public int screenWidth;
            public int screenHeight;
            public bool coldStartPassed;
            public bool cameraFramingPassed;
            public bool stemMatrixPassed;
            public int stemMatrixTotalCases;
            public int stemMatrixPassedCases;
            public bool negativeFloatingRejected;
            public bool negativeBuriedRejected;
            public bool rt60x3SpeciesPassed;
            public int rt60xSpeciesCompleted;
            public int zeroErrorShaderCount;
            public int errorShaderCount;
            public bool environmentBridgePassed;
            public bool m3InteractionSuitePassed;
            public float m3InteractionAccuracyPercent;
            public float m3InteractionMeanLatencyMs;
            public float m3InteractionP95LatencyMs;
            public bool hudAuditPassed;
            public bool scaling18RunPassed;
            public int scalingRunsCompleted;
            public List<PlantCheckEntry> plants = new List<PlantCheckEntry>();
            public SaveLoadCheckReport saveLoad = new SaveLoadCheckReport();
            public SplitAuditReport splitView = new SplitAuditReport();
            public List<string> screenshots = new List<string>();
            public List<string> errors = new List<string>();
        }

        private IEnumerator Start()
        {
            if (!string.IsNullOrWhiteSpace(demoOutputMp4Path))
            {
                yield return RunDemoVideoRecording();
                yield break;
            }
            if (!string.IsNullOrWhiteSpace(startupShotPngPath) && string.IsNullOrWhiteSpace(outputRoot))
            {
                yield return RunStartupShotProbe();
                yield break;
            }

            Directory.CreateDirectory(outputRoot);
            string shotDir = Path.Combine(outputRoot, "screenshots");
            Directory.CreateDirectory(shotDir);

            StandaloneSummaryReport summary = new StandaloneSummaryReport
            {
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                graphicsDeviceName = SystemInfo.graphicsDeviceName,
                graphicsDeviceType = SystemInfo.graphicsDeviceType.ToString(),
#if ENABLE_IL2CPP
                scriptingBackend = "IL2CPP",
#else
                scriptingBackend = "Mono",
#endif
                isBatchMode = Application.isBatchMode,
                screenWidth = Screen.width,
                screenHeight = Screen.height
            };

            Debug.Log($"[M5StandaloneVerify] Starting real standalone verification into: {outputRoot}");
            yield return new WaitForSecondsRealtime(1.5f);

            Camera cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
            GardenHUD hud = FindAnyObjectByType<GardenHUD>();
            RuntimeProfiler profiler = FindAnyObjectByType<RuntimeProfiler>();
            SplitViewportController split = FindAnyObjectByType<SplitViewportController>();
            BenchmarkRunner runner = FindAnyObjectByType<BenchmarkRunner>();
            DayNightCycle dayNight = FindAnyObjectByType<DayNightCycle>();
            GardenInteractionController interaction = FindAnyObjectByType<GardenInteractionController>();
            M5EnvironmentVisualBridge envBridge = FindAnyObjectByType<M5EnvironmentVisualBridge>();
            CameraOrbitController orbit = FindAnyObjectByType<CameraOrbitController>();

            // Ensure adapters are attached
            if (profiler != null) profiler.RegisterLodAdapter(new Member2LodAdapter());
            Member3InteractionAdapter m3Adapter = new Member3InteractionAdapter(interaction, cam);
            if (runner != null) runner.RegisterInteractionAdapter(m3Adapter);

            // -----------------------------------------------------------------
            // 1. Cold-start, 3-species silhouettes, shaders, and stem placement
            // -----------------------------------------------------------------
            PlantSimulation[] sims = FindObjectsByType<PlantSimulation>();
            Array.Sort(sims, (a, b) => a.transform.position.x.CompareTo(b.transform.position.x));

            int errorShaderTotal = 0;
            int validShaderTotal = 0;
            Renderer[] allRenderers = FindObjectsByType<Renderer>();
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null || mats[m].shader == null ||
                        mats[m].shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        errorShaderTotal++;
                        summary.errors.Add($"Invalid/error shader on {r.name}[{m}]");
                    }
                    else
                    {
                        validShaderTotal++;
                    }
                }
            }
            summary.zeroErrorShaderCount = validShaderTotal;
            summary.errorShaderCount = errorShaderTotal;

            bool allPlantsOk = sims.Length == 3;
            GameObject benchGo = GameObject.Find("BenchTop");
            float benchTopY = benchGo != null && benchGo.GetComponent<Renderer>() != null
                ? benchGo.GetComponent<Renderer>().bounds.max.y
                : 0.825f;

            for (int i = 0; i < sims.Length; i++)
            {
                PlantSimulation sim = sims[i];
                ProceduralPlantMesh mesh = sim.GetComponent<ProceduralPlantMesh>();
                MeshRenderer mr = sim.GetComponent<MeshRenderer>();
                List<string> shNames = new List<string>();
                bool hasErr = false;
                if (mr != null)
                {
                    foreach (Material mat in mr.sharedMaterials)
                    {
                        string sn = mat != null && mat.shader != null ? mat.shader.name : "NULL";
                        shNames.Add(sn);
                        if (sn == "NULL" || sn.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0) hasErr = true;
                    }
                }

                // Locate nearest open pot (OpenPotRuntimeMeshBinder lives on child PotBody/PlantSoil)
                OpenPotRuntimeMeshBinder[] pots = FindObjectsByType<OpenPotRuntimeMeshBinder>();
                GameObject bestPot = null;
                GameObject bestSoil = null;
                float bestDist = float.MaxValue;
                for (int p = 0; p < pots.Length; p++)
                {
                    Transform potRoot = pots[p].transform.parent != null ? pots[p].transform.parent : pots[p].transform;
                    Transform pb = potRoot.Find("PotBody");
                    Transform ps = potRoot.Find("PlantSoil");
                    if (pb == null || ps == null) continue;
                    float d = Vector2.Distance(
                        new Vector2(potRoot.position.x, potRoot.position.z),
                        new Vector2(sim.transform.position.x, sim.transform.position.z));
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestPot = pb.gameObject;
                        bestSoil = ps.gameObject;
                    }
                }

                PotPlacementRecord rec = OpenPotPresentation.EvaluatePlacement(
                    $"ColdStart_{sim.name}",
                    "Greenhouse3Species",
                    sim.gameObject,
                    bestPot,
                    bestSoil,
                    benchTopY,
                    0.33f,
                    cam,
                    "M5OpenPot_M4PBR");

                PlantCheckEntry entry = new PlantCheckEntry
                {
                    plantName = sim.name,
                    speciesName = sim.Config != null ? sim.Config.speciesName : "Unknown",
                    archetype = mesh != null ? mesh.SpeciesArchetype.ToString() : "None",
                    profileName = mesh != null && mesh.SpeciesProfile != null ? mesh.SpeciesProfile.name : "None",
                    vertices = mesh != null ? mesh.ActiveVertexCount : 0,
                    triangles = mesh != null ? mesh.ActiveTriangleCount : 0,
                    lodLevel = mesh != null ? mesh.CurrentLodLevel : -1,
                    rebuildMs = mesh != null ? mesh.LastMeshRebuildMs : 0f,
                    stemMethod = rec.stemMeasurementMethod,
                    stemDeltaMeters = rec.stemToSoilDeviationM,
                    potPlacementPassed = rec.checksPassed,
                    hasErrorShader = hasErr,
                    shaderNames = shNames.ToArray()
                };
                summary.plants.Add(entry);
                if (!rec.checksPassed || hasErr || entry.vertices <= 0) allPlantsOk = false;
            }
            summary.coldStartPassed = allPlantsOk && errorShaderTotal == 0 && hud != null && profiler != null && split != null;

            yield return CaptureShot(shotDir, "01_greenhouse_overview.png", summary.screenshots);

            // -----------------------------------------------------------------
            // 1b. Overview Camera Framing Audit (all 3 pots visible, uncropped, unobstructed by HUD)
            // -----------------------------------------------------------------
            if (cam != null && hud != null)
            {
                Dictionary<string, Rect> hudRects = hud.GetVisiblePanelScreenRects();
                float leftEdge = hudRects.TryGetValue("LeftPanel", out Rect lr) ? lr.xMax : 0f;
                float rightEdge = hudRects.TryGetValue("RightPanel", out Rect rr) ? rr.xMin : Screen.width;
                float bottomEdge = hudRects.TryGetValue("BottomStatus", out Rect br) ? br.yMax : 0f;
                float topEdge = hudRects.TryGetValue("Header", out Rect hr) ? hr.yMin : Screen.height;

                StringBuilder fSb = new StringBuilder();
                fSb.AppendLine("{");
                fSb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "  \"viewport\": \"{0}x{1}\", \"cameraMode\": \"{2}\", \"safeZone\": {{ \"xMin\": {3:F1}, \"xMax\": {4:F1}, \"yMin\": {5:F1}, \"yMax\": {6:F1} }},",
                    Screen.width, Screen.height, orbit != null ? orbit.CurrentMode.ToString() : "None",
                    leftEdge, rightEdge, bottomEdge, topEdge));
                fSb.AppendLine("  \"pots\": [");

                bool allPotsFramed = true;
                string[] potNames = { "TerracottaPot_Herb", "TerracottaPot_Succulent", "TerracottaPot_Orchid" };
                for (int pi = 0; pi < potNames.Length; pi++)
                {
                    GameObject po = GameObject.Find(potNames[pi]);
                    Renderer pRend = po != null && po.transform.Find("PotBody") != null
                        ? po.transform.Find("PotBody").GetComponent<Renderer>()
                        : null;
                    bool ok = false;
                    float minX = 0f, maxX = 0f, minY = 0f, maxY = 0f;
                    if (pRend != null)
                    {
                        Bounds b = pRend.bounds;
                        minX = float.PositiveInfinity; maxX = float.NegativeInfinity;
                        minY = float.PositiveInfinity; maxY = float.NegativeInfinity;
                        bool inFront = true;
                        for (int dx = -1; dx <= 1; dx += 2)
                        for (int dy = -1; dy <= 1; dy += 2)
                        for (int dz = -1; dz <= 1; dz += 2)
                        {
                            Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3(dx, dy, dz));
                            Vector3 sp = cam.WorldToScreenPoint(corner);
                            if (sp.z <= 0f) inFront = false;
                            minX = Mathf.Min(minX, sp.x); maxX = Mathf.Max(maxX, sp.x);
                            minY = Mathf.Min(minY, sp.y); maxY = Mathf.Max(maxY, sp.y);
                        }
                        ok = inFront && minY >= bottomEdge - 4f && maxY <= topEdge + 4f && minX >= leftEdge - 8f && maxX <= rightEdge + 8f;
                    }
                    if (!ok) allPotsFramed = false;
                    fSb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "    {{ \"pot\": \"{0}\", \"xMin\": {1:F1}, \"xMax\": {2:F1}, \"yMin\": {3:F1}, \"yMax\": {4:F1}, \"framedUnobstructed\": {5} }}{6}",
                        potNames[pi], minX, maxX, minY, maxY, ok ? "true" : "false", pi < potNames.Length - 1 ? "," : ""));
                }
                // Audit GrowLampStand horizontal clearance from HUD sidebars too
                GameObject lampStandGo = GameObject.Find("GrowLampStand");
                bool lampClearOfSidebars = true;
                float lampMinX = 0f, lampMaxX = 0f, lampMinY = 0f, lampMaxY = 0f;
                if (lampStandGo != null && lampStandGo.GetComponent<Renderer>() != null)
                {
                    Bounds lb = lampStandGo.GetComponent<Renderer>().bounds;
                    lampMinX = float.PositiveInfinity; lampMaxX = float.NegativeInfinity;
                    lampMinY = float.PositiveInfinity; lampMaxY = float.NegativeInfinity;
                    for (int dx = -1; dx <= 1; dx += 2)
                    for (int dy = -1; dy <= 1; dy += 2)
                    for (int dz = -1; dz <= 1; dz += 2)
                    {
                        Vector3 corner = lb.center + Vector3.Scale(lb.extents, new Vector3(dx, dy, dz));
                        Vector3 sp = cam.WorldToScreenPoint(corner);
                        lampMinX = Mathf.Min(lampMinX, sp.x); lampMaxX = Mathf.Max(lampMaxX, sp.x);
                        lampMinY = Mathf.Min(lampMinY, sp.y); lampMaxY = Mathf.Max(lampMaxY, sp.y);
                    }
                    lampClearOfSidebars = lampMinX >= leftEdge - 8f && lampMaxX <= rightEdge + 8f;
                }
                fSb.AppendLine("  ],");
                fSb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "  \"growLampStand\": {{ \"xMin\": {0:F1}, \"xMax\": {1:F1}, \"yMin\": {2:F1}, \"yMax\": {3:F1}, \"clearOfSidebars\": {4} }},",
                    lampMinX, lampMaxX, lampMinY, lampMaxY, lampClearOfSidebars ? "true" : "false"));
                fSb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "  \"cameraDistance\": {0:F3}, \"cameraPitch\": {1:F2}, \"allPotsFramed\": {2}",
                    orbit != null ? orbit.OrbitDistance : 0f, orbit != null ? orbit.OrbitPitchDegrees : 0f,
                    (allPotsFramed && lampClearOfSidebars) ? "true" : "false"));
                fSb.AppendLine("}");
                File.WriteAllText(Path.Combine(outputRoot, "camera_framing_audit.json"), fSb.ToString(), new UTF8Encoding(false));
                summary.cameraFramingPassed = allPotsFramed && lampClearOfSidebars;
            }

            // -----------------------------------------------------------------
            // 1c. Comprehensive Multi-Stage x Multi-LOD Stem-Base Contact Matrix + Negative Rejection Tests
            // -----------------------------------------------------------------
            if (sims.Length == 3)
            {
                StringBuilder smCsv = new StringBuilder();
                smCsv.AppendLine("species,stage,lod_level,soil_y,origin_y,stem_base_y,whole_min_y,stem_dev_m,method,passed,failed_checks");
                int smTotal = 0, smPass = 0;

                (string name, float m, float l, float n, float h, float g)[] stages =
                {
                    ("Seedling",   0.55f, 0.70f, 0.60f, 0.88f, 0.08f),
                    ("Vegetative", 0.55f, 0.70f, 0.60f, 0.90f, 0.38f),
                    ("Blooming",   0.58f, 0.75f, 0.65f, 0.96f, 0.92f),
                    ("Wilting",    0.12f, 0.70f, 0.55f, 0.34f, 0.68f)
                };

                for (int si = 0; si < sims.Length; si++)
                {
                    PlantSimulation ps = sims[si];
                    ProceduralPlantMesh pm = ps.GetComponent<ProceduralPlantMesh>();
                    string potNm = ps.name.Contains("Herb") ? "TerracottaPot_Herb"
                        : (ps.name.Contains("Succulent") ? "TerracottaPot_Succulent" : "TerracottaPot_Orchid");
                    GameObject po = GameObject.Find(potNm);
                    GameObject pb = po != null && po.transform.Find("PotBody") != null ? po.transform.Find("PotBody").gameObject : null;
                    GameObject psoil = po != null && po.transform.Find("PlantSoil") != null ? po.transform.Find("PlantSoil").gameObject : null;

                    for (int st = 0; st < stages.Length; st++)
                    {
                        var stg = stages[st];
                        ps.ConfigureScenarioState(stg.m, stg.l, stg.n, stg.h, stg.g);
                        for (int lod = 0; lod <= 2; lod++)
                        {
                            if (pm != null)
                            {
                                pm.SetLodOverride(lod);
                                pm.RebuildMeshNow();
                            }
                            PotPlacementRecord rec = OpenPotPresentation.EvaluatePlacement(
                                $"Stem_{ps.name}_{stg.name}_LOD{lod}", "StemMatrix",
                                ps.gameObject, pb, psoil, benchTopY, 0.33f, cam, "M5OpenPot_M4PBR", stg.name);
                            smTotal++;
                            if (rec.checksPassed) smPass++;
                            smCsv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                                "{0},{1},LOD{2},{3:F4},{4:F4},{5:F4},{6:F4},{7:F5},{8},{9},\"{10}\"",
                                ps.name, stg.name, lod, rec.soilSurfaceY, rec.plantOriginY, rec.stemBaseY,
                                rec.wholeRendererMinY, rec.stemToSoilDeviationM, rec.stemMeasurementMethod,
                                rec.checksPassed ? "true" : "false", rec.failedChecks ?? ""));
                        }
                    }
                    if (pm != null) pm.SetLodOverride(-1);
                }

                // Capture clean Blooming Overview & Close-Up Orchid screenshots!
                sims[0].ConfigureScenarioState(0.58f, 0.72f, 0.65f, 0.96f, 0.92f);
                sims[1].ConfigureScenarioState(0.35f, 0.82f, 0.62f, 0.95f, 0.92f);
                sims[2].ConfigureScenarioState(0.62f, 0.60f, 0.64f, 0.94f, 0.92f);
                for (int si = 0; si < sims.Length; si++) sims[si].GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
                yield return new WaitForSecondsRealtime(0.25f);
                yield return CaptureShot(shotDir, "01b_greenhouse_overview_blooming.png", summary.screenshots);

                if (interaction != null && orbit != null)
                {
                    interaction.SelectPlant(sims[2], focusCamera: true);
                    orbit.SetMode(CameraViewMode.CloseUp);
                    orbit.SnapImmediate();
                    yield return new WaitForSecondsRealtime(0.25f);
                    yield return CaptureShot(shotDir, "01c_greenhouse_closeup_orchid.png", summary.screenshots);
                    orbit.SetMode(CameraViewMode.Overview);
                    orbit.SnapImmediate();
                    interaction.SelectPlant(sims[1], focusCamera: false);
                }

                // Negative rejection tests: deliberately float (+3.0 cm) and bury (-3.0 cm) a copy of Orchid
                PlantSimulation orchidSim = sims[2];
                Vector3 origPos = orchidSim.transform.position;
                GameObject oPot = GameObject.Find("TerracottaPot_Orchid");
                GameObject oPb = oPot != null && oPot.transform.Find("PotBody") != null ? oPot.transform.Find("PotBody").gameObject : null;
                GameObject oSoil = oPot != null && oPot.transform.Find("PlantSoil") != null ? oPot.transform.Find("PlantSoil").gameObject : null;

                orchidSim.transform.position = origPos + new Vector3(0f, 0.030f, 0f);
                PotPlacementRecord floatRec = OpenPotPresentation.EvaluatePlacement("Neg_Float3cm", "NegativeTest", orchidSim.gameObject, oPb, oSoil, benchTopY, 0.33f, cam, "M5OpenPot_M4PBR");
                summary.negativeFloatingRejected = !floatRec.checksPassed;

                orchidSim.transform.position = origPos + new Vector3(0f, -0.030f, 0f);
                PotPlacementRecord buryRec = OpenPotPresentation.EvaluatePlacement("Neg_Bury3cm", "NegativeTest", orchidSim.gameObject, oPb, oSoil, benchTopY, 0.33f, cam, "M5OpenPot_M4PBR");
                summary.negativeBuriedRejected = !buryRec.checksPassed;

                orchidSim.transform.position = origPos;
                smCsv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "Negative_Float_Orchid,Blooming,LOD0,{0:F4},{1:F4},{2:F4},{3:F4},{4:F5},{5},{6},\"{7}\"",
                    floatRec.soilSurfaceY, floatRec.plantOriginY, floatRec.stemBaseY, floatRec.wholeRendererMinY,
                    floatRec.stemToSoilDeviationM, floatRec.stemMeasurementMethod, floatRec.checksPassed ? "true" : "false", floatRec.failedChecks ?? ""));
                smCsv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "Negative_Bury_Orchid,Blooming,LOD0,{0:F4},{1:F4},{2:F4},{3:F4},{4:F5},{5},{6},\"{7}\"",
                    buryRec.soilSurfaceY, buryRec.plantOriginY, buryRec.stemBaseY, buryRec.wholeRendererMinY,
                    buryRec.stemToSoilDeviationM, buryRec.stemMeasurementMethod, buryRec.checksPassed ? "true" : "false", buryRec.failedChecks ?? ""));

                File.WriteAllText(Path.Combine(outputRoot, "stem_placement_matrix.csv"), smCsv.ToString(), new UTF8Encoding(false));
                summary.stemMatrixTotalCases = smTotal;
                summary.stemMatrixPassedCases = smPass;
                summary.stemMatrixPassed = (smPass == smTotal) && summary.negativeFloatingRejected && summary.negativeBuriedRejected;
            }

            // -----------------------------------------------------------------
            // 2. Environment Bridge check (M4 Weather/Lamp/Wind -> M1 & M2)
            // -----------------------------------------------------------------
            bool bridgeOk = false;
            if (dayNight != null && sims.Length > 0)
            {
                dayNight.SetWeatherMode(WeatherMode.Overcast, true);
                dayNight.SetGrowLamp(true);
                yield return new WaitForSecondsRealtime(0.4f);
                if (envBridge != null) envBridge.PushEnvironmentNow();
                yield return null;

                bool lampSeen = sims[0].TargetExternalLight > 0.2f;
                bool overcastWind = dayNight.WindStrength > 0.1f;
                bridgeOk = lampSeen && overcastWind;
                yield return CaptureShot(shotDir, "02_greenhouse_overcast_lamp.png", summary.screenshots);

                dayNight.SetWeatherMode(WeatherMode.Sunny, true);
                dayNight.SetGrowLamp(false);
                yield return new WaitForSecondsRealtime(0.25f);
            }
            summary.environmentBridgePassed = bridgeOk;

            // -----------------------------------------------------------------
            // 3. M1 Save/Load round-trip + duplicate-name check (disposable path)
            // -----------------------------------------------------------------
            string tmpSave = Path.Combine(outputRoot, "disposable_garden_save.json");
            if (sims.Length == 3)
            {
                float savedHr = 14.25f;
                if (dayNight != null) dayNight.ResetClock(savedHr);
                sims[0].ConfigureScenarioState(0.51f, 0.62f, 0.44f, 0.81f, 0.37f);
                sims[1].ConfigureScenarioState(0.32f, 0.78f, 0.55f, 0.90f, 0.61f);
                sims[2].ConfigureScenarioState(0.66f, 0.48f, 0.59f, 0.74f, 0.49f);
                sims[0].SetIntegrationMethod(IntegrationMethod.RK4);

                bool savedOk = PlantSaveSystem.Save(sims, savedHr, tmpSave);

                // Mutate away from saved state
                sims[0].ConfigureScenarioState(0.11f, 0.12f, 0.13f, 0.25f, 0.05f);
                sims[1].ConfigureScenarioState(0.88f, 0.15f, 0.19f, 0.40f, 0.12f);
                sims[2].ConfigureScenarioState(0.22f, 0.89f, 0.21f, 0.33f, 0.09f);
                if (dayNight != null) dayNight.ResetClock(6.0f);

                bool loadedOk = PlantSaveSystem.TryLoad(sims, out float loadedHr, tmpSave);
                float maxDiff = 0f;
                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(sims[0].Moisture - 0.51f));
                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(sims[0].Growth - 0.37f));
                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(sims[1].Moisture - 0.32f));
                maxDiff = Mathf.Max(maxDiff, Mathf.Abs(sims[2].Health - 0.74f));
                bool rk4Restored = sims[0].Integrator == IntegrationMethod.RK4;

                // Restore clean thriving state
                sims[0].SetIntegrationMethod(IntegrationMethod.Euler);
                sims[0].ConfigureScenarioState(0.58f, 0.72f, 0.65f, 0.96f, 0.82f);
                sims[1].ConfigureScenarioState(0.35f, 0.82f, 0.62f, 0.95f, 0.74f);
                sims[2].ConfigureScenarioState(0.62f, 0.56f, 0.64f, 0.94f, 0.78f);
                foreach (PlantSimulation s in sims)
                {
                    ProceduralPlantMesh pm = s.GetComponent<ProceduralPlantMesh>();
                    if (pm != null) pm.RebuildMeshNow();
                }
                if (dayNight != null) dayNight.ResetClock(9.5f);

                // Duplicate-name save/load edge test on two temporary GameObjects
                string dupSave = Path.Combine(outputRoot, "disposable_dupname_save.json");
                GameObject dupA = new GameObject("DupTestPlant");
                GameObject dupB = new GameObject("DupTestPlant");
                PlantSimulation dSimA = dupA.AddComponent<PlantSimulation>();
                PlantSimulation dSimB = dupB.AddComponent<PlantSimulation>();
                PlantConfig dCfg = PlantConfig.CreateRuntimeDefault();
                dSimA.SetConfig(dCfg, true);
                dSimB.SetConfig(dCfg, true);
                dSimA.ConfigureScenarioState(0.41f, 0.60f, 0.55f, 0.88f, 0.30f);
                dSimB.ConfigureScenarioState(0.73f, 0.60f, 0.55f, 0.92f, 0.75f);
                PlantSimulation[] dupArr = { dSimA, dSimB };
                bool dupSaved = PlantSaveSystem.Save(dupArr, 11.0f, dupSave);
                dSimA.ConfigureScenarioState(0.15f, 0.20f, 0.20f, 0.50f, 0.10f);
                dSimB.ConfigureScenarioState(0.15f, 0.20f, 0.20f, 0.50f, 0.10f);
                bool dupLoaded = PlantSaveSystem.TryLoad(dupArr, out _, dupSave);
                bool dupDistinct = Mathf.Abs(dSimA.Moisture - 0.41f) < 0.01f && Mathf.Abs(dSimB.Moisture - 0.73f) < 0.01f;
                Destroy(dupA);
                Destroy(dupB);
                Destroy(dCfg);

                summary.saveLoad = new SaveLoadCheckReport
                {
                    roundTripPassed = savedOk && loadedOk && maxDiff < 0.005f && Mathf.Abs(loadedHr - savedHr) < 0.01f && rk4Restored,
                    duplicateNameCheckPassed = dupSaved && dupLoaded && dupDistinct,
                    savedPlantCount = sims.Length,
                    savedHour = savedHr,
                    loadedHour = loadedHr,
                    maxStateDiffAfterReload = maxDiff,
                    notes = dupDistinct
                        ? "3-plant + clock + integrator round-trip PASS; duplicate-name index fallback PASS."
                        : "3-plant round-trip evaluated; duplicate-name objects collided on name lookup (documented M1 PlantSaveSystem behavior)."
                };
            }

            // -----------------------------------------------------------------
            // 4. M3 SimulateInteraction real accuracy & latency suite
            // -----------------------------------------------------------------
            if (interaction != null && cam != null)
            {
                if (orbit != null) orbit.SetMode(CameraViewMode.Overview);
                yield return new WaitForSecondsRealtime(0.5f);

                // Pick a real visible HUD screen point inside the Header bar for ignoreUiGuard:false rejection test
                Vector2? hudProbePoint = new Vector2(Screen.width * 0.5f, Screen.height - 18f);
                if (hud != null)
                {
                    Dictionary<string, Rect> rects = hud.GetVisiblePanelScreenRects();
                    if (rects.TryGetValue("Header", out Rect hdr))
                    {
                        hudProbePoint = hdr.center;
                    }
                }

                InteractionAuditReport m3Rep = m3Adapter.RunDetailedSuite(
                    hudProbePoint,
                    Path.Combine(outputRoot, "M3_Interaction"));

                summary.m3InteractionSuitePassed = m3Rep.totalCases > 0 && m3Rep.failedCases == 0;
                summary.m3InteractionAccuracyPercent = m3Rep.accuracyRate * 100f;
                summary.m3InteractionMeanLatencyMs = m3Rep.meanLatencyMs;
                summary.m3InteractionP95LatencyMs = m3Rep.p95LatencyMs;
            }

            // -----------------------------------------------------------------
            // 5. Split View (20 cycles + MPB coexistence + synchronized care)
            // -----------------------------------------------------------------
            if (split != null && sims.Length > 0)
            {
                int passedCycles = 0;
                bool mpbOk = false;
                bool syncOk = false;
                int totalEvents = 0;

                // Select Herb first, enable Split View, capture screenshot + test MPB & care sync
                if (interaction != null) interaction.SelectPlant(sims[0]);
                yield return null;

                if (split.EnableSplitView())
                {
                    yield return new WaitForSecondsRealtime(0.35f);

                    // MPB coexistence test: set custom probe property on baseline soil, step frame, verify preserved
                    GameObject basePot = GameObject.Find("TerracottaPot_BaselineVisual");
                    Renderer baseSoilR = basePot != null && basePot.transform.Find("PlantSoil") != null
                        ? basePot.transform.Find("PlantSoil").GetComponent<Renderer>()
                        : null;
                    if (baseSoilR != null)
                    {
                        MaterialPropertyBlock probeMpb = new MaterialPropertyBlock();
                        baseSoilR.GetPropertyBlock(probeMpb);
                        probeMpb.SetFloat("_M5CoexistenceProbe", 42.5f);
                        baseSoilR.SetPropertyBlock(probeMpb);
                        yield return new WaitForSecondsRealtime(0.15f);
                        MaterialPropertyBlock checkMpb = new MaterialPropertyBlock();
                        baseSoilR.GetPropertyBlock(checkMpb);
                        mpbOk = Mathf.Abs(checkMpb.GetFloat("_M5CoexistenceProbe") - 42.5f) < 0.001f;
                    }

                    // Synchronized care without double-apply
                    int prevEvents = split.CareEventLog.Count;
                    float mBeforeP = split.ProposedSimulation.Moisture;
                    float mBeforeB = split.BaselineSimulation.Moisture;
                    split.ApplySynchronizedCare(CareTool.Water, "StandaloneVerify", 1f, playAudioFeedback: false);
                    yield return null;
                    float dmP = split.ProposedSimulation.Moisture - mBeforeP;
                    float dmB = split.BaselineSimulation.Moisture - mBeforeB;
                    syncOk = dmP > 0.01f && dmB > 0.01f && (split.CareEventLog.Count - prevEvents) == 1;
                    totalEvents = split.CareEventLog.Count;

                    yield return CaptureShot(shotDir, "03_split_view_herb.png", summary.screenshots);

                    // Also verify Split View Baseline plant stem-base contact numerically and append to stem_placement_matrix.csv
                    GameObject splitBasePlant = split.BaselineSimulation != null ? split.BaselineSimulation.gameObject : null;
                    GameObject splitBasePotBody = basePot != null && basePot.transform.Find("PotBody") != null
                        ? basePot.transform.Find("PotBody").gameObject
                        : null;
                    GameObject splitBaseSoilObj = basePot != null && basePot.transform.Find("PlantSoil") != null
                        ? basePot.transform.Find("PlantSoil").gameObject
                        : null;
                    if (splitBasePlant != null && splitBasePotBody != null && splitBaseSoilObj != null)
                    {
                        float splitSupportY = basePot.transform.position.y;
                        PotPlacementRecord splitRec = OpenPotPresentation.EvaluatePlacement(
                            "SplitView_Baseline_Herb", "SplitView",
                            splitBasePlant, splitBasePotBody, splitBaseSoilObj, splitSupportY, 0.33f, null, "M5OpenPot_SplitBaseline", "Budding");
                        string smCsvPath = Path.Combine(outputRoot, "stem_placement_matrix.csv");
                        if (File.Exists(smCsvPath))
                        {
                            File.AppendAllText(smCsvPath, string.Format(CultureInfo.InvariantCulture,
                                "SplitView_Baseline_Herb,SplitView,LOD0,{0:F4},{1:F4},{2:F4},{3:F4},{4:F5},{5},{6},\"{7}\"\n",
                                splitRec.soilSurfaceY, splitRec.plantOriginY, splitRec.stemBaseY,
                                splitRec.wholeRendererMinY, splitRec.stemToSoilDeviationM, splitRec.stemMeasurementMethod,
                                splitRec.checksPassed ? "true" : "false", splitRec.failedChecks ?? ""), new UTF8Encoding(false));
                        }
                        if (!splitRec.checksPassed)
                        {
                            summary.stemMatrixPassed = false;
                            summary.errors.Add($"SplitView baseline stem placement failed: {splitRec.failedChecks}");
                        }
                    }

                    split.DisableSplitView();
                    yield return null;
                }

                // Switch to Orchid and capture Split View screenshot
                if (sims.Length >= 3 && interaction != null)
                {
                    interaction.SelectPlant(sims[2]);
                    yield return null;
                    if (split.EnableSplitView())
                    {
                        yield return new WaitForSecondsRealtime(0.3f);
                        yield return CaptureShot(shotDir, "04_split_view_orchid.png", summary.screenshots);
                        split.DisableSplitView();
                        yield return null;
                    }
                }

                // 20 rapid enable/disable cycles
                for (int c = 0; c < 20; c++)
                {
                    bool en = split.EnableSplitView();
                    yield return null;
                    split.DisableSplitView();
                    yield return null;
                    AudioListener[] listeners = FindObjectsByType<AudioListener>();
                    int activeListeners = 0;
                    for (int a = 0; a < listeners.Length; a++) if (listeners[a].enabled) activeListeners++;
                    if (en && !split.IsSplitActive && activeListeners == 1) passedCycles++;
                }

                summary.splitView = new SplitAuditReport
                {
                    cyclesExecuted = 20,
                    cyclesPassed = passedCycles,
                    mpbCoexistencePassed = mpbOk,
                    syncCareNoDoubleApplyPassed = syncOk,
                    careEventsRecorded = totalEvents,
                    notes = $"20/20 cycles={passedCycles == 20}, MPB={mpbOk}, SyncCare={syncOk}"
                };
            }

            // -----------------------------------------------------------------
            // 6. HUD Validation at live standalone resolution + 5 responsive sizes (Expanded/Collapsed x Normal/Split)
            // -----------------------------------------------------------------
            if (hud != null)
            {
                string hudDir = Path.Combine(outputRoot, "HUD_Audit");
                Directory.CreateDirectory(hudDir);
                bool allHudOk = true;
                List<GardenHUD.HudDetailedValidationResult> hudResults = new List<GardenHUD.HudDetailedValidationResult>();
                (int w, int h, bool real)[] testResolutions =
                {
                    (Screen.width, Screen.height, true),
                    (1920, 1080, false),
                    (1280, 720, false),
                    (1600, 900, false),
                    (1366, 768, false)
                };

                for (int rIdx = 0; rIdx < testResolutions.Length; rIdx++)
                {
                    var tr = testResolutions[rIdx];
                    if (tr.real) hud.ApplyResponsiveLayoutForResolution(0, 0);
                    else hud.ApplyResponsiveLayoutForResolution(tr.w, tr.h);
                    yield return null;

                    for (int sp = 0; sp < 2; sp++)
                    {
                        if (sp == 1 && split != null) split.EnableSplitView();
                        yield return null;

                        hud.SetPanelsCollapsed(false, false);
                        yield return null;
                        var rExp = hud.RunDetailedLayoutValidation(tr.real, tr.w, tr.h, false);
                        hudResults.Add(rExp);
                        if (rExp.overlapCount > 0 || rExp.panelClippingCount > 0 || rExp.enabledButtonsFailed > 0) allHudOk = false;

                        hud.SetPanelsCollapsed(true, true);
                        yield return null;
                        if (tr.real && sp == 0) yield return CaptureShot(shotDir, "05_hud_collapsed.png", summary.screenshots);
                        var rCol = hud.RunDetailedLayoutValidation(tr.real, tr.w, tr.h, false);
                        hudResults.Add(rCol);
                        if (rCol.overlapCount > 0 || rCol.panelClippingCount > 0 || rCol.enabledButtonsFailed > 0) allHudOk = false;

                        hud.SetPanelsCollapsed(false, false);
                        if (sp == 1 && split != null) split.DisableSplitView();
                        yield return null;
                    }
                }
                hud.ApplyResponsiveLayoutForResolution(0, 0);
                yield return null;

                // Write HUD audit JSON
                StringBuilder hsb = new StringBuilder();
                hsb.AppendLine("{ \"results\": [");
                for (int i = 0; i < hudResults.Count; i++)
                {
                    hsb.Append(JsonUtility.ToJson(hudResults[i], true));
                    if (i < hudResults.Count - 1) hsb.AppendLine(",");
                }
                hsb.AppendLine("\n] }");
                File.WriteAllText(Path.Combine(hudDir, "standalone_hud_audit.json"), hsb.ToString(), new UTF8Encoding(false));
                summary.hudAuditPassed = allHudOk;
            }

            // -----------------------------------------------------------------
            // 6b. Integrated Real-Time 1x vs 60x Update() Validation for ALL 3 Species (Herb, Succulent, Orchid)
            // -----------------------------------------------------------------
            bool runRt60x = HasCliSwitch("-m5RunRt60x");
            if (profiler != null && runRt60x && sims.Length == 3)
            {
                string rtRoot = Path.Combine(outputRoot, "RT60x_3Species");
                Directory.CreateDirectory(rtRoot);
                bool allRtPass = true;
                int rtDone = 0;

                List<RealTimeCareAction> schedule60s = new List<RealTimeCareAction>
                {
                    new RealTimeCareAction { scheduledSimTimeSeconds = 25f, tool = "Water", multiplier = 1.0f },
                    new RealTimeCareAction { scheduledSimTimeSeconds = 45f, tool = "Fertilize", multiplier = 1.0f }
                };

                for (int si = 0; si < sims.Length; si++)
                {
                    PlantSimulation ps = sims[si];
                    string spId = ps.name.Contains("Herb") ? "Herb"
                        : (ps.name.Contains("Succulent") ? "Succulent" : "Orchid");
                    string spDir = Path.Combine(rtRoot, spId);
                    Directory.CreateDirectory(spDir);
                    Debug.Log($"[M5StandaloneVerify] Running real-time 1x vs 60x Update() test for {spId} (60s sim, 2 discrete care actions)...");

                    bool startedRt = profiler.StartRealTime60xBenchmark(
                        simulatedDurationSeconds: 60f,
                        outputDirectoryOverride: spDir,
                        forceRunInBackgroundDuringBenchmark: true,
                        careSchedule: schedule60s,
                        testLabel: $"Integrated_RT60x_{spId}_60s",
                        configOverride: ps.Config,
                        speciesIdOverride: spId);

                    if (startedRt)
                    {
                        while (profiler.IsBenchmarkRunning)
                        {
                            yield return new WaitForSecondsRealtime(0.5f);
                        }
                        rtDone++;
                        if (profiler.LastRealTime60xReport == null || !string.Equals(profiler.LastRealTime60xReport.verificationStatus, "PASS", StringComparison.OrdinalIgnoreCase))
                        {
                            allRtPass = false;
                        }
                    }
                    else
                    {
                        allRtPass = false;
                    }
                }
                summary.rt60xSpeciesCompleted = rtDone;
                summary.rt60x3SpeciesPassed = allRtPass && rtDone == 3;
            }

            // -----------------------------------------------------------------
            // 7. Real Graphical 18-Run Standalone DX11 Scaling Campaign (1/3/9 x AutoLOD/LOD0 x 3 reps x 5s+30s)
            // -----------------------------------------------------------------
            bool skipPerf = HasCliSwitch("-m5SkipPerf");
            if (profiler != null && !skipPerf)
            {
                string perfDir = Path.Combine(outputRoot, "Perf18_Standalone_DX11");
                Directory.CreateDirectory(perfDir);
                Debug.Log("[M5StandaloneVerify] Starting real graphical 18-run scaling benchmark (1/3/9 x LOD_Auto/LOD0_Forced x 3 reps, 5s warmup + 30s measure)...");

                bool started = profiler.StartScalingBenchmark(
                    new[] { 1, 3, 9 },
                    repetitions: 3,
                    warmupSeconds: 5f,
                    measureSeconds: 30f,
                    outputDirectoryOverride: perfDir,
                    forceRunInBackgroundDuringBenchmark: true);

                if (started)
                {
                    bool shotAuto = false;
                    bool shotForced = false;
                    while (profiler.IsBenchmarkRunning)
                    {
                        string lbl = profiler.BenchmarkStateLabel ?? string.Empty;
                        if (!shotAuto && lbl.IndexOf("P9_LOD_Auto_Rep1", StringComparison.OrdinalIgnoreCase) >= 0 && lbl.IndexOf("Meas", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            shotAuto = true;
                            yield return CaptureShot(shotDir, "06_scaling_9p_lod_auto.png", summary.screenshots);
                        }
                        if (!shotForced && lbl.IndexOf("P9_LOD0_Forced_Rep1", StringComparison.OrdinalIgnoreCase) >= 0 && lbl.IndexOf("Meas", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            shotForced = true;
                            yield return CaptureShot(shotDir, "07_scaling_9p_lod0_forced.png", summary.screenshots);
                        }
                        yield return new WaitForSecondsRealtime(0.5f);
                    }

                    RuntimeScalingReport rep = profiler.LastScalingReport;
                    summary.scalingRunsCompleted = rep != null && rep.runs != null ? rep.runs.Count : 0;
                    summary.scaling18RunPassed = summary.scalingRunsCompleted == 18;
                }
            }

            string sumPath = Path.Combine(outputRoot, "standalone_verification_summary.json");
            File.WriteAllText(sumPath, JsonUtility.ToJson(summary, true), new UTF8Encoding(false));
            Debug.Log($"[M5StandaloneVerify] COMPLETE! Summary written to {sumPath} | coldStart={summary.coldStartPassed} m3={summary.m3InteractionSuitePassed} split={summary.splitView.cyclesPassed}/20 hud={summary.hudAuditPassed} perfRuns={summary.scalingRunsCompleted}");

            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit(0);
        }

        private static void WriteAudioClipToWav(AudioClip clip, string wavPath)
        {
            if (clip == null) return;
            int samples = clip.samples;
            int channels = clip.channels;
            int sampleRate = clip.frequency;
            float[] data = new float[samples * channels];
            clip.GetData(data, 0);

            using (var fs = new FileStream(wavPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                int dataBytes = data.Length * 2;
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)channels);
                bw.Write(sampleRate);
                bw.Write(sampleRate * channels * 2);
                bw.Write((short)(channels * 2));
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                for (int i = 0; i < data.Length; i++)
                {
                    short pcm = (short)Mathf.RoundToInt(Mathf.Clamp(data[i], -1f, 1f) * 32767f);
                    bw.Write(pcm);
                }
            }
        }

        private IEnumerator RunDemoVideoRecording()
        {
            const int fps = 30;
            // Allow startup Full HD display switch & first 3D frame to settle cleanly
            yield return new WaitForSecondsRealtime(1.2f);
            yield return new WaitForEndOfFrame();

            int w = Screen.width;
            int h = Screen.height;
            string outDir = Path.GetDirectoryName(demoOutputMp4Path);
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            string clipsDir = Path.Combine(outDir ?? ".", "AudioClips");
            Directory.CreateDirectory(clipsDir);

            // Export genuine GardenAudioManager 44.1 kHz PCM clips directly from live Unity AudioClips
            GardenAudioManager audioMgr = FindAnyObjectByType<GardenAudioManager>();
            if (audioMgr != null)
            {
                WriteAudioClipToWav(audioMgr.DayAmbientClip, Path.Combine(clipsDir, "DayAmbient.wav"));
                WriteAudioClipToWav(audioMgr.NightAmbientClip, Path.Combine(clipsDir, "NightAmbient.wav"));
                WriteAudioClipToWav(audioMgr.WaterSfxClip, Path.Combine(clipsDir, "Water.wav"));
                WriteAudioClipToWav(audioMgr.FertilizeSfxClip, Path.Combine(clipsDir, "Fertilize.wav"));
                WriteAudioClipToWav(audioMgr.PruneSfxClip, Path.Combine(clipsDir, "Prune.wav"));
                WriteAudioClipToWav(audioMgr.LampSfxClip, Path.Combine(clipsDir, "Lamp.wav"));
                WriteAudioClipToWav(audioMgr.BloomChimeClip, Path.Combine(clipsDir, "Bloom.wav"));
                WriteAudioClipToWav(audioMgr.WiltChimeClip, Path.Combine(clipsDir, "Wilt.wav"));
            }

            int framesWritten = 0;
            List<string> audioEventsJson = new List<string>(128);
            List<string> ambienceCurveJson = new List<string>(700);
            List<string> chapterLogJson = new List<string>(16);

            void RecordAudioEvent(string clipKey, float pitch, Vector3 worldPos)
            {
                float tSec = framesWritten / (float)fps;
                float pan = Mathf.Clamp(worldPos.x * 0.45f, -0.55f, 0.55f);
                audioEventsJson.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "    {{ \"time\": {0:F3}, \"event\": \"{1}\", \"pitch\": {2:F3}, \"pan\": {3:F3} }}",
                    tSec, clipKey, pitch, pan));
            }

            if (audioMgr != null)
                audioMgr.OnAudioClipTriggered += RecordAudioEvent;

            Process ffmpeg = null;
            Stream stdin = null;
            Texture2D readTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Rect readRect = new Rect(0, 0, w, h);
            Time.captureFramerate = fps;

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = $"-y -f rawvideo -pix_fmt rgba -s {w}x{h} -r {fps} -i - -vf vflip -c:v libx264 -preset fast -crf 18 -pix_fmt yuv420p \"{demoOutputMp4Path}\"",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                ffmpeg = Process.Start(psi);
                if (ffmpeg != null)
                {
                    ffmpeg.BeginErrorReadLine();
                    stdin = ffmpeg.StandardInput.BaseStream;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[M5DemoRecord] Failed to start ffmpeg: " + ex.Message);
                if (audioMgr != null) audioMgr.OnAudioClipTriggered -= RecordAudioEvent;
                Application.Quit(1);
                yield break;
            }

            DayNightCycle dnc = FindAnyObjectByType<DayNightCycle>();

            IEnumerator CaptureFrames(int count, Action<int> perFrameAction = null)
            {
                for (int i = 0; i < count; i++)
                {
                    perFrameAction?.Invoke(i);
                    yield return new WaitForEndOfFrame();
                    if (framesWritten % 8 == 0)
                    {
                        float tSec = framesWritten / (float)fps;
                        float dl = dnc != null ? dnc.DaylightFactor : 1.0f;
                        float ws = dnc != null ? dnc.WindStrength : 0.28f;
                        ambienceCurveJson.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "    {{ \"time\": {0:F3}, \"daylight\": {1:F4}, \"wind\": {2:F4} }}",
                            tSec, dl, ws));
                    }
                    if (stdin != null && Screen.width == w && Screen.height == h)
                    {
                        readTex.ReadPixels(readRect, 0, 0, false);
                        byte[] raw = readTex.GetRawTextureData();
                        stdin.Write(raw, 0, raw.Length);
                        framesWritten++;
                    }
                }
            }

            void MarkChapter(string label)
            {
                chapterLogJson.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "    {{ \"chapter\": \"{0}\", \"startFrame\": {1}, \"startSec\": {2:F3} }}",
                    label, framesWritten, framesWritten / (float)fps));
            }

            void ClickUi(string btnName)
            {
                GameObject go = GameObject.Find(btnName);
                if (go == null || EventSystem.current == null) return;
                var ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute(go, ped, ExecuteEvents.pointerClickHandler);
            }

            GardenHUD hud = FindAnyObjectByType<GardenHUD>();
            GardenInteractionController interaction = FindAnyObjectByType<GardenInteractionController>();
            CameraOrbitController orbit = FindAnyObjectByType<CameraOrbitController>();
            SplitViewportController split = FindAnyObjectByType<SplitViewportController>();
            PlantSimulation[] sims = FindObjectsByType<PlantSimulation>();
            Array.Sort(sims, (a, b) => a.transform.position.x.CompareTo(b.transform.position.x));

            // -----------------------------------------------------------------
            // CH 1 (0:00–0:18, 540 frames): Main Menu -> How to Play -> Start New Garden
            // -----------------------------------------------------------------
            MarkChapter("Ch1_MainMenu");
            yield return CaptureFrames(240); // 0:00–0:08 orbiting sunlit greenhouse behind Main Menu
            ClickUi("BtnMenuHowToPlay");
            yield return CaptureFrames(150); // 0:08–0:13 How to Play panel
            ClickUi("BtnBackFromHowToPlay");
            yield return CaptureFrames(60);  // 0:13–0:15 back on Title
            ClickUi("BtnMenuStartNew");
            yield return CaptureFrames(90);  // 0:15–0:18 crisp Cold-Start Overview

            // -----------------------------------------------------------------
            // CH 2 (0:18–0:36, 540 frames): 3 Procedural Species & Close-Up Orbit
            // -----------------------------------------------------------------
            MarkChapter("Ch2_ThreeSpecies_Camera");
            dnc?.ResetClock(10.5f);
            sims[0].ConfigureScenarioState(0.55f, 0.72f, 0.62f, 0.94f, 0.62f);
            sims[1].ConfigureScenarioState(0.32f, 0.80f, 0.58f, 0.94f, 0.65f);
            sims[2].ConfigureScenarioState(0.62f, 0.58f, 0.62f, 0.94f, 0.82f);
            foreach (PlantSimulation ps in sims) ps.GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            interaction?.SelectPlant(sims[0], focusCamera: false);
            hud?.RefreshUiNow();
            yield return CaptureFrames(90);  // 0:18–0:21 Sunburst Herb selected
            interaction?.SelectPlant(sims[1], focusCamera: false);
            hud?.RefreshUiNow();
            yield return CaptureFrames(90);  // 0:21–0:24 Desert Succulent selected
            interaction?.SelectPlant(sims[2], focusCamera: true);
            orbit?.SetMode(CameraViewMode.CloseUp);
            hud?.RefreshUiNow();
            Camera mainCam = Camera.main;
            yield return CaptureFrames(270, f =>
            {
                if (orbit != null && mainCam != null)
                {
                    float yaw = -25f + (f / 270f) * 75f;
                    orbit.Configure(mainCam, sims[2].transform, yaw, 19f, 2.05f);
                }
            }); // 0:24–0:33 smooth Close-Up orbit around Shade Orchid
            if (orbit != null && mainCam != null)
            {
                orbit.Configure(mainCam, sims[1].transform, 0f, 18f, 2.55f);
                orbit.SetMode(CameraViewMode.Overview);
                orbit.SnapImmediate();
            }
            yield return CaptureFrames(90); // 0:33–0:36 Overview

            // -----------------------------------------------------------------
            // CH 3 (0:36–0:58, 660 frames): Water + Soil Wetness, Fertilize, Seedling Prune Guard
            // -----------------------------------------------------------------
            MarkChapter("Ch3_CareTools_Guards");
            dnc?.ResetClock(11.0f);
            sims[0].ConfigureScenarioState(0.24f, 0.72f, 0.58f, 0.92f, 0.68f);
            interaction?.SelectPlant(sims[0], focusCamera: false);
            interaction?.SelectTool(CareTool.Water);
            hud?.RefreshUiNow();
            yield return CaptureFrames(60);  // 0:36–0:38 dry soil contrast
            interaction?.PerformToolAction(CareTool.Water); // Real Water splash SFX + droplet VFX!
            hud?.RefreshUiNow();
            yield return CaptureFrames(180); // 0:38–0:44 droplets + dark glossy wet soil

            interaction?.SelectPlant(sims[1], focusCamera: false);
            interaction?.SelectTool(CareTool.Fertilize);
            hud?.RefreshUiNow();
            yield return CaptureFrames(45);
            interaction?.PerformToolAction(CareTool.Fertilize); // Real Fertilize chime SFX + sparkles!
            hud?.RefreshUiNow();
            yield return CaptureFrames(165); // 0:45.5–0:51 golden sparkle burst VFX

            sims[2].ConfigureScenarioState(0.60f, 0.58f, 0.60f, 0.90f, 0.08f);
            sims[2].GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            interaction?.SelectPlant(sims[2], focusCamera: false);
            interaction?.SelectTool(CareTool.Prune);
            hud?.RefreshUiNow();
            yield return CaptureFrames(45);
            interaction?.PerformToolAction(CareTool.Prune); // Rejected: InvalidStage!
            hud?.RefreshUiNow();
            yield return CaptureFrames(165); // 0:52.5–0:58 visible Seedling rejection message

            // -----------------------------------------------------------------
            // CH 4 (0:58–1:18, 600 frames): Weather, 24h Night Crossfade & Forward+ Grow Lamp
            // -----------------------------------------------------------------
            MarkChapter("Ch4_Weather_Night_GrowLamp");
            sims[2].ConfigureScenarioState(0.62f, 0.58f, 0.62f, 0.95f, 0.92f);
            sims[2].GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            // Click real HUD BtnWeather so bottom status clears "Cannot prune a Seedling..." immediately!
            ClickUi("BtnWeather"); // Sunny -> PartlyCloudy
            hud?.RefreshUiNow();
            yield return CaptureFrames(120); // 0:58–1:02 PartlyCloudy status & soft shadows
            ClickUi("BtnWeather"); // PartlyCloudy -> Overcast
            hud?.RefreshUiNow();
            yield return CaptureFrames(180, f =>
            {
                float hr = Mathf.Lerp(11.5f, 23.8f, f / 179f);
                dnc?.ResetClock(hr);
            }); // 1:02–1:08 sunset -> midnight Overcast (day birdsong crossfades to night crickets!)
            dnc?.ResetClock(0.2f);
            yield return CaptureFrames(60);  // 1:08–1:10 dark midnight contrast + cricket ambience
            // Click real HUD BtnLamp so Grow Lamp click SFX plays AND status updates to "Grow Lamp ON"!
            ClickUi("BtnLamp");
            hud?.RefreshUiNow();
            yield return CaptureFrames(240); // 1:10–1:18 warm magenta Forward+ Grow Lamp + bokeh dust motes

            // -----------------------------------------------------------------
            // CH 5 (1:18–1:42, 720 frames): Bright Daylight 10x RK4 Growth & Mature Prune
            // -----------------------------------------------------------------
            MarkChapter("Ch5_Daylight_RK4_Growth");
            ClickUi("BtnLamp"); // Grow Lamp OFF (audible click SFX)
            dnc?.SetWeatherMode(WeatherMode.PartlyCloudy, immediate: true);
            dnc?.ResetClock(9.5f);
            foreach (PlantSimulation ps in sims)
            {
                ps.SetIntegrationMethod(IntegrationMethod.RK4);
                ps.ResetSimulation(true);
                ps.SetTimeScale(10f);
                ps.SetPaused(false);
            }
            interaction?.SelectPlant(sims[0], focusCamera: false);
            interaction?.SelectTool(CareTool.Water);
            hud?.RefreshUiNow();
            int lastWaterSfxFrame = -999;
            yield return CaptureFrames(510, f =>
            {
                // Keep bright daylight progression (09:30 -> 14:30) under PartlyCloudy (L~0.62 optimal for ALL 3 species!)
                dnc?.ResetClock(Mathf.Lerp(9.5f, 14.5f, f / 509f));
                // Keep all 3 species comfortably inside their species-specific OPT moisture/nutrient bands -> lush blooming!
                if (f > 0 && f % 12 == 0)
                {
                    if (sims[0].Moisture < 0.54f)
                    {
                        sims[0].ApplyWater(0.70f);
                        if (f - lastWaterSfxFrame >= 95)
                        {
                            audioMgr?.PlayWaterSfx(sims[0].transform.position);
                            lastWaterSfxFrame = f;
                        }
                    }
                    if (sims[1].Moisture < 0.28f) sims[1].ApplyWater(0.55f);
                    if (sims[2].Moisture < 0.56f) sims[2].ApplyWater(0.70f);
                    if (sims[0].Nutrients < 0.56f) sims[0].ApplyFertilizer(0.65f);
                    if (sims[1].Nutrients < 0.54f) sims[1].ApplyFertilizer(0.60f);
                    if (sims[2].Nutrients < 0.56f) sims[2].ApplyFertilizer(0.65f);
                }
                if (f == 135 || f == 300)
                {
                    audioMgr?.PlayFertilizeSfx(sims[0].transform.position);
                }
            }); // 1:18–1:35 bright daylight 10x RK4 growth: Seedling -> Vegetative -> Budding -> Blooming + Bloom chimes!
            foreach (PlantSimulation ps in sims) ps.SetTimeScale(1f);
            dnc?.SetWeatherMode(WeatherMode.Sunny, immediate: true);
            dnc?.ResetClock(14.5f);
            // Mature Prune succeeds cleanly with leaf-snip VFX + Prune SFX!
            sims[0].ConfigureScenarioState(0.58f, 0.78f, 0.66f, 0.82f, 0.96f);
            sims[1].ConfigureScenarioState(0.34f, 0.82f, 0.64f, 0.95f, 0.94f);
            sims[2].ConfigureScenarioState(0.62f, 0.58f, 0.64f, 0.96f, 0.95f);
            foreach (PlantSimulation ps in sims) ps.GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            interaction?.SelectPlant(sims[0], focusCamera: false);
            interaction?.SelectTool(CareTool.Prune);
            hud?.RefreshUiNow();
            yield return CaptureFrames(30);
            interaction?.PerformToolAction(CareTool.Prune); // Real Prune snip SFX + leaf burst!
            hud?.RefreshUiNow();
            yield return CaptureFrames(180); // 1:36–1:42 bright blooming 3-species canopy + Prune confirmation

            // -----------------------------------------------------------------
            // CH 6 (1:42–2:04, 660 frames): Bright Daylight Biological Stress Contrast
            // -----------------------------------------------------------------
            MarkChapter("Ch6_BiologicalStress_Daylight");
            dnc?.SetWeatherMode(WeatherMode.PartlyCloudy, immediate: true);
            dnc?.ResetClock(11.0f);
            sims[0].ConfigureScenarioState(0.18f, 0.62f, 0.60f, 0.62f, 0.92f); // Herb drying into drought wilting
            sims[1].ConfigureScenarioState(0.54f, 0.62f, 0.62f, 0.90f, 0.92f); // Succulent about to be overwatered
            sims[2].ConfigureScenarioState(0.62f, 0.58f, 0.64f, 0.96f, 0.95f); // Healthy Shade Orchid contrast
            foreach (PlantSimulation ps in sims) ps.GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            interaction?.SelectPlant(sims[1], focusCamera: false);
            interaction?.SelectTool(CareTool.Water);
            hud?.RefreshUiNow();
            yield return CaptureFrames(45); // 1:42–1:43.5
            // Spaced audible Water splashes at 10x speed -> Desert Succulent stays OVERWTR (M > 0.85, 3x root-rot!)
            foreach (PlantSimulation ps in sims) ps.SetTimeScale(10f);
            yield return CaptureFrames(375, f =>
            {
                dnc?.ResetClock(Mathf.Lerp(11.0f, 12.5f, f / 374f));
                if (f == 15 || f == 75 || f == 135 || f == 195 || f == 255 || f == 315)
                {
                    interaction?.PerformToolAction(CareTool.Water);
                }
                // Keep Shade Orchid lush & blooming as healthy right-side contrast
                if (f % 20 == 0 && sims[2].Moisture < 0.62f) sims[2].ApplyWater(0.7f);
            }); // 1:43.5–1:56 real-time Succulent OVERWTR root-rot + Herb drought wilting droop!
            foreach (PlantSimulation ps in sims) ps.SetTimeScale(1f);
            dnc?.ResetClock(12.5f);
            hud?.RefreshUiNow();
            yield return CaptureFrames(240); // 1:56–2:04 clear bright daylight view of OVERWTR Succulent + Wilting Herb

            // -----------------------------------------------------------------
            // CH 7 (2:04–2:28, 720 frames): Bright Midday Split View (EXACT 2:04–2:28 sync!)
            // -----------------------------------------------------------------
            MarkChapter("Ch7_SplitView_Midday");
            dnc?.SetWeatherMode(WeatherMode.Sunny, immediate: true);
            dnc?.ResetClock(11.5f);
            sims[0].ConfigureScenarioState(0.62f, 0.85f, 0.72f, 0.96f, 0.88f);
            sims[1].ConfigureScenarioState(0.34f, 0.82f, 0.64f, 0.95f, 0.92f);
            sims[2].ConfigureScenarioState(0.62f, 0.58f, 0.64f, 0.95f, 0.94f);
            foreach (PlantSimulation ps in sims) ps.GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            interaction?.SelectPlant(sims[0], focusCamera: false);
            split?.EnableSplitView();
            split?.SetSynchronizedTimeScale(12f);
            hud?.RefreshUiNow();
            yield return CaptureFrames(690, f =>
            {
                // Keep bright sunny midday (11:30 -> 13:00) throughout entire Split-View chapter!
                dnc?.ResetClock(Mathf.Lerp(11.5f, 13.0f, f / 689f));
                // Synchronized overwatering keeps BOTH sides saturated (M > 0.85):
                // Left Proposed collapses from root-rot toxicity, Right Baseline stays lush H=1.00 Blooming!
                if (f == 30 || f == 90 || f == 150 || f == 210 || f == 270 || f == 330 || f == 390 || f == 450 || f == 510 || f == 570)
                {
                    split?.ApplySynchronizedCare(CareTool.Water, "DemoSplit", 1.15f, playAudioFeedback: (f <= 390));
                }
                if (f == 180 || f == 360 || f == 540)
                {
                    split?.ApplySynchronizedCare(CareTool.Fertilize, "DemoSplit", 0.65f, playAudioFeedback: false);
                }
                // Keep neighboring Succulent & Orchid hydrated so left greenhouse bench stays vibrant
                if (f % 30 == 0)
                {
                    if (sims[1].Moisture < 0.30f) sims[1].ApplyWater(0.55f);
                    if (sims[2].Moisture < 0.58f) sims[2].ApplyWater(0.70f);
                }
            }); // 2:04–2:27 bright midday Split-View divergence: Left Proposed wilts/yellows, Right Baseline blooms green!
            split?.SetSynchronizedTimeScale(1f);
            split?.DisableSplitView();
            hud?.RefreshUiNow();
            yield return CaptureFrames(30); // 2:27–2:28 clean single-view return

            // -----------------------------------------------------------------
            // CH 8 (2:28–2:40, 360 frames): JSON Save/Load + Blooming Panorama Finale
            // -----------------------------------------------------------------
            MarkChapter("Ch8_SaveLoad_Benchmark_Finale");
            dnc?.SetWeatherMode(WeatherMode.Sunny, immediate: true);
            dnc?.ResetClock(12.5f);
            orbit?.SetMode(CameraViewMode.Overview);
            sims[0].ConfigureScenarioState(0.58f, 0.82f, 0.66f, 0.96f, 0.95f);
            sims[1].ConfigureScenarioState(0.35f, 0.82f, 0.64f, 0.95f, 0.94f);
            sims[2].ConfigureScenarioState(0.64f, 0.58f, 0.64f, 0.96f, 0.95f);
            foreach (PlantSimulation ps in sims) ps.GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            interaction?.SelectPlant(sims[0], focusCamera: false);
            ClickUi("BtnSave");
            hud?.RefreshUiNow();
            yield return CaptureFrames(60);  // 2:28–2:30 Saved 3 plants cleanly
            sims[0].ConfigureScenarioState(0.18f, 0.78f, 0.40f, 0.45f, 0.22f);
            sims[0].GetComponent<ProceduralPlantMesh>()?.RebuildMeshNow();
            hud?.RefreshUiNow();
            yield return CaptureFrames(45);  // 2:30–2:31.5 visible perturbed Seedling state
            ClickUi("BtnLoad");
            hud?.RefreshUiNow();
            yield return CaptureFrames(90);  // 2:31.5–2:34.5 restored cleanly from JSON (qa_2m34s catches clean Overview + Loaded!)
            hud?.SetPanelsCollapsed(true, true);
            yield return CaptureFrames(165, f =>
            {
                if (orbit != null && mainCam != null)
                {
                    float yaw = Mathf.Lerp(-8f, 12f, f / 164f);
                    orbit.Configure(mainCam, sims[1].transform, yaw, 21f, 3.85f);
                }
            }); // 2:34.5–2:40 bright blooming 3-species panorama finale!

            // Unsubscribe & write demo_audio_events.json
            if (audioMgr != null)
                audioMgr.OnAudioClipTriggered -= RecordAudioEvent;

            string eventsPath = Path.Combine(outDir ?? ".", "demo_audio_events.json");
            StringBuilder evSb = new StringBuilder();
            evSb.AppendLine("{");
            evSb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  \"fps\": {0}, \"totalFrames\": {1}, \"durationSec\": {2:F3},", fps, framesWritten, framesWritten / (float)fps));
            evSb.AppendLine("  \"chapters\": [");
            evSb.AppendLine(string.Join(",\n", chapterLogJson));
            evSb.AppendLine("  ],");
            evSb.AppendLine("  \"sfxEvents\": [");
            evSb.AppendLine(string.Join(",\n", audioEventsJson));
            evSb.AppendLine("  ],");
            evSb.AppendLine("  \"ambienceCurve\": [");
            evSb.AppendLine(string.Join(",\n", ambienceCurveJson));
            evSb.AppendLine("  ]");
            evSb.AppendLine("}");
            File.WriteAllText(eventsPath, evSb.ToString(), new UTF8Encoding(false));

            // Close ffmpeg pipe cleanly
            Time.captureFramerate = 0;
            try
            {
                stdin?.Flush();
                stdin?.Close();
                ffmpeg?.WaitForExit(30000);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[M5DemoRecord] ffmpeg finalize warning: " + ex.Message);
            }
            Destroy(readTex);
            Debug.Log($"[M5DemoRecord] COMPLETE: wrote {framesWritten} frames ({framesWritten / (float)fps:F2}s), {audioEventsJson.Count} SFX events -> {demoOutputMp4Path}");
            Application.Quit(0);
        }

        private IEnumerator RunStartupShotProbe()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            yield return new WaitForEndOfFrame();

            string dir = Path.GetDirectoryName(startupShotPngPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                File.WriteAllBytes(startupShotPngPath, tex.EncodeToPNG());
                Destroy(tex);
            }

            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            string rpName = urp != null ? urp.name : "None";
            float renderScale = urp != null ? urp.renderScale : -1f;
            int msaa = urp != null ? urp.msaaSampleCount : -1;
            int qIdx = QualitySettings.GetQualityLevel();
            string qName = (qIdx >= 0 && qIdx < QualitySettings.names.Length) ? QualitySettings.names[qIdx] : qIdx.ToString();

            string jsonPath = Path.ChangeExtension(startupShotPngPath, ".json");
            string json = string.Format(
                CultureInfo.InvariantCulture,
                "{{\n  \"screenWidth\": {0},\n  \"screenHeight\": {1},\n  \"fullScreen\": {2},\n  \"fullScreenMode\": \"{3}\",\n  \"displaySystemWidth\": {4},\n  \"displaySystemHeight\": {5},\n  \"qualityLevel\": \"{6}\",\n  \"renderPipeline\": \"{7}\",\n  \"renderScale\": {8:F2},\n  \"msaaSampleCount\": {9},\n  \"globalTextureMipmapLimit\": {10},\n  \"anisotropicFiltering\": \"{11}\",\n  \"mainMenuOpen\": {12}\n}}\n",
                Screen.width,
                Screen.height,
                Screen.fullScreen ? "true" : "false",
                Screen.fullScreenMode,
                Display.main != null ? Display.main.systemWidth : 0,
                Display.main != null ? Display.main.systemHeight : 0,
                qName,
                rpName,
                renderScale,
                msaa,
                QualitySettings.globalTextureMipmapLimit,
                QualitySettings.anisotropicFiltering,
                MainMenuOverlay.IsMenuOpen ? "true" : "false");
            File.WriteAllText(jsonPath, json, new UTF8Encoding(false));
            Debug.Log($"[M5StartupShot] Captured {startupShotPngPath} ({Screen.width}x{Screen.height}, RP={rpName}, scale={renderScale:F2}, MSAA={msaa}x, menuOpen={MainMenuOverlay.IsMenuOpen})");

            yield return new WaitForSecondsRealtime(0.25f);
            Application.Quit(0);
        }

        private static IEnumerator CaptureShot(string dir, string fileName, List<string> record)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(dir, fileName);
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
                record.Add(fileName);
            }
        }
    }
}
