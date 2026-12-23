using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Evaluation;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace VirtualPlantCaretaker.UI
{
    /// <summary>
    /// Professional, responsive uGUI Canvas botanical monitoring dashboard for Virtual Plant Caretaker.
    /// Phase 6 design:
    /// - Deep Forest / Emerald / Sage / Warm Ivory / Terracotta / Amber / Critical Red palette.
    /// - Responsive CanvasScaler + compact-layout adaptation (586x501 through 1920x1080) and
    ///   collapsible Telemetry / Controls drawers preserving maximum 3D plant visibility.
    /// - Live M(t), L(t), N(t), H(t), G(t) bars with PlantConfig optimal-band markers, explicit
    ///   unclamped G(t)/G_max readout, and non-color-only text status tags (OPT/LOW/HIGH/CRIT).
    /// - A+ live scrolling M(t) &amp; H(t) mini-graph using a single pre-allocated Texture2D buffer.
    /// - Split-Viewport comparison overlay (Proposed Left vs. Baseline Right) with synchronized care.
    /// - Live RuntimeProfiler telemetry (FPS, frame time, P95, 1% low, verts/tris, LOD, GPU ms).
    /// - Accurate IsPointerOverHUD(Vector2) hit-testing wired to Member 3's interaction guard.
    /// Owned by Member 5 (Evaluation, Split-Viewport, HUD &amp; Scene Auto-Builder).
    /// </summary>
    public class GardenHUD : MonoBehaviour
    {
        // Botanical Color Palette (readonly static structs are Unity 6.7 safe; no mutable static fields)
        private static Color Hex(byte r, byte g, byte b, byte a = 255) => new Color32(r, g, b, a);

        private const int GraphWidth = 192;
        private const int GraphHeight = 56;
        private const int GraphHistoryCapacity = 96;
        private const float GraphSampleIntervalSeconds = 0.5f;
        private const float UiRefreshIntervalSeconds = 0.12f;

        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private ProceduralPlantMesh proceduralMesh;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private GardenInteractionController interactionController;
        [SerializeField] private GardenAudioManager audioManager;
        [SerializeField] private BenchmarkRunner benchmarkRunner;
        [SerializeField] private RuntimeProfiler runtimeProfiler;
        [SerializeField] private SplitViewportController splitViewportController;

        // Runtime Canvas hierarchy (owned & destroyed cleanly on OnDestroy)
        private GameObject canvasRootObj;
        private Canvas hudCanvas;
        private CanvasScaler canvasScaler;
        private GraphicRaycaster hudRaycaster;
        private Font uiFont;

        // Main panel RectTransforms & adaptive layout refs
        private RectTransform headerRect;
        private RectTransform leftPanelRect;
        private RectTransform rightPanelRect;
        private RectTransform splitOverlayRect;
        private RectTransform splitDividerRect;
        private RectTransform bottomStatusRect;
        private ScrollRect leftScrollRect;
        private ScrollRect rightScrollRect;
        private VerticalLayoutGroup leftContentVlg;
        private VerticalLayoutGroup rightContentVlg;
        private readonly List<LayoutElement> meterBoxLayoutElements = new List<LayoutElement>(5);
        private readonly List<LayoutElement> sectionHeaderLayoutElements = new List<LayoutElement>(10);
        private LayoutElement miniGraphLayoutElement;
        private LayoutElement transitionsLayoutElement;
        private LayoutElement perfGpuLayoutElement;
        private HorizontalLayoutGroup headerHlg;
        private LayoutElement headerTitleLe;
        private LayoutElement headerClockLe;
        private LayoutElement headerStateBadgeLe;
        private LayoutElement headerModelBadgeLe;
        private LayoutElement leftToggleBtnLe;
        private LayoutElement rightToggleBtnLe;
        private LayoutElement menuBtnLe;

        private bool leftCollapsed;
        private bool rightCollapsed;
        private bool compactModeActive;
        private int lastScreenW;
        private int lastScreenH;
        private bool wasSplitActive;
        private float lastUiRefreshTime = -1f;

        // Header widgets
        private Text headerPlantMetaText;
        private Text headerStateBadgeText;
        private Image headerStateBadgeBg;
        private Text headerModelBadgeText;
        private Image headerModelBadgeBg;
        private Text headerClockText;
        private Text leftToggleBtnText;
        private Text rightToggleBtnText;

        // Biological meter widgets
        private MeterWidgets meterM;
        private MeterWidgets meterL;
        private MeterWidgets meterN;
        private MeterWidgets meterH;
        private MeterWidgets meterG;

        // Mini-graph widgets (reusable single Texture2D, zero per-frame alloc)
        private RawImage miniGraphImage;
        private Texture2D miniGraphTex;
        private Color32[] graphPixels;
        private readonly float[] graphMoistureHistory = new float[GraphHistoryCapacity];
        private readonly float[] graphHealthHistory = new float[GraphHistoryCapacity];
        private int graphSampleCount;
        private int graphWriteIndex;
        private float lastGraphSampleTime = -1f;

        // Performance & Transition widgets
        private Text perfPrimaryText;
        private Text perfSecondaryText;
        private Text perfGpuGeomText;
        private Text transitionsText;

        // Care, Simulation, Comparison & Benchmark widgets
        private Button[] speedButtons = new Button[3];
        private Image[] speedButtonBgs = new Image[3];
        private Button pauseButton;
        private Image pauseButtonBg;
        private Text pauseButtonText;

        private Button waterBtn, fertBtn, pruneBtn, lampBtn, applyToolBtn;
        private Image waterBtnBg, fertBtnBg, pruneBtnBg, lampBtnBg;
        private Text lampBtnText, applyToolBtnText;

        private Button proposedBtn, baselineBtn, splitBtn;
        private Image proposedBtnBg, baselineBtnBg, splitBtnBg;
        private Text splitBtnText;

        private Button weatherBtn, solverBtn, saveBtn, loadBtn, camModeBtn;
        private Image weatherBtnBg, solverBtnBg, camModeBtnBg;
        private Text weatherBtnText, solverBtnText, camModeBtnText;

        private Button runBenchBtn, runScalingBtn, cancelBenchBtn;
        private Text benchStatusText;

        // Split-view overlay widgets
        private Text splitLeftStatsText;
        private Text splitRightStatsText;

        // Bottom status bar widget
        private Text bottomStatusText;
        private string localStatusOverride = string.Empty;
        private float localStatusExpireTime;

        private struct MeterWidgets
        {
            public Text valueText;
            public Text tagText;
            public Image tagBg;
            public RectTransform fillRect;
            public Image fillImg;
            public RectTransform optBandRect;
        }

        public bool IsCompactLayout => compactModeActive;
        public bool IsLeftPanelCollapsed => leftCollapsed;
        public bool IsRightPanelCollapsed => rightCollapsed;
        public bool HasValidRuntimeServices => runtimeProfiler != null && splitViewportController != null && simulation != null;
        public Canvas HudCanvas => hudCanvas;
        public CanvasScaler HudCanvasScaler => canvasScaler;

        private void Awake()
        {
            ResolveReferences();
            BuildCanvasDashboard();
            RegisterInteractionGuard();
        }

        private void Start()
        {
            if (Application.isPlaying && (runtimeProfiler == null || splitViewportController == null))
            {
                Member5RuntimeBootstrap.EnsureInitialized();
            }
            ResolveReferences();
            RegisterInteractionGuard();
            ApplyResponsiveLayout(force: true);
            RefreshUiNow();
        }

        private void HandlePlantSelected(PlantSimulation selected)
        {
            if (selected == null) return;
            simulation = selected;
            proceduralMesh = selected.GetComponent<ProceduralPlantMesh>();
            graphSampleCount = 0;
            graphWriteIndex = 0;
            RecordMiniGraphSample();
            RefreshUiNow();
        }

        private void HandleInteractionLogged(InteractionEvent evt)
        {
            if (!string.IsNullOrEmpty(evt.feedbackMessage))
            {
                SetLocalStatus($"{evt.feedbackMessage} ({evt.latencyMs:F2} ms)");
            }
            RefreshUiNow();
        }

        private void OnDestroy()
        {
            if (interactionController != null)
            {
                interactionController.OnPlantSelected -= HandlePlantSelected;
                interactionController.OnInteractionLogged -= HandleInteractionLogged;
            }
            if (miniGraphTex != null)
            {
                Destroy(miniGraphTex);
                miniGraphTex = null;
            }
            if (canvasRootObj != null)
            {
                Destroy(canvasRootObj);
                canvasRootObj = null;
            }
        }

        /// <summary>
        /// Preserves exact legacy 6-argument public signature used by GardenSceneBuilder and existing callers.
        /// </summary>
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
            RegisterInteractionGuard();
        }

        /// <summary>
        /// Wires Phase 3 RuntimeProfiler and Phase 5 SplitViewportController into the dashboard.
        /// </summary>
        public void ConfigureExtendedLinks(RuntimeProfiler targetProfiler, SplitViewportController targetSplit)
        {
            runtimeProfiler = targetProfiler;
            splitViewportController = targetSplit;
            RegisterInteractionGuard();
        }

        public void SetPanelsCollapsed(bool collapseLeft, bool collapseRight)
        {
            leftCollapsed = collapseLeft;
            rightCollapsed = collapseRight;
            ApplyResponsiveLayout(force: true);
            Canvas.ForceUpdateCanvases();
            ClipperRegistry.instance.Cull();
        }

        /// <summary>
        /// Accurate screen-space UI hit test wired to Member 3's GardenInteractionController so
        /// clicking any visible HUD control never falls through to 3D world raycasting.
        /// </summary>
        public bool IsPointerOverHUD(Vector2 screenPosition)
        {
            if (MainMenuOverlay.IsMenuOpen) return true;
            if (hudCanvas == null || !hudCanvas.isActiveAndEnabled) return false;
            if (ContainsScreenPoint(headerRect, screenPosition)) return true;
            if (ContainsScreenPoint(leftPanelRect, screenPosition)) return true;
            if (ContainsScreenPoint(rightPanelRect, screenPosition)) return true;
            if (ContainsScreenPoint(splitOverlayRect, screenPosition)) return true;
            if (ContainsScreenPoint(bottomStatusRect, screenPosition)) return true;
            return false;
        }

        /// <summary>
        /// Returns screen-space bounding boxes of all currently visible HUD panels for automated
        /// layout overlap and clipping verification.
        /// </summary>
        public Dictionary<string, Rect> GetVisiblePanelScreenRects()
        {
            Dictionary<string, Rect> map = new Dictionary<string, Rect>(5);
            AddScreenRect(map, "Header", headerRect);
            AddScreenRect(map, "LeftPanel", leftPanelRect);
            AddScreenRect(map, "RightPanel", rightPanelRect);
            AddScreenRect(map, "SplitOverlay", splitOverlayRect);
            AddScreenRect(map, "BottomStatus", bottomStatusRect);
            return map;
        }

        /// <summary>
        /// Forces responsive layout recomputation for a specified viewport size (used by
        /// automated multi-resolution validation harness). Passing 0 restores live Screen dimensions.
        /// </summary>
        public void ApplyResponsiveLayoutForResolution(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                ApplyResponsiveLayout(force: true);
                return;
            }
            ApplyResponsiveLayoutInternal(width, height);
            Canvas.ForceUpdateCanvases();
            ClipperRegistry.instance.Cull();
        }

        [Serializable]
        public struct HudButtonValidationRecord
        {
            public string resolution;
            public string renderSource;
            public string uiMode;
            public string panelState;
            public string buttonName;
            public string label;
            public bool interactable;
            public bool insideScrollRect;
            public string initialVisibility;
            public bool scrolledToTest;
            public float xMin;
            public float yMin;
            public float xMax;
            public float yMax;
            public int hudGuardPassed;
            public int raycastPassed;
            public int pointsTested;
            public string topHitObject;
            public string status;
            public string notes;
        }

        [Serializable]
        public class HudDetailedValidationResult
        {
            public string resolution;
            public string renderSource;
            public bool isRealGameViewRender;
            public string uiMode;
            public string panelState;
            public bool compactMode;
            public int visiblePanelCount;
            public int overlapCount;
            public int panelClippingCount;
            public int textClippingCount;
            public bool leftTelemetryFitsWithoutScroll;
            public bool center3DUnobstructed;
            public int enabledButtonsTotal;
            public int enabledButtonsPassed;
            public int enabledButtonsFailed;
            public int disabledButtonsCount;
            public int scrolledButtonsVerified;
            public int hitChecksPassed;
            public int hitChecksTotal;
            public string overlaps;
            public string panelClipping;
            public string textClipping;
            public string dispatchedClicks;
            public List<HudButtonValidationRecord> buttons = new List<HudButtonValidationRecord>();
        }

        /// <summary>
        /// Runs comprehensive machine-readable layout, overlap, panel/text clipping, and genuine
        /// EventSystem + GraphicRaycaster per-button validation (including ScrollRect awareness,
        /// auto-scroll verification for scrolled controls, and explicit DISABLED_NOT_APPLICABLE
        /// classification for pending M1/M4 controls).
        /// </summary>
        public HudDetailedValidationResult RunDetailedLayoutValidation(
            bool isRealGameViewRender,
            int viewportWidth,
            int viewportHeight,
            bool dispatchSafeButtonClicks)
        {
            Canvas.ForceUpdateCanvases();
            if (leftScrollRect != null) leftScrollRect.verticalNormalizedPosition = 1f;
            if (rightScrollRect != null) rightScrollRect.verticalNormalizedPosition = 1f;
            Canvas.ForceUpdateCanvases();
            ClipperRegistry.instance.Cull();

            bool splitActive = splitViewportController != null && splitViewportController.IsSplitActive;
            string uiMode = splitActive ? "Split" : "Single";
            string panelState = (leftCollapsed && rightCollapsed)
                ? "Collapsed"
                : ((!leftCollapsed && !rightCollapsed) ? "Expanded" : $"L:{(leftCollapsed ? "Off" : "On")}_R:{(rightCollapsed ? "Off" : "On")}");
            string resLabel = $"{viewportWidth}x{viewportHeight}";
            string renderSource = isRealGameViewRender ? "RealGameView" : "OffscreenRenderTexture";

            Dictionary<string, Rect> panels = GetVisiblePanelScreenRects();
            List<string> overlaps = new List<string>();
            List<string> panelClipping = new List<string>();
            List<string> textClipping = new List<string>();
            List<string> dispatched = new List<string>();

            // 1. Panel-vs-panel overlap & viewport bounds check
            List<KeyValuePair<string, Rect>> pList = new List<KeyValuePair<string, Rect>>(panels);
            for (int i = 0; i < pList.Count; i++)
            {
                Rect r = pList[i].Value;
                if (r.xMin < -2f || r.yMin < -2f || r.xMax > viewportWidth + 2f || r.yMax > viewportHeight + 2f)
                {
                    panelClipping.Add($"Panel:{pList[i].Key}({r.xMin:F1},{r.yMin:F1},{r.xMax:F1},{r.yMax:F1})");
                }
                for (int j = i + 1; j < pList.Count; j++)
                {
                    if (pList[i].Value.Overlaps(pList[j].Value))
                    {
                        overlaps.Add($"{pList[i].Key}<->{pList[j].Key}");
                    }
                }
            }

            // 2. Check whether LeftTelemetryPanel (including RECENT FSM TRANSITIONS) fits cleanly without clipping
            bool leftFitsWithoutScroll = true;
            if (leftScrollRect != null && leftPanelRect != null && leftPanelRect.gameObject.activeInHierarchy)
            {
                float contentH = leftScrollRect.content != null ? leftScrollRect.content.rect.height : 0f;
                float vpH = leftScrollRect.viewport != null ? leftScrollRect.viewport.rect.height : 0f;
                leftFitsWithoutScroll = contentH <= vpH + 2.5f;
                if (!leftFitsWithoutScroll && !splitActive)
                {
                    textClipping.Add($"LeftTelemetryScrollOverflow(content={contentH:F1}>viewport={vpH:F1})");
                }
            }

            // 3. Check actual visible Text components for vertical clipping
            Text[] allTexts = canvasRootObj != null
                ? canvasRootObj.GetComponentsInChildren<Text>(false)
                : Array.Empty<Text>();
            for (int i = 0; i < allTexts.Length; i++)
            {
                Text t = allTexts[i];
                if (t == null || !t.gameObject.activeInHierarchy || string.IsNullOrEmpty(t.text)) continue;
                RectTransform trt = t.GetComponent<RectTransform>();
                if (trt == null) continue;
                Rect sr = GetScreenRect(trt);
                if (sr.width < 1f || sr.height < 1f) continue;

                ScrollRect parentScroll = t.GetComponentInParent<ScrollRect>();
                if (parentScroll != null && parentScroll.viewport != null)
                {
                    Rect vpRect = GetScreenRect(parentScroll.viewport);
                    // Only flag text inside a scroll viewport if it's partially clipped at top/bottom AND not intentionally scrollable in Split mode
                    bool fullyOutside = sr.yMax <= vpRect.yMin + 1f || sr.yMin >= vpRect.yMax - 1f;
                    if (!fullyOutside && !splitActive && (sr.yMin < vpRect.yMin - 2f || sr.yMax > vpRect.yMax + 2f))
                    {
                        textClipping.Add($"TextClippedByViewport:{t.name}(y=[{sr.yMin:F1},{sr.yMax:F1}] vs vp=[{vpRect.yMin:F1},{vpRect.yMax:F1}])");
                    }
                }
                else
                {
                    if (sr.xMin < -2f || sr.xMax > viewportWidth + 2f || sr.yMin < -2f || sr.yMax > viewportHeight + 2f)
                    {
                        textClipping.Add($"TextOutsideViewport:{t.name}({sr.xMin:F1},{sr.yMin:F1},{sr.xMax:F1},{sr.yMax:F1})");
                    }
                }
            }

            // 4. Real EventSystem + GraphicRaycaster per-button verification (with ScrollRect awareness)
            Button[] allButtons = canvasRootObj != null
                ? canvasRootObj.GetComponentsInChildren<Button>(false)
                : Array.Empty<Button>();
            List<HudButtonValidationRecord> btnRecords = new List<HudButtonValidationRecord>(allButtons.Length);
            List<RaycastResult> raycastResults = new List<RaycastResult>(16);

            int enabledTotal = 0;
            int enabledPassed = 0;
            int enabledFailed = 0;
            int disabledCount = 0;
            int scrolledVerified = 0;
            int hitChecksPassed = 0;
            int hitChecksTotal = 0;

            for (int i = 0; i < allButtons.Length; i++)
            {
                Button b = allButtons[i];
                if (b == null || !b.gameObject.activeInHierarchy) continue;
                RectTransform brt = b.GetComponent<RectTransform>();
                if (brt == null) continue;

                Text lblTxt = b.GetComponentInChildren<Text>(true);
                string btnLabel = lblTxt != null ? lblTxt.text : b.name;
                ScrollRect parentScroll = b.GetComponentInParent<ScrollRect>();
                bool inScroll = parentScroll != null && parentScroll.viewport != null && parentScroll.content != null;
                float savedScrollPos = inScroll ? parentScroll.verticalNormalizedPosition : 1f;

                Rect br = GetScreenRect(brt);
                string initVis = "VISIBLE";
                bool scrolledToTest = false;

                if (inScroll)
                {
                    Rect vpRect = GetScreenRect(parentScroll.viewport);
                    bool fullyInside = br.yMin >= vpRect.yMin - 1.5f && br.yMax <= vpRect.yMax + 1.5f;
                    bool fullyOutside = br.yMax <= vpRect.yMin + 1.5f || br.yMin >= vpRect.yMax - 1.5f;
                    if (!fullyInside)
                    {
                        initVis = fullyOutside ? "SCROLLED_OUT_OF_VIEW" : "PARTIALLY_CLIPPED_IN_SCROLL";
                        // Scroll the parent ScrollRect so the button enters its visible viewport cleanly
                        if (ScrollButtonIntoViewport(parentScroll, brt))
                        {
                            scrolledToTest = true;
                            Canvas.ForceUpdateCanvases();
                            ClipperRegistry.instance.Cull();
                            br = GetScreenRect(brt);
                        }
                    }
                }
                else if (br.xMin < -2f || br.xMax > viewportWidth + 2f || br.yMin < -2f || br.yMax > viewportHeight + 2f)
                {
                    initVis = "CLIPPED_BY_VIEWPORT";
                }

                // Disabled buttons (e.g. pending M1/M4 controls or idle Cancel) are explicitly marked NOT_APPLICABLE
                if (!b.interactable)
                {
                    disabledCount++;
                    bool inBounds = br.width >= 1f && br.height >= 1f && br.xMin >= -2f && br.xMax <= viewportWidth + 2f;
                    btnRecords.Add(new HudButtonValidationRecord
                    {
                        resolution = resLabel,
                        renderSource = renderSource,
                        uiMode = uiMode,
                        panelState = panelState,
                        buttonName = b.name,
                        label = btnLabel,
                        interactable = false,
                        insideScrollRect = inScroll,
                        initialVisibility = initVis,
                        scrolledToTest = scrolledToTest,
                        xMin = br.xMin,
                        yMin = br.yMin,
                        xMax = br.xMax,
                        yMax = br.yMax,
                        hudGuardPassed = 0,
                        raycastPassed = 0,
                        pointsTested = 0,
                        topHitObject = "N/A_DISABLED",
                        status = inBounds ? "DISABLED_NOT_APPLICABLE" : "FAIL_DISABLED_CLIPPED",
                        notes = b.name.EndsWith("NA", StringComparison.Ordinal)
                            ? "Pending teammate integration (explicitly disabled with UI explanation)."
                            : "Contextually disabled in current state."
                    });
                    if (inScroll && scrolledToTest)
                    {
                        parentScroll.verticalNormalizedPosition = savedScrollPos;
                        Canvas.ForceUpdateCanvases();
                    }
                    continue;
                }

                enabledTotal++;
                float insetX = Mathf.Min(3f, br.width * 0.2f);
                float insetY = Mathf.Min(3f, br.height * 0.2f);
                Vector2[] pts =
                {
                    br.center,
                    new Vector2(br.xMin + insetX, br.center.y),
                    new Vector2(br.xMax - insetX, br.center.y),
                    new Vector2(br.center.x, br.yMin + insetY),
                    new Vector2(br.center.x, br.yMax - insetY)
                };

                int guardPass = 0;
                int rayPass = 0;
                string lastTopHit = "none";

                for (int p = 0; p < pts.Length; p++)
                {
                    hitChecksTotal++;
                    bool guardOk = IsPointerOverHUD(pts[p]);
                    if (guardOk) guardPass++;

                    bool rayOk = false;
                    if (hudRaycaster != null && EventSystem.current != null)
                    {
                        raycastResults.Clear();
                        PointerEventData ped = new PointerEventData(EventSystem.current) { position = pts[p] };
                        hudRaycaster.Raycast(ped, raycastResults);
                        if (raycastResults.Count > 0)
                        {
                            GameObject topGo = raycastResults[0].gameObject;
                            lastTopHit = topGo != null ? topGo.name : "null";
                            if (topGo != null && (topGo == b.gameObject || topGo.transform.IsChildOf(b.transform)))
                            {
                                rayOk = true;
                            }
                        }
                    }
                    else
                    {
                        rayOk = guardOk;
                    }

                    if (rayOk) rayPass++;
                    if (guardOk && rayOk) hitChecksPassed++;
                }

                bool btnPassed = guardPass == pts.Length && rayPass == pts.Length
                                 && br.xMin >= -2f && br.xMax <= viewportWidth + 2f
                                 && br.yMin >= -2f && br.yMax <= viewportHeight + 2f;

                if (btnPassed)
                {
                    enabledPassed++;
                    if (scrolledToTest) scrolledVerified++;
                }
                else
                {
                    enabledFailed++;
                }

                btnRecords.Add(new HudButtonValidationRecord
                {
                    resolution = resLabel,
                    renderSource = renderSource,
                    uiMode = uiMode,
                    panelState = panelState,
                    buttonName = b.name,
                    label = btnLabel,
                    interactable = true,
                    insideScrollRect = inScroll,
                    initialVisibility = initVis,
                    scrolledToTest = scrolledToTest,
                    xMin = br.xMin,
                    yMin = br.yMin,
                    xMax = br.xMax,
                    yMax = br.yMax,
                    hudGuardPassed = guardPass,
                    raycastPassed = rayPass,
                    pointsTested = pts.Length,
                    topHitObject = lastTopHit,
                    status = btnPassed ? (scrolledToTest ? "PASS_AFTER_SCROLL" : "PASS") : "FAIL",
                    notes = btnPassed
                        ? (scrolledToTest ? "Scrollable button brought into viewport and verified via GraphicRaycaster." : "Directly hit by GraphicRaycaster and IsPointerOverHUD.")
                        : $"guard={guardPass}/{pts.Length}, raycast={rayPass}/{pts.Length}, topHit={lastTopHit}"
                });

                if (inScroll && scrolledToTest)
                {
                    parentScroll.verticalNormalizedPosition = savedScrollPos;
                    Canvas.ForceUpdateCanvases();
                }
            }

            // 5. Unobstructed 3D plant center must return IsPointerOverHUD == false
            Vector2 center3D = new Vector2(viewportWidth * 0.5f, viewportHeight * 0.5f);
            bool centerBlocked = IsPointerOverHUD(center3D);

            // 6. Genuine uGUI PointerClick event dispatch verification on safe buttons
            if (dispatchSafeButtonClicks && EventSystem.current != null)
            {
                PointerEventData ped = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                if (fertBtn != null && fertBtn.gameObject.activeInHierarchy && interactionController != null)
                {
                    ExecuteEvents.Execute(fertBtn.gameObject, ped, ExecuteEvents.pointerClickHandler);
                    dispatched.Add($"BtnFert->ActiveTool={interactionController.ActiveTool}");
                }
                if (waterBtn != null && waterBtn.gameObject.activeInHierarchy && interactionController != null)
                {
                    ExecuteEvents.Execute(waterBtn.gameObject, ped, ExecuteEvents.pointerClickHandler);
                    dispatched.Add($"BtnWater->ActiveTool={interactionController.ActiveTool}");
                }
                if (speedButtons[1] != null && speedButtons[1].gameObject.activeInHierarchy && simulation != null)
                {
                    ExecuteEvents.Execute(speedButtons[1].gameObject, ped, ExecuteEvents.pointerClickHandler);
                    dispatched.Add($"BtnSpeed10x->TimeScale={simulation.TimeScale:F0}");
                }
                if (speedButtons[0] != null && speedButtons[0].gameObject.activeInHierarchy && simulation != null)
                {
                    ExecuteEvents.Execute(speedButtons[0].gameObject, ped, ExecuteEvents.pointerClickHandler);
                    dispatched.Add($"BtnSpeed1x->TimeScale={simulation.TimeScale:F0}");
                }
            }

            return new HudDetailedValidationResult
            {
                resolution = resLabel,
                renderSource = renderSource,
                isRealGameViewRender = isRealGameViewRender,
                uiMode = uiMode,
                panelState = panelState,
                compactMode = compactModeActive,
                visiblePanelCount = panels.Count,
                overlapCount = overlaps.Count,
                panelClippingCount = panelClipping.Count,
                textClippingCount = textClipping.Count,
                leftTelemetryFitsWithoutScroll = leftFitsWithoutScroll,
                center3DUnobstructed = !centerBlocked,
                enabledButtonsTotal = enabledTotal,
                enabledButtonsPassed = enabledPassed,
                enabledButtonsFailed = enabledFailed,
                disabledButtonsCount = disabledCount,
                scrolledButtonsVerified = scrolledVerified,
                hitChecksPassed = hitChecksPassed,
                hitChecksTotal = hitChecksTotal,
                overlaps = string.Join("; ", overlaps),
                panelClipping = string.Join("; ", panelClipping),
                textClipping = string.Join("; ", textClipping),
                dispatchedClicks = string.Join("; ", dispatched),
                buttons = btnRecords
            };
        }

        private static bool ScrollButtonIntoViewport(ScrollRect sr, RectTransform target)
        {
            if (sr == null || sr.viewport == null || sr.content == null || target == null) return false;
            float contentH = sr.content.rect.height;
            float viewportH = sr.viewport.rect.height;
            float scrollable = contentH - viewportH;
            if (scrollable <= 1f) return false;

            // Compute target center Y in content local space (pivot of content is top y=0, children go negative Y)
            Bounds b = RectTransformUtility.CalculateRelativeRectTransformBounds(sr.content, target);
            float distFromTop = -b.center.y;
            float desiredTopOffset = Mathf.Clamp(distFromTop - viewportH * 0.5f, 0f, scrollable);
            // verticalNormalizedPosition: 1 = top, 0 = bottom
            sr.verticalNormalizedPosition = Mathf.Clamp01(1f - (desiredTopOffset / scrollable));
            return true;
        }

        private static Rect GetScreenRect(RectTransform rt)
        {
            Canvas c = rt.GetComponentInParent<Canvas>();
            Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay) ? c.worldCamera : null;
            Vector3[] corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 p0 = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 p2 = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(p0.x, p2.x), Mathf.Min(p0.y, p2.y), Mathf.Max(p0.x, p2.x), Mathf.Max(p0.y, p2.y));
        }

        /// <summary>
        /// Backward-compatible JSON summary wrapper over RunDetailedLayoutValidation.
        /// </summary>
        public string RunLayoutValidationJson(
            bool isRealGameViewRender,
            int viewportWidth,
            int viewportHeight,
            bool dispatchSafeButtonClicks)
        {
            HudDetailedValidationResult r = RunDetailedLayoutValidation(isRealGameViewRender, viewportWidth, viewportHeight, dispatchSafeButtonClicks);
            return JsonUtility.ToJson(r, false);
        }

        private void Update()
        {
            if (hudCanvas == null) return;

            bool splitNow = splitViewportController != null && splitViewportController.IsSplitActive;
            if (Screen.width != lastScreenW || Screen.height != lastScreenH || splitNow != wasSplitActive)
            {
                if (splitNow && !wasSplitActive)
                {
                    // Auto-collapse side panels in split-view so both viewports remain unobstructed
                    leftCollapsed = true;
                    rightCollapsed = true;
                }
                else if (!splitNow && wasSplitActive)
                {
                    leftCollapsed = Screen.width < 760;
                    rightCollapsed = Screen.width < 760;
                }
                wasSplitActive = splitNow;
                ApplyResponsiveLayout(force: true);
            }

            if (!hudCanvas.enabled) return;

            float now = Time.unscaledTime;
            if (now - lastGraphSampleTime >= GraphSampleIntervalSeconds)
            {
                lastGraphSampleTime = now;
                RecordMiniGraphSample();
            }

            if (now - lastUiRefreshTime >= UiRefreshIntervalSeconds)
            {
                lastUiRefreshTime = now;
                RefreshUiNow();
            }
        }

        public void RefreshUiNow()
        {
            if (hudCanvas == null) return;
            if (simulation == null) ResolveReferences();

            bool splitActive = splitViewportController != null && splitViewportController.IsSplitActive;

            // 1. Header
            if (simulation != null)
            {
                string plantName = simulation.gameObject != null ? simulation.gameObject.name : "VirtualPlant";
                string speciesName = simulation.Config != null && !string.IsNullOrEmpty(simulation.Config.speciesName)
                    ? simulation.Config.speciesName
                    : (simulation.Config != null ? simulation.Config.name : "DefaultPlantConfig");
                headerPlantMetaText.text = $"{plantName} ({speciesName})  |  t = {simulation.SimulationTime:F1}s";

                PlantState st = simulation.CurrentState;
                headerStateBadgeText.text = st.ToString().ToUpperInvariant();
                headerStateBadgeBg.color = GetStateColor(st);

                if (splitActive)
                {
                    headerModelBadgeText.text = "SPLIT: PROP | BASE";
                    headerModelBadgeBg.color = Hex(0xCA, 0x79, 0x53);
                }
                else if (simulation.UseBaselineMode)
                {
                    headerModelBadgeText.text = "BASELINE MODEL";
                    headerModelBadgeBg.color = Hex(0xCA, 0x79, 0x53);
                }
                else
                {
                    headerModelBadgeText.text = "PROPOSED ODE";
                    headerModelBadgeBg.color = Hex(0x37, 0xB9, 0x82);
                }
            }

            if (dayNightCycle != null)
            {
                headerClockText.text = $"{dayNightCycle.GetFormattedTime()} | {dayNightCycle.WeatherMode} | Lamp: {(dayNightCycle.GrowLampEnabled ? "ON" : "OFF")}";
            }
            else
            {
                headerClockText.text = "Env: N/A";
            }

            leftToggleBtnText.text = leftCollapsed ? "Telemetry [+]" : "Telemetry [-]";
            rightToggleBtnText.text = rightCollapsed ? "Controls [+]" : "Controls [-]";

            // 2. Biological Telemetry
            if (simulation != null)
            {
                PlantConfig cfg = simulation.Config;
                float mMin = cfg != null ? cfg.moistureOptimalMin : 0.35f;
                float mMax = cfg != null ? cfg.moistureOptimalMax : 0.75f;
                float mCrit = cfg != null ? cfg.moistureCriticalLow : 0.18f;
                float mOver = cfg != null ? cfg.moistureOverwaterThreshold : 0.86f;

                float lMin = cfg != null ? cfg.lightOptimalMin : 0.35f;
                float lMax = cfg != null ? cfg.lightOptimalMax : 0.95f;
                float lCrit = cfg != null ? cfg.lightCriticalLow : 0.16f;

                float nMin = cfg != null ? cfg.nutrientOptimalMin : 0.30f;
                float nMax = cfg != null ? cfg.nutrientOptimalMax : 0.85f;
                float nCrit = cfg != null ? cfg.nutrientCriticalLow : 0.14f;

                float hWilt = cfg != null ? cfg.wiltingHealthThreshold : 0.42f;
                float hRec = cfg != null ? cfg.recoveryHealthThreshold : 0.50f;
                float gMax = cfg != null ? cfg.maxGrowth : 1.25f;

                UpdateMeter(meterM, simulation.Moisture, 1f, $"{simulation.Moisture:F2}", mMin, mMax,
                    simulation.Moisture < mCrit ? "CRIT-DRY" : (simulation.Moisture > mOver ? "OVERWTR" : (simulation.Moisture < mMin ? "LOW" : (simulation.Moisture > mMax ? "HIGH" : "OPT"))),
                    simulation.Moisture < mCrit || simulation.Moisture > mOver ? Hex(0xE3, 0x61, 0x61) : (simulation.Moisture >= mMin && simulation.Moisture <= mMax ? Hex(0x37, 0xB9, 0x82) : Hex(0xE6, 0xAA, 0x48)));

                UpdateMeter(meterL, simulation.LightExposure, 1f, $"{simulation.LightExposure:F2}", lMin, lMax,
                    simulation.LightExposure < lCrit ? "CRIT-LOW" : (simulation.LightExposure < lMin ? "LOW" : "OPT"),
                    simulation.LightExposure < lCrit ? Hex(0xE3, 0x61, 0x61) : (simulation.LightExposure >= lMin ? Hex(0x37, 0xB9, 0x82) : Hex(0xE6, 0xAA, 0x48)));

                UpdateMeter(meterN, simulation.Nutrients, 1f, $"{simulation.Nutrients:F2}", nMin, nMax,
                    simulation.Nutrients < nCrit ? "CRIT-LOW" : (simulation.Nutrients < nMin ? "LOW" : "OPT"),
                    simulation.Nutrients < nCrit ? Hex(0xE3, 0x61, 0x61) : (simulation.Nutrients >= nMin ? Hex(0x37, 0xB9, 0x82) : Hex(0xE6, 0xAA, 0x48)));

                UpdateMeter(meterH, simulation.Health, 1f, $"{simulation.Health:F2}", hRec, 1f,
                    simulation.Health < hWilt ? "STRESS" : (simulation.Health < hRec ? "HYST" : "HEALTHY"),
                    simulation.Health < hWilt ? Hex(0xE3, 0x61, 0x61) : (simulation.Health < hRec ? Hex(0xE6, 0xAA, 0x48) : Hex(0x37, 0xB9, 0x82)));

                // Growth explicitly displays true unclamped G(t) / G_max (never falsely clamping 1.25 to 100%)
                UpdateMeter(meterG, simulation.Growth, gMax, $"{simulation.Growth:F2}/{gMax:F2}", 0f, 1f,
                    FormatStageBadge(simulation.CurrentState),
                    GetStateColor(simulation.CurrentState));

                // Recent FSM transitions (up to 3 concise lines)
                IReadOnlyList<StateTransitionRecord> log = simulation.TransitionLog;
                if (log.Count == 0)
                {
                    transitionsText.text = "No FSM transitions yet.";
                }
                else
                {
                    int start = Mathf.Max(0, log.Count - 3);
                    string txt = string.Empty;
                    for (int i = log.Count - 1; i >= start; i--)
                    {
                        StateTransitionRecord rec = log[i];
                        if (txt.Length > 0) txt += "\n";
                        txt += $"t={rec.simulationTime:F1}s: {rec.fromState} -> {rec.toState}";
                    }
                    transitionsText.text = txt;
                }
            }

            // 3. Performance Panel
            if (runtimeProfiler != null && runtimeProfiler.ValidSampleCount > 0)
            {
                perfPrimaryText.text = $"FPS: {runtimeProfiler.RollingMeanFps:F1}  |  1% Low: {runtimeProfiler.OnePercentLowFps:F1}";
                perfSecondaryText.text = $"Frame: {runtimeProfiler.MeanFrameTimeMs:F2} ms  |  P95: {runtimeProfiler.P95FrameTimeMs:F2} ms";
                string gpuStr = runtimeProfiler.GpuTimingAvailable ? $"{runtimeProfiler.MeanGpuFrameTimeMs:F2} ms" : "N/A";
                string rebStr = runtimeProfiler.MeshRebuildTimingAvailable ? $"{runtimeProfiler.MeanMeshRebuildTimeMs:F2} ms" : "N/A";
                perfGpuGeomText.text = $"GPU: {gpuStr}  |  LOD: {runtimeProfiler.CurrentLodSummary}  |  Reb: {rebStr}\n" +
                                       $"Mesh ({runtimeProfiler.ActiveProceduralPlantCount}p): {runtimeProfiler.TotalActiveVertices} v / {runtimeProfiler.TotalActiveTriangles} t";
            }
            else
            {
                float fallbackMs = Time.unscaledDeltaTime * 1000f;
                float fallbackFps = fallbackMs > 0.01f ? 1000f / fallbackMs : 0f;
                perfPrimaryText.text = $"FPS: {fallbackFps:F1} (Warming up)";
                perfSecondaryText.text = $"Frame: {fallbackMs:F2} ms  |  P95: N/A";
                int v = proceduralMesh != null ? proceduralMesh.VertexCount : 0;
                int t = proceduralMesh != null ? proceduralMesh.TriangleCount : 0;
                string lodStr = proceduralMesh != null ? $"LOD{proceduralMesh.CurrentLodLevel}" : "--";
                perfGpuGeomText.text = $"GPU: N/A  |  LOD: {lodStr}\nMesh: {v} v / {t} t";
            }

            // 4. Controls active state styling
            float[] presets = { 1f, 10f, 60f };
            bool isPaused = simulation != null && simulation.IsPaused;
            for (int i = 0; i < 3; i++)
            {
                bool active = simulation != null && !isPaused && Mathf.Approximately(simulation.TimeScale, presets[i]);
                speedButtonBgs[i].color = active ? Hex(0x37, 0xB9, 0x82) : Hex(0x1D, 0x47, 0x3B);
            }
            pauseButtonBg.color = isPaused ? Hex(0xE6, 0xAA, 0x48) : Hex(0x1D, 0x47, 0x3B);
            pauseButtonText.text = isPaused ? "Resume" : "Pause";

            CareTool tool = interactionController != null ? interactionController.ActiveTool : CareTool.Water;
            waterBtnBg.color = tool == CareTool.Water ? Hex(0x37, 0xB9, 0x82) : Hex(0x1D, 0x47, 0x3B);
            fertBtnBg.color = tool == CareTool.Fertilize ? Hex(0x37, 0xB9, 0x82) : Hex(0x1D, 0x47, 0x3B);
            pruneBtnBg.color = tool == CareTool.Prune ? Hex(0x37, 0xB9, 0x82) : Hex(0x1D, 0x47, 0x3B);
            bool lampOn = dayNightCycle != null && dayNightCycle.GrowLampEnabled;
            lampBtnBg.color = lampOn ? Hex(0xCA, 0x79, 0x53) : Hex(0x1D, 0x47, 0x3B);
            lampBtnText.text = lampOn ? "4: Lamp (ON)" : "4: Lamp (OFF)";
            applyToolBtnText.text = splitActive ? $"Apply Synced ({tool})" : $"Apply Tool ({tool})";

            bool useBase = simulation != null && simulation.UseBaselineMode;
            proposedBtnBg.color = !splitActive && !useBase ? Hex(0x37, 0xB9, 0x82) : Hex(0x1D, 0x47, 0x3B);

            if (weatherBtnText != null && dayNightCycle != null)
            {
                weatherBtnText.text = $"Weather: {dayNightCycle.WeatherMode}";
            }
            if (solverBtnText != null && simulation != null)
            {
                bool isRk4 = simulation.Integrator == IntegrationMethod.RK4;
                solverBtnText.text = isRk4 ? "Solver: RK4" : "Solver: Euler";
                if (solverBtnBg != null) solverBtnBg.color = isRk4 ? Hex(0x37, 0xB9, 0x82) : Hex(0x1D, 0x47, 0x3B);
            }
            if (camModeBtnText != null && interactionController != null)
            {
                camModeBtnText.text = $"Cam: {interactionController.CameraMode}";
            }
            baselineBtnBg.color = !splitActive && useBase ? Hex(0xCA, 0x79, 0x53) : Hex(0x1D, 0x47, 0x3B);
            splitBtnBg.color = splitActive ? Hex(0xCA, 0x79, 0x53) : Hex(0x1D, 0x47, 0x3B);
            splitBtnText.text = splitActive ? "Split View (ON)" : "Split View";

            // 5. Benchmark controls state
            bool benchBusy = (benchmarkRunner != null && benchmarkRunner.IsRunning)
                             || (runtimeProfiler != null && runtimeProfiler.IsBenchmarkRunning);
            runBenchBtn.interactable = !benchBusy && benchmarkRunner != null;
            runScalingBtn.interactable = !benchBusy && runtimeProfiler != null;
            cancelBenchBtn.interactable = runtimeProfiler != null && runtimeProfiler.IsBenchmarkRunning;

            if (runtimeProfiler != null && runtimeProfiler.IsBenchmarkRunning)
            {
                benchStatusText.text = $"{runtimeProfiler.BenchmarkStateLabel} ({runtimeProfiler.BenchmarkProgress01 * 100f:F0}%)";
            }
            else if (benchmarkRunner != null && benchmarkRunner.LastReport != null)
            {
                BenchmarkSummaryReport r = benchmarkRunner.LastReport;
                benchStatusText.text = $"{r.suiteMode}: {r.passedScenarios} PASS | {r.partialScenarios} PARTIAL | {r.failedScenarios} FAIL\n" +
                                       $"FPS/Raycast: Unmeasured in offline suite (see Profiler / Interaction)";
            }
            else if (benchmarkRunner != null)
            {
                benchStatusText.text = benchmarkRunner.LastStatusMessage;
            }
            else
            {
                benchStatusText.text = "BenchmarkRunner unavailable.";
            }

            // 6. Split-View Overlay Metrics
            if (splitActive && splitViewportController != null)
            {
                PlantSimulation p = splitViewportController.ProposedSimulation;
                PlantSimulation b = splitViewportController.BaselineSimulation;
                if (p != null)
                {
                    splitLeftStatsText.text = $"LEFT: PROPOSED ODE  [{p.CurrentState}]\nM={p.Moisture:F2}  L={p.LightExposure:F2}  N={p.Nutrients:F2}  H={p.Health:F2}  G={p.Growth:F2}";
                }
                if (b != null)
                {
                    splitRightStatsText.text = $"RIGHT: BASELINE MODEL  [{b.CurrentState}]  (Synced Care)\nM={b.Moisture:F2}  L={b.LightExposure:F2}  N={b.Nutrients:F2}  H={b.Health:F2}  G={b.Growth:F2}";
                }
            }

            // 7. Bottom Status Bar
            if (!string.IsNullOrEmpty(localStatusOverride) && Time.unscaledTime < localStatusExpireTime)
            {
                bottomStatusText.text = localStatusOverride;
            }
            else if (interactionController != null)
            {
                bottomStatusText.text = interactionController.LastFeedbackMessage;
            }
            else
            {
                bottomStatusText.text = "Virtual Plant Caretaker ready. Use controls or click plant to apply care.";
            }
        }

        private void ApplyResponsiveLayout(bool force = false)
        {
            ApplyResponsiveLayoutInternal(Screen.width, Screen.height);
        }

        private void ApplyResponsiveLayoutInternal(int viewW, int viewH)
        {
            if (hudCanvas == null) return;
            lastScreenW = viewW;
            lastScreenH = viewH;

            // Compact layout automatically engages for narrow/short Game Views (e.g., 586x501, 1100x506)
            compactModeActive = viewW < 820 || viewH < 560;
            bool ultraNarrow = viewW < 680;
            bool splitActive = splitViewportController != null && splitViewportController.IsSplitActive;

            if (canvasScaler != null)
            {
                canvasScaler.referenceResolution = compactModeActive ? new Vector2(960f, 640f) : new Vector2(1366f, 768f);
                canvasScaler.matchWidthOrHeight = ultraNarrow ? 0.20f : (compactModeActive ? 0.60f : 0.50f);
            }

            // Tighten vertical spacing in compact mode so RECENT FSM TRANSITIONS never clips at 1100x506
            if (leftContentVlg != null)
            {
                leftContentVlg.spacing = compactModeActive ? 3.5f : 6f;
                leftContentVlg.padding = compactModeActive ? new RectOffset(2, 2, 1, 6) : new RectOffset(2, 2, 2, 16);
            }
            if (rightContentVlg != null)
            {
                rightContentVlg.spacing = compactModeActive ? 4f : 6f;
                rightContentVlg.padding = compactModeActive ? new RectOffset(2, 2, 1, 8) : new RectOffset(2, 2, 2, 16);
            }
            for (int i = 0; i < meterBoxLayoutElements.Count; i++)
            {
                if (meterBoxLayoutElements[i] != null) meterBoxLayoutElements[i].preferredHeight = compactModeActive ? 26f : 32f;
            }
            for (int i = 0; i < sectionHeaderLayoutElements.Count; i++)
            {
                if (sectionHeaderLayoutElements[i] != null) sectionHeaderLayoutElements[i].preferredHeight = compactModeActive ? 14f : 16f;
            }
            if (miniGraphLayoutElement != null)
            {
                miniGraphLayoutElement.preferredHeight = compactModeActive ? 46f : 66f;
                miniGraphLayoutElement.minHeight = compactModeActive ? 44f : 62f;
            }
            if (transitionsLayoutElement != null)
            {
                transitionsLayoutElement.minHeight = compactModeActive ? 36f : 46f;
                transitionsLayoutElement.preferredHeight = compactModeActive ? 38f : 48f;
            }
            if (perfGpuLayoutElement != null)
            {
                perfGpuLayoutElement.minHeight = compactModeActive ? 24f : 28f;
            }

            // Adapt header widths in ultraNarrow viewports (586x501) so zero badges/buttons clip horizontally
            if (headerHlg != null) headerHlg.spacing = ultraNarrow ? 4f : 8f;
            if (headerTitleLe != null) headerTitleLe.minWidth = ultraNarrow ? 104f : 172f;
            if (headerClockLe != null) headerClockLe.minWidth = ultraNarrow ? 98f : 126f;
            if (headerStateBadgeLe != null) { headerStateBadgeLe.minWidth = ultraNarrow ? 72f : 90f; headerStateBadgeLe.preferredWidth = headerStateBadgeLe.minWidth; }
            if (headerModelBadgeLe != null) { headerModelBadgeLe.minWidth = ultraNarrow ? 102f : 126f; headerModelBadgeLe.preferredWidth = headerModelBadgeLe.minWidth; }
            if (leftToggleBtnLe != null) { leftToggleBtnLe.minWidth = ultraNarrow ? 76f : 92f; leftToggleBtnLe.preferredWidth = leftToggleBtnLe.minWidth; }
            if (rightToggleBtnLe != null) { rightToggleBtnLe.minWidth = ultraNarrow ? 74f : 86f; rightToggleBtnLe.preferredWidth = rightToggleBtnLe.minWidth; }
            if (menuBtnLe != null) { menuBtnLe.minWidth = ultraNarrow ? 44f : 56f; menuBtnLe.preferredWidth = menuBtnLe.minWidth; }

            float panelW = ultraNarrow ? 244f : (compactModeActive ? 268f : 304f);
            float headerH = compactModeActive ? 42f : 50f;
            float bottomH = compactModeActive ? 28f : 34f;
            float pad = compactModeActive ? 8f : 10f;
            float gap = compactModeActive ? 6f : 8f;

            // Header full top bar
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.offsetMin = new Vector2(pad, -(pad + headerH));
            headerRect.offsetMax = new Vector2(-pad, -pad);

            // Bottom status bar (strictly non-overlapping with side panels!)
            bottomStatusRect.anchorMin = new Vector2(0f, 0f);
            bottomStatusRect.anchorMax = new Vector2(1f, 0f);
            bottomStatusRect.pivot = new Vector2(0.5f, 0f);
            bottomStatusRect.offsetMin = new Vector2(pad, pad);
            bottomStatusRect.offsetMax = new Vector2(-pad, pad + bottomH);

            float sideTopOffset = pad + headerH + gap;
            float sideBottomOffset = pad + bottomH + gap;
            // Shift side drawers cleanly below SplitComparisonBanner when Split View is active (0 overlaps!)
            float effectiveSideTop = splitActive ? sideTopOffset + 54f : sideTopOffset;

            // Left panel
            leftPanelRect.gameObject.SetActive(!leftCollapsed);
            leftPanelRect.anchorMin = new Vector2(0f, 0f);
            leftPanelRect.anchorMax = new Vector2(0f, 1f);
            leftPanelRect.pivot = new Vector2(0f, 1f);
            leftPanelRect.offsetMin = new Vector2(pad, sideBottomOffset);
            leftPanelRect.offsetMax = new Vector2(pad + panelW, -effectiveSideTop);

            // Right panel
            rightPanelRect.gameObject.SetActive(!rightCollapsed);
            rightPanelRect.anchorMin = new Vector2(1f, 0f);
            rightPanelRect.anchorMax = new Vector2(1f, 1f);
            rightPanelRect.pivot = new Vector2(1f, 1f);
            rightPanelRect.offsetMin = new Vector2(-(pad + panelW), sideBottomOffset);
            rightPanelRect.offsetMax = new Vector2(-pad, -effectiveSideTop);

            // Split-view comparison banner & center viewport divider (visible ONLY when Split View is active)
            splitOverlayRect.gameObject.SetActive(splitActive);
            splitOverlayRect.anchorMin = new Vector2(0f, 1f);
            splitOverlayRect.anchorMax = new Vector2(1f, 1f);
            splitOverlayRect.pivot = new Vector2(0.5f, 1f);
            splitOverlayRect.offsetMin = new Vector2(pad, -(sideTopOffset + 48f));
            splitOverlayRect.offsetMax = new Vector2(-pad, -sideTopOffset);

            if (splitDividerRect != null)
            {
                splitDividerRect.gameObject.SetActive(splitActive);
                splitDividerRect.anchorMin = new Vector2(0.5f, 0f);
                splitDividerRect.anchorMax = new Vector2(0.5f, 1f);
                splitDividerRect.pivot = new Vector2(0.5f, 0.5f);
                splitDividerRect.offsetMin = new Vector2(-1.5f, sideBottomOffset);
                splitDividerRect.offsetMax = new Vector2(1.5f, -(sideTopOffset + 50f));
            }
        }

        private void BuildCanvasDashboard()
        {
            if (canvasRootObj != null) return;

            if (!Application.isBatchMode)
            {
                try
                {
                    uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Calibri", "Arial" }, 14);
                }
                catch
                {
                    uiFont = null;
                }
            }
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            EnsureEventSystem();

            canvasRootObj = new GameObject("GardenHUD_Canvas");
            canvasRootObj.transform.SetParent(transform, false);

            hudCanvas = canvasRootObj.AddComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hudCanvas.sortingOrder = 50;

            canvasScaler = canvasRootObj.AddComponent<CanvasScaler>();
            canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasScaler.referenceResolution = new Vector2(1366f, 768f);
            canvasScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            canvasScaler.matchWidthOrHeight = 0.5f;
            canvasScaler.dynamicPixelsPerUnit = 2f;

            hudRaycaster = canvasRootObj.AddComponent<GraphicRaycaster>();

            BuildHeaderBar(canvasRootObj.transform);
            BuildLeftTelemetryPanel(canvasRootObj.transform);
            BuildRightControlsPanel(canvasRootObj.transform);
            BuildSplitOverlayBanner(canvasRootObj.transform);
            BuildBottomStatusBar(canvasRootObj.transform);

            InitializeMiniGraphTexture();
        }

        private void BuildHeaderBar(Transform parent)
        {
            GameObject headerObj = CreatePanel("HeaderBar", parent, Hex(0x10, 0x2D, 0x26, 232));
            headerRect = headerObj.GetComponent<RectTransform>();

            HorizontalLayoutGroup hlg = headerObj.AddComponent<HorizontalLayoutGroup>();
            headerHlg = hlg;
            hlg.padding = new RectOffset(12, 12, 6, 6);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Title & Meta
            GameObject titleGroup = new GameObject("TitleGroup", typeof(RectTransform));
            titleGroup.transform.SetParent(headerObj.transform, false);
            LayoutElement titleLe = titleGroup.AddComponent<LayoutElement>();
            headerTitleLe = titleLe;
            titleLe.flexibleWidth = 1f;
            titleLe.minWidth = 180f;
            VerticalLayoutGroup vlg = titleGroup.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 1f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            CreateText("Title", titleGroup.transform, "VIRTUAL PLANT CARETAKER", 14, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleLeft);
            headerPlantMetaText = CreateText("PlantMeta", titleGroup.transform, "VirtualPlant | DefaultPlantConfig | t = 0.0s", 10, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleLeft);

            // State & Model badges
            (headerStateBadgeBg, headerStateBadgeText) = CreateBadge("StateBadge", headerObj.transform, "SEEDLING", Hex(0x37, 0xB9, 0x82), 92f);
            headerStateBadgeLe = headerStateBadgeBg.GetComponent<LayoutElement>();
            (headerModelBadgeBg, headerModelBadgeText) = CreateBadge("ModelBadge", headerObj.transform, "PROPOSED ODE", Hex(0x1D, 0x47, 0x3B), 130f);
            headerModelBadgeLe = headerModelBadgeBg.GetComponent<LayoutElement>();

            // Clock
            headerClockText = CreateText("ClockText", headerObj.transform, "12:00 | Lamp: OFF", 11, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleRight);
            LayoutElement clkLe = headerClockText.gameObject.AddComponent<LayoutElement>();
            headerClockLe = clkLe;
            clkLe.minWidth = 128f;

            // Collapse toggles
            var leftTog = CreateButton("ToggleTelemetryBtn", headerObj.transform, "Telemetry [-]", Hex(0x1D, 0x47, 0x3B), 94f, 26f, () =>
            {
                leftCollapsed = !leftCollapsed;
                ApplyResponsiveLayout(force: true);
                RefreshUiNow();
            });
            leftToggleBtnText = leftTog.txt;
            leftToggleBtnLe = leftTog.btn.GetComponent<LayoutElement>();
            var rightTog = CreateButton("ToggleControlsBtn", headerObj.transform, "Controls [-]", Hex(0x1D, 0x47, 0x3B), 88f, 26f, () =>
            {
                rightCollapsed = !rightCollapsed;
                ApplyResponsiveLayout(force: true);
                RefreshUiNow();
            });
            rightToggleBtnText = rightTog.txt;
            rightToggleBtnLe = rightTog.btn.GetComponent<LayoutElement>();

            var menuBtn = CreateButton("BtnMenu", headerObj.transform, "Menu", Hex(0x28, 0x5B, 0x4C), 56f, 26f, () =>
            {
                MainMenuOverlay.Instance?.ToggleMenuFromGameplay();
            });
            menuBtnLe = menuBtn.btn.GetComponent<LayoutElement>();
        }

        private void BuildLeftTelemetryPanel(Transform parent)
        {
            GameObject panelObj = CreatePanel("LeftTelemetryPanel", parent, Hex(0x10, 0x2D, 0x26, 224));
            leftPanelRect = panelObj.GetComponent<RectTransform>();
            Transform content = CreateScrollableContent(panelObj, "TelemetryScroll", out leftScrollRect, out leftContentVlg);

            CreateSectionHeader(content, "BIOLOGICAL STATE (M, L, N, H, G)");
            meterM = CreateMeterRow(content, "Moisture M(t)", Hex(0x3B, 0xA8, 0xE8));
            meterL = CreateMeterRow(content, "Light L(t)", Hex(0xE6, 0xAA, 0x48));
            meterN = CreateMeterRow(content, "Nutrients N(t)", Hex(0x6D, 0xC4, 0x5C));
            meterH = CreateMeterRow(content, "Health H(t)", Hex(0x37, 0xB9, 0x82));
            meterG = CreateMeterRow(content, "Growth G(t)", Hex(0xCA, 0x79, 0x53));

            CreateSectionHeader(content, "LIVE TREND: M(t) CYAN | H(t) AMBER (0.0 - 1.0)");
            GameObject graphFrame = CreatePanel("MiniGraphFrame", content, Hex(0x0B, 0x1F, 0x1A, 240));
            LayoutElement gLe = graphFrame.AddComponent<LayoutElement>();
            miniGraphLayoutElement = gLe;
            gLe.preferredHeight = 66f;
            gLe.minHeight = 62f;
            GameObject rawObj = new GameObject("MiniGraphRaw", typeof(RectTransform));
            rawObj.transform.SetParent(graphFrame.transform, false);
            RectTransform rawRt = rawObj.GetComponent<RectTransform>();
            rawRt.anchorMin = Vector2.zero;
            rawRt.anchorMax = Vector2.one;
            rawRt.offsetMin = new Vector2(24f, 4f);
            rawRt.offsetMax = new Vector2(-4f, -4f);
            miniGraphImage = rawObj.AddComponent<RawImage>();

            // Crisp 1.0 / 0.5 / 0.0 y-axis scale labels on left edge of mini-graph
            Text yTop = CreateText("GraphYTop", graphFrame.transform, "1.0", 9, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.UpperLeft);
            RectTransform ytRt = yTop.GetComponent<RectTransform>();
            ytRt.anchorMin = new Vector2(0f, 1f); ytRt.anchorMax = new Vector2(0f, 1f); ytRt.pivot = new Vector2(0f, 1f);
            ytRt.offsetMin = new Vector2(3f, -15f); ytRt.offsetMax = new Vector2(23f, -2f);
            Text yMid = CreateText("GraphYMid", graphFrame.transform, "0.5", 9, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleLeft);
            RectTransform ymRt = yMid.GetComponent<RectTransform>();
            ymRt.anchorMin = new Vector2(0f, 0.5f); ymRt.anchorMax = new Vector2(0f, 0.5f); ymRt.pivot = new Vector2(0f, 0.5f);
            ymRt.offsetMin = new Vector2(3f, -6f); ymRt.offsetMax = new Vector2(23f, 6f);
            Text yBot = CreateText("GraphYBot", graphFrame.transform, "0.0", 9, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.LowerLeft);
            RectTransform ybRt = yBot.GetComponent<RectTransform>();
            ybRt.anchorMin = new Vector2(0f, 0f); ybRt.anchorMax = new Vector2(0f, 0f); ybRt.pivot = new Vector2(0f, 0f);
            ybRt.offsetMin = new Vector2(3f, 2f); ybRt.offsetMax = new Vector2(23f, 14f);

            CreateSectionHeader(content, "PERFORMANCE & GEOMETRY TELEMETRY");
            perfPrimaryText = CreateText("PerfPrimary", content, "FPS: -- | 1% Low: --", 11, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleLeft);
            perfSecondaryText = CreateText("PerfSecondary", content, "Frame: -- ms | P95: -- ms", 10, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleLeft);
            perfGpuGeomText = CreateText("PerfGpuGeom", content, "GPU: N/A | LOD: N/A\nMesh: -- v / -- t", 10, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.UpperLeft);
            LayoutElement pgLe = perfGpuGeomText.gameObject.AddComponent<LayoutElement>();
            perfGpuLayoutElement = pgLe;
            pgLe.minHeight = 28f;

            CreateSectionHeader(content, "RECENT FSM TRANSITIONS");
            transitionsText = CreateText("TransitionsText", content, "No FSM transitions yet.", 10, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.UpperLeft);
            LayoutElement trLe = transitionsText.gameObject.AddComponent<LayoutElement>();
            transitionsLayoutElement = trLe;
            trLe.minHeight = 46f;
            trLe.preferredHeight = 48f;
        }

        private void BuildRightControlsPanel(Transform parent)
        {
            GameObject panelObj = CreatePanel("RightControlsPanel", parent, Hex(0x10, 0x2D, 0x26, 224));
            rightPanelRect = panelObj.GetComponent<RectTransform>();
            Transform content = CreateScrollableContent(panelObj, "ControlsScroll", out rightScrollRect, out rightContentVlg);

            // 1. Care Tools
            CreateSectionHeader(content, "CARE TOOLS (1-4 / CLICK PLANT)");
            Transform row1 = CreateRow(content, 28f);
            (waterBtn, waterBtnBg, _) = CreateButton("BtnWater", row1, "1: Water", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () => SelectOrApplyCareTool(CareTool.Water), flex: true);
            (fertBtn, fertBtnBg, _) = CreateButton("BtnFert", row1, "2: Fertilize", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () => SelectOrApplyCareTool(CareTool.Fertilize), flex: true);

            Transform row2 = CreateRow(content, 28f);
            (pruneBtn, pruneBtnBg, _) = CreateButton("BtnPrune", row2, "3: Prune", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () => SelectOrApplyCareTool(CareTool.Prune), flex: true);
            (lampBtn, lampBtnBg, lampBtnText) = CreateButton("BtnLamp", row2, "4: Lamp (OFF)", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
            {
                if (splitViewportController != null && splitViewportController.IsSplitActive)
                {
                    splitViewportController.ApplySynchronizedGrowLampToggle();
                    SetLocalStatus("Grow Lamp toggled symmetrically across both viewports.");
                }
                else if (interactionController != null)
                {
                    interactionController.PerformToolAction(CareTool.ToggleGrowLamp);
                }
                else
                {
                    dayNightCycle?.ToggleGrowLamp();
                }
                RefreshUiNow();
            }, flex: true);

            Transform rowApply = CreateRow(content, 32f);
            (applyToolBtn, _, applyToolBtnText) = CreateButton("BtnApplyTool", rowApply, "Apply Tool (Water)", Hex(0x37, 0xB9, 0x82), 0f, 32f, OnApplyActiveToolClicked, flex: true);

            // 2. Simulation Controls
            CreateSectionHeader(content, "SIMULATION SPEED & ENVIRONMENT");
            Transform rowSpeed = CreateRow(content, 28f);
            float[] speeds = { 1f, 10f, 60f };
            for (int i = 0; i < 3; i++)
            {
                float s = speeds[i];
                (speedButtons[i], speedButtonBgs[i], _) = CreateButton($"BtnSpeed{s:0}x", rowSpeed, $"{s:0}x", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
                {
                    if (splitViewportController != null && splitViewportController.IsSplitActive)
                    {
                        splitViewportController.SetSynchronizedPaused(false);
                        splitViewportController.SetSynchronizedTimeScale(s);
                    }
                    else
                    {
                        foreach (PlantSimulation ps in FindObjectsByType<PlantSimulation>())
                        {
                            if ((ps.gameObject.hideFlags & HideFlags.HideAndDontSave) != 0)
                                continue;
                            ps.SetPaused(false);
                            ps.SetTimeScale(s);
                        }
                    }
                    SetLocalStatus($"Simulation speed set to {s:0}x.");
                    RefreshUiNow();
                }, flex: true);
            }
            (pauseButton, pauseButtonBg, pauseButtonText) = CreateButton("BtnPause", rowSpeed, "Pause", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
            {
                bool nextPaused = simulation != null && !simulation.IsPaused;
                if (splitViewportController != null && splitViewportController.IsSplitActive)
                {
                    splitViewportController.SetSynchronizedPaused(nextPaused);
                }
                else
                {
                    foreach (PlantSimulation ps in FindObjectsByType<PlantSimulation>())
                    {
                        if ((ps.gameObject.hideFlags & HideFlags.HideAndDontSave) != 0)
                            continue;
                        ps.SetPaused(nextPaused);
                    }
                }
                SetLocalStatus(nextPaused ? "Simulation paused." : "Simulation resumed.");
                RefreshUiNow();
            }, flex: true);

            // Integrated M4 Weather, M1 Euler/RK4 Solver, M3 Camera Mode & M1 Save/Load Controls
            Transform rowEnv = CreateRow(content, 26f);
            (weatherBtn, weatherBtnBg, weatherBtnText) = CreateButton("BtnWeather", rowEnv, "Weather: Sunny", Hex(0x1D, 0x47, 0x3B), 0f, 26f, () =>
            {
                if (dayNightCycle != null)
                {
                    WeatherMode next = dayNightCycle.CycleWeatherMode();
                    SetLocalStatus($"Weather switched to {next} (alpha={DayNightCycle.GetTargetWeatherAlpha(next):F2}).");
                    RefreshUiNow();
                }
            }, flex: true);
            (solverBtn, solverBtnBg, solverBtnText) = CreateButton("BtnSolver", rowEnv, "Solver: Euler", Hex(0x1D, 0x47, 0x3B), 0f, 26f, () =>
            {
                if (simulation != null)
                {
                    IntegrationMethod next = simulation.Integrator == IntegrationMethod.Euler ? IntegrationMethod.RK4 : IntegrationMethod.Euler;
                    foreach (PlantSimulation ps in FindObjectsByType<PlantSimulation>())
                    {
                        ps.SetIntegrationMethod(next);
                    }
                    SetLocalStatus($"Numerical integrator switched to {next}.");
                    RefreshUiNow();
                }
            }, flex: true);

            Transform rowSaveCam = CreateRow(content, 26f);
            (saveBtn, _, _) = CreateButton("BtnSave", rowSaveCam, "Save", Hex(0x1D, 0x47, 0x3B), 0f, 26f, () =>
            {
                PlantSimulation[] all = GetPersistentScenePlants();
                float hr = dayNightCycle != null ? dayNightCycle.HourOfDay : 9.5f;
                bool ok = PlantSaveSystem.Save(all, hr);
                SetLocalStatus(ok ? $"Saved {all.Length} plant(s) at {hr:F1}h." : "Save failed.");
                RefreshUiNow();
            }, flex: true);
            (loadBtn, _, _) = CreateButton("BtnLoad", rowSaveCam, "Load", Hex(0x1D, 0x47, 0x3B), 0f, 26f, () =>
            {
                PlantSimulation[] all = GetPersistentScenePlants();
                if (PlantSaveSystem.TryLoad(all, out float savedHr))
                {
                    dayNightCycle?.ResetClock(savedHr);
                    foreach (ProceduralPlantMesh pm in FindObjectsByType<ProceduralPlantMesh>()) pm.RebuildMeshNow();
                    SetLocalStatus($"Loaded {all.Length} plant(s) at {savedHr:F1}h.");
                }
                else
                {
                    SetLocalStatus("No saved garden state found.");
                }
                RefreshUiNow();
            }, flex: true);
            (camModeBtn, camModeBtnBg, camModeBtnText) = CreateButton("BtnCamMode", rowSaveCam, "Cam: Overview", Hex(0x1D, 0x47, 0x3B), 0f, 26f, () =>
            {
                if (interactionController != null)
                {
                    interactionController.ToggleCameraMode();
                    SetLocalStatus($"Camera mode: {interactionController.CameraMode}.");
                    RefreshUiNow();
                }
            }, flex: true);

            // 3. Model & Split-Viewport Comparison
            CreateSectionHeader(content, "MODEL COMPARISON (LECTURE 6 SPLIT)");
            Transform rowModel = CreateRow(content, 28f);
            (proposedBtn, proposedBtnBg, _) = CreateButton("BtnProposed", rowModel, "Proposed", Hex(0x37, 0xB9, 0x82), 0f, 28f, () =>
            {
                if (splitViewportController != null && splitViewportController.IsSplitActive) splitViewportController.DisableSplitView();
                simulation?.SetBaselineMode(false);
                SetLocalStatus("Switched to Proposed coupled ODE model.");
                RefreshUiNow();
            }, flex: true);
            (baselineBtn, baselineBtnBg, _) = CreateButton("BtnBaseline", rowModel, "Baseline", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
            {
                if (splitViewportController != null && splitViewportController.IsSplitActive) splitViewportController.DisableSplitView();
                simulation?.SetBaselineMode(true);
                SetLocalStatus("Switched to Fixed/Unregulated Baseline model.");
                RefreshUiNow();
            }, flex: true);
            (splitBtn, splitBtnBg, splitBtnText) = CreateButton("BtnSplit", rowModel, "Split View", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
            {
                if (splitViewportController != null)
                {
                    bool on = splitViewportController.ToggleSplitView();
                    SetLocalStatus(on ? "Split-Viewport enabled: Proposed (Left) vs Baseline (Right)." : "Returned to Single-Viewport mode.");
                    ApplyResponsiveLayout(force: true);
                    RefreshUiNow();
                }
                else
                {
                    SetLocalStatus("SplitViewportController not attached in scene.");
                }
            }, flex: true);

            // 4. Automated Benchmark & Profiler Controls
            CreateSectionHeader(content, "AUTOMATED BENCHMARKS");
            Transform rowBench = CreateRow(content, 28f);
            (runBenchBtn, _, _) = CreateButton("BtnRunSciBench", rowBench, "Run Scientific 10", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
            {
                if (benchmarkRunner != null && !benchmarkRunner.IsRunning)
                {
                    benchmarkRunner.RunAllScenarios(new BenchmarkRunOptions { SuiteMode = BenchmarkSuiteMode.Scientific10, ExportResults = true, ExportTrajectories = true });
                    SetLocalStatus(benchmarkRunner.LastStatusMessage);
                    RefreshUiNow();
                }
            }, flex: true);
            (runScalingBtn, _, _) = CreateButton("BtnRunScaling", rowBench, "FPS Scaling", Hex(0x1D, 0x47, 0x3B), 0f, 28f, () =>
            {
                if (runtimeProfiler != null && !runtimeProfiler.IsBenchmarkRunning)
                {
                    runtimeProfiler.StartScalingBenchmark(new[] { 1, 3, 9 }, 1, 2f, 5f, null, true);
                    SetLocalStatus("Started live 1/3/9 Play-Mode FPS scaling preview.");
                    RefreshUiNow();
                }
            }, flex: true);

            Transform rowCancel = CreateRow(content, 24f);
            (cancelBenchBtn, _, _) = CreateButton("BtnCancelBench", rowCancel, "Cancel Active Profiler Run", Hex(0x52, 0x26, 0x26), 0f, 24f, () =>
            {
                runtimeProfiler?.CancelBenchmark();
                SetLocalStatus("Cancellation requested for active profiler run.");
                RefreshUiNow();
            }, flex: true);

            benchStatusText = CreateText("BenchStatusText", content, "Ready for isolated benchmark execution.", 10, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.UpperLeft);
        }

        private void BuildSplitOverlayBanner(Transform parent)
        {
            GameObject banner = CreatePanel("SplitComparisonBanner", parent, Hex(0x10, 0x2D, 0x26, 224));
            splitOverlayRect = banner.GetComponent<RectTransform>();

            HorizontalLayoutGroup hlg = banner.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 4, 4);
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;

            splitLeftStatsText = CreateText("SplitLeftStats", banner.transform, "LEFT: PROPOSED ODE", 11, FontStyle.Bold, Hex(0x37, 0xB9, 0x82), TextAnchor.MiddleLeft);
            splitRightStatsText = CreateText("SplitRightStats", banner.transform, "RIGHT: BASELINE MODEL", 11, FontStyle.Bold, Hex(0xCA, 0x79, 0x53), TextAnchor.MiddleRight);
            banner.SetActive(false);

            GameObject divider = CreatePanel("SplitViewportDivider", parent, Hex(0xA6, 0xCD, 0xB4, 180));
            splitDividerRect = divider.GetComponent<RectTransform>();
            divider.SetActive(false);
        }

        private void BuildBottomStatusBar(Transform parent)
        {
            GameObject bar = CreatePanel("BottomStatusBar", parent, Hex(0x10, 0x2D, 0x26, 228));
            bottomStatusRect = bar.GetComponent<RectTransform>();
            bottomStatusText = CreateText("BottomStatusText", bar.transform, "Virtual Plant Caretaker ready.", 11, FontStyle.Normal, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleLeft);
            RectTransform rt = bottomStatusText.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(12f, 2f);
            rt.offsetMax = new Vector2(-12f, -2f);
        }

        private void SelectOrApplyCareTool(CareTool tool)
        {
            interactionController?.SelectTool(tool);
            SetLocalStatus($"Selected care tool: {tool}.");
            RefreshUiNow();
        }

        private void OnApplyActiveToolClicked()
        {
            CareTool tool = interactionController != null ? interactionController.ActiveTool : CareTool.Water;
            if (splitViewportController != null && splitViewportController.IsSplitActive)
            {
                (bool p, bool b) = splitViewportController.ApplySynchronizedCare(tool, "HUD", 1f, playAudioFeedback: true);
                SetLocalStatus($"Synced {tool} applied -> Proposed:{p}, Baseline:{b}");
            }
            else if (interactionController != null)
            {
                interactionController.PerformToolAction(tool);
            }
            else if (simulation != null)
            {
                if (tool == CareTool.Water) simulation.ApplyWater(1f);
                else if (tool == CareTool.Fertilize) simulation.ApplyFertilizer(1f);
                else if (tool == CareTool.Prune) simulation.ApplyPrune();
            }
            RefreshUiNow();
        }

        private void InitializeMiniGraphTexture()
        {
            miniGraphTex = new Texture2D(GraphWidth, GraphHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            graphPixels = new Color32[GraphWidth * GraphHeight];
            miniGraphImage.texture = miniGraphTex;
            RedrawMiniGraph();
        }

        private void RecordMiniGraphSample()
        {
            if (simulation == null || miniGraphTex == null) return;
            graphMoistureHistory[graphWriteIndex] = Mathf.Clamp01(simulation.Moisture);
            graphHealthHistory[graphWriteIndex] = Mathf.Clamp01(simulation.Health);
            graphWriteIndex = (graphWriteIndex + 1) % GraphHistoryCapacity;
            if (graphSampleCount < GraphHistoryCapacity) graphSampleCount++;
            RedrawMiniGraph();
        }

        private void RedrawMiniGraph()
        {
            if (miniGraphTex == null || graphPixels == null) return;

            Color32 bg = new Color32(11, 31, 26, 255);
            Color32 grid = new Color32(28, 68, 56, 255);
            Color32 mCol = new Color32(59, 168, 232, 255);
            Color32 hCol = new Color32(230, 170, 72, 255);

            for (int i = 0; i < graphPixels.Length; i++) graphPixels[i] = bg;

            // 0.0, 0.5, 1.0 horizontal guide lines
            int midY = GraphHeight / 2;
            for (int x = 0; x < GraphWidth; x++)
            {
                graphPixels[x] = grid;
                graphPixels[midY * GraphWidth + x] = grid;
                graphPixels[(GraphHeight - 1) * GraphWidth + x] = grid;
            }

            if (graphSampleCount >= 2)
            {
                int start = graphSampleCount < GraphHistoryCapacity ? 0 : graphWriteIndex;
                int prevX = 0;
                int prevMy = Mathf.Clamp(Mathf.RoundToInt(graphMoistureHistory[start] * (GraphHeight - 3)) + 1, 1, GraphHeight - 2);
                int prevHy = Mathf.Clamp(Mathf.RoundToInt(graphHealthHistory[start] * (GraphHeight - 3)) + 1, 1, GraphHeight - 2);

                for (int i = 1; i < graphSampleCount; i++)
                {
                    int idx = (start + i) % GraphHistoryCapacity;
                    int x = Mathf.Clamp(Mathf.RoundToInt((float)i / (GraphHistoryCapacity - 1) * (GraphWidth - 1)), 0, GraphWidth - 1);
                    int my = Mathf.Clamp(Mathf.RoundToInt(graphMoistureHistory[idx] * (GraphHeight - 3)) + 1, 1, GraphHeight - 2);
                    int hy = Mathf.Clamp(Mathf.RoundToInt(graphHealthHistory[idx] * (GraphHeight - 3)) + 1, 1, GraphHeight - 2);
                    DrawLinePixel(prevX, prevMy, x, my, mCol);
                    DrawLinePixel(prevX, prevHy, x, hy, hCol);
                    prevX = x;
                    prevMy = my;
                    prevHy = hy;
                }
            }

            miniGraphTex.SetPixels32(graphPixels);
            miniGraphTex.Apply(false);
        }

        private void DrawLinePixel(int x0, int y0, int x1, int y1, Color32 col)
        {
            int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
            int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            while (true)
            {
                if (x0 >= 0 && x0 < GraphWidth && y0 >= 0 && y0 < GraphHeight)
                {
                    graphPixels[y0 * GraphWidth + x0] = col;
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        private MeterWidgets CreateMeterRow(Transform parent, string label, Color barColor)
        {
            GameObject box = new GameObject($"Meter_{label}", typeof(RectTransform));
            box.transform.SetParent(parent, false);
            VerticalLayoutGroup vlg = box.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            LayoutElement le = box.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;
            meterBoxLayoutElements.Add(le);

            // Top label + numeric value + status tag
            Transform topRow = CreateRow(box.transform, 15f);
            Text lbl = CreateText("Lbl", topRow, label, 10, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleLeft);
            lbl.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            Text val = CreateText("Val", topRow, "0.00", 10, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleRight);
            val.gameObject.AddComponent<LayoutElement>().minWidth = 54f;
            (Image tagBg, Text tagTxt) = CreateBadge("Tag", topRow, "OPT", Hex(0x37, 0xB9, 0x82), 54f, 14f, 9);

            // Progress bar track with optimal-band highlight
            GameObject track = CreatePanel("Track", box.transform, Hex(0x0B, 0x1F, 0x1A, 255));
            LayoutElement trackLe = track.AddComponent<LayoutElement>();
            trackLe.preferredHeight = 11f;

            GameObject fillObj = CreatePanel("Fill", track.transform, barColor);
            RectTransform fillRt = fillObj.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0.5f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            GameObject optObj = CreatePanel("OptBand", track.transform, Hex(0xF5, 0xF7, 0xEF, 65));
            RectTransform optRt = optObj.GetComponent<RectTransform>();
            optRt.anchorMin = new Vector2(0.35f, 0f);
            optRt.anchorMax = new Vector2(0.75f, 1f);
            optRt.offsetMin = Vector2.zero;
            optRt.offsetMax = Vector2.zero;

            return new MeterWidgets
            {
                valueText = val,
                tagText = tagTxt,
                tagBg = tagBg,
                fillRect = fillRt,
                fillImg = fillObj.GetComponent<Image>(),
                optBandRect = optRt
            };
        }

        private static void UpdateMeter(
            MeterWidgets m,
            float rawValue,
            float maxValue,
            string formattedValue,
            float optMinNorm,
            float optMaxNorm,
            string tag,
            Color tagColor)
        {
            float norm = maxValue > 1e-4f ? Mathf.Clamp01(rawValue / maxValue) : 0f;
            m.valueText.text = formattedValue;
            m.tagText.text = tag;
            m.tagBg.color = tagColor;
            m.fillRect.anchorMax = new Vector2(norm, 1f);
            m.optBandRect.anchorMin = new Vector2(Mathf.Clamp01(optMinNorm), 0f);
            m.optBandRect.anchorMax = new Vector2(Mathf.Clamp01(optMaxNorm), 1f);
        }

        private Transform CreateScrollableContent(GameObject panelObj, string name, out ScrollRect scrollRect, out VerticalLayoutGroup contentVlg)
        {
            GameObject vp = new GameObject($"{name}_Viewport", typeof(RectTransform), typeof(RectMask2D));
            vp.transform.SetParent(panelObj.transform, false);
            RectTransform vpRt = vp.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(8f, 8f);
            vpRt.offsetMax = new Vector2(-8f, -8f);

            GameObject content = new GameObject($"{name}_Content", typeof(RectTransform));
            content.transform.SetParent(vp.transform, false);
            RectTransform cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(2, 2, 2, 16);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect sr = panelObj.AddComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 24f;

            scrollRect = sr;
            contentVlg = vlg;
            return content.transform;
        }

        private void CreateSectionHeader(Transform parent, string title)
        {
            Text t = CreateText($"Hdr_{title}", parent, title, 10, FontStyle.Bold, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleLeft);
            LayoutElement le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 16f;
            sectionHeaderLayoutElements.Add(le);
        }

        private Transform CreateRow(Transform parent, float height)
        {
            GameObject row = new GameObject("Row", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 5f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return row.transform;
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.color = color;
            return go;
        }

        private Text CreateText(string name, Transform parent, string text, int fontSize, FontStyle style, Color color, TextAnchor align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            Text t = go.GetComponent<Text>();
            t.font = uiFont;
            t.text = text;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private (Image bg, Text txt) CreateBadge(string name, Transform parent, string label, Color bgCol, float width, float height = 22f, int fontSize = 10)
        {
            GameObject go = CreatePanel(name, parent, bgCol);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            le.preferredHeight = height;
            Text txt = CreateText("Txt", go.transform, label, fontSize, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleCenter);
            RectTransform rt = txt.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(4f, 0f);
            rt.offsetMax = new Vector2(-4f, 0f);
            return (go.GetComponent<Image>(), txt);
        }

        private (Button btn, Image bg, Text txt) CreateButton(
            string name,
            Transform parent,
            string label,
            Color bgCol,
            float width,
            float height,
            Action onClick,
            bool flex = false)
        {
            GameObject go = CreatePanel(name, parent, bgCol);
            Button btn = go.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            cb.disabledColor = new Color(0.65f, 0.65f, 0.65f, 0.65f);
            btn.colors = cb;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            LayoutElement le = go.AddComponent<LayoutElement>();
            if (flex) le.flexibleWidth = 1f;
            else { le.minWidth = width; le.preferredWidth = width; }
            le.preferredHeight = height;
            le.minHeight = height;

            Text txt = CreateText("Label", go.transform, label, 10, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleCenter);
            RectTransform rt = txt.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(4f, 2f);
            rt.offsetMax = new Vector2(-4f, -2f);

            return (btn, go.GetComponent<Image>(), txt);
        }

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        private void RegisterInteractionGuard()
        {
            if (interactionController != null)
            {
                interactionController.RegisterPointerOverUICheck(IsPointerOverHUD);
                interactionController.OnPlantSelected -= HandlePlantSelected;
                interactionController.OnPlantSelected += HandlePlantSelected;
                interactionController.OnInteractionLogged -= HandleInteractionLogged;
                interactionController.OnInteractionLogged += HandleInteractionLogged;
                if (interactionController.SelectedPlant != null)
                {
                    HandlePlantSelected(interactionController.SelectedPlant);
                }
            }
            if (splitViewportController != null)
            {
                splitViewportController.RegisterPointerOverUICheck(IsPointerOverHUD);
            }
        }

        private void SetLocalStatus(string msg)
        {
            localStatusOverride = msg;
            localStatusExpireTime = Time.unscaledTime + 5.0f;
        }

        private static bool ContainsScreenPoint(RectTransform rt, Vector2 screenPos)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return false;
            Canvas c = rt.GetComponentInParent<Canvas>();
            Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay) ? c.worldCamera : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam);
        }

        private static void AddScreenRect(Dictionary<string, Rect> map, string key, RectTransform rt)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return;
            Canvas c = rt.GetComponentInParent<Canvas>();
            Camera cam = (c != null && c.renderMode != RenderMode.ScreenSpaceOverlay) ? c.worldCamera : null;
            Vector3[] corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 p0 = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 p2 = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            map[key] = Rect.MinMaxRect(p0.x, p0.y, p2.x, p2.y);
        }

        private static string FormatStageBadge(PlantState state)
        {
            switch (state)
            {
                case PlantState.Seedling: return "SEEDLING";
                case PlantState.Vegetative: return "VEG";
                case PlantState.Budding: return "BUDDING";
                case PlantState.Blooming: return "BLOOM";
                case PlantState.Wilting: return "WILT";
                case PlantState.Dormant: return "DORMANT";
                default: return state.ToString().ToUpperInvariant();
            }
        }

        private static Color GetStateColor(PlantState state)
        {
            switch (state)
            {
                case PlantState.Seedling: return Hex(0x37, 0xB9, 0x82);
                case PlantState.Vegetative: return Hex(0x2B, 0x9C, 0x6B);
                case PlantState.Budding: return Hex(0x4E, 0xA8, 0x7A);
                case PlantState.Blooming: return Hex(0xCA, 0x79, 0x53);
                case PlantState.Wilting: return Hex(0xE6, 0xAA, 0x48);
                case PlantState.Dormant: return Hex(0xE3, 0x61, 0x61);
                default: return Hex(0x1D, 0x47, 0x3B);
            }
        }

        private PlantSimulation[] GetPersistentScenePlants()
        {
            PlantSimulation[] all = FindObjectsByType<PlantSimulation>();
            PlantSimulation splitBaseline = splitViewportController != null ? splitViewportController.BaselineSimulation : null;
            List<PlantSimulation> list = new List<PlantSimulation>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                PlantSimulation ps = all[i];
                if (ps == null || (ps.gameObject.hideFlags & HideFlags.HideAndDontSave) != 0)
                    continue;
                if (splitBaseline != null && ps == splitBaseline)
                    continue;
                list.Add(ps);
            }
            return list.ToArray();
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (proceduralMesh == null) proceduralMesh = FindAnyObjectByType<ProceduralPlantMesh>();
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            if (interactionController == null) interactionController = FindAnyObjectByType<GardenInteractionController>();
            if (audioManager == null) audioManager = FindAnyObjectByType<GardenAudioManager>();
            if (benchmarkRunner == null) benchmarkRunner = FindAnyObjectByType<BenchmarkRunner>();
            if (runtimeProfiler == null) runtimeProfiler = FindAnyObjectByType<RuntimeProfiler>();
            if (splitViewportController == null) splitViewportController = FindAnyObjectByType<SplitViewportController>();
        }
    }
}
