using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Scientifically rigorous, transactionally atomic multi-file CSV and JSON exporter.
    /// Phase 2B.1 extensions:
    /// - Explicit verification_status ("PASS", "FAIL", "PARTIAL", "BLOCKED").
    /// - Per-variable RMSE/SSE (M, L, N, H, G) + aggregate RMSE/SSE on canonical 2s grid.
    /// - Trajectory rows explicitly tagged with is_canonical_grid and sample_kind.
    /// - Exports sensitivity raw trajectories, matched control reports, and action audits.
    /// Owned by Member 5 (Evaluation, Baselines, Benchmarks &amp; HUD).
    /// </summary>
    public static class BenchmarkExporter
    {
        private const string UnavailableCsvToken = "N/A";

        public static void ExportAll(
            BenchmarkSummaryReport report,
            string outputDirectory,
            bool exportTrajectories = true,
            Action<int, string> onAfterFileCommitted = null)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory cannot be null or empty.", nameof(outputDirectory));

            Directory.CreateDirectory(outputDirectory);

            string csvPath = Path.Combine(outputDirectory, "metrics.csv");
            string jsonPath = Path.Combine(outputDirectory, "benchmark_summary.json");
            string trajPath = Path.Combine(outputDirectory, "timeseries_trajectories.csv");

            bool writeTraj = exportTrajectories && report.trajectories != null && report.trajectories.Count > 0;

            string csvContent = BuildMetricsCsv(report);
            string jsonContent = BuildSummaryJson(report);
            string trajContent = writeTraj ? BuildTrajectoriesCsv(report.trajectories) : null;

            List<(string targetPath, string content)> batch = new List<(string, string)>(3)
            {
                (csvPath, csvContent),
                (jsonPath, jsonContent)
            };
            if (writeTraj)
            {
                batch.Add((trajPath, trajContent));
            }

            CommitTransactionalBatch(batch, onAfterFileCommitted);

            report.csvOutputPath = csvPath;
            report.jsonOutputPath = jsonPath;
            report.trajectoriesOutputPath = writeTraj ? trajPath : null;
        }

        public static void ExportSensitivityReport(TimestepSensitivityReport report, string outputDirectory)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory required.", nameof(outputDirectory));

            Directory.CreateDirectory(outputDirectory);
            string csvPath = Path.Combine(outputDirectory, "timestep_sensitivity.csv");
            string jsonPath = Path.Combine(outputDirectory, "timestep_sensitivity.json");
            string trajPath = Path.Combine(outputDirectory, "sensitivity_trajectories.csv");

            List<(string, string)> batch = new List<(string, string)>(3)
            {
                (csvPath, BuildSensitivityCsv(report)),
                (jsonPath, BuildSensitivityJson(report))
            };
            if (report.rawTrajectories != null && report.rawTrajectories.Count > 0)
            {
                batch.Add((trajPath, BuildTrajectoriesCsv(report.rawTrajectories)));
            }

            CommitTransactionalBatch(batch, null);
        }

        public static void ExportMatchedControlsReport(MatchedControlsReport report, string outputDirectory)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory required.", nameof(outputDirectory));

            Directory.CreateDirectory(outputDirectory);
            List<(string, string)> batch = new List<(string, string)>(4)
            {
                (Path.Combine(outputDirectory, "matched_controls_summary.csv"), BuildMatchedControlsCsv(report)),
                (Path.Combine(outputDirectory, "matched_controls_summary.json"), BuildMatchedControlsJson(report))
            };
            if (report.trajectories != null && report.trajectories.Count > 0)
            {
                batch.Add((Path.Combine(outputDirectory, "matched_controls_trajectories.csv"), BuildTrajectoriesCsv(report.trajectories)));
            }
            if (report.actionAudits != null && report.actionAudits.Count > 0)
            {
                batch.Add((Path.Combine(outputDirectory, "pruning_action_audit.csv"), BuildActionAuditCsv(report.actionAudits)));
            }

            CommitTransactionalBatch(batch, null);
        }

        public static string BuildMetricsCsv(BenchmarkSummaryReport report)
        {
            StringBuilder sb = new StringBuilder(8192);
            sb.Append(
                "scenario_id,scenario_name,run_id,suite_mode,model_type,species_id,care_policy_mode," +
                "schedule_id,schedule_hash,duration_sim_s,step_size_s,total_steps," +
                "final_moisture,final_light,final_nutrients,final_health,final_growth,final_state," +
                "transition_count,transition_sequence,execution_succeeded,hypothesis_validated,verification_status,verification_passed,failure_reasons," +
                "scheduled_care_actions,executed_sim_care_actions,sim_care_effective_actions," +
                "sim_care_effective_rate_available,sim_care_effective_rate," +
                "raycast_interaction_measured,raycast_attempts,raycast_successful_applications," +
                "raycast_correct_rejections,raycast_interaction_accuracy,avg_raycast_latency_ms," +
                "avg_sim_step_time_ms,mesh_rebuild_count,mesh_rebuild_timing_available,avg_mesh_rebuild_time_ms," +
                "avg_total_step_time_ms,total_wall_time_ms," +
                "rendered_fps_measured,measured_rendered_fps,measured_rendered_frame_time_ms," +
                "num_err_available,num_err_matched_samples,num_err_max_abs,num_err_rmse,num_err_sse," +
                "num_err_rmse_m,num_err_rmse_l,num_err_rmse_n,num_err_rmse_h,num_err_rmse_g," +
                "num_err_sse_m,num_err_sse_l,num_err_sse_n,num_err_sse_h,num_err_sse_g," +
                "mesh_vertices,mesh_triangles,trajectory_samples,canonical_grid_samples,blocked_subtests," +
                "config_asset_name,config_source_type,config_param_fingerprint," +
                "paired_comparison_checked,paired_comparison_valid,paired_comparison_status," +
                "matched_control_checked,matched_control_valid,matched_control_id,moisture_stress_intervals\n");

            for (int i = 0; i < report.scenarios.Count; i++)
            {
                BenchmarkScenarioResult r = report.scenarios[i];
                AppendCsvField(sb, r.scenarioId); sb.Append(',');
                AppendCsvField(sb, r.scenarioName); sb.Append(',');
                AppendCsvField(sb, r.runId); sb.Append(',');
                AppendCsvField(sb, r.suiteMode); sb.Append(',');
                AppendCsvField(sb, r.modelType); sb.Append(',');
                AppendCsvField(sb, r.speciesId); sb.Append(',');
                AppendCsvField(sb, r.carePolicyMode); sb.Append(',');
                AppendCsvField(sb, r.scheduleId); sb.Append(',');
                AppendCsvField(sb, r.scheduleHash); sb.Append(',');
                sb.Append(FormatFloat(r.durationSimSeconds, "F1", nameof(r.durationSimSeconds))); sb.Append(',');
                sb.Append(FormatFloat(r.stepSizeSimSeconds, "F4", nameof(r.stepSizeSimSeconds))); sb.Append(',');
                sb.Append(r.totalSteps.ToString(CultureInfo.InvariantCulture)); sb.Append(',');

                sb.Append(FormatFloat(r.finalMoisture, "F4", nameof(r.finalMoisture))); sb.Append(',');
                sb.Append(FormatFloat(r.finalLight, "F4", nameof(r.finalLight))); sb.Append(',');
                sb.Append(FormatFloat(r.finalNutrients, "F4", nameof(r.finalNutrients))); sb.Append(',');
                sb.Append(FormatFloat(r.finalHealth, "F4", nameof(r.finalHealth))); sb.Append(',');
                sb.Append(FormatFloat(r.finalGrowth, "F4", nameof(r.finalGrowth))); sb.Append(',');
                AppendCsvField(sb, r.finalState); sb.Append(',');

                sb.Append(r.transitionCount.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                AppendCsvField(sb, r.transitionSequence); sb.Append(',');
                sb.Append(r.executionSucceeded ? "true" : "false"); sb.Append(',');
                sb.Append(r.hypothesisValidated ? "true" : "false"); sb.Append(',');
                AppendCsvField(sb, r.verificationStatus ?? (r.stateVerificationPassed ? "PASS" : "FAIL")); sb.Append(',');
                sb.Append(r.verificationStatus ?? (r.stateVerificationPassed ? "PASS" : "FAIL")); sb.Append(',');
                AppendCsvField(sb, r.failureReasons ?? string.Empty); sb.Append(',');

                sb.Append(r.scheduledCareActions.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.executedSimCareActions.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.simCareEffectiveActions.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.simCareEffectiveRateAvailable ? "true" : "false"); sb.Append(',');
                sb.Append(r.simCareEffectiveRateAvailable ? FormatFloat(r.simCareEffectiveRate, "F4", nameof(r.simCareEffectiveRate)) : UnavailableCsvToken); sb.Append(',');

                sb.Append(r.raycastInteractionMeasured ? "true" : "false"); sb.Append(',');
                sb.Append(r.raycastInteractionMeasured ? r.raycastAttempts.ToString(CultureInfo.InvariantCulture) : UnavailableCsvToken); sb.Append(',');
                sb.Append(r.raycastInteractionMeasured ? r.raycastSuccessfulApplications.ToString(CultureInfo.InvariantCulture) : UnavailableCsvToken); sb.Append(',');
                sb.Append(r.raycastInteractionMeasured ? r.raycastCorrectRejections.ToString(CultureInfo.InvariantCulture) : UnavailableCsvToken); sb.Append(',');
                sb.Append(r.raycastInteractionMeasured ? FormatFloat(r.raycastInteractionAccuracy, "F4", nameof(r.raycastInteractionAccuracy)) : UnavailableCsvToken); sb.Append(',');
                sb.Append(r.raycastInteractionMeasured && r.raycastLatencyAvailable ? FormatFloat(r.avgRaycastLatencyMs, "F4", nameof(r.avgRaycastLatencyMs)) : UnavailableCsvToken); sb.Append(',');

                sb.Append(FormatFloat(r.avgSimStepTimeMs, "F4", nameof(r.avgSimStepTimeMs))); sb.Append(',');
                sb.Append(r.meshRebuildCount.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.meshRebuildTimingAvailable ? "true" : "false"); sb.Append(',');
                sb.Append(r.meshRebuildTimingAvailable ? FormatFloat(r.avgMeshRebuildTimeMs, "F4", nameof(r.avgMeshRebuildTimeMs)) : UnavailableCsvToken); sb.Append(',');
                sb.Append(FormatFloat(r.avgTotalStepTimeMs, "F4", nameof(r.avgTotalStepTimeMs))); sb.Append(',');
                sb.Append(FormatFloat(r.totalWallTimeMs, "F3", nameof(r.totalWallTimeMs))); sb.Append(',');

                sb.Append(r.renderedFpsMeasured ? "true" : "false"); sb.Append(',');
                sb.Append(r.renderedFpsMeasured ? FormatFloat(r.measuredRenderedFps, "F2", nameof(r.measuredRenderedFps)) : UnavailableCsvToken); sb.Append(',');
                sb.Append(r.renderedFpsMeasured ? FormatFloat(r.measuredRenderedFrameTimeMs, "F3", nameof(r.measuredRenderedFrameTimeMs)) : UnavailableCsvToken); sb.Append(',');

                bool ne = r.numericalError.available;
                sb.Append(ne ? "true" : "false"); sb.Append(',');
                sb.Append(ne ? r.numericalError.matchedSampleCount.ToString(CultureInfo.InvariantCulture) : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.maxAbsError, "F6", "maxAbsError") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.rmse, "F6", "rmse") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.sse, "F6", "sse") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.rmseMoisture, "F6", "rmseMoisture") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.rmseLight, "F6", "rmseLight") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.rmseNutrients, "F6", "rmseNutrients") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.rmseHealth, "F6", "rmseHealth") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.rmseGrowth, "F6", "rmseGrowth") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.sseMoisture, "F6", "sseMoisture") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.sseLight, "F6", "sseLight") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.sseNutrients, "F6", "sseNutrients") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.sseHealth, "F6", "sseHealth") : UnavailableCsvToken); sb.Append(',');
                sb.Append(ne ? FormatFloat(r.numericalError.sseGrowth, "F6", "sseGrowth") : UnavailableCsvToken); sb.Append(',');

                sb.Append(r.finalMeshVertices.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.finalMeshTriangles.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.trajectorySampleCount.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(r.canonicalGridSampleCount.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                AppendCsvField(sb, r.blockedSubtests ?? string.Empty); sb.Append(',');
                AppendCsvField(sb, r.configAssetName ?? string.Empty); sb.Append(',');
                AppendCsvField(sb, r.configSourceType ?? string.Empty); sb.Append(',');
                AppendCsvField(sb, r.configParameterFingerprintSha256 ?? string.Empty); sb.Append(',');
                sb.Append(r.pairedComparisonChecked ? "true" : "false"); sb.Append(',');
                sb.Append(r.pairedComparisonChecked ? (r.pairedComparisonValid ? "true" : "false") : UnavailableCsvToken); sb.Append(',');
                AppendCsvField(sb, r.pairedComparisonStatus ?? "NOT_APPLICABLE"); sb.Append(',');
                sb.Append(r.matchedControlChecked ? "true" : "false"); sb.Append(',');
                sb.Append(r.matchedControlChecked ? (r.matchedControlValid ? "true" : "false") : UnavailableCsvToken); sb.Append(',');
                AppendCsvField(sb, r.matchedControlId ?? string.Empty); sb.Append(',');
                AppendCsvField(sb, r.moistureStressIntervalSummary ?? "none");
                sb.Append('\n');
            }

            return sb.ToString();
        }

        public static string BuildTrajectoriesCsv(IReadOnlyList<BenchmarkTrajectorySample> samples)
        {
            StringBuilder sb = new StringBuilder(samples.Count * 180 + 256);
            sb.Append(
                "scenario_id,run_id,suite_mode,model_type,species_id,schedule_id,schedule_hash," +
                "dt_s,sim_time_s,is_canonical_grid,sample_kind,moisture,light,nutrients,health,growth,fsm_state," +
                "care_event,transition_event,rendered_fps_measured,raycast_interaction_measured\n");

            for (int i = 0; i < samples.Count; i++)
            {
                BenchmarkTrajectorySample s = samples[i];
                AppendCsvField(sb, s.scenarioId); sb.Append(',');
                AppendCsvField(sb, s.runId); sb.Append(',');
                AppendCsvField(sb, s.suiteMode); sb.Append(',');
                AppendCsvField(sb, s.modelType); sb.Append(',');
                AppendCsvField(sb, s.speciesId); sb.Append(',');
                AppendCsvField(sb, s.scheduleId); sb.Append(',');
                AppendCsvField(sb, s.scheduleHash); sb.Append(',');
                sb.Append(FormatFloat(s.dtSeconds, "F4", nameof(s.dtSeconds))); sb.Append(',');
                sb.Append(FormatFloat(s.simTimeSeconds, "F3", nameof(s.simTimeSeconds))); sb.Append(',');
                sb.Append(s.isCanonicalGrid ? "true" : "false"); sb.Append(',');
                AppendCsvField(sb, s.sampleKind ?? "periodic"); sb.Append(',');
                sb.Append(FormatFloat(s.moisture, "F6", nameof(s.moisture))); sb.Append(',');
                sb.Append(FormatFloat(s.light, "F6", nameof(s.light))); sb.Append(',');
                sb.Append(FormatFloat(s.nutrients, "F6", nameof(s.nutrients))); sb.Append(',');
                sb.Append(FormatFloat(s.health, "F6", nameof(s.health))); sb.Append(',');
                sb.Append(FormatFloat(s.growth, "F6", nameof(s.growth))); sb.Append(',');
                AppendCsvField(sb, s.fsmState); sb.Append(',');
                AppendCsvField(sb, s.careEvent ?? string.Empty); sb.Append(',');
                AppendCsvField(sb, s.transitionEvent ?? string.Empty); sb.Append(',');
                sb.Append(s.renderedFpsMeasured ? "true" : "false"); sb.Append(',');
                sb.Append(s.raycastInteractionMeasured ? "true" : "false");
                sb.Append('\n');
            }

            return sb.ToString();
        }

        public static string BuildActionAuditCsv(IReadOnlyList<BenchmarkActionAuditRecord> audits)
        {
            StringBuilder sb = new StringBuilder(audits.Count * 160 + 256);
            sb.Append(
                "scenario_id,completed_tick,sim_time_s,action_type,requested_multiplier,actual_return_value," +
                "classification,reason,pre_fsm_state,post_fsm_state," +
                "pre_moisture,post_moisture,delta_moisture," +
                "pre_nutrients,post_nutrients,delta_nutrients," +
                "pre_health,post_health,delta_health\n");

            for (int i = 0; i < audits.Count; i++)
            {
                BenchmarkActionAuditRecord a = audits[i];
                AppendCsvField(sb, a.scenarioId); sb.Append(',');
                sb.Append(a.completedTick.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(FormatFloat(a.simTimeSeconds, "F3", nameof(a.simTimeSeconds))); sb.Append(',');
                AppendCsvField(sb, a.actionType); sb.Append(',');
                sb.Append(FormatFloat(a.requestedMultiplier, "F2", nameof(a.requestedMultiplier))); sb.Append(',');
                sb.Append(a.actualReturnValue ? "true" : "false"); sb.Append(',');
                AppendCsvField(sb, a.classification); sb.Append(',');
                AppendCsvField(sb, a.reason); sb.Append(',');
                AppendCsvField(sb, a.preFsmState); sb.Append(',');
                AppendCsvField(sb, a.postFsmState); sb.Append(',');
                sb.Append(FormatFloat(a.preMoisture, "F6", "preM")); sb.Append(',');
                sb.Append(FormatFloat(a.postMoisture, "F6", "postM")); sb.Append(',');
                sb.Append(FormatFloat(a.deltaMoisture, "F6", "dM")); sb.Append(',');
                sb.Append(FormatFloat(a.preNutrients, "F6", "preN")); sb.Append(',');
                sb.Append(FormatFloat(a.postNutrients, "F6", "postN")); sb.Append(',');
                sb.Append(FormatFloat(a.deltaNutrients, "F6", "dN")); sb.Append(',');
                sb.Append(FormatFloat(a.preHealth, "F6", "preH")); sb.Append(',');
                sb.Append(FormatFloat(a.postHealth, "F6", "postH")); sb.Append(',');
                sb.Append(FormatFloat(a.deltaHealth, "F6", "dH"));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static string BuildSummaryJson(BenchmarkSummaryReport report)
        {
            StringBuilder sb = new StringBuilder(16384);
            sb.Append("{\n");
            AppendJsonStringProp(sb, 1, "schemaVersion", report.schemaVersion, true);
            AppendJsonStringProp(sb, 1, "runId", report.runId, true);
            AppendJsonStringProp(sb, 1, "suiteMode", report.suiteMode, true);
            AppendJsonStringProp(sb, 1, "generatedUtc", report.generatedUtc, true);
            AppendJsonStringProp(sb, 1, "unityVersion", report.unityVersion, true);
            AppendJsonStringProp(sb, 1, "executionContext", report.executionContext, true);
            AppendJsonBoolProp(sb, 1, "isolatedExecution", report.isolatedExecution, true);
            AppendJsonStringProp(sb, 1, "performanceMeasurementScope", report.performanceMeasurementScope, true);
            AppendJsonIntProp(sb, 1, "totalScenarios", report.totalScenarios, true);
            AppendJsonIntProp(sb, 1, "executedScenarios", report.executedScenarios, true);
            AppendJsonIntProp(sb, 1, "passedScenarios", report.passedScenarios, true);
            AppendJsonIntProp(sb, 1, "partialScenarios", report.partialScenarios, true);
            AppendJsonIntProp(sb, 1, "failedScenarios", report.failedScenarios, true);
            AppendJsonBoolProp(sb, 1, "allControlledComparisonsValid", report.allControlledComparisonsValid, true);
            AppendJsonStringProp(sb, 1, "controlledComparisonStatus", report.controlledComparisonStatus ?? "NOT_APPLICABLE", true);
            AppendJsonIntProp(sb, 1, "diagnosticControlCount", report.diagnosticControls != null ? report.diagnosticControls.Count : 0, true);
            AppendJsonBoolProp(sb, 1, "renderedFpsMeasured", report.renderedFpsMeasured, true);
            AppendJsonNullableFloatProp(sb, 1, "measuredRenderedFps", report.renderedFpsMeasured, report.measuredRenderedFps, "F2", true);
            AppendJsonNullableFloatProp(sb, 1, "measuredRenderedFrameTimeMs", report.renderedFpsMeasured, report.measuredRenderedFrameTimeMs, "F3", true);
            AppendJsonBoolProp(sb, 1, "raycastInteractionMeasured", report.raycastInteractionMeasured, true);
            AppendJsonFloatProp(sb, 1, "totalBenchmarkWallTimeMs", report.totalBenchmarkWallTimeMs, "F3", true);
            AppendJsonIntProp(sb, 1, "totalTrajectorySamples", report.totalTrajectorySamples, true);
            AppendJsonStringProp(sb, 1, "csvRelativePath", report.csvRelativePath, true);
            AppendJsonStringProp(sb, 1, "jsonRelativePath", report.jsonRelativePath, true);
            AppendJsonStringProp(sb, 1, "trajectoriesRelativePath", report.trajectoriesRelativePath, true);

            sb.Append("  \"units\": {\n");
            AppendJsonStringProp(sb, 2, "durationSimSeconds", "s", true);
            AppendJsonStringProp(sb, 2, "stepSizeSimSeconds", "s", true);
            AppendJsonStringProp(sb, 2, "timingMetrics", "ms", true);
            AppendJsonStringProp(sb, 2, "renderedFps", "frames/s", false);
            sb.Append("  },\n");

            sb.Append("  \"configProvenance\": [\n");
            if (report.configProvenance != null)
            {
                for (int i = 0; i < report.configProvenance.Count; i++)
                {
                    ConfigProvenanceInfo cp = report.configProvenance[i];
                    sb.Append("    {\n");
                    AppendJsonStringProp(sb, 3, "speciesId", cp.speciesId, true);
                    AppendJsonStringProp(sb, 3, "configAssetName", cp.configAssetName, true);
                    AppendJsonStringProp(sb, 3, "configSourceType", cp.configSourceType, true);
                    AppendJsonStringProp(sb, 3, "configAssetRelativePath", cp.configAssetRelativePath, true);
                    AppendJsonStringProp(sb, 3, "parameterFingerprintSha256", cp.parameterFingerprintSha256, true);
                    AppendJsonBoolProp(sb, 3, "matchesPersistentDefaultAsset", cp.matchesPersistentDefaultAsset, false);
                    sb.Append(i < report.configProvenance.Count - 1 ? "    },\n" : "    }\n");
                }
            }
            sb.Append("  ],\n");

            sb.Append("  \"speciesMatrix\": [\n");
            for (int i = 0; i < report.speciesMatrix.Count; i++)
            {
                SpeciesEvaluationStatus sp = report.speciesMatrix[i];
                sb.Append("    {\n");
                AppendJsonStringProp(sb, 3, "speciesId", sp.speciesId, true);
                AppendJsonStringProp(sb, 3, "status", sp.status, true);
                AppendJsonStringProp(sb, 3, "configAssetName", sp.configAssetName, true);
                AppendJsonStringProp(sb, 3, "configSourceType", sp.configSourceType ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "configAssetRelativePath", sp.configAssetRelativePath ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "configParameterFingerprintSha256", sp.configParameterFingerprintSha256 ?? string.Empty, true);
                AppendJsonBoolProp(sb, 3, "matchesPersistentDefaultAsset", sp.matchesPersistentDefaultAsset, true);
                AppendJsonStringProp(sb, 3, "reason", sp.reason, false);
                sb.Append(i < report.speciesMatrix.Count - 1 ? "    },\n" : "    }\n");
            }
            sb.Append("  ],\n");

            sb.Append("  \"scheduleEquivalenceChecks\": [\n");
            for (int i = 0; i < report.scheduleEquivalenceChecks.Count; i++)
            {
                ScheduleEquivalenceRecord eq = report.scheduleEquivalenceChecks[i];
                sb.Append("    {\n");
                AppendJsonStringProp(sb, 3, "pairName", eq.pairName, true);
                AppendJsonStringProp(sb, 3, "proposedScenarioId", eq.proposedScenarioId, true);
                AppendJsonStringProp(sb, 3, "baselineScenarioId", eq.baselineScenarioId, true);
                AppendJsonStringProp(sb, 3, "proposedSpeciesId", eq.proposedSpeciesId ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "baselineSpeciesId", eq.baselineSpeciesId ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "proposedConfigFingerprint", eq.proposedConfigFingerprint ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "baselineConfigFingerprint", eq.baselineConfigFingerprint ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "proposedScheduleHash", eq.proposedScheduleHash, true);
                AppendJsonStringProp(sb, 3, "baselineScheduleHash", eq.baselineScheduleHash, true);
                AppendJsonIntProp(sb, 3, "proposedScheduledActions", eq.proposedScheduledActions, true);
                AppendJsonIntProp(sb, 3, "baselineScheduledActions", eq.baselineScheduledActions, true);
                AppendJsonBoolProp(sb, 3, "bothScenariosPresent", eq.bothScenariosPresent, true);
                AppendJsonBoolProp(sb, 3, "speciesMatch", eq.speciesMatch, true);
                AppendJsonBoolProp(sb, 3, "configFingerprintsMatch", eq.configFingerprintsMatch, true);
                AppendJsonBoolProp(sb, 3, "initialConditionsMatch", eq.initialConditionsMatch, true);
                AppendJsonBoolProp(sb, 3, "actionSequencesMatch", eq.actionSequencesMatch, true);
                AppendJsonBoolProp(sb, 3, "hashesMatch", eq.hashesMatch, true);
                AppendJsonBoolProp(sb, 3, "comparisonValid", eq.comparisonValid, true);
                AppendJsonStringProp(sb, 3, "comparisonValidityStatus", eq.comparisonValidityStatus ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "mismatchReasons", eq.mismatchReasons ?? string.Empty, false);
                sb.Append(i < report.scheduleEquivalenceChecks.Count - 1 ? "    },\n" : "    }\n");
            }
            sb.Append("  ],\n");

            sb.Append("  \"diagnosticControls\": [\n");
            if (report.diagnosticControls != null)
            {
                for (int i = 0; i < report.diagnosticControls.Count; i++)
                {
                    BenchmarkScenarioResult dc = report.diagnosticControls[i];
                    sb.Append("    {\n");
                    AppendJsonStringProp(sb, 3, "scenarioId", dc.scenarioId, true);
                    AppendJsonStringProp(sb, 3, "speciesId", dc.speciesId, true);
                    AppendJsonStringProp(sb, 3, "configAssetName", dc.configAssetName ?? string.Empty, true);
                    AppendJsonStringProp(sb, 3, "configParameterFingerprintSha256", dc.configParameterFingerprintSha256 ?? string.Empty, true);
                    AppendJsonFloatProp(sb, 3, "durationSimSeconds", dc.durationSimSeconds, "F1", true);
                    AppendJsonFloatProp(sb, 3, "finalMoisture", dc.finalMoisture, "F6", true);
                    AppendJsonFloatProp(sb, 3, "finalLight", dc.finalLight, "F6", true);
                    AppendJsonFloatProp(sb, 3, "finalNutrients", dc.finalNutrients, "F6", true);
                    AppendJsonFloatProp(sb, 3, "finalHealth", dc.finalHealth, "F6", true);
                    AppendJsonFloatProp(sb, 3, "finalGrowth", dc.finalGrowth, "F6", true);
                    AppendJsonStringProp(sb, 3, "finalState", dc.finalState, true);
                    AppendJsonStringProp(sb, 3, "moistureStressIntervalSummary", dc.moistureStressIntervalSummary ?? "none", true);
                    AppendJsonStringProp(sb, 3, "diagnosticSummary", dc.diagnosticSummary ?? string.Empty, false);
                    sb.Append(i < report.diagnosticControls.Count - 1 ? "    },\n" : "    }\n");
                }
            }
            sb.Append("  ],\n");

            sb.Append("  \"scenarios\": [\n");
            for (int i = 0; i < report.scenarios.Count; i++)
            {
                BenchmarkScenarioResult r = report.scenarios[i];
                bool hasNext = i < report.scenarios.Count - 1;
                sb.Append("    {\n");
                AppendJsonStringProp(sb, 3, "scenarioId", r.scenarioId, true);
                AppendJsonStringProp(sb, 3, "scenarioName", r.scenarioName, true);
                AppendJsonStringProp(sb, 3, "runId", r.runId, true);
                AppendJsonStringProp(sb, 3, "suiteMode", r.suiteMode, true);
                AppendJsonStringProp(sb, 3, "modelType", r.modelType, true);
                AppendJsonStringProp(sb, 3, "speciesId", r.speciesId, true);
                AppendJsonStringProp(sb, 3, "configAssetName", r.configAssetName ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "configSourceType", r.configSourceType ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "configParameterFingerprintSha256", r.configParameterFingerprintSha256 ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "scientificObjective", r.scientificObjective, true);
                AppendJsonStringProp(sb, 3, "carePolicyMode", r.carePolicyMode, true);
                AppendJsonStringProp(sb, 3, "scheduleId", r.scheduleId, true);
                AppendJsonStringProp(sb, 3, "scheduleHash", r.scheduleHash, true);
                AppendJsonFloatProp(sb, 3, "durationSimSeconds", r.durationSimSeconds, "F1", true);
                AppendJsonFloatProp(sb, 3, "stepSizeSimSeconds", r.stepSizeSimSeconds, "F4", true);
                AppendJsonIntProp(sb, 3, "totalSteps", r.totalSteps, true);

                AppendJsonFloatProp(sb, 3, "finalMoisture", r.finalMoisture, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalLight", r.finalLight, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalNutrients", r.finalNutrients, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalHealth", r.finalHealth, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalGrowth", r.finalGrowth, "F6", true);
                AppendJsonStringProp(sb, 3, "finalState", r.finalState, true);
                AppendJsonIntProp(sb, 3, "transitionCount", r.transitionCount, true);
                AppendJsonStringProp(sb, 3, "transitionSequence", r.transitionSequence, true);

                AppendJsonBoolProp(sb, 3, "executionSucceeded", r.executionSucceeded, true);
                AppendJsonBoolProp(sb, 3, "hypothesisValidated", r.hypothesisValidated, true);
                AppendJsonStringProp(sb, 3, "verificationStatus", r.verificationStatus ?? (r.stateVerificationPassed ? "PASS" : "FAIL"), true);
                AppendJsonBoolProp(sb, 3, "stateVerificationPassed", r.stateVerificationPassed, true);
                AppendJsonStringProp(sb, 3, "verificationNote", r.verificationNote, true);
                AppendJsonStringProp(sb, 3, "failureReasons", r.failureReasons ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "diagnosticSummary", r.diagnosticSummary ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "blockedSubtests", r.blockedSubtests ?? string.Empty, true);
                AppendJsonBoolProp(sb, 3, "pairedComparisonChecked", r.pairedComparisonChecked, true);
                AppendJsonBoolProp(sb, 3, "pairedComparisonValid", r.pairedComparisonValid, true);
                AppendJsonStringProp(sb, 3, "pairedComparisonStatus", r.pairedComparisonStatus ?? "NOT_APPLICABLE", true);
                AppendJsonBoolProp(sb, 3, "matchedControlChecked", r.matchedControlChecked, true);
                AppendJsonBoolProp(sb, 3, "matchedControlValid", r.matchedControlValid, true);
                AppendJsonStringProp(sb, 3, "matchedControlId", r.matchedControlId ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "matchedControlSummary", r.matchedControlSummary ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "moistureStressIntervalSummary", r.moistureStressIntervalSummary ?? "none", true);

                AppendJsonIntProp(sb, 3, "scheduledCareActions", r.scheduledCareActions, true);
                AppendJsonIntProp(sb, 3, "executedSimCareActions", r.executedSimCareActions, true);
                AppendJsonIntProp(sb, 3, "simCareEffectiveActions", r.simCareEffectiveActions, true);
                AppendJsonBoolProp(sb, 3, "simCareEffectiveRateAvailable", r.simCareEffectiveRateAvailable, true);
                AppendJsonNullableFloatProp(sb, 3, "simCareEffectiveRate", r.simCareEffectiveRateAvailable, r.simCareEffectiveRate, "F6", true);

                AppendJsonBoolProp(sb, 3, "raycastInteractionMeasured", r.raycastInteractionMeasured, true);
                AppendJsonNullableIntProp(sb, 3, "raycastAttempts", r.raycastInteractionMeasured, r.raycastAttempts, true);
                AppendJsonNullableIntProp(sb, 3, "raycastSuccessfulApplications", r.raycastInteractionMeasured, r.raycastSuccessfulApplications, true);
                AppendJsonNullableIntProp(sb, 3, "raycastCorrectRejections", r.raycastInteractionMeasured, r.raycastCorrectRejections, true);
                AppendJsonNullableFloatProp(sb, 3, "raycastInteractionAccuracy", r.raycastInteractionMeasured, r.raycastInteractionAccuracy, "F6", true);
                AppendJsonNullableFloatProp(sb, 3, "avgRaycastLatencyMs", r.raycastInteractionMeasured && r.raycastLatencyAvailable, r.avgRaycastLatencyMs, "F4", true);

                AppendJsonFloatProp(sb, 3, "avgSimStepTimeMs", r.avgSimStepTimeMs, "F6", true);
                AppendJsonIntProp(sb, 3, "meshRebuildCount", r.meshRebuildCount, true);
                AppendJsonBoolProp(sb, 3, "meshRebuildTimingAvailable", r.meshRebuildTimingAvailable, true);
                AppendJsonNullableFloatProp(sb, 3, "avgMeshRebuildTimeMs", r.meshRebuildTimingAvailable, r.avgMeshRebuildTimeMs, "F6", true);
                AppendJsonFloatProp(sb, 3, "avgTotalStepTimeMs", r.avgTotalStepTimeMs, "F6", true);
                AppendJsonFloatProp(sb, 3, "totalWallTimeMs", r.totalWallTimeMs, "F4", true);

                AppendJsonBoolProp(sb, 3, "renderedFpsMeasured", r.renderedFpsMeasured, true);
                AppendJsonNullableFloatProp(sb, 3, "measuredRenderedFps", r.renderedFpsMeasured, r.measuredRenderedFps, "F2", true);
                AppendJsonNullableFloatProp(sb, 3, "measuredRenderedFrameTimeMs", r.renderedFpsMeasured, r.measuredRenderedFrameTimeMs, "F3", true);

                AppendNumericalErrorJsonBlock(sb, 3, r.numericalError, true);

                AppendJsonIntProp(sb, 3, "finalMeshVertices", r.finalMeshVertices, true);
                AppendJsonIntProp(sb, 3, "finalMeshTriangles", r.finalMeshTriangles, true);
                AppendJsonIntProp(sb, 3, "trajectorySampleCount", r.trajectorySampleCount, true);
                AppendJsonIntProp(sb, 3, "canonicalGridSampleCount", r.canonicalGridSampleCount, false);
                sb.Append(hasNext ? "    },\n" : "    }\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static void AppendNumericalErrorJsonBlock(StringBuilder sb, int indent, BenchmarkNumericalErrorMetrics ne, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append("\"numericalError\": {\n");
            AppendJsonBoolProp(sb, indent + 1, "available", ne.available, true);
            AppendJsonBoolProp(sb, indent + 1, "canonicalGridOnly", ne.canonicalGridOnly, true);
            AppendJsonStringProp(sb, indent + 1, "referenceLabel", ne.available ? ne.referenceLabel : null, true);
            AppendJsonNullableFloatProp(sb, indent + 1, "referenceDtSeconds", ne.available, ne.referenceDtSeconds, "F4", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "comparisonDtSeconds", ne.available, ne.comparisonDtSeconds, "F4", true);
            AppendJsonNullableIntProp(sb, indent + 1, "matchedSampleCount", ne.available, ne.matchedSampleCount, true);
            AppendJsonNullableIntProp(sb, indent + 1, "aggregateDenominator", ne.available, ne.aggregateDenominator, true);
            AppendJsonNullableFloatProp(sb, indent + 1, "maxAbsError", ne.available, ne.maxAbsError, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "rmse", ne.available, ne.rmse, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "sse", ne.available, ne.sse, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "rmseMoisture", ne.available, ne.rmseMoisture, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "rmseLight", ne.available, ne.rmseLight, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "rmseNutrients", ne.available, ne.rmseNutrients, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "rmseHealth", ne.available, ne.rmseHealth, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "rmseGrowth", ne.available, ne.rmseGrowth, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "sseMoisture", ne.available, ne.sseMoisture, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "sseLight", ne.available, ne.sseLight, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "sseNutrients", ne.available, ne.sseNutrients, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "sseHealth", ne.available, ne.sseHealth, "F6", true);
            AppendJsonNullableFloatProp(sb, indent + 1, "sseGrowth", ne.available, ne.sseGrowth, "F6", false);
            AppendIndent(sb, indent);
            sb.Append(trailingComma ? "},\n" : "}\n");
        }

        private static string BuildSensitivityCsv(TimestepSensitivityReport report)
        {
            StringBuilder sb = new StringBuilder(4096);
            sb.Append(
                "scenario_id,species_id,duration_sim_s,dt_s,total_steps,expected_canonical_samples,matched_canonical_samples,aggregate_denominator," +
                "final_moisture,final_light,final_nutrients,final_health,final_growth,final_state," +
                "transition_count,transition_timestamps,transition_time_deltas_vs_ref," +
                "max_abs_err,agg_rmse,agg_sse," +
                "rmse_m,rmse_l,rmse_n,rmse_h,rmse_g," +
                "sse_m,sse_l,sse_n,sse_h,sse_g\n");

            for (int i = 0; i < report.entries.Count; i++)
            {
                TimestepSensitivityEntry e = report.entries[i];
                BenchmarkNumericalErrorMetrics ne = e.errorVsFinest;
                AppendCsvField(sb, e.scenarioId); sb.Append(',');
                AppendCsvField(sb, e.speciesId); sb.Append(',');
                sb.Append(FormatFloat(e.durationSimSeconds, "F1", "dur")); sb.Append(',');
                sb.Append(FormatFloat(e.dtSeconds, "F4", "dt")); sb.Append(',');
                sb.Append(e.totalSteps.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(e.expectedCanonicalSamples.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(ne.matchedSampleCount.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(ne.aggregateDenominator.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                sb.Append(FormatFloat(e.finalMoisture, "F6", "m")); sb.Append(',');
                sb.Append(FormatFloat(e.finalLight, "F6", "l")); sb.Append(',');
                sb.Append(FormatFloat(e.finalNutrients, "F6", "n")); sb.Append(',');
                sb.Append(FormatFloat(e.finalHealth, "F6", "h")); sb.Append(',');
                sb.Append(FormatFloat(e.finalGrowth, "F6", "g")); sb.Append(',');
                AppendCsvField(sb, e.finalState); sb.Append(',');
                sb.Append(e.transitionCount.ToString(CultureInfo.InvariantCulture)); sb.Append(',');
                AppendCsvField(sb, e.transitionTimestamps ?? string.Empty); sb.Append(',');
                AppendCsvField(sb, e.transitionTimeDeltasVsRef ?? string.Empty); sb.Append(',');
                sb.Append(FormatFloat(ne.maxAbsError, "F6", "maxAbs")); sb.Append(',');
                sb.Append(FormatFloat(ne.rmse, "F6", "rmse")); sb.Append(',');
                sb.Append(FormatFloat(ne.sse, "F6", "sse")); sb.Append(',');
                sb.Append(FormatFloat(ne.rmseMoisture, "F6", "rmseM")); sb.Append(',');
                sb.Append(FormatFloat(ne.rmseLight, "F6", "rmseL")); sb.Append(',');
                sb.Append(FormatFloat(ne.rmseNutrients, "F6", "rmseN")); sb.Append(',');
                sb.Append(FormatFloat(ne.rmseHealth, "F6", "rmseH")); sb.Append(',');
                sb.Append(FormatFloat(ne.rmseGrowth, "F6", "rmseG")); sb.Append(',');
                sb.Append(FormatFloat(ne.sseMoisture, "F6", "sseM")); sb.Append(',');
                sb.Append(FormatFloat(ne.sseLight, "F6", "sseL")); sb.Append(',');
                sb.Append(FormatFloat(ne.sseNutrients, "F6", "sseN")); sb.Append(',');
                sb.Append(FormatFloat(ne.sseHealth, "F6", "sseH")); sb.Append(',');
                sb.Append(FormatFloat(ne.sseGrowth, "F6", "sseG"));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static string BuildSensitivityJson(TimestepSensitivityReport report)
        {
            StringBuilder sb = new StringBuilder(8192);
            sb.Append("{\n");
            AppendJsonStringProp(sb, 1, "generatedUtc", report.generatedUtc, true);
            AppendJsonStringProp(sb, 1, "unityVersion", report.unityVersion, true);
            AppendJsonStringProp(sb, 1, "speciesId", report.speciesId, true);
            AppendJsonFloatProp(sb, 1, "referenceDtSeconds", report.referenceDtSeconds, "F4", true);
            AppendJsonStringProp(sb, 1, "gridConvention", report.gridConvention, true);
            AppendJsonStringProp(sb, 1, "errorFormulaNote", report.errorFormulaNote, true);
            sb.Append("  \"entries\": [\n");
            for (int i = 0; i < report.entries.Count; i++)
            {
                TimestepSensitivityEntry e = report.entries[i];
                sb.Append("    {\n");
                AppendJsonStringProp(sb, 3, "scenarioId", e.scenarioId, true);
                AppendJsonStringProp(sb, 3, "speciesId", e.speciesId, true);
                AppendJsonFloatProp(sb, 3, "durationSimSeconds", e.durationSimSeconds, "F1", true);
                AppendJsonFloatProp(sb, 3, "dtSeconds", e.dtSeconds, "F4", true);
                AppendJsonIntProp(sb, 3, "totalSteps", e.totalSteps, true);
                AppendJsonIntProp(sb, 3, "expectedCanonicalSamples", e.expectedCanonicalSamples, true);
                AppendJsonFloatProp(sb, 3, "finalMoisture", e.finalMoisture, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalLight", e.finalLight, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalNutrients", e.finalNutrients, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalHealth", e.finalHealth, "F6", true);
                AppendJsonFloatProp(sb, 3, "finalGrowth", e.finalGrowth, "F6", true);
                AppendJsonStringProp(sb, 3, "finalState", e.finalState, true);
                AppendJsonIntProp(sb, 3, "transitionCount", e.transitionCount, true);
                AppendJsonStringProp(sb, 3, "transitionTimestamps", e.transitionTimestamps ?? string.Empty, true);
                AppendJsonStringProp(sb, 3, "transitionTimeDeltasVsRef", e.transitionTimeDeltasVsRef ?? string.Empty, true);
                AppendNumericalErrorJsonBlock(sb, 3, e.errorVsFinest, false);
                sb.Append(i < report.entries.Count - 1 ? "    },\n" : "    }\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static string BuildMatchedControlsCsv(MatchedControlsReport report)
        {
            StringBuilder sb = new StringBuilder(2048);
            sb.Append(
                "comparison_name,treatment_id,control_id,duration_sim_s,dt_s,manipulated_variable," +
                "treatment_m,control_m,treatment_n,control_n,treatment_h,control_h,treatment_g,control_g," +
                "treatment_state,control_state,delta_g,delta_h,growth_ratio,confounding_assessment\n");
            for (int i = 0; i < report.comparisons.Count; i++)
            {
                MatchedControlComparisonRecord c = report.comparisons[i];
                AppendCsvField(sb, c.comparisonName); sb.Append(',');
                AppendCsvField(sb, c.treatmentScenarioId); sb.Append(',');
                AppendCsvField(sb, c.controlScenarioId); sb.Append(',');
                sb.Append(FormatFloat(c.durationSimSeconds, "F1", "dur")); sb.Append(',');
                sb.Append(FormatFloat(c.dtSeconds, "F4", "dt")); sb.Append(',');
                AppendCsvField(sb, c.manipulatedVariable); sb.Append(',');
                sb.Append(FormatFloat(c.treatmentFinalMoisture, "F6", "tm")); sb.Append(',');
                sb.Append(FormatFloat(c.controlFinalMoisture, "F6", "cm")); sb.Append(',');
                sb.Append(FormatFloat(c.treatmentFinalNutrients, "F6", "tn")); sb.Append(',');
                sb.Append(FormatFloat(c.controlFinalNutrients, "F6", "cn")); sb.Append(',');
                sb.Append(FormatFloat(c.treatmentFinalHealth, "F6", "th")); sb.Append(',');
                sb.Append(FormatFloat(c.controlFinalHealth, "F6", "ch")); sb.Append(',');
                sb.Append(FormatFloat(c.treatmentFinalGrowth, "F6", "tg")); sb.Append(',');
                sb.Append(FormatFloat(c.controlFinalGrowth, "F6", "cg")); sb.Append(',');
                AppendCsvField(sb, c.treatmentFinalState); sb.Append(',');
                AppendCsvField(sb, c.controlFinalState); sb.Append(',');
                sb.Append(FormatFloat(c.deltaGrowthTreatmentMinusControl, "F6", "dg")); sb.Append(',');
                sb.Append(FormatFloat(c.deltaHealthTreatmentMinusControl, "F6", "dh")); sb.Append(',');
                sb.Append(FormatFloat(c.growthRatioTreatmentOverControl, "F6", "gr")); sb.Append(',');
                AppendCsvField(sb, c.confoundingAssessment ?? string.Empty);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static string BuildMatchedControlsJson(MatchedControlsReport report)
        {
            StringBuilder sb = new StringBuilder(4096);
            sb.Append("{\n");
            AppendJsonStringProp(sb, 1, "generatedUtc", report.generatedUtc, true);
            AppendJsonStringProp(sb, 1, "unityVersion", report.unityVersion, true);
            AppendJsonStringProp(sb, 1, "speciesId", report.speciesId, true);
            sb.Append("  \"comparisons\": [\n");
            for (int i = 0; i < report.comparisons.Count; i++)
            {
                MatchedControlComparisonRecord c = report.comparisons[i];
                sb.Append("    {\n");
                AppendJsonStringProp(sb, 3, "comparisonName", c.comparisonName, true);
                AppendJsonStringProp(sb, 3, "treatmentScenarioId", c.treatmentScenarioId, true);
                AppendJsonStringProp(sb, 3, "controlScenarioId", c.controlScenarioId, true);
                AppendJsonFloatProp(sb, 3, "durationSimSeconds", c.durationSimSeconds, "F1", true);
                AppendJsonFloatProp(sb, 3, "dtSeconds", c.dtSeconds, "F4", true);
                AppendJsonStringProp(sb, 3, "manipulatedVariable", c.manipulatedVariable, true);
                AppendJsonFloatProp(sb, 3, "treatmentFinalMoisture", c.treatmentFinalMoisture, "F6", true);
                AppendJsonFloatProp(sb, 3, "controlFinalMoisture", c.controlFinalMoisture, "F6", true);
                AppendJsonFloatProp(sb, 3, "treatmentFinalNutrients", c.treatmentFinalNutrients, "F6", true);
                AppendJsonFloatProp(sb, 3, "controlFinalNutrients", c.controlFinalNutrients, "F6", true);
                AppendJsonFloatProp(sb, 3, "treatmentFinalHealth", c.treatmentFinalHealth, "F6", true);
                AppendJsonFloatProp(sb, 3, "controlFinalHealth", c.controlFinalHealth, "F6", true);
                AppendJsonFloatProp(sb, 3, "treatmentFinalGrowth", c.treatmentFinalGrowth, "F6", true);
                AppendJsonFloatProp(sb, 3, "controlFinalGrowth", c.controlFinalGrowth, "F6", true);
                AppendJsonStringProp(sb, 3, "treatmentFinalState", c.treatmentFinalState, true);
                AppendJsonStringProp(sb, 3, "controlFinalState", c.controlFinalState, true);
                AppendJsonFloatProp(sb, 3, "deltaGrowthTreatmentMinusControl", c.deltaGrowthTreatmentMinusControl, "F6", true);
                AppendJsonFloatProp(sb, 3, "deltaHealthTreatmentMinusControl", c.deltaHealthTreatmentMinusControl, "F6", true);
                AppendJsonFloatProp(sb, 3, "growthRatioTreatmentOverControl", c.growthRatioTreatmentOverControl, "F6", true);
                AppendJsonStringProp(sb, 3, "confoundingAssessment", c.confoundingAssessment ?? string.Empty, false);
                sb.Append(i < report.comparisons.Count - 1 ? "    },\n" : "    }\n");
            }
            sb.Append("  ]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        private static void CommitTransactionalBatch(
            List<(string targetPath, string content)> files,
            Action<int, string> onAfterFileCommitted)
        {
            UTF8Encoding utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            string txId = Guid.NewGuid().ToString("N");

            List<string> stagedPaths = new List<string>(files.Count);
            List<string> backupPaths = new List<string>(files.Count);
            List<bool> hadOriginal = new List<bool>(files.Count);
            int committedCount = 0;

            try
            {
                for (int i = 0; i < files.Count; i++)
                {
                    string target = files[i].targetPath;
                    string dir = Path.GetDirectoryName(target) ?? ".";
                    string fileName = Path.GetFileName(target);
                    string staged = Path.Combine(dir, $".{fileName}.{txId}.tmp");
                    string backup = Path.Combine(dir, $".{fileName}.{txId}.bak");

                    using (FileStream fs = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (StreamWriter sw = new StreamWriter(fs, utf8NoBom))
                    {
                        sw.Write(files[i].content);
                        sw.Flush();
                        fs.Flush(flushToDisk: true);
                    }

                    stagedPaths.Add(staged);
                    backupPaths.Add(backup);
                    hadOriginal.Add(File.Exists(target));
                }

                for (int i = 0; i < files.Count; i++)
                {
                    if (hadOriginal[i]) File.Copy(files[i].targetPath, backupPaths[i], overwrite: true);
                }

                for (int i = 0; i < files.Count; i++)
                {
                    string target = files[i].targetPath;
                    if (File.Exists(target)) File.Replace(stagedPaths[i], target, destinationBackupFileName: null);
                    else File.Move(stagedPaths[i], target);
                    committedCount = i + 1;
                    onAfterFileCommitted?.Invoke(i, target);
                }

                for (int i = 0; i < backupPaths.Count; i++) TryDeleteFile(backupPaths[i]);
            }
            catch
            {
                for (int i = committedCount - 1; i >= 0; i--)
                {
                    try
                    {
                        string target = files[i].targetPath;
                        if (hadOriginal[i] && File.Exists(backupPaths[i])) File.Copy(backupPaths[i], target, overwrite: true);
                        else if (!hadOriginal[i] && File.Exists(target)) File.Delete(target);
                    }
                    catch { }
                }

                for (int i = 0; i < stagedPaths.Count; i++) TryDeleteFile(stagedPaths[i]);
                for (int i = 0; i < backupPaths.Count; i++) TryDeleteFile(backupPaths[i]);
                throw;
            }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void AppendCsvField(StringBuilder sb, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            bool needsQuotes = false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == ',' || c == '"' || c == '\r' || c == '\n') { needsQuotes = true; break; }
            }
            if (!needsQuotes) { sb.Append(value); return; }
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] == '"') sb.Append("\"\"");
                else sb.Append(value[i]);
            }
            sb.Append('"');
        }

        private static string FormatFloat(float value, string format, string fieldName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidOperationException($"Refusing to export non-finite float for '{fieldName}': {value}.");
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        private static void AppendIndent(StringBuilder sb, int level)
        {
            for (int i = 0; i < level; i++) sb.Append("  ");
        }

        private static void AppendJsonStringProp(StringBuilder sb, int indent, string name, string value, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append('"').Append(EscapeJson(name)).Append("\": ");
            if (value == null) sb.Append("null");
            else sb.Append('"').Append(EscapeJson(value)).Append('"');
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendJsonBoolProp(StringBuilder sb, int indent, string name, bool value, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append('"').Append(EscapeJson(name)).Append("\": ").Append(value ? "true" : "false");
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendJsonIntProp(StringBuilder sb, int indent, string name, int value, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append('"').Append(EscapeJson(name)).Append("\": ").Append(value.ToString(CultureInfo.InvariantCulture));
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendJsonNullableIntProp(StringBuilder sb, int indent, string name, bool available, int value, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append('"').Append(EscapeJson(name)).Append("\": ");
            sb.Append(available ? value.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendJsonFloatProp(StringBuilder sb, int indent, string name, float value, string format, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append('"').Append(EscapeJson(name)).Append("\": ").Append(FormatFloat(value, format, name));
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static void AppendJsonNullableFloatProp(StringBuilder sb, int indent, string name, bool available, float value, string format, bool trailingComma)
        {
            AppendIndent(sb, indent);
            sb.Append('"').Append(EscapeJson(name)).Append("\": ");
            sb.Append(available ? FormatFloat(value, format, name) : "null");
            sb.Append(trailingComma ? ",\n" : "\n");
        }

        private static string EscapeJson(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            StringBuilder sb = new StringBuilder(input.Length + 8);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
