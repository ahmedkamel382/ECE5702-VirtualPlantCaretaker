using System.Text;
using UnityEditor;
using UnityEngine;

namespace VirtualPlantCaretaker.Simulation.EditorTools
{
    public class PlantSimulationSelfTest
    {
        private int passed;
        private int failed;
        private StringBuilder report;

        [MenuItem("Tools/Virtual Plant Caretaker/M1/Run Self Test")]
        public static void Run()
        {
            new PlantSimulationSelfTest().RunAll();
        }

        private void RunAll()
        {
            passed = 0;
            failed = 0;
            report = new StringBuilder("M1 SELF-TEST REPORT\n");

            PlantConfig herb = Load("HerbConfig");
            PlantConfig succ = Load("SucculentConfig");
            PlantConfig orchid = Load("OrchidConfig");
            if (herb == null || succ == null || orchid == null)
            {
                Debug.LogError("Species configs missing. Run Tools > Virtual Plant Caretaker > M1 > Create Species Configs first.");
                return;
            }

            TestIntegrators(herb);
            TestDrought(herb);
            TestSucculentRootRot(succ);
            TestOrchidScorch(orchid);
            TestHysteresis(herb);
            TestCare(herb);
            TestPhototropism(herb);

            report.AppendLine($"RESULT: {passed} passed, {failed} failed");
            if (failed == 0) Debug.Log(report.ToString());
            else Debug.LogError(report.ToString());
        }

        private PlantConfig Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<PlantConfig>("Assets/Config/" + name + ".asset");
        }

        private PlantSimulation Make(PlantConfig cfg, out GameObject go)
        {
            go = new GameObject("M1_SelfTest") { hideFlags = HideFlags.HideAndDontSave };
            PlantSimulation sim = go.AddComponent<PlantSimulation>();
            sim.SetConfig(cfg, true);
            return sim;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) passed++; else failed++;
            report.AppendLine((ok ? "[PASS] " : "[FAIL] ") + name + " - " + detail);
        }

        private bool Reached(PlantSimulation sim, params PlantState[] states)
        {
            foreach (StateTransitionRecord r in sim.TransitionLog)
            {
                foreach (PlantState s in states)
                {
                    if (r.toState == s) return true;
                }
            }
            return false;
        }

        private bool InRange(PlantSimulation s)
        {
            float[] v = { s.Moisture, s.LightExposure, s.Nutrients, s.Health, s.Growth };
            foreach (float x in v)
            {
                if (float.IsNaN(x) || float.IsInfinity(x) || x < 0f) return false;
            }
            return s.Moisture <= 1f && s.LightExposure <= 1f && s.Nutrients <= 1f
                   && s.Health <= 1f && s.Growth <= s.Config.maxGrowth + 0.0001f;
        }

        private void TestIntegrators(PlantConfig cfg)
        {
            float[] finalG = new float[2];
            float[] finalH = new float[2];
            bool stable = true;

            for (int m = 0; m < 2; m++)
            {
                PlantSimulation sim = Make(cfg, out GameObject go);
                sim.SetIntegrationMethod(m == 0 ? IntegrationMethod.Euler : IntegrationMethod.RK4);
                sim.ConfigureScenarioState(0.58f, 0.65f, 0.62f, 0.85f, 0.08f);
                sim.SetExternalLight(0.7f);
                for (int i = 0; i < 300; i++)
                {
                    sim.StepSimulation(1f); // 1 s of real time at 60x = 20 sub-steps
                    if (i % 30 == 0) sim.ApplyWater(0.5f);
                    if (i % 60 == 0) sim.ApplyFertilizer(0.5f);
                    if (!InRange(sim)) stable = false;
                }
                finalG[m] = sim.Growth;
                finalH[m] = sim.Health;
                Object.DestroyImmediate(go);
            }

            float dG = Mathf.Abs(finalG[0] - finalG[1]);
            float dH = Mathf.Abs(finalH[0] - finalH[1]);
            Check("Euler/RK4 stable at 60x", stable && dG < 0.05f,
                $"Euler G={finalG[0]:F4} H={finalH[0]:F3} | RK4 G={finalG[1]:F4} H={finalH[1]:F3} | |dG|={dG:F5} |dH|={dH:F5}");
        }

        private void TestDrought(PlantConfig cfg)
        {
            PlantSimulation sim = Make(cfg, out GameObject go);
            sim.ConfigureScenarioState(0.05f, 0.7f, 0.6f, 0.85f, 0.30f);
            sim.SetExternalLight(0.7f);
            for (int i = 0; i < 60; i++) sim.StepSimulation(1f);
            Check("Herb drought leads to wilting", Reached(sim, PlantState.Wilting, PlantState.Dormant),
                $"final H={sim.Health:F2}, state={sim.CurrentState}, transitions={sim.TransitionLog.Count}");
            Object.DestroyImmediate(go);
        }

        private void TestSucculentRootRot(PlantConfig cfg)
        {
            PlantSimulation sim = Make(cfg, out GameObject go);
            sim.ConfigureScenarioState(0.95f, 0.8f, 0.55f, 0.85f, 0.30f);
            sim.SetExternalLight(0.8f);
            for (int i = 0; i < 60; i++) sim.StepSimulation(1f);
            Check("Succulent overwatering root-rot", Reached(sim, PlantState.Wilting, PlantState.Dormant),
                $"final H={sim.Health:F2}, M={sim.Moisture:F2}, state={sim.CurrentState}");
            Object.DestroyImmediate(go);
        }

        private float RunOrchid(PlantConfig cfg, float targetLight, out bool scorching)
        {
            PlantSimulation sim = Make(cfg, out GameObject go);
            sim.ConfigureScenarioState(0.65f, 0.5f, 0.6f, 0.9f, 0.2f);
            sim.SetExternalLight(targetLight);
            for (int i = 0; i < 60; i++)
            {
                sim.StepSimulation(1f);
                if (i % 10 == 9) sim.ApplyWater(0.3f);
            }
            scorching = sim.IsScorching;
            float h = sim.Health;
            Object.DestroyImmediate(go);
            return h;
        }

        private void TestOrchidScorch(PlantConfig cfg)
        {
            float hSafe = RunOrchid(cfg, 0.6f, out bool safeScorch);
            float hBright = RunOrchid(cfg, 1.0f, out bool brightScorch);
            Check("Orchid scorches under strong light",
                brightScorch && !safeScorch && hBright < hSafe - 0.1f,
                $"H(L=0.6)={hSafe:F2} scorch={safeScorch} | H(L=1.0)={hBright:F2} scorch={brightScorch}");
        }

        private void TestHysteresis(PlantConfig cfg)
        {
            PlantStateSnapshot s = new PlantStateSnapshot { health = cfg.recoveryHealthThreshold + 0.01f, growth = 0.5f };
            PlantState stay = PlantStateMachine.Evaluate(cfg, s, PlantState.Wilting, "test", out _);
            s.health = cfg.recoveryHealthThreshold + cfg.stateHysteresis + 0.01f;
            PlantState leave = PlantStateMachine.Evaluate(cfg, s, PlantState.Wilting, "test", out _);
            Check("FSM hysteresis (+/-0.03)", stay == PlantState.Wilting && leave != PlantState.Wilting,
                $"inside margin -> {stay}, above margin -> {leave}");
        }

        private void TestCare(PlantConfig cfg)
        {
            PlantSimulation sim = Make(cfg, out GameObject go);
            sim.ConfigureScenarioState(0.30f, 0.7f, 0.6f, 0.85f, 0.30f);
            int events = 0;
            sim.OnCareApplied += _ => events++;
            sim.ApplyWater(1f);
            float expected = 0.30f + cfg.waterMoistureDelta;
            Check("Care impulse + OnCareApplied", Mathf.Abs(sim.Moisture - expected) < 0.01f && events == 1,
                $"M={sim.Moisture:F3} expected={expected:F3}, events={events}");
            Object.DestroyImmediate(go);
        }

        private void TestPhototropism(PlantConfig cfg)
        {
            PlantSimulation sim = Make(cfg, out GameObject go);
            sim.SetLightSources(0.5f, new Vector3(1f, 1f, 0f), 0.5f, new Vector3(-1f, 1f, 0f));
            Vector3 d = sim.DominantLightDir;
            Check("DominantLightDir (sun + lamp)", Mathf.Abs(d.x) < 0.01f && d.y > 0.99f,
                $"dir=({d.x:F2}, {d.y:F2}, {d.z:F2}), targetLight={sim.TargetExternalLight:F2}");
            Object.DestroyImmediate(go);
        }
    }
}