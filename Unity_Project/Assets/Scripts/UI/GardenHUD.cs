using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Evaluation;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.UI
{
    /// <summary>
    /// Clean runtime HUD displaying live M(t), L(t), N(t), H(t), G(t) meters, growth stage,
    /// time-scale buttons (1x, 10x, 60x), care tool buttons, Baseline vs. Proposed model toggle,
    /// Automated Benchmark trigger, and live FPS/frame-time telemetry.
    /// Owned by Member 5 (HUD, Scene Auto-Builder &amp; Verification).
    /// </summary>
    public class GardenHUD : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private ProceduralPlantMesh proceduralMesh;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private GardenInteractionController interactionController;
        [SerializeField] private GardenAudioManager audioManager;
        [SerializeField] private BenchmarkRunner benchmarkRunner;

        private Rect leftPanelRect;
        private Rect rightPanelRect;
        private Rect bottomToastRect;

        private GUIStyle panelStyle;
        private GUIStyle headerStyle;
        private GUIStyle subHeaderStyle;
        private GUIStyle labelStyle;
        private GUIStyle smallMutedStyle;
        private GUIStyle badgeStyle;
        private GUIStyle buttonStyle;
        private GUIStyle activeButtonStyle;
        private Texture2D whiteTex;
        private bool stylesInitialized;

        private void Awake()
        {
            ResolveReferences();
            if (interactionController != null)
            {
                interactionController.RegisterPointerOverUICheck(IsPointerOverHUD);
            }
        }

        private void OnDestroy()
        {
            if (whiteTex != null)
            {
                Destroy(whiteTex);
            }
        }

        public void ConfigureLinks(
            PlantSimulation targetSimulation,
            ProceduralPlantMesh targetMesh,
            DayNightCycle targetDayNight,
            GardenInteractionController targetInteraction,
            GardenAudioManager targetAudio,
            BenchmarkRunner targetBenchmark)
        {
            simulation = targetSimulation;
            proceduralMesh = targetMesh;
            dayNightCycle = targetDayNight;
            interactionController = targetInteraction;
            audioManager = targetAudio;
            benchmarkRunner = targetBenchmark;

            if (interactionController != null)
            {
                interactionController.RegisterPointerOverUICheck(IsPointerOverHUD);
            }
        }

        /// <summary>
        /// Checks whether a screen-space pointer position lies over any HUD panel
        /// so UI clicks never pass through as world raycasts.
        /// </summary>
        public bool IsPointerOverHUD(Vector2 screenPosition)
        {
            Vector2 guiPos = new Vector2(screenPosition.x, Screen.height - screenPosition.y);
            return leftPanelRect.Contains(guiPos)
                   || rightPanelRect.Contains(guiPos)
                   || bottomToastRect.Contains(guiPos);
        }

        private void OnGUI()
        {
            ResolveReferences();
            EnsureStyles();

            const float margin = 14f;
            float leftWidth = Mathf.Min(320f, Screen.width * 0.34f);
            float rightWidth = Mathf.Min(310f, Screen.width * 0.33f);

            leftPanelRect = new Rect(margin, margin, leftWidth, Mathf.Min(545f, Screen.height - margin * 2f));
            rightPanelRect = new Rect(Screen.width - rightWidth - margin, margin, rightWidth, Mathf.Min(545f, Screen.height - margin * 2f));
            bottomToastRect = new Rect(margin, Screen.height - 44f, Screen.width - margin * 2f, 32f);

            DrawTelemetryPanel(leftPanelRect);
            DrawControlPanel(rightPanelRect);
            DrawStatusBar(bottomToastRect);
        }

        private void DrawTelemetryPanel(Rect area)
        {
            GUI.Box(area, GUIContent.none, panelStyle);
            GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, area.height - 20f));

            GUILayout.Label("VIRTUAL PLANT CARETAKER", headerStyle);
            GUILayout.Label("Topic 02  •  Procedural Botany Simulation", smallMutedStyle);
            GUILayout.Space(8f);

            if (simulation != null)
            {
                // Stage & Mode Badges
                GUILayout.BeginHorizontal();
                DrawBadge($"STAGE: {simulation.CurrentState.ToString().ToUpperInvariant()}", GetStateColor(simulation.CurrentState));
                GUILayout.Space(6f);
                DrawBadge(simulation.UseBaselineMode ? "BASELINE" : "PROPOSED ODE",
                    simulation.UseBaselineMode ? new Color(0.75f, 0.45f, 0.18f) : new Color(0.18f, 0.56f, 0.36f));
                GUILayout.EndHorizontal();

                GUILayout.Space(10f);
                GUILayout.Label("BIOLOGICAL & ENVIRONMENTAL STATE", subHeaderStyle);
                GUILayout.Space(4f);

                PlantConfig cfg = simulation.Config;
                DrawMeterBar("Moisture M(t)", simulation.Moisture, new Color(0.22f, 0.64f, 0.96f),
                    cfg != null ? cfg.moistureOptimalMin : 0.35f, cfg != null ? cfg.moistureOptimalMax : 0.75f);
                DrawMeterBar("Light Exposure L(t)", simulation.LightExposure, new Color(0.98f, 0.78f, 0.22f),
                    cfg != null ? cfg.lightOptimalMin : 0.35f, cfg != null ? cfg.lightOptimalMax : 0.95f);
                DrawMeterBar("Nutrients N(t)", simulation.Nutrients, new Color(0.55f, 0.82f, 0.32f),
                    cfg != null ? cfg.nutrientOptimalMin : 0.30f, cfg != null ? cfg.nutrientOptimalMax : 0.85f);
                DrawMeterBar("Health H(t)", simulation.Health, Color.Lerp(new Color(0.88f, 0.28f, 0.24f), new Color(0.22f, 0.80f, 0.40f), simulation.Health),
                    0.50f, 1.0f);
                DrawMeterBar($"Growth G(t) [{simulation.Growth:F2}]", simulation.NormalizedGrowth, new Color(0.84f, 0.42f, 0.78f),
                    0f, 1f);

                GUILayout.Space(8f);
                GUILayout.Label("ENVIRONMENT & RUNTIME TELEMETRY", subHeaderStyle);
                GUILayout.Space(3f);

                if (dayNightCycle != null)
                {
                    string lampState = dayNightCycle.GrowLampEnabled ? "ON" : "OFF";
                    GUILayout.Label($"Clock: {dayNightCycle.GetFormattedTime()}  |  Lamp: {lampState}", labelStyle);
                }

                float fps = benchmarkRunner != null ? benchmarkRunner.LiveFps : (1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime));
                float frameMs = benchmarkRunner != null ? benchmarkRunner.LiveFrameTimeMs : Time.unscaledDeltaTime * 1000f;
                GUILayout.Label($"Performance: {fps:F1} FPS  ({frameMs:F2} ms/frame)", labelStyle);

                if (proceduralMesh != null)
                {
                    GUILayout.Label($"Procedural Mesh: {proceduralMesh.VertexCount} verts  |  {proceduralMesh.TriangleCount} tris  |  {proceduralMesh.ActiveLeafCount} leaves", smallMutedStyle);
                }

                if (interactionController != null)
                {
                    GUILayout.Label($"Interactions: {interactionController.SuccessfulInteractions}/{interactionController.TotalInteractionAttempts} ({interactionController.InteractionSuccessRate * 100f:F0}% success)", smallMutedStyle);
                }

                // Recent FSM Transition Log
                GUILayout.Space(8f);
                GUILayout.Label("RECENT FSM TRANSITIONS", subHeaderStyle);
                IReadOnlyList<StateTransitionRecord> log = simulation.TransitionLog;
                if (log.Count == 0)
                {
                    GUILayout.Label("No transitions yet — care for plant or speed up time.", smallMutedStyle);
                }
                else
                {
                    int start = Mathf.Max(0, log.Count - 4);
                    for (int i = log.Count - 1; i >= start; i--)
                    {
                        StateTransitionRecord rec = log[i];
                        GUILayout.Label($"• t={rec.simulationTime:F0}s: {rec.fromState} → {rec.toState}", smallMutedStyle);
                    }
                }
            }

            GUILayout.EndArea();
        }

        private void DrawControlPanel(Rect area)
        {
            GUI.Box(area, GUIContent.none, panelStyle);
            GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 10f, area.width - 24f, area.height - 20f));

            GUILayout.Label("CARE CONTROLS & BENCHMARK", headerStyle);
            GUILayout.Space(8f);

            // 1. Simulation Time-Scale
            GUILayout.Label("SIMULATION TIME-SCALE", subHeaderStyle);
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            float[] presets = simulation != null && simulation.Config != null && simulation.Config.timeScalePresets != null && simulation.Config.timeScalePresets.Length > 0
                ? simulation.Config.timeScalePresets
                : new[] { 1f, 10f, 60f };

            for (int i = 0; i < presets.Length; i++)
            {
                float preset = presets[i];
                bool isActive = simulation != null && !simulation.IsPaused && Mathf.Approximately(simulation.TimeScale, preset);
                if (GUILayout.Button($"{preset:0}x", isActive ? activeButtonStyle : buttonStyle, GUILayout.Height(28f)))
                {
                    if (simulation != null)
                    {
                        simulation.SetPaused(false);
                        simulation.SetTimeScale(preset);
                    }
                }
            }

            bool paused = simulation != null && simulation.IsPaused;
            if (GUILayout.Button(paused ? "Resume" : "Pause", paused ? activeButtonStyle : buttonStyle, GUILayout.Height(28f)))
            {
                simulation?.SetPaused(!paused);
            }
            GUILayout.EndHorizontal();

            // 2. Care Tools
            GUILayout.Space(10f);
            GUILayout.Label("CARE TOOLS (Click Plant or Press Space)", subHeaderStyle);
            GUILayout.Space(3f);

            CareTool currentTool = interactionController != null ? interactionController.ActiveTool : CareTool.Water;

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("1: Water", currentTool == CareTool.Water ? activeButtonStyle : buttonStyle, GUILayout.Height(30f)))
            {
                interactionController?.SelectTool(CareTool.Water);
            }
            if (GUILayout.Button("2: Fertilize", currentTool == CareTool.Fertilize ? activeButtonStyle : buttonStyle, GUILayout.Height(30f)))
            {
                interactionController?.SelectTool(CareTool.Fertilize);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("3: Prune", currentTool == CareTool.Prune ? activeButtonStyle : buttonStyle, GUILayout.Height(30f)))
            {
                interactionController?.SelectTool(CareTool.Prune);
            }
            bool lampOn = dayNightCycle != null && dayNightCycle.GrowLampEnabled;
            if (GUILayout.Button(lampOn ? "4: Lamp (ON)" : "4: Lamp (OFF)", lampOn ? activeButtonStyle : buttonStyle, GUILayout.Height(30f)))
            {
                interactionController?.PerformToolAction(CareTool.ToggleGrowLamp);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            if (GUILayout.Button($"Apply Active Tool Now ({currentTool})", activeButtonStyle, GUILayout.Height(32f)))
            {
                interactionController?.PerformToolAction(currentTool);
            }

            // 3. Model Comparison Toggle
            GUILayout.Space(12f);
            GUILayout.Label("EVALUATION MODEL MODE", subHeaderStyle);
            GUILayout.Space(3f);
            if (simulation != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Proposed Model", !simulation.UseBaselineMode ? activeButtonStyle : buttonStyle, GUILayout.Height(30f)))
                {
                    simulation.SetBaselineMode(false);
                }
                if (GUILayout.Button("Baseline Model", simulation.UseBaselineMode ? activeButtonStyle : buttonStyle, GUILayout.Height(30f)))
                {
                    simulation.SetBaselineMode(true);
                }
                GUILayout.EndHorizontal();
            }

            // 4. Automated Benchmark Trigger & Summary
            GUILayout.Space(12f);
            GUILayout.Label("AUTOMATED BENCHMARK HARNESS", subHeaderStyle);
            GUILayout.Space(3f);

            GUI.enabled = benchmarkRunner != null && !benchmarkRunner.IsRunning;
            if (GUILayout.Button("Run Automated Benchmark (CSV + JSON)", activeButtonStyle, GUILayout.Height(34f)))
            {
                benchmarkRunner?.RunAllScenarios();
            }
            GUI.enabled = true;

            if (benchmarkRunner != null)
            {
                GUILayout.Space(4f);
                GUILayout.Label(benchmarkRunner.LastStatusMessage, smallMutedStyle);
                if (benchmarkRunner.LastReport != null && benchmarkRunner.LastReport.scenarios.Count > 0)
                {
                    GUILayout.Space(2f);
                    for (int i = 0; i < benchmarkRunner.LastReport.scenarios.Count; i++)
                    {
                        BenchmarkScenarioResult r = benchmarkRunner.LastReport.scenarios[i];
                        string mark = r.stateVerificationPassed ? "PASS" : "FAIL";
                        GUILayout.Label($"[{mark}] {r.scenarioName}: {r.finalState} (H={r.finalHealth:F2}, G={r.finalGrowth:F2})", smallMutedStyle);
                    }
                }
            }

            // 5. Utilities
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset Plant", buttonStyle, GUILayout.Height(26f)))
            {
                simulation?.ResetSimulation(true);
                dayNightCycle?.ResetClock(9.5f);
                interactionController?.ResetTelemetry();
            }
            bool muted = audioManager != null && audioManager.IsMuted;
            if (GUILayout.Button(muted ? "Unmute Audio" : "Mute Audio", buttonStyle, GUILayout.Height(26f)))
            {
                audioManager?.ToggleMute();
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        private void DrawStatusBar(Rect area)
        {
            GUI.Box(area, GUIContent.none, panelStyle);
            string feedback = interactionController != null
                ? interactionController.LastFeedbackMessage
                : "Virtual Plant Caretaker Ready.";
            string controlsHint = "Controls: Left-Click Plant/Pot = Care  |  Right-Drag / Q,E = Orbit  |  Scroll = Zoom  |  1-4 = Tools";
            GUI.Label(new Rect(area.x + 12f, area.y + 6f, area.width - 24f, 20f), $"{feedback}    •    {controlsHint}", smallMutedStyle);
        }

        private void DrawMeterBar(string title, float value01, Color fillColor, float optMin, float optMax)
        {
            float clamped = Mathf.Clamp01(value01);
            GUILayout.BeginHorizontal();
            GUILayout.Label(title, labelStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label($"{clamped * 100f:F0}%", labelStyle);
            GUILayout.EndHorizontal();

            Rect barRect = GUILayoutUtility.GetRect(10f, 14f, GUILayout.ExpandWidth(true));
            DrawSolidRect(barRect, new Color(0.14f, 0.16f, 0.20f, 0.95f));

            // Optimal band subtle guide tint
            if (optMax > optMin)
            {
                Rect optRect = new Rect(
                    barRect.x + barRect.width * Mathf.Clamp01(optMin),
                    barRect.y,
                    barRect.width * Mathf.Clamp01(optMax - optMin),
                    barRect.height);
                DrawSolidRect(optRect, new Color(1f, 1f, 1f, 0.08f));
            }

            Rect fillRect = new Rect(barRect.x, barRect.y, barRect.width * clamped, barRect.height);
            DrawSolidRect(fillRect, fillColor);
            GUILayout.Space(5f);
        }

        private void DrawBadge(string text, Color bgColor)
        {
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = bgColor;
            GUILayout.Label(text, badgeStyle, GUILayout.Height(24f));
            GUI.backgroundColor = prev;
        }

        private void DrawSolidRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, whiteTex);
            GUI.color = prev;
        }

        private static Color GetStateColor(PlantState state)
        {
            return state switch
            {
                PlantState.Seedling => new Color(0.32f, 0.65f, 0.42f),
                PlantState.Vegetative => new Color(0.18f, 0.68f, 0.30f),
                PlantState.Budding => new Color(0.68f, 0.42f, 0.78f),
                PlantState.Blooming => new Color(0.88f, 0.30f, 0.54f),
                PlantState.Wilting => new Color(0.82f, 0.56f, 0.16f),
                PlantState.Dormant => new Color(0.62f, 0.22f, 0.20f),
                _ => Color.gray
            };
        }

        private void EnsureStyles()
        {
            if (stylesInitialized && whiteTex != null) return;

            whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            whiteTex.SetPixel(0, 0, Color.white);
            whiteTex.Apply();

            Texture2D panelTex = MakeSolidTexture(new Color(0.08f, 0.10f, 0.14f, 0.86f));
            Texture2D btnTex = MakeSolidTexture(new Color(0.19f, 0.23f, 0.29f, 0.95f));
            Texture2D btnHoverTex = MakeSolidTexture(new Color(0.26f, 0.32f, 0.40f, 0.98f));
            Texture2D activeBtnTex = MakeSolidTexture(new Color(0.16f, 0.55f, 0.38f, 0.98f));

            panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = panelTex }
            };

            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.97f, 1.0f) }
            };

            subHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.66f, 0.78f, 0.88f) }
            };

            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = new Color(0.92f, 0.94f, 0.96f) }
            };

            smallMutedStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                wordWrap = true,
                normal = { textColor = new Color(0.74f, 0.79f, 0.85f) }
            };

            badgeStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = whiteTex, textColor = Color.white }
            };

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                normal = { background = btnTex, textColor = Color.white },
                hover = { background = btnHoverTex, textColor = Color.white },
                active = { background = activeBtnTex, textColor = Color.white }
            };

            activeButtonStyle = new GUIStyle(buttonStyle)
            {
                normal = { background = activeBtnTex, textColor = Color.white },
                hover = { background = activeBtnTex, textColor = Color.white }
            };

            stylesInitialized = true;
        }

        private static Texture2D MakeSolidTexture(Color col)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, col);
            tex.Apply();
            return tex;
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (proceduralMesh == null) proceduralMesh = FindAnyObjectByType<ProceduralPlantMesh>();
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            if (interactionController == null) interactionController = FindAnyObjectByType<GardenInteractionController>();
            if (audioManager == null) audioManager = FindAnyObjectByType<GardenAudioManager>();
            if (benchmarkRunner == null) benchmarkRunner = FindAnyObjectByType<BenchmarkRunner>();
        }
    }
}
