using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Member 5 adapter consuming Member 2's genuine ProceduralPlantMesh LOD and rebuild telemetry APIs.
    /// Zero modifications to Member 2 scripts or shaders.
    /// </summary>
    public sealed class Member2LodAdapter : ILodControlAdapter
    {
        public string AdapterName => "Member2_ProceduralLOD";
        public bool SupportsLodControl => true;

        public void SetLodOverride(Component proceduralMeshComponent, int lodOverride)
        {
            if (proceduralMeshComponent is ProceduralPlantMesh pm)
            {
                pm.SetLodOverride(lodOverride);
            }
        }

        public int GetCurrentLodLevel(Component proceduralMeshComponent)
        {
            return proceduralMeshComponent is ProceduralPlantMesh pm ? pm.CurrentLodLevel : -1;
        }

        public bool TryGetLastMeshRebuildMs(Component proceduralMeshComponent, out float rebuildMs)
        {
            if (proceduralMeshComponent is ProceduralPlantMesh pm)
            {
                rebuildMs = pm.LastMeshRebuildMs;
                return rebuildMs >= 0f && !float.IsNaN(rebuildMs) && !float.IsInfinity(rebuildMs);
            }
            rebuildMs = 0f;
            return false;
        }
    }

    /// <summary>
    /// Structured per-case interaction verification record produced by Member3InteractionAdapter.
    /// </summary>
    [Serializable]
    public struct InteractionTestCaseRecord
    {
        public string caseId;
        public string tool;
        public string targetPlant;
        public float screenX;
        public float screenY;
        public bool ignoreUiGuard;
        public bool bypassCooldown;
        public bool expectedHit;
        public bool expectedApplied;
        public string expectedRejection;
        public bool actualHit;
        public bool actualApplied;
        public string actualRejection;
        public string hitObjectName;
        public float latencyMs;
        public bool casePassed;
        public string feedback;
    }

    /// <summary>
    /// Detailed interaction accuracy &amp; latency audit summary exported by Member3InteractionAdapter.
    /// </summary>
    [Serializable]
    public sealed class InteractionAuditReport
    {
        public int totalCases;
        public int passedCases;
        public int failedCases;
        public int expectedPositiveCount;
        public int truePositives;
        public int falsePositives;
        public int expectedNegativeCount;
        public int trueNegatives;
        public int falseNegatives;
        public float accuracyRate;
        public float meanLatencyMs;
        public float medianLatencyMs;
        public float p95LatencyMs;
        public List<InteractionTestCaseRecord> cases = new List<InteractionTestCaseRecord>();
    }

    /// <summary>
    /// Member 5 adapter consuming Member 3's genuine GardenInteractionController.SimulateInteraction API.
    /// Uses M3's recommended local (0, 0.55, 0) target projected to screen coordinates and tests valid
    /// actions, invalid-stage rejection, off-target rejection, cooldown rejection, and ignoreUiGuard:false
    /// PointerOverUI rejection without duplicating any input handler.
    /// </summary>
    public sealed class Member3InteractionAdapter : IInteractionBenchmarkAdapter
    {
        private readonly GardenInteractionController controller;
        private readonly Camera targetCamera;

        public string AdapterName => "Member3_SimulateInteraction";
        public InteractionAuditReport LastDetailedReport { get; private set; }

        public Member3InteractionAdapter(GardenInteractionController interactionController, Camera camera)
        {
            controller = interactionController;
            targetCamera = camera;
        }

        public InteractionBenchmarkSummary RunInteractionSuite(string scenarioName)
        {
            InteractionAuditReport detailed = RunDetailedSuite(null, null);
            LastDetailedReport = detailed;

            if (detailed == null || detailed.totalCases == 0)
            {
                return new InteractionBenchmarkSummary { measured = false };
            }

            return new InteractionBenchmarkSummary
            {
                measured = true,
                attempts = detailed.totalCases,
                successfulApplications = detailed.truePositives,
                correctRejections = detailed.trueNegatives,
                accuracy = detailed.accuracyRate,
                latencyAvailable = detailed.meanLatencyMs >= 0f,
                avgLatencyMs = detailed.meanLatencyMs
            };
        }

        public InteractionAuditReport RunDetailedSuite(Vector2? knownHudButtonScreenPos, string exportDirectory = null)
        {
            InteractionAuditReport report = new InteractionAuditReport();
            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            if (controller == null || cam == null)
            {
                return report;
            }

            IReadOnlyList<PlantSimulation> plants = controller.RegisteredPlants;
            if (plants == null || plants.Count == 0)
            {
                PlantSimulation fallback = controller.SelectedPlant ?? Object.FindAnyObjectByType<PlantSimulation>();
                if (fallback != null)
                {
                    controller.RegisterPlant(fallback);
                    plants = controller.RegisteredPlants;
                }
            }
            if (plants == null || plants.Count == 0)
            {
                return report;
            }

            // Snapshot live states of all plants so the interaction audit restores clean live state afterward
            var savedStates = new List<(PlantSimulation sim, PlantStateSnapshot snap, bool paused, float light)>(plants.Count);
            for (int i = 0; i < plants.Count; i++)
            {
                PlantSimulation ps = plants[i];
                if (ps == null) continue;
                savedStates.Add((ps, ps.GetSnapshot(), ps.IsPaused, ps.TargetExternalLight));
                ps.SetPaused(true);
            }
            PlantSimulation origSelected = controller.SelectedPlant;
            CareTool origTool = controller.ActiveTool;

            try
            {
                controller.ResetTelemetry();
                List<float> latencies = new List<float>(32);

                void RunCase(
                    string caseId,
                    CareTool tool,
                    string targetName,
                    Vector2 screenPos,
                    bool bypassCooldown,
                    bool ignoreUiGuard,
                    bool expectHit,
                    bool expectApplied,
                    InteractionRejectionReason expectRej)
                {
                    InteractionEvent evt = controller.SimulateInteraction(tool, screenPos, bypassCooldown, ignoreUiGuard);
                    bool passed = (evt.hitSuccess == expectHit)
                        && (evt.applied == expectApplied)
                        && (evt.rejectionReason == expectRej);

                    report.totalCases++;
                    if (passed) report.passedCases++; else report.failedCases++;

                    if (expectApplied)
                    {
                        report.expectedPositiveCount++;
                        if (evt.applied) report.truePositives++;
                        else report.falseNegatives++;
                    }
                    else
                    {
                        report.expectedNegativeCount++;
                        if (!evt.applied && evt.rejectionReason == expectRej) report.trueNegatives++;
                        else if (evt.applied) report.falsePositives++;
                    }

                    if (!float.IsNaN(evt.latencyMs) && !float.IsInfinity(evt.latencyMs) && evt.latencyMs >= 0f)
                    {
                        latencies.Add(evt.latencyMs);
                    }

                    report.cases.Add(new InteractionTestCaseRecord
                    {
                        caseId = caseId,
                        tool = tool.ToString(),
                        targetPlant = targetName,
                        screenX = screenPos.x,
                        screenY = screenPos.y,
                        ignoreUiGuard = ignoreUiGuard,
                        bypassCooldown = bypassCooldown,
                        expectedHit = expectHit,
                        expectedApplied = expectApplied,
                        expectedRejection = expectRej.ToString(),
                        actualHit = evt.hitSuccess,
                        actualApplied = evt.applied,
                        actualRejection = evt.rejectionReason.ToString(),
                        hitObjectName = evt.hitObjectName ?? string.Empty,
                        latencyMs = evt.latencyMs,
                        casePassed = passed,
                        feedback = evt.feedbackMessage ?? string.Empty
                    });
                }

                // 1. Valid multi-plant Water & Fertilize targeting M3's recommended local (0, 0.55, 0) on every plant
                for (int i = 0; i < plants.Count; i++)
                {
                    PlantSimulation ps = plants[i];
                    if (ps == null) continue;
                    ps.ConfigureScenarioState(0.45f, 0.65f, 0.45f, 0.85f, 0.50f);
                    ProceduralPlantMesh pm = ps.GetComponent<ProceduralPlantMesh>();
                    if (pm != null) pm.RebuildMeshNow();
                    Physics.SyncTransforms();

                    Vector3 worldTarget = ps.transform.TransformPoint(new Vector3(0f, 0.55f, 0f));
                    Vector3 sp = cam.WorldToScreenPoint(worldTarget);
                    Vector2 sp2 = new Vector2(sp.x, sp.y);

                    RunCase($"Valid_Water_{ps.name}", CareTool.Water, ps.name, sp2,
                        bypassCooldown: true, ignoreUiGuard: true,
                        expectHit: true, expectApplied: true, expectRej: InteractionRejectionReason.None);

                    RunCase($"Valid_Fertilize_{ps.name}", CareTool.Fertilize, ps.name, sp2,
                        bypassCooldown: true, ignoreUiGuard: true,
                        expectHit: true, expectApplied: true, expectRej: InteractionRejectionReason.None);
                }

                // 2. Valid Prune on a stressed Vegetative/Budding plant
                PlantSimulation primary = plants[0];
                primary.ConfigureScenarioState(0.55f, 0.65f, 0.60f, 0.62f, 0.50f);
                ProceduralPlantMesh primaryMesh = primary.GetComponent<ProceduralPlantMesh>();
                if (primaryMesh != null) primaryMesh.RebuildMeshNow();
                Physics.SyncTransforms();
                Vector3 pSp = cam.WorldToScreenPoint(primary.transform.TransformPoint(new Vector3(0f, 0.55f, 0f)));
                Vector2 pSp2 = new Vector2(pSp.x, pSp.y);

                RunCase("Valid_Prune_StressedPlant", CareTool.Prune, primary.name, pSp2,
                    bypassCooldown: true, ignoreUiGuard: true,
                    expectHit: true, expectApplied: true, expectRej: InteractionRejectionReason.None);

                // 3. Invalid-stage rejection: Prune on a Seedling must reject with InvalidStage
                primary.ConfigureScenarioState(0.55f, 0.65f, 0.60f, 0.85f, 0.08f);
                if (primaryMesh != null) primaryMesh.RebuildMeshNow();
                Physics.SyncTransforms();
                RunCase("Reject_Prune_Seedling", CareTool.Prune, primary.name, pSp2,
                    bypassCooldown: true, ignoreUiGuard: true,
                    expectHit: true, expectApplied: false, expectRej: InteractionRejectionReason.InvalidStage);

                // 4. Cooldown rejection: Water with bypassCooldown:false twice immediately
                primary.ConfigureScenarioState(0.35f, 0.65f, 0.60f, 0.85f, 0.50f);
                RunCase("Cooldown_FirstWater_Applies", CareTool.Water, primary.name, pSp2,
                    bypassCooldown: false, ignoreUiGuard: true,
                    expectHit: true, expectApplied: true, expectRej: InteractionRejectionReason.None);
                RunCase("Reject_Water_OnCooldown", CareTool.Water, primary.name, pSp2,
                    bypassCooldown: false, ignoreUiGuard: true,
                    expectHit: true, expectApplied: false, expectRej: InteractionRejectionReason.Cooldown);

                // 5. Off-target sky miss rejection
                Vector2 skyCorner = new Vector2(cam.pixelWidth - 10f, cam.pixelHeight - 10f);
                RunCase("Reject_OffTarget_SkyMiss", CareTool.Water, "None", skyCorner,
                    bypassCooldown: true, ignoreUiGuard: true,
                    expectHit: false, expectApplied: false, expectRej: InteractionRejectionReason.NoTargetHit);

                // 6. PointerOverUI rejection using 4-arg overload with ignoreUiGuard:false
                if (knownHudButtonScreenPos.HasValue)
                {
                    RunCase("Reject_PointerOverUI", CareTool.Water, "HUD", knownHudButtonScreenPos.Value,
                        bypassCooldown: true, ignoreUiGuard: false,
                        expectHit: false, expectApplied: false, expectRej: InteractionRejectionReason.PointerOverUI);
                }

                // 7. Toggle Grow Lamp (twice to restore original state)
                RunCase("Valid_ToggleGrowLamp_On", CareTool.ToggleGrowLamp, "GrowLamp", pSp2,
                    bypassCooldown: true, ignoreUiGuard: true,
                    expectHit: true, expectApplied: true, expectRej: InteractionRejectionReason.None);
                RunCase("Valid_ToggleGrowLamp_Restore", CareTool.ToggleGrowLamp, "GrowLamp", pSp2,
                    bypassCooldown: true, ignoreUiGuard: true,
                    expectHit: true, expectApplied: true, expectRej: InteractionRejectionReason.None);

                // Compute aggregate accuracy and latency statistics (mean, median, P95)
                report.accuracyRate = report.totalCases > 0 ? (float)report.passedCases / report.totalCases : 0f;
                if (latencies.Count > 0)
                {
                    latencies.Sort();
                    double sum = 0.0;
                    for (int i = 0; i < latencies.Count; i++) sum += latencies[i];
                    report.meanLatencyMs = (float)(sum / latencies.Count);
                    report.medianLatencyMs = Percentile(latencies, 0.50f);
                    report.p95LatencyMs = Percentile(latencies, 0.95f);
                }

                if (!string.IsNullOrWhiteSpace(exportDirectory))
                {
                    ExportInteractionReport(report, exportDirectory);
                }
            }
            finally
            {
                for (int i = 0; i < savedStates.Count; i++)
                {
                    var item = savedStates[i];
                    if (item.sim == null) continue;
                    item.sim.ConfigureScenarioState(item.snap.moisture, item.snap.light, item.snap.nutrients, item.snap.health, item.snap.growth);
                    item.sim.SetExternalLight(item.light);
                    item.sim.SetPaused(item.paused);
                    ProceduralPlantMesh pm = item.sim.GetComponent<ProceduralPlantMesh>();
                    if (pm != null) pm.RebuildMeshNow();
                }
                if (origSelected != null) controller.SelectPlant(origSelected, focusCamera: false);
                controller.SelectTool(origTool);
            }

            LastDetailedReport = report;
            return report;
        }

        private static float Percentile(List<float> sorted, float q)
        {
            if (sorted.Count == 0) return 0f;
            if (sorted.Count == 1) return sorted[0];
            float idx = Mathf.Clamp01(q) * (sorted.Count - 1);
            int lo = Mathf.FloorToInt(idx);
            int hi = Mathf.CeilToInt(idx);
            return Mathf.Lerp(sorted[lo], sorted[hi], idx - lo);
        }

        public static void ExportInteractionReport(InteractionAuditReport report, string directory)
        {
            if (report == null || string.IsNullOrWhiteSpace(directory)) return;
            Directory.CreateDirectory(directory);
            UTF8Encoding utf8 = new UTF8Encoding(false);

            StringBuilder csv = new StringBuilder();
            csv.AppendLine("case_id,tool,target_plant,screen_x,screen_y,ignore_ui_guard,bypass_cooldown,expected_hit,expected_applied,expected_rejection,actual_hit,actual_applied,actual_rejection,hit_object,latency_ms,case_passed,feedback");
            for (int i = 0; i < report.cases.Count; i++)
            {
                var c = report.cases[i];
                csv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3:F1},{4:F1},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14:F4},{15},\"{16}\"",
                    c.caseId, c.tool, c.targetPlant, c.screenX, c.screenY,
                    c.ignoreUiGuard ? "true" : "false", c.bypassCooldown ? "true" : "false",
                    c.expectedHit ? "true" : "false", c.expectedApplied ? "true" : "false", c.expectedRejection,
                    c.actualHit ? "true" : "false", c.actualApplied ? "true" : "false", c.actualRejection,
                    c.hitObjectName, c.latencyMs, c.casePassed ? "true" : "false",
                    (c.feedback ?? string.Empty).Replace("\"", "'")));
            }
            File.WriteAllText(Path.Combine(directory, "interaction_accuracy_latency.csv"), csv.ToString(), utf8);
            File.WriteAllText(Path.Combine(directory, "interaction_accuracy_latency.json"), JsonUtility.ToJson(report, true), utf8);
        }
    }

    // M5EnvironmentVisualBridge lives in its own matching file (M5EnvironmentVisualBridge.cs)
    // so Unity serializes a standard MonoScript asset GUID in saved scenes and standalone builds.

    /// <summary>
    /// Locked M1 <-> M2 species pairing helper used by GardenSceneBuilder, SplitViewportController,
    /// and RuntimeProfiler to map species archetypes cleanly to their verified PlantConfig and
    /// SpeciesGeometryProfile assets.
    /// </summary>
    public static class M5SpeciesPairingHelper
    {
        public static PlantSpeciesArchetype ResolveArchetype(PlantConfig config)
        {
            if (config == null) return PlantSpeciesArchetype.SunburstHerb;
            string arch = config.speciesArchetype ?? string.Empty;
            if (arch.IndexOf("Succulent", StringComparison.OrdinalIgnoreCase) >= 0) return PlantSpeciesArchetype.DesertSucculent;
            if (arch.IndexOf("Orchid", StringComparison.OrdinalIgnoreCase) >= 0) return PlantSpeciesArchetype.ShadeOrchid;
            string name = config.speciesName ?? config.name ?? string.Empty;
            if (name.IndexOf("Succulent", StringComparison.OrdinalIgnoreCase) >= 0) return PlantSpeciesArchetype.DesertSucculent;
            if (name.IndexOf("Orchid", StringComparison.OrdinalIgnoreCase) >= 0) return PlantSpeciesArchetype.ShadeOrchid;
            return PlantSpeciesArchetype.SunburstHerb;
        }
    }
}
