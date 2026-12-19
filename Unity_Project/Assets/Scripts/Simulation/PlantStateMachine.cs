using System.Collections.Generic;
using UnityEngine;

namespace VirtualPlantCaretaker.Simulation
{
    /// <summary>
    /// Deterministic 6-state lifecycle FSM (Seedling, Vegetative, Budding, Blooming, Wilting, Dormant)
    /// with hysteresis margins and an append-only transition log.
    /// Owned by Member 1 (Plant Physiology Engine).
    /// </summary>
    public class PlantStateMachine
    {
        private readonly List<StateTransitionRecord> history = new List<StateTransitionRecord>(64);

        public PlantState Current { get; private set; } = PlantState.Seedling;

        /// <summary>Read-only transition log (records are value-type copies).</summary>
        public IReadOnlyList<StateTransitionRecord> History => history;

        /// <summary>Clears the log and sets the initial state without logging a transition.</summary>
        public void Reset(PlantConfig cfg, in PlantStateSnapshot snapshot, string primaryStressor = "None")
        {
            history.Clear();
            Current = Evaluate(cfg, snapshot, PlantState.Seedling, primaryStressor, out _);
        }

        /// <summary>Restores a saved state and history (used by the save/load system).</summary>
        public void Restore(PlantState state, IEnumerable<StateTransitionRecord> savedHistory)
        {
            history.Clear();
            if (savedHistory != null)
            {
                history.AddRange(savedHistory);
            }
            Current = state;
        }

        /// <summary>Evaluates the FSM. Returns true and fills the record if a transition happened.</summary>
        public bool TryUpdate(
            PlantConfig cfg,
            in PlantStateSnapshot snapshot,
            string primaryStressor,
            out StateTransitionRecord record)
        {
            PlantState next = Evaluate(cfg, snapshot, Current, primaryStressor, out string reason);
            if (next == Current)
            {
                record = default;
                return false;
            }

            record = new StateTransitionRecord
            {
                simulationTime = snapshot.simulationTime,
                fromState = Current,
                toState = next,
                reason = reason,
                moisture = snapshot.moisture,
                light = snapshot.light,
                nutrients = snapshot.nutrients,
                health = snapshot.health,
                growth = snapshot.growth
            };

            Current = next;
            history.Add(record);
            return true;
        }

        /// <summary>
        /// Pure transition function. Hysteresis: Dormant is left only above dormantThreshold + h,
        /// Wilting is left only above recoveryThreshold + h, so the state cannot flicker near a threshold.
        /// </summary>
        public static PlantState Evaluate(
            PlantConfig cfg,
            in PlantStateSnapshot s,
            PlantState prior,
            string primaryStressor,
            out string reason)
        {
            float h = Mathf.Max(0f, cfg.stateHysteresis);
            bool wasDormant = prior == PlantState.Dormant;
            bool wasWilting = prior == PlantState.Wilting;

            if (s.health <= cfg.dormantHealthThreshold ||
                (wasDormant && s.health < cfg.dormantHealthThreshold + h))
            {
                reason = "Health critically depleted (" + primaryStressor + ")";
                return PlantState.Dormant;
            }

            if (s.health <= cfg.wiltingHealthThreshold ||
                ((wasWilting || wasDormant) && s.health < cfg.recoveryHealthThreshold + h))
            {
                reason = "Stress wilting (" + primaryStressor + ")";
                return PlantState.Wilting;
            }

            if (s.growth >= cfg.bloomingGrowthThreshold)
            {
                reason = $"Growth reached blooming threshold ({s.growth:F2} >= {cfg.bloomingGrowthThreshold:F2})";
                return PlantState.Blooming;
            }

            if (s.growth >= cfg.buddingGrowthThreshold)
            {
                reason = $"Growth reached budding threshold ({s.growth:F2} >= {cfg.buddingGrowthThreshold:F2})";
                return PlantState.Budding;
            }

            if (s.growth >= cfg.vegetativeGrowthThreshold)
            {
                reason = $"Growth reached vegetative threshold ({s.growth:F2} >= {cfg.vegetativeGrowthThreshold:F2})";
                return PlantState.Vegetative;
            }

            reason = "Seedling stage";
            return PlantState.Seedling;
        }
    }
}