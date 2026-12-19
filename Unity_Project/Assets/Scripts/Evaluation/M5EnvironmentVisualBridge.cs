using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Lightweight Member 5 scene integration bridge forwarding Member 4 DayNightCycle wind &amp;
    /// directional solar/lamp sources to Member 1 (SetLightSources for phototropism DominantLightDir)
    /// and Member 2 (PlantVisualController.SetWindParameters) without modifying M1, M2, or M4 scripts.
    /// Lives in its own matching script file so Unity serializes a standard MonoScript asset GUID.
    /// </summary>
    public class M5EnvironmentVisualBridge : MonoBehaviour
    {
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private Transform growLampTransform;
        [SerializeField] private List<PlantSimulation> simulations = new List<PlantSimulation>();
        [SerializeField] private List<PlantVisualController> visualControllers = new List<PlantVisualController>();

        public void ConfigureLinks(
            DayNightCycle targetDayNight,
            Transform targetGrowLamp,
            IEnumerable<PlantSimulation> targetSimulations,
            IEnumerable<PlantVisualController> targetVisuals)
        {
            dayNightCycle = targetDayNight;
            growLampTransform = targetGrowLamp;
            simulations.Clear();
            if (targetSimulations != null)
            {
                foreach (var s in targetSimulations)
                {
                    if (s != null && !simulations.Contains(s)) simulations.Add(s);
                }
            }
            visualControllers.Clear();
            if (targetVisuals != null)
            {
                foreach (var v in targetVisuals)
                {
                    if (v != null && !visualControllers.Contains(v)) visualControllers.Add(v);
                }
            }
        }

        private void LateUpdate()
        {
            PushEnvironmentNow();
        }

        public void PushEnvironmentNow()
        {
            if (dayNightCycle == null) return;

            float sunIntensity = Mathf.Clamp01(dayNightCycle.DaylightFactor * dayNightCycle.WeatherLightMultiplier);
            float lampIntensity = dayNightCycle.GrowLampEnabled ? 0.55f : 0f;
            Vector3 sunDir = dayNightCycle.SunDirection;
            if (sunDir.sqrMagnitude < 1e-4f) sunDir = Vector3.up;

            for (int i = 0; i < simulations.Count; i++)
            {
                PlantSimulation sim = simulations[i];
                if (sim == null || !sim.gameObject.activeInHierarchy) continue;
                Vector3 towardLamp = growLampTransform != null
                    ? (growLampTransform.position - sim.transform.position).normalized
                    : Vector3.up;
                sim.SetLightSources(sunIntensity, sunDir, lampIntensity, towardLamp);
            }

            float windStrength = dayNightCycle.WindStrength;
            Vector3 windDir = dayNightCycle.WindDirection;
            for (int i = 0; i < visualControllers.Count; i++)
            {
                PlantVisualController vc = visualControllers[i];
                if (vc == null || !vc.gameObject.activeInHierarchy) continue;
                vc.SetWindParameters(windStrength, windDir);
            }
        }
    }
}
