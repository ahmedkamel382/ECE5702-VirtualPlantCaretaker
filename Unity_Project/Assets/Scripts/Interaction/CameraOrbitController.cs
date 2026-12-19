using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Camera framing mode used by <see cref="CameraOrbitController"/>.
    /// </summary>
    public enum CameraViewMode
    {
        Overview = 0,
        CloseUp = 1
    }

    /// <summary>
    /// Smooth damped spherical orbit, zoom clamping, and focus camera controller (Member 3).
    /// Uses exponential smoothing (Lecture 1) on spherical coordinates so yaw/pitch/distance
    /// are frame-rate independent, and LookAt framing (Lecture 3) toward the active pivot.
    /// Supports Overview Mode (frames all registered potted plants) and Close-Up Mode
    /// (frames the selected plant), with right-drag orbit, Q/E keyboard yaw, and scroll zoom.
    /// Owned by Member 3 (Interactive Care Mechanics, 3D Raycasting, Particle Feedback &amp; Camera Controller).
    /// </summary>
    public class CameraOrbitController : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Transform orbitTarget;

        [Header("Orbit Limits")]
        [SerializeField] private float defaultDistance = 3.2f;
        [SerializeField] private float minDistance = 1.6f;
        [SerializeField] private float maxDistance = 5.5f;
        [SerializeField] private float defaultYawDegrees = 32f;
        [SerializeField] private float defaultPitchDegrees = 22f;
        [SerializeField] private float minPitchDegrees = 8f;
        [SerializeField] private float maxPitchDegrees = 68f;
        [SerializeField] private float closeUpHeightOffset = 0.55f;

        [Header("Damping & Input")]
        [Tooltip("Exponential smoothing rate (1/s) for orbit yaw/pitch responsiveness.")]
        [SerializeField] private float orbitDamping = 9f;
        [Tooltip("Exponential smoothing rate (1/s) for pivot & distance focus transitions.")]
        [SerializeField] private float focusDamping = 5.5f;
        [SerializeField] private float orbitSensitivity = 0.25f;
        [SerializeField] private float pitchSensitivity = 0.20f;
        [SerializeField] private float keyboardYawSpeed = 65f;
        [SerializeField] private float zoomSpeed = 0.002f;
        [SerializeField] private float overviewFramingMargin = 1.30f;

        private readonly List<Transform> overviewTargets = new List<Transform>();
        private Bounds overviewBounds = new Bounds(new Vector3(0f, 0.85f, 0f), new Vector3(1f, 1.5f, 1f));
        private float nextOverviewBoundsRefreshTime;
        private float overviewZoomScale = 1f;

        private float currentYawDegrees;
        private float currentPitchDegrees;
        private float currentDistance;
        private float targetYawDegrees;
        private float targetPitchDegrees;
        private float targetDistance;
        private float closeUpDistance;
        private Vector3 smoothedPivot;
        private bool initialized;
        private Func<Vector2, bool> pointerOverUiCheck;

        public CameraViewMode CurrentMode { get; private set; } = CameraViewMode.CloseUp;
        public bool IsCloseUp => CurrentMode == CameraViewMode.CloseUp;
        public bool IsInitialized => initialized;
        public Camera TargetCamera => targetCamera;
        public Transform OrbitTarget => orbitTarget;
        public float OrbitYawDegrees => targetYawDegrees;
        public float OrbitPitchDegrees => targetPitchDegrees;
        public float OrbitDistance => targetDistance;
        public float MinDistance => minDistance;
        public float MaxDistance => maxDistance;
        public float MinPitchDegrees => minPitchDegrees;
        public float MaxPitchDegrees => maxPitchDegrees;

        private void Awake()
        {
            ResolveCamera();
            if (!initialized)
            {
                if (orbitTarget == null)
                {
                    PlantSimulation sim = FindAnyObjectByType<PlantSimulation>();
                    if (sim != null)
                    {
                        orbitTarget = sim.transform;
                    }
                }

                targetYawDegrees = defaultYawDegrees;
                targetPitchDegrees = Mathf.Clamp(defaultPitchDegrees, minPitchDegrees, maxPitchDegrees);
                targetDistance = Mathf.Clamp(defaultDistance, minDistance, maxDistance);
                closeUpDistance = targetDistance;

                if (Application.isPlaying)
                {
                    SnapImmediate();
                }
            }
        }

        /// <summary>
        /// Assigns scene references and initial orbit angles/distances. Called by
        /// <see cref="GardenInteractionController"/> during wiring; snaps the camera only in Play mode.
        /// </summary>
        public void Configure(
            Camera cameraRef,
            Transform focusTarget,
            float yawDegrees,
            float pitchDegrees,
            float initialDistance,
            float minDistanceOverride = -1f,
            float maxDistanceOverride = -1f)
        {
            if (cameraRef != null)
            {
                targetCamera = cameraRef;
            }

            if (focusTarget != null)
            {
                orbitTarget = focusTarget;
            }

            if (minDistanceOverride > 0f)
            {
                minDistance = minDistanceOverride;
            }

            if (maxDistanceOverride > 0f)
            {
                maxDistance = Mathf.Max(minDistance, maxDistanceOverride);
            }

            targetYawDegrees = yawDegrees;
            targetPitchDegrees = Mathf.Clamp(pitchDegrees, minPitchDegrees, maxPitchDegrees);
            targetDistance = Mathf.Clamp(initialDistance, minDistance, maxDistance);
            closeUpDistance = targetDistance;

            if (Application.isPlaying)
            {
                SnapImmediate();
            }
        }

        public void SetPointerOverUICheck(Func<Vector2, bool> check)
        {
            pointerOverUiCheck = check;
        }

        public void SetOrbitTarget(Transform target)
        {
            if (target != null)
            {
                orbitTarget = target;
            }
        }

        /// <summary>
        /// Registers the plant transforms framed by Overview Mode.
        /// </summary>
        public void SetOverviewTargets(IEnumerable<Transform> targets)
        {
            overviewTargets.Clear();
            if (targets != null)
            {
                foreach (Transform target in targets)
                {
                    if (target != null)
                    {
                        overviewTargets.Add(target);
                    }
                }
            }

            RefreshOverviewBounds();
            nextOverviewBoundsRefreshTime = Time.unscaledTime + 0.5f;
        }

        /// <summary>
        /// Smoothly moves the camera to frame the given transform in Close-Up mode, or switches to Overview.
        /// </summary>
        public void FocusOn(Transform target, bool closeUp = true)
        {
            if (target != null)
            {
                orbitTarget = target;
            }

            SetMode(closeUp ? CameraViewMode.CloseUp : CameraViewMode.Overview);
        }

        public void SetMode(CameraViewMode mode)
        {
            CurrentMode = mode;
            if (mode == CameraViewMode.CloseUp)
            {
                targetDistance = Mathf.Clamp(closeUpDistance, minDistance, maxDistance);
            }
            else
            {
                RefreshOverviewBounds();
                nextOverviewBoundsRefreshTime = Time.unscaledTime + 0.5f;
            }
        }

        public void ToggleViewMode()
        {
            SetMode(CurrentMode == CameraViewMode.CloseUp ? CameraViewMode.Overview : CameraViewMode.CloseUp);
        }

        /// <summary>
        /// Immediately places the camera at the exact target orbit pose (no smoothing).
        /// </summary>
        public void SnapImmediate()
        {
            ResolveCamera();
            if (targetCamera == null)
            {
                return;
            }

            RefreshOverviewBounds();
            nextOverviewBoundsRefreshTime = Time.unscaledTime + 0.5f;

            ComputeDesiredPose(out Vector3 desiredPivot, out float desiredDistance);
            currentYawDegrees = targetYawDegrees;
            currentPitchDegrees = targetPitchDegrees;
            currentDistance = desiredDistance;
            smoothedPivot = desiredPivot;
            initialized = true;
            ApplyCameraTransform();
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
            {
                ResolveCamera();
            }

            if (targetCamera == null)
            {
                return;
            }

            if (!initialized)
            {
                targetYawDegrees = defaultYawDegrees;
                targetPitchDegrees = Mathf.Clamp(defaultPitchDegrees, minPitchDegrees, maxPitchDegrees);
                targetDistance = Mathf.Clamp(defaultDistance, minDistance, maxDistance);
                closeUpDistance = targetDistance;
                SnapImmediate();
                if (!initialized)
                {
                    return;
                }
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            HandleInput(dt);
            ComputeDesiredPose(out Vector3 desiredPivot, out float desiredDistance);

            float orbitAlpha = 1f - Mathf.Exp(-Mathf.Max(0.01f, orbitDamping) * dt);
            float focusAlpha = 1f - Mathf.Exp(-Mathf.Max(0.01f, focusDamping) * dt);

            currentYawDegrees = Mathf.LerpAngle(currentYawDegrees, targetYawDegrees, orbitAlpha);
            currentPitchDegrees = Mathf.Lerp(currentPitchDegrees, targetPitchDegrees, orbitAlpha);
            currentDistance = Mathf.Lerp(currentDistance, desiredDistance, focusAlpha);
            smoothedPivot = Vector3.Lerp(smoothedPivot, desiredPivot, focusAlpha);

            ApplyCameraTransform();
        }

        private void HandleInput(float dt)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.qKey.isPressed)
                {
                    targetYawDegrees -= keyboardYawSpeed * dt;
                }

                if (keyboard.eKey.isPressed)
                {
                    targetYawDegrees += keyboardYawSpeed * dt;
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            Vector2 mousePos = mouse.position.ReadValue();
            if (pointerOverUiCheck != null && pointerOverUiCheck(mousePos))
            {
                return;
            }

            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                targetYawDegrees += delta.x * orbitSensitivity;
                targetPitchDegrees = Mathf.Clamp(targetPitchDegrees - delta.y * pitchSensitivity, minPitchDegrees, maxPitchDegrees);
            }

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                if (CurrentMode == CameraViewMode.Overview)
                {
                    overviewZoomScale = Mathf.Clamp(overviewZoomScale - scrollY * zoomSpeed * 0.25f, 0.75f, 1.4f);
                }
                else
                {
                    targetDistance = Mathf.Clamp(targetDistance - scrollY * zoomSpeed, minDistance, maxDistance);
                    closeUpDistance = targetDistance;
                }
            }
#endif
        }

        private void ComputeDesiredPose(out Vector3 desiredPivot, out float desiredDistance)
        {
            if (CurrentMode == CameraViewMode.Overview)
            {
                if (Time.unscaledTime >= nextOverviewBoundsRefreshTime)
                {
                    RefreshOverviewBounds();
                    nextOverviewBoundsRefreshTime = Time.unscaledTime + 0.5f;
                }

                desiredPivot = overviewBounds.center;

                float fov = targetCamera != null ? targetCamera.fieldOfView : 45f;
                float aspect = targetCamera != null && targetCamera.aspect > 0.01f ? targetCamera.aspect : 1.6f;
                float halfVerticalRad = fov * 0.5f * Mathf.Deg2Rad;
                float halfHorizontalRad = Mathf.Atan(Mathf.Tan(halfVerticalRad) * aspect);

                float distanceByHeight = overviewBounds.extents.y / Mathf.Max(0.05f, Mathf.Tan(halfVerticalRad));
                float distanceByWidth = overviewBounds.extents.x / Mathf.Max(0.05f, Mathf.Tan(halfHorizontalRad));
                float framedDistance = (Mathf.Max(distanceByHeight, distanceByWidth) * overviewFramingMargin + overviewBounds.extents.z) * overviewZoomScale;
                desiredDistance = Mathf.Clamp(framedDistance, minDistance, maxDistance);
            }
            else
            {
                Vector3 focusPos = orbitTarget != null ? orbitTarget.position : new Vector3(0f, 0.85f, 0f);
                desiredPivot = focusPos + Vector3.up * closeUpHeightOffset;
                desiredDistance = Mathf.Clamp(targetDistance, minDistance, maxDistance);
            }
        }

        private void RefreshOverviewBounds()
        {
            bool hasAny = false;
            Bounds combined = new Bounds();

            for (int i = 0; i < overviewTargets.Count; i++)
            {
                Transform target = overviewTargets[i];
                if (target == null)
                {
                    continue;
                }

                Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Renderer renderer = renderers[r];
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    if (!hasAny)
                    {
                        combined = renderer.bounds;
                        hasAny = true;
                    }
                    else
                    {
                        combined.Encapsulate(renderer.bounds);
                    }
                }
            }

            if (!hasAny && orbitTarget != null)
            {
                combined = new Bounds(
                    orbitTarget.position + Vector3.up * closeUpHeightOffset,
                    new Vector3(0.9f, 1.4f, 0.9f));
                hasAny = true;
            }

            if (!hasAny)
            {
                combined = new Bounds(new Vector3(0f, 0.85f, 0f), new Vector3(1f, 1.5f, 1f));
            }

            overviewBounds = combined;
        }

        private void ApplyCameraTransform()
        {
            if (targetCamera == null)
            {
                return;
            }

            Quaternion orbitRotation = Quaternion.Euler(currentPitchDegrees, currentYawDegrees, 0f);
            Vector3 position = smoothedPivot + orbitRotation * new Vector3(0f, 0f, -currentDistance);
            targetCamera.transform.position = position;

            Vector3 lookDirection = smoothedPivot - position;
            if (lookDirection.sqrMagnitude > 0.0001f)
            {
                targetCamera.transform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            }
        }

        private void ResolveCamera()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }
        }
    }
}
