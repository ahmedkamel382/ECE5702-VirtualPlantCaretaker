using System;
using UnityEngine;
using UnityEngine.UI;
using Unity.Scripting.LifecycleManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VirtualPlantCaretaker.UI
{
    /// <summary>
    /// Opt-in live demo presentation caption bar toggled with F9 (Left/Right or PageUp/PageDown
    /// to step slides). Completely hidden by default, inert in -batchmode / -m5AutoVerify,
    /// and click-through (no GraphicRaycaster, raycastTarget = false on all graphics).
    /// </summary>
    [AutoStaticsCleanup]
    public sealed partial class DemoCaptionOverlay : MonoBehaviour
    {
        public static DemoCaptionOverlay Instance { get; private set; }

        public bool IsVisible => isVisible;
        public int CurrentSlideIndex => currentSlideIndex;
        public int SlideCount => slides.Length;

        private const string HostObjectName = "__DemoCaptionOverlay__";

        private readonly (string tag, string caption)[] slides =
        {
            ("01 / 10  •  MAIN MENU & GREENHOUSE",
             "Welcome to Virtual Plant Caretaker (Unity 6.7 LTS, URP Forward+) — a 100% procedural 3D botanical simulation with zero downloaded plant models."),
            ("02 / 10  •  THREE PROCEDURAL SPECIES",
             "Three distinct species generated live in C#: Sunburst Herb (fast balanced growth), Desert Succulent (drought-tolerant rosette), and Shade Orchid (bilateral blossoms)."),
            ("03 / 10  •  WATER, FERTILIZE & PBR SOIL WETNESS",
             "Clicking a plant fires 3D inverse-projection raycasts, procedural URP water/sparkle bursts, spatial 3D audio, and dynamic PBR soil darkening & gloss."),
            ("04 / 10  •  STAGE-AWARE PRUNING & VALIDATION",
             "Care actions enforce biological rules and cooldowns: pruning a Seedling is safely rejected (InvalidStage), while mature plants gain +0.12 health & overwater relief."),
            ("05 / 10  •  WEATHER, DAY/NIGHT & FORWARD+ GROW LAMP",
             "24-hour solar arc, weather attenuation (Sunny / PartlyCloudy / Overcast), equal-power day/night audio crossfade, and an overhead URP Forward+ Grow Lamp spotlight."),
            ("06 / 10  •  60x ACCELERATED GROWTH & RK4/EULER SOLVER",
             "Sub-stepped RK4 & Euler ODE solvers keep 1x, 10x, and 60x acceleration numerically stable while meshes rebuild dynamically from Seedling to Blooming at LOD0."),
            ("07 / 10  •  MULTI-SPECIES PHYSIOLOGICAL STRESS",
             "Each species reacts differently to mistreatment: Desert Succulent suffers overwatering root-rot, Shade Orchid scorches under intense light, and Herb wilts with hysteresis."),
            ("08 / 10  •  LECTURE 6 SPLIT-VIEW COMPARISON",
             "Side-by-side Camera.rect Split View runs synchronized care on our Regulated Proposed ODE (Left) vs. an Unregulated Baseline (Right), exposing overwatering divergence."),
            ("09 / 10  •  JSON SAVE / LOAD PERSISTENCE",
             "Full garden state — all 3 species' physiology, FSM transition logs, integrator choice, and greenhouse clock — persists atomically to JSON and restores cleanly."),
            ("10 / 10  •  SCIENTIFIC BENCHMARKS & 12 IEEE FIGURES",
             "Isolated 30-scenario Scientific suite (30/30 PASS), Euler-vs-RK4 SSE study, 18-run DX11 scaling (>246 FPS at 9 plants), and 12 one-command reproducible IEEE plots.")
        };

        private Canvas captionCanvas;
        private GameObject barObj;
        private Text tagText;
        private Text bodyText;
        private Font uiFont;
        private bool isVisible;
        private int currentSlideIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (MainMenuOverlay.ShouldBypassOverlay())
                return;

            if (Instance != null)
                return;

            GameObject go = new GameObject(HostObjectName);
            Instance = go.AddComponent<DemoCaptionOverlay>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null)
                uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 14);
        }

        private void Start()
        {
            if (MainMenuOverlay.ShouldBypassOverlay())
            {
                Destroy(gameObject);
                return;
            }

            BuildCaptionCanvas();
            SetVisible(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.f9Key.wasPressedThisFrame)
            {
                ToggleVisible();
            }
            else if (isVisible)
            {
                if (kb.rightArrowKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame)
                    NextSlide();
                else if (kb.leftArrowKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame)
                    PreviousSlide();
            }
#endif
        }

        public void ToggleVisible() => SetVisible(!isVisible);

        public void SetVisible(bool visible)
        {
            isVisible = visible;
            if (captionCanvas != null) captionCanvas.enabled = visible;
            if (barObj != null) barObj.SetActive(visible);
            if (visible) RefreshSlideText();
        }

        public void NextSlide()
        {
            currentSlideIndex = (currentSlideIndex + 1) % slides.Length;
            RefreshSlideText();
        }

        public void PreviousSlide()
        {
            currentSlideIndex = (currentSlideIndex - 1 + slides.Length) % slides.Length;
            RefreshSlideText();
        }

        public void SetSlide(int index)
        {
            currentSlideIndex = Mathf.Clamp(index, 0, slides.Length - 1);
            RefreshSlideText();
        }

        private void RefreshSlideText()
        {
            var slide = slides[currentSlideIndex];
            if (tagText != null)
                tagText.text = $"{slide.tag}    [F9: Hide  •  ← / →: Step Captions]";
            if (bodyText != null)
                bodyText.text = slide.caption;
        }

        private void BuildCaptionCanvas()
        {
            GameObject canvasObj = new GameObject("DemoCaptionCanvas");
            canvasObj.transform.SetParent(transform, false);

            captionCanvas = canvasObj.AddComponent<Canvas>();
            captionCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            captionCanvas.sortingOrder = 90;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1366f, 768f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Deliberately NO GraphicRaycaster so mouse clicks pass cleanly through to gameplay!

            barObj = new GameObject("CaptionBar", typeof(RectTransform));
            barObj.transform.SetParent(canvasObj.transform, false);
            Image bg = barObj.AddComponent<Image>();
            bg.color = new Color32(10, 24, 21, 232);
            bg.raycastTarget = false;

            RectTransform rt = barObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.16f, 0f);
            rt.anchorMax = new Vector2(0.84f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(0f, 50f);
            rt.offsetMax = new Vector2(0f, 126f);

            VerticalLayoutGroup vlg = barObj.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(18, 18, 8, 8);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            GameObject tagObj = new GameObject("CaptionTag", typeof(RectTransform));
            tagObj.transform.SetParent(barObj.transform, false);
            tagObj.AddComponent<LayoutElement>().preferredHeight = 16f;
            tagText = tagObj.AddComponent<Text>();
            tagText.font = uiFont;
            tagText.fontSize = 11;
            tagText.fontStyle = FontStyle.Bold;
            tagText.color = new Color32(55, 185, 130, 255);
            tagText.alignment = TextAnchor.MiddleLeft;
            tagText.raycastTarget = false;

            GameObject bodyObj = new GameObject("CaptionBody", typeof(RectTransform));
            bodyObj.transform.SetParent(barObj.transform, false);
            LayoutElement bodyLe = bodyObj.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            bodyText = bodyObj.AddComponent<Text>();
            bodyText.font = uiFont;
            bodyText.fontSize = 14;
            bodyText.fontStyle = FontStyle.Bold;
            bodyText.color = new Color32(245, 247, 239, 255);
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.lineSpacing = 1.15f;
            bodyText.raycastTarget = false;

            RefreshSlideText();
        }
    }
}
