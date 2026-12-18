using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace VirtualPlantCaretaker.Simulation
{
    /// <summary>One plant's saved state (JSON-serializable).</summary>
    [Serializable]
    public class PlantSaveEntry
    {
        public string plantId;
        public string speciesName;
        public string configName;
        public IntegrationMethod integrator;
        public bool baselineMode;
        public float timeScale;
        public PlantStateSnapshot snapshot;
        public float targetLight;
        public float scorchTimer;
        public Vector3 lightDir = Vector3.up;
        public List<StateTransitionRecord> history = new List<StateTransitionRecord>();
    }

    /// <summary>Whole-garden save file: all plants plus the global simulated clock.</summary>
    [Serializable]
    public class PlantSaveData
    {
        public int version = 1;
        public string savedAtUtc;
        public float globalSimulatedHour;
        public List<PlantSaveEntry> plants = new List<PlantSaveEntry>();
    }

    /// <summary>
    /// JSON save/load for all plants (M, L, N, H, G, FSM stage, transition log, simulated time).
    /// Uses only the public API of PlantSimulation. Owned by Member 1.
    /// </summary>
    public static class PlantSaveSystem
    {
        public const int CurrentVersion = 1;

        public static string DefaultPath =>
            Path.Combine(Application.persistentDataPath, "plant_save.json");

        /// <summary>Builds a save object from the live plants (no file access).</summary>
        public static PlantSaveData Capture(IReadOnlyList<PlantSimulation> plants, float globalSimulatedHour = 0f)
        {
            PlantSaveData data = new PlantSaveData
            {
                version = CurrentVersion,
                savedAtUtc = DateTime.UtcNow.ToString("o"),
                globalSimulatedHour = globalSimulatedHour
            };

            if (plants == null)
            {
                return data;
            }

            for (int i = 0; i < plants.Count; i++)
            {
                PlantSimulation p = plants[i];
                if (p == null)
                {
                    continue;
                }

                PlantSaveEntry e = new PlantSaveEntry
                {
                    plantId = p.gameObject.name,
                    speciesName = p.Config != null ? p.Config.speciesName : "",
                    configName = p.Config != null ? p.Config.name : "",
                    integrator = p.Integrator,
                    baselineMode = p.UseBaselineMode,
                    timeScale = p.TimeScale,
                    snapshot = p.GetSnapshot(),
                    targetLight = p.TargetExternalLight,
                    scorchTimer = p.ScorchTimer,
                    lightDir = p.DominantLightDir
                };
                e.history.AddRange(p.TransitionLog);
                data.plants.Add(e);
            }

            return data;
        }

        /// <summary>Writes the save file. Returns true on success.</summary>
        public static bool Save(IReadOnlyList<PlantSimulation> plants, float globalSimulatedHour = 0f, string path = null)
        {
            try
            {
                string target = string.IsNullOrEmpty(path) ? DefaultPath : path;
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonUtility.ToJson(Capture(plants, globalSimulatedHour), true);

                // Write to a temp file first so a crash cannot corrupt the old save.
                string tmp = target + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(target))
                {
                    File.Delete(target);
                }
                File.Move(tmp, target);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("PlantSaveSystem.Save failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>Reads the save file and applies it to the given plants. Returns true on success.</summary>
        public static bool TryLoad(IReadOnlyList<PlantSimulation> plants, out float globalSimulatedHour, string path = null)
        {
            globalSimulatedHour = 0f;
            try
            {
                string source = string.IsNullOrEmpty(path) ? DefaultPath : path;
                if (!File.Exists(source))
                {
                    Debug.LogWarning("PlantSaveSystem: no save file at " + source);
                    return false;
                }

                PlantSaveData data = JsonUtility.FromJson<PlantSaveData>(File.ReadAllText(source));
                if (data == null || data.version != CurrentVersion)
                {
                    Debug.LogWarning("PlantSaveSystem: unsupported or empty save file.");
                    return false;
                }

                Apply(data, plants);
                globalSimulatedHour = data.globalSimulatedHour;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("PlantSaveSystem.TryLoad failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Applies a save object to live plants. Each saved entry is used at most once, so two plants
        /// that share a GameObject name never load the same entry.
        /// </summary>
        public static void Apply(PlantSaveData data, IReadOnlyList<PlantSimulation> plants)
        {
            if (data == null || plants == null)
            {
                return;
            }

            bool[] used = new bool[data.plants.Count];

            for (int i = 0; i < plants.Count; i++)
            {
                PlantSimulation p = plants[i];
                if (p == null)
                {
                    continue;
                }

                PlantSaveEntry e = FindEntry(data, p.gameObject.name, i, used);
                if (e == null)
                {
                    continue;
                }

                if (p.Config != null && !string.IsNullOrEmpty(e.configName) && p.Config.name != e.configName)
                {
                    Debug.LogWarning($"PlantSaveSystem: '{p.gameObject.name}' uses config '{p.Config.name}' " +
                                     $"but the save used '{e.configName}'.");
                }

                p.SetIntegrationMethod(e.integrator);
                p.SetBaselineMode(e.baselineMode);
                p.SetTimeScale(e.timeScale);
                p.RestoreState(e.snapshot, e.scorchTimer, e.targetLight, e.lightDir, e.history);
            }
        }

        /// <summary>
        /// Finds an unused entry: same plantId first, then the unused entry at the same index,
        /// then the first unused entry. Marks the chosen entry as used.
        /// </summary>
        private static PlantSaveEntry FindEntry(PlantSaveData data, string id, int index, bool[] used)
        {
            for (int j = 0; j < data.plants.Count; j++)
            {
                if (!used[j] && data.plants[j].plantId == id)
                {
                    used[j] = true;
                    return data.plants[j];
                }
            }

            if (index >= 0 && index < data.plants.Count && !used[index])
            {
                used[index] = true;
                return data.plants[index];
            }

            for (int j = 0; j < data.plants.Count; j++)
            {
                if (!used[j])
                {
                    used[j] = true;
                    return data.plants[j];
                }
            }

            return null;
        }
    }
}