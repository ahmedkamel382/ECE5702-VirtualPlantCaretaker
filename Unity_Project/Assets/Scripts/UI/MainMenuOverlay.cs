using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Unity.Scripting.LifecycleManagement;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Evaluation;
using VirtualPlantCaretaker.Simulation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace VirtualPlantCaretaker.UI
{
    /// <summary>
    /// Full-featured dark-botanical Main Menu, How to Play, Settings, and Credits overlay
    /// rendered above the live orbiting 3D greenhouse in Play Mode and standalone builds.
    /// Includes a standalone Full HD startup resolution/quality guard and zero-lag Settings toggles.
    /// Automatically bypassed in -batchmode and -m5AutoVerify automation runs.
    /// </summary>
    [AutoStaticsCleanup]
    public sealed partial class MainMenuOverlay : MonoBehaviour
    {
        public enum FrameRateCapMode
        {
            VSync = 0,
            Cap60 = 1,
            Uncapped = 2
        }

        public static MainMenuOverlay Instance { get; private set; }
        public static bool IsMenuOpen => Instance != null && Instance.menuOpen;

        public bool IsOpen => menuOpen;
        public string CurrentPanelName => !menuOpen ? "Closed" : activePanel;
        public Canvas MenuCanvas => menuCanvas;
        public bool DesiredFullScreen => desiredFullScreen;
        public FrameRateCapMode CurrentFrameRateMode => frameRateMode;
        public string SettingAudioLabel => settingAudioText != null ? settingAudioText.text : string.Empty;
        public string SettingSolverLabel => settingSolverText != null ? settingSolverText.text : string.Empty;
        public string SettingWeatherLabel => settingWeatherText != null ? settingWeatherText.text : string.Empty;
        public string SettingDisplayLabel => settingDisplayText != null ? settingDisplayText.text : string.Empty;
        public string SettingFrameRateLabel => settingFrameRateText != null ? settingFrameRateText.text : string.Empty;

        private const string HostObjectName = "__MainMenuOverlay__";
        private static readonly Vector3 TitleOrbitPivot = new Vector3(0f, 0.98f, 0f);

        private Canvas menuCanvas;
        private CanvasScaler menuScaler;
        private GameObject backdropObj;
        private GameObject titlePanel;
        private GameObject howToPlayPanel;
        private GameObject settingsPanel;
        private GameObject creditsPanel;

        // Title buttons
        private Button resumeBtn;
        private Image resumeBtnBg;
        private Button startNewBtn;
        private Image startNewBtnBg;
        private Button continueBtn;
        private Image continueBtnBg;
        private Text continueBtnText;

        // Settings button widgets (updated immediately on click frame)
        private Text settingAudioText;
        private Image settingAudioBg;
        private Text settingSolverText;
        private Image settingSolverBg;
        private Text settingWeatherText;
        private Image settingWeatherBg;
        private Text settingDisplayText;
        private Image settingDisplayBg;
        private Text settingFrameRateText;
        private Image settingFrameRateBg;
        private FrameRateCapMode frameRateMode = FrameRateCapMode.VSync;

        // Cached scene references (eliminates per-click / per-frame FindAnyObjectByType stalls)
        private GardenAudioManager cachedAudio;
        private DayNightCycle cachedDayNight;
        private GardenHUD cachedHud;
        private GardenInteractionController cachedInteraction;
        private CameraOrbitController cachedOrbit;
        private SplitViewportController cachedSplit;
        private Camera cachedMainCam;
        private readonly List<PlantSimulation> cachedPlants = new List<PlantSimulation>(4);

        // Saved component states while menu is open
        private bool cachedHudCanvasWasEnabled = true;
        private bool cachedInteractionWasEnabled = true;
        private bool cachedOrbitWasEnabled = true;
        private readonly Dictionary<PlantSimulation, bool> savedPauseStates = new Dictionary<PlantSimulation, bool>();

        // Explicit display-mode tracking (fixes async Screen.fullScreen label lag & 4:3 distortion)
        private bool desiredFullScreen;
        private float displayToggleGraceUntil;
        private int fullScreenTargetWidth = 1920;
        private int fullScreenTargetHeight = 1080;
        private int windowedTargetWidth = 1600;
        private int windowedTargetHeight = 900;

        private Font uiFont;
        private bool menuOpen;
        private bool hasStartedSession;
        private string activePanel = "Title";
        private float titleOrbitYaw = 18f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (ShouldBypassOverlay())
                return;

            if (Instance != null)
                return;

            GameObject go = new GameObject(HostObjectName);
            Instance = go.AddComponent<MainMenuOverlay>();
        }

        public static bool ShouldBypassOverlay()
        {
            if (Application.isBatchMode)
                return true;

            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-m5AutoVerify", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "-skipMainMenu", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasCliArg(string flag)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            ComputeTargetResolutions();
            ApplyCrispStartupDisplay();
            uiFont = ResolveCrispUiFont();
        }

        private void Start()
        {
            if (ShouldBypassOverlay())
            {
                Destroy(gameObject);
                return;
            }

            EnsureEventSystem();
            CacheSceneReferences();
            BuildCanvasHierarchy();
            OpenMenu(fromGameplay: false);
        }

        private void OnDestroy()
        {
            if (menuOpen)
            {
                RestoreGameplayComponents(unpausePlants: false);
                SetHudVisible(true);
            }
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                HandleEscapeKey();
            }
#endif
            if (menuOpen && activePanel == "Title" && !hasStartedSession)
            {
                AdvanceTitleOrbit(Time.unscaledDeltaTime);
            }

#if !UNITY_EDITOR
            // Reconcile external Alt+Enter switches once async SetResolution grace period completes
            if (menuOpen && activePanel == "Settings" && Time.unscaledTime >= displayToggleGraceUntil)
            {
                if (Screen.fullScreen != desiredFullScreen)
                {
                    desiredFullScreen = Screen.fullScreen;
                    UpdateDisplaySettingVisual();
                }
            }
#endif
        }

        private void ComputeTargetResolutions()
        {
            int sysW = Display.main != null && Display.main.systemWidth > 0 ? Display.main.systemWidth : 1920;
            int sysH = Display.main != null && Display.main.systemHeight > 0 ? Display.main.systemHeight : 1080;

            fullScreenTargetWidth = Mathf.Max(1280, sysW);
            fullScreenTargetHeight = Mathf.Max(720, sysH);

            // Pick a crisp 16:9 windowed resolution that fits comfortably inside the monitor work area
            if (sysW >= 1920 && sysH >= 1080)
            {
                windowedTargetWidth = 1600;
                windowedTargetHeight = 900;
            }
            else if (sysW >= 1366 && sysH >= 768)
            {
                windowedTargetWidth = 1280;
                windowedTargetHeight = 720;
            }
            else
            {
                int fitW = Mathf.Max(960, Mathf.FloorToInt(sysW * 0.85f));
                int fitH = Mathf.RoundToInt(fitW * 9f / 16f);
                if (fitH > Mathf.FloorToInt(sysH * 0.85f))
                {
                    fitH = Mathf.Max(540, Mathf.FloorToInt(sysH * 0.85f));
                    fitW = Mathf.RoundToInt(fitH * 16f / 9f);
                }
                windowedTargetWidth = fitW;
                windowedTargetHeight = fitH;
            }
        }

        private void ApplyCrispStartupDisplay()
        {
#if UNITY_EDITOR
            desiredFullScreen = Screen.fullScreen;
#else
            if (Application.isBatchMode || HasCliArg("-m5AutoVerify") || HasCliArg("-m5DemoRecord"))
            {
                desiredFullScreen = Screen.fullScreen;
                return;
            }

            // Default standalone gameplay to cool, quiet VSync (60 Hz) so laptop GPUs don't run uncapped at 98% load
            ApplyFrameRateMode(FrameRateCapMode.VSync);

            if (HasCliArg("-screen-width") || HasCliArg("-screen-height"))
            {
                desiredFullScreen = Screen.fullScreen;
                return;
            }

            // Force PC / High-Fidelity URP quality tier & full-res textures so standalone builds never degrade
            string[] qualityNames = QualitySettings.names;
            int pcIndex = -1;
            for (int i = 0; i < qualityNames.Length; i++)
            {
                if (string.Equals(qualityNames[i], "PC", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(qualityNames[i], "High Fidelity", StringComparison.OrdinalIgnoreCase))
                {
                    pcIndex = i;
                    break;
                }
            }
            if (pcIndex < 0 && qualityNames.Length > 0)
                pcIndex = qualityNames.Length - 1;

            if (pcIndex >= 0 && QualitySettings.GetQualityLevel() != pcIndex)
                QualitySettings.SetQualityLevel(pcIndex, applyExpensiveChanges: true);

            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

            // Override any stale Windows Registry Screenmanager low-res PlayerPrefs with crisp native Full HD
            desiredFullScreen = true;
            displayToggleGraceUntil = Time.unscaledTime + 0.75f;
            Screen.SetResolution(fullScreenTargetWidth, fullScreenTargetHeight, FullScreenMode.FullScreenWindow);
#endif
        }

        private static Font ResolveCrispUiFont()
        {
            if (!Application.isBatchMode)
            {
                try
                {
                    Font osFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Calibri", "Arial" }, 18);
                    if (osFont != null)
                        return osFont;
                }
                catch
                {
                    // Fall back cleanly on headless/non-Windows platforms
                }
            }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public void HandleEscapeKey()
        {
            if (!menuOpen)
            {
                OpenMenu(fromGameplay: true);
                return;
            }

            if (activePanel != "Title")
            {
                ShowTitlePanel();
            }
            else if (hasStartedSession)
            {
                OnResumeClicked();
            }
        }

        public void ToggleMenuFromGameplay()
        {
            if (menuOpen)
            {
                if (hasStartedSession)
                    OnResumeClicked();
            }
            else
            {
                OpenMenu(fromGameplay: true);
            }
        }

        public void OpenMenu(bool fromGameplay)
        {
            if (fromGameplay)
                hasStartedSession = true;

            CacheSceneReferences();

            if (!menuOpen)
            {
                PauseAllScenePlants(recordPrevious: true);
                SuspendGameplayInputControllers();
                SetHudVisible(false);
            }

            menuOpen = true;
            if (menuCanvas != null)
                menuCanvas.enabled = true;
            if (backdropObj != null)
                backdropObj.SetActive(true);

            ShowTitlePanel();
            RefreshDynamicButtons();
        }

        public void CloseMenu(bool unpausePlants)
        {
            menuOpen = false;
            activePanel = "Closed";
            if (backdropObj != null)
                backdropObj.SetActive(false);
            if (menuCanvas != null)
                menuCanvas.enabled = false;

            RestoreGameplayComponents(unpausePlants);
            SetHudVisible(true);

            if (cachedHud == null)
                cachedHud = FindAnyObjectByType<GardenHUD>();
            cachedHud?.RefreshUiNow();
        }

        public void ShowTitlePanel()
        {
            activePanel = "Title";
            SetActivePanels(title: true, howToPlay: false, settings: false, credits: false);
            RefreshDynamicButtons();
        }

        public void ShowHowToPlayPanel()
        {
            activePanel = "HowToPlay";
            SetActivePanels(title: false, howToPlay: true, settings: false, credits: false);
        }

        public void ShowSettingsPanel()
        {
            activePanel = "Settings";
            CacheSceneReferences();
            SetActivePanels(title: false, howToPlay: false, settings: true, credits: false);
            RefreshAllSettingsVisuals();
        }

        public void ShowCreditsPanel()
        {
            activePanel = "Credits";
            SetActivePanels(title: false, howToPlay: false, settings: false, credits: true);
        }

        public void OnResumeClicked()
        {
            hasStartedSession = true;
            CloseMenu(unpausePlants: false);
        }

        public void OnStartNewGardenClicked()
        {
            hasStartedSession = true;
            CacheSceneReferences();

            if (cachedSplit != null && cachedSplit.IsSplitActive)
                cachedSplit.DisableSplitView();

            for (int i = 0; i < cachedPlants.Count; i++)
            {
                PlantSimulation ps = cachedPlants[i];
                if (ps == null) continue;
                ps.SetBaselineMode(false);
                ps.SetTimeScale(1f);
                ps.ResetSimulation(true);
                ps.SetPaused(false);
            }

            if (cachedDayNight != null)
            {
                cachedDayNight.SetGrowLamp(false);
                cachedDayNight.SetWeatherMode(WeatherMode.Sunny, immediate: true);
                cachedDayNight.ResetClock(9.5f);
            }

            CloseMenu(unpausePlants: true);
            ResetCameraToOverview();
        }

        public void OnContinueSavedClicked()
        {
            if (!File.Exists(PlantSaveSystem.DefaultPath))
                return;

            hasStartedSession = true;
            CacheSceneReferences();

            if (cachedSplit != null && cachedSplit.IsSplitActive)
                cachedSplit.DisableSplitView();

            PlantSimulation[] plants = cachedPlants.ToArray();
            if (PlantSaveSystem.TryLoad(plants, out float savedHour))
            {
                cachedDayNight?.ResetClock(savedHour);
                CloseMenu(unpausePlants: true);
                ResetCameraToOverview();
            }
        }

        public void OnSplitViewStartClicked()
        {
            hasStartedSession = true;
            CacheSceneReferences();
            CloseMenu(unpausePlants: true);
            ResetCameraToOverview();

            if (cachedSplit != null && !cachedSplit.IsSplitActive)
                cachedSplit.EnableSplitView();
        }

        public void OnExitClicked()
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // Instant same-frame Settings toggles (zero FindAnyObjectByType stalls, zero async label lag)
        public void ToggleAudioSetting()
        {
            if (cachedAudio == null) cachedAudio = FindAnyObjectByType<GardenAudioManager>();
            if (cachedAudio != null) cachedAudio.ToggleMute();
            UpdateAudioSettingVisual();
            Canvas.ForceUpdateCanvases();
        }

        public void ToggleSolverSetting()
        {
            if (cachedPlants.Count == 0) RefreshCachedPlants();
            IntegrationMethod next = (cachedPlants.Count > 0 && cachedPlants[0] != null && cachedPlants[0].Integrator == IntegrationMethod.RK4)
                ? IntegrationMethod.Euler
                : IntegrationMethod.RK4;
            for (int i = 0; i < cachedPlants.Count; i++)
            {
                if (cachedPlants[i] != null)
                    cachedPlants[i].SetIntegrationMethod(next);
            }
            UpdateSolverSettingVisual(next);
            Canvas.ForceUpdateCanvases();
        }

        public void CycleWeatherSetting()
        {
            if (cachedDayNight == null) cachedDayNight = FindAnyObjectByType<DayNightCycle>();
            WeatherMode next = cachedDayNight != null ? cachedDayNight.CycleWeatherMode() : WeatherMode.Sunny;
            UpdateWeatherSettingVisual(next);
            Canvas.ForceUpdateCanvases();
        }

        public void ToggleDisplayMode()
        {
            desiredFullScreen = !desiredFullScreen;
            displayToggleGraceUntil = Time.unscaledTime + 0.65f;

            if (desiredFullScreen)
            {
                Screen.SetResolution(fullScreenTargetWidth, fullScreenTargetHeight, FullScreenMode.FullScreenWindow);
            }
            else
            {
                Screen.SetResolution(windowedTargetWidth, windowedTargetHeight, FullScreenMode.Windowed);
            }

            UpdateDisplaySettingVisual();
            Canvas.ForceUpdateCanvases();
        }

        public void CycleFrameRateMode()
        {
            FrameRateCapMode next = (FrameRateCapMode)(((int)frameRateMode + 1) % 3);
            ApplyFrameRateMode(next);
            UpdateFrameRateSettingVisual();
            Canvas.ForceUpdateCanvases();
        }

        public void ApplyFrameRateMode(FrameRateCapMode mode)
        {
            frameRateMode = mode;
            switch (mode)
            {
                case FrameRateCapMode.VSync:
                    QualitySettings.vSyncCount = 1;
                    Application.targetFrameRate = -1;
                    break;
                case FrameRateCapMode.Cap60:
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = 60;
                    break;
                case FrameRateCapMode.Uncapped:
                default:
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = -1;
                    break;
            }
        }

        private void AdvanceTitleOrbit(float dt)
        {
            if (cachedMainCam == null)
                cachedMainCam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
            if (cachedMainCam == null)
                return;

            titleOrbitYaw = (titleOrbitYaw + 8.5f * Mathf.Clamp(dt, 0f, 0.1f)) % 360f;
            float pitchRad = 18f * Mathf.Deg2Rad;
            float yawRad = titleOrbitYaw * Mathf.Deg2Rad;
            float distance = 3.15f;

            Vector3 offset = new Vector3(
                Mathf.Sin(yawRad) * Mathf.Cos(pitchRad),
                Mathf.Sin(pitchRad),
                -Mathf.Cos(yawRad) * Mathf.Cos(pitchRad)) * distance;

            cachedMainCam.transform.position = TitleOrbitPivot + offset;
            cachedMainCam.transform.LookAt(TitleOrbitPivot);
        }

        private void ResetCameraToOverview()
        {
            if (cachedOrbit == null) cachedOrbit = FindAnyObjectByType<CameraOrbitController>();
            if (cachedMainCam == null) cachedMainCam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
            if (cachedOrbit == null)
                return;

            Transform focus = cachedOrbit.OrbitTarget;
            if (focus == null && cachedPlants.Count > 0)
                focus = cachedPlants[0].transform;

            if (cachedMainCam != null && focus != null)
            {
                cachedOrbit.Configure(cachedMainCam, focus, 0f, 18f, 2.55f);
            }
            cachedOrbit.SetMode(CameraViewMode.Overview);
            cachedOrbit.SnapImmediate();
        }

        private void CacheSceneReferences()
        {
            if (cachedAudio == null) cachedAudio = FindAnyObjectByType<GardenAudioManager>();
            if (cachedDayNight == null) cachedDayNight = FindAnyObjectByType<DayNightCycle>();
            if (cachedHud == null) cachedHud = FindAnyObjectByType<GardenHUD>();
            if (cachedInteraction == null) cachedInteraction = FindAnyObjectByType<GardenInteractionController>();
            if (cachedOrbit == null) cachedOrbit = FindAnyObjectByType<CameraOrbitController>();
            if (cachedSplit == null) cachedSplit = FindAnyObjectByType<SplitViewportController>();
            if (cachedMainCam == null) cachedMainCam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
            RefreshCachedPlants();
        }

        private void RefreshCachedPlants()
        {
            cachedPlants.Clear();
            PlantSimulation[] all = FindObjectsByType<PlantSimulation>();
            PlantSimulation splitBaseline = cachedSplit != null ? cachedSplit.BaselineSimulation : null;
            for (int i = 0; i < all.Length; i++)
            {
                PlantSimulation ps = all[i];
                if (ps == null || (ps.gameObject.hideFlags & HideFlags.HideAndDontSave) != 0)
                    continue;
                if (splitBaseline != null && ps == splitBaseline)
                    continue;
                cachedPlants.Add(ps);
            }
        }

        private void SuspendGameplayInputControllers()
        {
            if (cachedInteraction != null)
            {
                cachedInteractionWasEnabled = cachedInteraction.enabled;
                cachedInteraction.enabled = false;
            }
            if (cachedOrbit != null)
            {
                cachedOrbitWasEnabled = cachedOrbit.enabled;
                cachedOrbit.enabled = false;
            }
        }

        private void RestoreGameplayComponents(bool unpausePlants)
        {
            if (cachedInteraction != null)
                cachedInteraction.enabled = cachedInteractionWasEnabled;
            if (cachedOrbit != null)
                cachedOrbit.enabled = cachedOrbitWasEnabled;

            if (unpausePlants)
            {
                for (int i = 0; i < cachedPlants.Count; i++)
                {
                    if (cachedPlants[i] != null)
                        cachedPlants[i].SetPaused(false);
                }
                savedPauseStates.Clear();
            }
            else
            {
                RestoreSavedPauseStates();
            }
        }

        private void PauseAllScenePlants(bool recordPrevious)
        {
            if (recordPrevious)
                savedPauseStates.Clear();

            for (int i = 0; i < cachedPlants.Count; i++)
            {
                PlantSimulation ps = cachedPlants[i];
                if (ps == null) continue;
                if (recordPrevious)
                    savedPauseStates[ps] = ps.IsPaused;
                ps.SetPaused(true);
            }
        }

        private void RestoreSavedPauseStates()
        {
            for (int i = 0; i < cachedPlants.Count; i++)
            {
                PlantSimulation ps = cachedPlants[i];
                if (ps == null) continue;
                if (savedPauseStates.TryGetValue(ps, out bool wasPaused))
                    ps.SetPaused(wasPaused);
                else
                    ps.SetPaused(false);
            }
            savedPauseStates.Clear();
        }

        private void SetHudVisible(bool visible)
        {
            if (cachedHud == null) cachedHud = FindAnyObjectByType<GardenHUD>();
            if (cachedHud == null || cachedHud.HudCanvas == null)
                return;

            if (!visible)
            {
                cachedHudCanvasWasEnabled = cachedHud.HudCanvas.enabled;
                cachedHud.HudCanvas.enabled = false;
            }
            else
            {
                cachedHud.HudCanvas.enabled = cachedHudCanvasWasEnabled;
            }
        }

        private void SetActivePanels(bool title, bool howToPlay, bool settings, bool credits)
        {
            if (titlePanel != null) titlePanel.SetActive(title);
            if (howToPlayPanel != null) howToPlayPanel.SetActive(howToPlay);
            if (settingsPanel != null) settingsPanel.SetActive(settings);
            if (creditsPanel != null) creditsPanel.SetActive(credits);
        }

        private void RefreshDynamicButtons()
        {
            if (resumeBtn != null)
                resumeBtn.gameObject.SetActive(hasStartedSession);

            if (startNewBtnBg != null)
                startNewBtnBg.color = hasStartedSession ? Hex(0x1D, 0x47, 0x3B) : Hex(0x37, 0xB9, 0x82);

            bool hasSave = File.Exists(PlantSaveSystem.DefaultPath);
            if (continueBtn != null)
                continueBtn.interactable = hasSave;
            if (continueBtnText != null)
                continueBtnText.text = hasSave ? "Continue / Load Saved Garden" : "Continue (No Save Yet)";
            if (continueBtnBg != null)
                continueBtnBg.color = hasSave ? Hex(0x1D, 0x47, 0x3B) : Hex(0x17, 0x2B, 0x26);
        }

        private void RefreshAllSettingsVisuals()
        {
            UpdateAudioSettingVisual();
            IntegrationMethod method = (cachedPlants.Count > 0 && cachedPlants[0] != null)
                ? cachedPlants[0].Integrator
                : IntegrationMethod.RK4;
            UpdateSolverSettingVisual(method);
            WeatherMode wm = cachedDayNight != null ? cachedDayNight.WeatherMode : WeatherMode.Sunny;
            UpdateWeatherSettingVisual(wm);
            UpdateDisplaySettingVisual();
            UpdateFrameRateSettingVisual();
        }

        private void UpdateAudioSettingVisual()
        {
            bool muted = cachedAudio != null && cachedAudio.IsMuted;
            if (settingAudioText != null)
                settingAudioText.text = muted ? "MUTED" : "ON (Spatial 3D)";
            if (settingAudioBg != null)
                settingAudioBg.color = muted ? Hex(0x8C, 0x3A, 0x3A) : Hex(0x27, 0x8A, 0x62);
        }

        private void UpdateSolverSettingVisual(IntegrationMethod method)
        {
            bool isRk4 = method == IntegrationMethod.RK4;
            if (settingSolverText != null)
                settingSolverText.text = isRk4 ? "RK4 (4th-Order)" : "Euler (1st-Order)";
            if (settingSolverBg != null)
                settingSolverBg.color = isRk4 ? Hex(0x27, 0x8A, 0x62) : Hex(0x1D, 0x47, 0x3B);
        }

        private void UpdateWeatherSettingVisual(WeatherMode mode)
        {
            if (settingWeatherText != null)
            {
                settingWeatherText.text = mode == WeatherMode.PartlyCloudy ? "Partly Cloudy" : mode.ToString();
            }
            if (settingWeatherBg != null)
            {
                settingWeatherBg.color = mode == WeatherMode.Sunny
                    ? Hex(0x27, 0x8A, 0x62)
                    : (mode == WeatherMode.PartlyCloudy ? Hex(0x2D, 0x68, 0x7A) : Hex(0x46, 0x58, 0x66));
            }
        }

        private void UpdateDisplaySettingVisual()
        {
            if (settingDisplayText != null)
            {
                settingDisplayText.text = desiredFullScreen
                    ? $"Fullscreen ({fullScreenTargetWidth}x{fullScreenTargetHeight})"
                    : $"Windowed ({windowedTargetWidth}x{windowedTargetHeight})";
            }
            if (settingDisplayBg != null)
            {
                settingDisplayBg.color = desiredFullScreen ? Hex(0x27, 0x8A, 0x62) : Hex(0x1D, 0x47, 0x3B);
            }
        }

        private void UpdateFrameRateSettingVisual()
        {
            if (settingFrameRateText != null)
            {
                settingFrameRateText.text = frameRateMode switch
                {
                    FrameRateCapMode.VSync => "VSync (Cool)",
                    FrameRateCapMode.Cap60 => "60 FPS",
                    _ => "Uncapped"
                };
            }
            if (settingFrameRateBg != null)
            {
                settingFrameRateBg.color = frameRateMode == FrameRateCapMode.Uncapped
                    ? Hex(0xCA, 0x79, 0x53)
                    : (frameRateMode == FrameRateCapMode.VSync ? Hex(0x27, 0x8A, 0x62) : Hex(0x2D, 0x68, 0x7A));
            }
        }

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null)
                return;

            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        private void BuildCanvasHierarchy()
        {
            GameObject canvasObj = new GameObject("MainMenuCanvas");
            canvasObj.transform.SetParent(transform, false);

            menuCanvas = canvasObj.AddComponent<Canvas>();
            menuCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            menuCanvas.sortingOrder = 100;
            menuCanvas.pixelPerfect = false;

            menuScaler = canvasObj.AddComponent<CanvasScaler>();
            menuScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            menuScaler.referenceResolution = new Vector2(1920f, 1080f);
            menuScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            menuScaler.matchWidthOrHeight = 0.5f;
            menuScaler.dynamicPixelsPerUnit = 2f;

            canvasObj.AddComponent<GraphicRaycaster>();

            // Translucent botanical vignette backdrop
            backdropObj = CreatePanel("MenuBackdrop", canvasObj.transform, Hex(0x09, 0x1A, 0x16, 152));
            StretchFull(backdropObj.GetComponent<RectTransform>());

            BuildTitlePanel(backdropObj.transform);
            BuildHowToPlayPanel(backdropObj.transform);
            BuildSettingsPanel(backdropObj.transform);
            BuildCreditsPanel(backdropObj.transform);
        }

        private void BuildTitlePanel(Transform parent)
        {
            titlePanel = CreateCenteredCard("TitleCard", parent, 730f, 690f);
            AddCardLayout(titlePanel, 34, 34, 28, 26, 14f);

            GameObject accent = CreatePanel("AccentBar", titlePanel.transform, Hex(0x37, 0xB9, 0x82));
            AddFixedHeight(accent, 5f);

            CreateLabel("Eyebrow", titlePanel.transform, "UNITY 6.7 LTS  •  URP FORWARD+  •  PROCEDURAL FSPM", 15, FontStyle.Bold, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleCenter, 24f);
            CreateLabel("GameTitle", titlePanel.transform, "VIRTUAL PLANT CARETAKER", 36, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleCenter, 48f);
            CreateLabel("Subtitle", titlePanel.transform, "Interactive 3D Procedural FSPM Botanical Simulation", 18, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleCenter, 28f);

            AddSpacer(titlePanel.transform, 6f);

            (resumeBtn, resumeBtnBg, _) = CreateMenuButton("BtnMenuResume", titlePanel.transform, "Resume Garden", Hex(0x37, 0xB9, 0x82), 54f, 18, OnResumeClicked);
            resumeBtn.gameObject.SetActive(false);

            (startNewBtn, startNewBtnBg, _) = CreateMenuButton("BtnMenuStartNew", titlePanel.transform, "Start New Garden", Hex(0x37, 0xB9, 0x82), 54f, 18, OnStartNewGardenClicked);
            (continueBtn, continueBtnBg, continueBtnText) = CreateMenuButton("BtnMenuContinue", titlePanel.transform, "Continue / Load Saved Garden", Hex(0x1D, 0x47, 0x3B), 52f, 17, OnContinueSavedClicked);
            CreateMenuButton("BtnMenuSplitView", titlePanel.transform, "Split-View Comparison (Proposed vs. Baseline)", Hex(0xCA, 0x79, 0x53), 52f, 17, OnSplitViewStartClicked);

            Transform row1 = CreateButtonRow(titlePanel.transform, 50f, 14f);
            CreateMenuButton("BtnMenuHowToPlay", row1, "How to Play", Hex(0x1D, 0x47, 0x3B), 50f, 17, ShowHowToPlayPanel, flex: true);
            CreateMenuButton("BtnMenuSettings", row1, "Settings", Hex(0x1D, 0x47, 0x3B), 50f, 17, ShowSettingsPanel, flex: true);

            Transform row2 = CreateButtonRow(titlePanel.transform, 50f, 14f);
            CreateMenuButton("BtnMenuCredits", row2, "Credits & About", Hex(0x1D, 0x47, 0x3B), 50f, 17, ShowCreditsPanel, flex: true);
            CreateMenuButton("BtnMenuExit", row2, "Exit", Hex(0x6E, 0x2A, 0x2A), 50f, 17, OnExitClicked, flex: true);

            AddSpacer(titlePanel.transform, 6f);
            CreateLabel("FooterHint", titlePanel.transform, "Esc: Menu  •  1–4 & Space: Care Tools  •  Right-Drag / Q·E: Orbit  •  Scroll: Zoom", 14, FontStyle.Normal, Hex(0x98, 0xC2, 0xAB), TextAnchor.MiddleCenter, 24f);
        }

        private void BuildHowToPlayPanel(Transform parent)
        {
            howToPlayPanel = CreateCenteredCard("HowToPlayCard", parent, 1140f, 845f);
            AddCardLayout(howToPlayPanel, 34, 34, 26, 26, 14f);

            GameObject accent = CreatePanel("AccentBar", howToPlayPanel.transform, Hex(0x37, 0xB9, 0x82));
            AddFixedHeight(accent, 5f);
            CreateLabel("Title", howToPlayPanel.transform, "HOW TO PLAY — VIRTUAL PLANT CARETAKER", 28, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleCenter, 38f);

            GameObject scrollObj = CreatePanel("HowToPlayScroll", howToPlayPanel.transform, Hex(0x0B, 0x1F, 0x1A, 228));
            LayoutElement scrollLe = scrollObj.AddComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 520f;
            ScrollRect sr = scrollObj.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.scrollSensitivity = 36f;

            GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(scrollObj.transform, false);
            StretchFull(viewport.GetComponent<RectTransform>(), 14f);

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            RectTransform cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.offsetMin = Vector2.zero;
            cRt.offsetMax = Vector2.zero;

            VerticalLayoutGroup cvlg = content.AddComponent<VerticalLayoutGroup>();
            cvlg.padding = new RectOffset(12, 12, 10, 16);
            cvlg.spacing = 12f;
            cvlg.childControlWidth = true;
            cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true;
            cvlg.childForceExpandHeight = false;
            ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sr.viewport = viewport.GetComponent<RectTransform>();
            sr.content = cRt;

            AddGuideSection(content.transform, "1. GOAL & MEET THE 3 PROCEDURAL SPECIES",
                "Nurture three 100% procedural botanical species from Seedling through Vegetative and Budding into full Blooming maturity by balancing Moisture M(t), Light L(t), and Nutrients N(t):\n" +
                "• Sunburst Herb (Left): Balanced water & light needs; fastest growth and lush radial flower crown.\n" +
                "• Desert Succulent (Center): Drought-tolerant fleshy rosette; SENSITIVE to overwatering root-rot (keep M < 0.75).\n" +
                "• Shade Orchid (Right): Loves higher moisture; SENSITIVE to bright light scorch (avoid Sunny midday + Grow Lamp ON).");

            AddGuideSection(content.transform, "2. CARE TOOLS & CONTROLS",
                "• Left-Click Plant / Pot / Soil: Select plant & apply active care tool (clicking the Grow Lamp toggles lighting).\n" +
                "• Key 1 — Water (+0.26 Moisture): Hydrates plant and darkens/glosses PBR soil via SoilWetnessController.\n" +
                "• Key 2 — Fertilize (+0.28 Nutrients): Boosts growth; avoid over-fertilizing above N > 0.95 (mild burn).\n" +
                "• Key 3 — Prune (+0.12 Health & overwater relief): Works on Vegetative+ plants (blocked on Seedlings).\n" +
                "• Key 4 — Grow Lamp: Adds +0.58 photosynthetic light at night or under Overcast skies.\n" +
                "• Space: Apply Active Tool   |   Right-Drag or Q / E: Orbit Camera   |   Scroll: Zoom   |   Esc: Open / Close Menu");

            AddGuideSection(content.transform, "3. HUD CONTROLS EXPLAINED",
                "• 1x / 10x / 60x & Pause: Synchronized across the whole greenhouse (all 3 plants accelerate or pause together).\n" +
                "• Weather: Cycle Sunny (1.00), PartlyCloudy (0.65), and Overcast (0.35) — dynamically adjusts light, shadows, and wind.\n" +
                "• Solver (RK4 / Euler): Live-switch numerical ODE integrators across all 3 plants.\n" +
                "• Cam (Overview / CloseUp) & Telemetry [-]/Controls [-]: Switch framing or collapse HUD drawers.\n" +
                "• Save / Load: Persist all 3 plants, FSM histories, solver, and greenhouse clock to JSON.\n" +
                "• Proposed / Baseline / Split View: Compare our regulated ODE against an unregulated Baseline side-by-side.\n" +
                "• Run Scientific 10 & FPS Scaling: Isolated benchmarks — never overwrite your live greenhouse plants.");

            CreateMenuButton("BtnBackFromHowToPlay", howToPlayPanel.transform, "Back to Main Menu", Hex(0x37, 0xB9, 0x82), 52f, 18, ShowTitlePanel);
            howToPlayPanel.SetActive(false);
        }

        private void BuildSettingsPanel(Transform parent)
        {
            settingsPanel = CreateCenteredCard("SettingsCard", parent, 820f, 616f);
            AddCardLayout(settingsPanel, 34, 34, 26, 24, 14f);

            GameObject accent = CreatePanel("AccentBar", settingsPanel.transform, Hex(0x37, 0xB9, 0x82));
            AddFixedHeight(accent, 5f);
            CreateLabel("Title", settingsPanel.transform, "SETTINGS", 28, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleCenter, 38f);

            (settingAudioBg, settingAudioText) = CreateSettingRow(
                settingsPanel.transform, "Audio (Spatial 3D & Ambience)", "BtnSettingAudio", "ON (Spatial 3D)", ToggleAudioSetting);

            (settingSolverBg, settingSolverText) = CreateSettingRow(
                settingsPanel.transform, "ODE Numerical Integrator", "BtnSettingSolver", "RK4 (4th-Order)", ToggleSolverSetting);

            (settingWeatherBg, settingWeatherText) = CreateSettingRow(
                settingsPanel.transform, "Greenhouse Weather", "BtnSettingWeather", "Sunny", CycleWeatherSetting);

            (settingDisplayBg, settingDisplayText) = CreateSettingRow(
                settingsPanel.transform, "Display Mode (16:9)", "BtnSettingDisplay", $"Fullscreen ({fullScreenTargetWidth}x{fullScreenTargetHeight})", ToggleDisplayMode);

            (settingFrameRateBg, settingFrameRateText) = CreateSettingRow(
                settingsPanel.transform, "Frame Rate Limit", "BtnSettingFrameRate", "VSync (Cool)", CycleFrameRateMode);

            AddSpacer(settingsPanel.transform, 8f);
            CreateMenuButton("BtnBackFromSettings", settingsPanel.transform, "Back to Main Menu", Hex(0x37, 0xB9, 0x82), 52f, 18, ShowTitlePanel);
            settingsPanel.SetActive(false);
        }

        private void BuildCreditsPanel(Transform parent)
        {
            creditsPanel = CreateCenteredCard("CreditsCard", parent, 940f, 670f);
            AddCardLayout(creditsPanel, 34, 34, 28, 26, 14f);

            GameObject accent = CreatePanel("AccentBar", creditsPanel.transform, Hex(0x37, 0xB9, 0x82));
            AddFixedHeight(accent, 5f);
            CreateLabel("Title", creditsPanel.transform, "CREDITS & ABOUT", 28, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleCenter, 38f);
            CreateLabel("Course", creditsPanel.transform, "AASTMT — Department of Computer Engineering (ECE5702: Virtual Plant Caretaker)", 17, FontStyle.Bold, Hex(0xA6, 0xCD, 0xB4), TextAnchor.MiddleCenter, 26f);

            GameObject bodyBox = CreatePanel("CreditsBody", creditsPanel.transform, Hex(0x0B, 0x1F, 0x1A, 228));
            LayoutElement bLe = bodyBox.AddComponent<LayoutElement>();
            bLe.flexibleHeight = 1f;
            bLe.minHeight = 400f;
            VerticalLayoutGroup bvlg = bodyBox.AddComponent<VerticalLayoutGroup>();
            bvlg.padding = new RectOffset(22, 22, 16, 16);
            bvlg.spacing = 10f;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;

            CreateWrappedText("TeamHeader", bodyBox.transform, "PURE-UNITY PROCEDURAL DEVELOPMENT TEAM", 17, FontStyle.Bold, Hex(0x37, 0xB9, 0x82));
            CreateWrappedText("TeamList", bodyBox.transform,
                "• Roaa Ahmed Omran — Physiology & ODE Engine (Coupled RK4/Euler, 3 Species & Hysteresis FSM)\n" +
                "• Ahmed Khalid — Procedural FSPM Geometry & URP Forward+ Shader (3 Silhouettes & LOD0–LOD2)\n" +
                "• Omar Abdel Nasser — Interactive Care Mechanics & Camera (3D Raycast Tools, Burst VFX & Orbit)\n" +
                "• Hazem Taha — Dynamic Environment & Spatial Audio (24h Solar Arc, PBR Soil & 44.1 kHz Audio)\n" +
                "• Bassel Adel — Evaluation, Split-View & UI (Controlled Baseline, HUD, Benchmarks & IEEE Plots)",
                16, FontStyle.Normal, Hex(0xF5, 0xF7, 0xEF));

            CreateWrappedText("TechDisclosure", bodyBox.transform,
                "Engine & Provenance: Unity 6.7 LTS (6000.7.0f1), URP 17.7.0 Forward+, C#. Zero external 3D plant models — all botanical geometry, foliage wind shaders, particle/soil/wood textures, and 44.1 kHz spatial audio are 100% procedurally generated in code.",
                15, FontStyle.Normal, Hex(0xA6, 0xCD, 0xB4));

            CreateWrappedText("ScopeNotice", bodyBox.transform,
                "Academic Scope: Built strictly for interactive multimedia graphics and simulation engineering evaluation — no clinical or therapeutic claims are made.",
                15, FontStyle.Italic, Hex(0xE6, 0xAA, 0x48));

            CreateMenuButton("BtnBackFromCredits", creditsPanel.transform, "Back to Main Menu", Hex(0x37, 0xB9, 0x82), 52f, 18, ShowTitlePanel);
            creditsPanel.SetActive(false);
        }

        private (Image bg, Text txt) CreateSettingRow(Transform parent, string labelText, string btnName, string initialValue, Action onClick)
        {
            GameObject row = CreatePanel(btnName + "_Row", parent, Hex(0x0B, 0x1F, 0x1A, 224));
            LayoutElement rLe = row.AddComponent<LayoutElement>();
            rLe.preferredHeight = 62f;
            rLe.minHeight = 62f;

            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(20, 14, 9, 9);
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            Text lbl = CreateLabel("Label", row.transform, labelText, 18, FontStyle.Bold, Hex(0xF5, 0xF7, 0xEF), TextAnchor.MiddleLeft, 40f);
            lbl.GetComponent<LayoutElement>().flexibleWidth = 1f;

            var btn = CreateMenuButton(btnName, row.transform, initialValue, Hex(0x1D, 0x47, 0x3B), 44f, 16, onClick);
            LayoutElement bLe = btn.btn.GetComponent<LayoutElement>();
            bLe.preferredWidth = 268f;
            bLe.minWidth = 268f;
            return (btn.bg, btn.txt);
        }

        private void AddGuideSection(Transform parent, string heading, string body)
        {
            CreateWrappedText("Heading", parent, heading, 18, FontStyle.Bold, Hex(0x37, 0xB9, 0x82));
            CreateWrappedText("Body", parent, body, 16, FontStyle.Normal, Hex(0xF5, 0xF7, 0xEF));
        }

        private GameObject CreateCenteredCard(string name, Transform parent, float width, float height)
        {
            GameObject card = CreatePanel(name, parent, Hex(0x10, 0x2D, 0x26, 244));
            RectTransform rt = card.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = Vector2.zero;
            return card;
        }

        private VerticalLayoutGroup AddCardLayout(GameObject card, int l, int r, int t, int b, float spacing)
        {
            VerticalLayoutGroup vlg = card.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(l, r, t, b);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            return vlg;
        }

        private Transform CreateButtonRow(Transform parent, float height, float spacing)
        {
            GameObject row = new GameObject("ButtonRow", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            HorizontalLayoutGroup hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row.transform;
        }

        private (Button btn, Image bg, Text txt) CreateMenuButton(
            string name, Transform parent, string label, Color bgColor, float height, int fontSize, Action onClick, bool flex = false)
        {
            GameObject obj = CreatePanel(name, parent, bgColor);
            LayoutElement le = obj.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            if (flex) le.flexibleWidth = 1f;

            Button btn = obj.AddComponent<Button>();
            Image img = obj.GetComponent<Image>();
            btn.targetGraphic = img;

            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            cb.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.75f);
            btn.colors = cb;

            btn.onClick.AddListener(() => onClick?.Invoke());

            GameObject txtObj = new GameObject("Text", typeof(RectTransform));
            txtObj.transform.SetParent(obj.transform, false);
            StretchFull(txtObj.GetComponent<RectTransform>(), 8f);
            Text txt = txtObj.AddComponent<Text>();
            txt.font = uiFont;
            txt.text = label;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.color = Hex(0xF5, 0xF7, 0xEF);
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;

            return (btn, img, txt);
        }

        private Text CreateLabel(string name, Transform parent, string text, int size, FontStyle style, Color color, TextAnchor anchor, float height)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            LayoutElement le = obj.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            Text t = obj.AddComponent<Text>();
            t.font = uiFont;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = anchor;
            t.raycastTarget = false;
            return t;
        }

        private Text CreateWrappedText(string name, Transform parent, string text, int size, FontStyle style, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            Text t = obj.AddComponent<Text>();
            t.font = uiFont;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = TextAnchor.UpperLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.24f;
            t.raycastTarget = false;
            return t;
        }

        private void AddSpacer(Transform parent, float height)
        {
            GameObject sp = new GameObject("Spacer", typeof(RectTransform));
            sp.transform.SetParent(parent, false);
            AddFixedHeight(sp, height);
        }

        private void AddFixedHeight(GameObject obj, float h)
        {
            LayoutElement le = obj.AddComponent<LayoutElement>();
            le.preferredHeight = h;
            le.minHeight = h;
        }

        private GameObject CreatePanel(string name, Transform parent, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            Image img = obj.AddComponent<Image>();
            img.color = color;
            return obj;
        }

        private static void StretchFull(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static Color Hex(byte r, byte g, byte b, byte a = 255)
        {
            return new Color32(r, g, b, a);
        }
    }
}
