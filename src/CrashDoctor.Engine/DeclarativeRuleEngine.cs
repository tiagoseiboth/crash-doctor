using System.Text.Json;
using System.Text.Json.Serialization;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Engine;

public sealed class DeclarativeRuleEngine
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed record RuleDefinition(
        string Id,
        string Title,
        DiagnosisCategory Category,
        int BaseWeight,
        string Summary,
        int[] EventIds,
        string[] ProviderContains,
        string[] BugcheckPrefixes,
        string[] ConfigKeys,
        double? MinCpuTempC,
        double? MinGpuHotspotTempC,
        double? MinVrmTempC,
        string[] SuggestedFixIds,
        string[] HardwareGuidance);

    private readonly IReadOnlyList<RuleDefinition> _rules;

    private DeclarativeRuleEngine(IReadOnlyList<RuleDefinition> rules) => _rules = rules;

    public static DeclarativeRuleEngine LoadFromJson(string json)
    {
        var rules = JsonSerializer.Deserialize<List<RuleDefinition>>(json, JsonOptions) ?? [];
        return new DeclarativeRuleEngine(rules);
    }

    public static DeclarativeRuleEngine LoadFromFile(string path)
        => File.Exists(path) ? LoadFromJson(File.ReadAllText(path)) : new DeclarativeRuleEngine([]);

    public IReadOnlyList<DiagnosticHypothesis> Evaluate(
        IReadOnlyList<CrashEvent> events,
        IReadOnlyList<ConfigAuditItem> configAudit,
        IReadOnlyList<TelemetrySample> samples)
    {
        var output = new List<DiagnosticHypothesis>();

        foreach (var rule in _rules)
        {
            var evidences = new List<DiagnosticEvidence>();
            int score = 0;

            var matchedEvents = events.Where(ev => MatchesEvent(rule, ev)).ToList();
            if (matchedEvents.Count > 0)
            {
                score += rule.BaseWeight + Math.Min(25, (matchedEvents.Count - 1) * 10);
                foreach (var ev in matchedEvents.Take(4))
                    evidences.Add(new DiagnosticEvidence(ev.TimestampUtc, ev.ProviderName, ev.Summary));
            }

            var matchedConfigs = configAudit
                .Where(c => c.RiskLevel != ConfigRiskLevel.Healthy &&
                            rule.ConfigKeys.Contains(c.Key, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (matchedConfigs.Count > 0)
            {
                score += matchedEvents.Count > 0 ? 20 : rule.BaseWeight;
                foreach (var cfg in matchedConfigs)
                    evidences.Add(new DiagnosticEvidence(null, "Auditoria", $"{cfg.DisplayName}: {cfg.CurrentValue}"));
            }

            EvaluateThermalPeaks(rule, samples, evidences, ref score);

            if (evidences.Count == 0 || score <= 0) continue;

            var confidence = Math.Clamp(score, 10, 95);
            var level = confidence >= 75 ? ConfidenceLevel.High : confidence >= 45 ? ConfidenceLevel.Medium : ConfidenceLevel.Low;

            output.Add(new DiagnosticHypothesis(
                rule.Id,
                rule.Title,
                rule.Category,
                confidence,
                level,
                rule.Summary,
                evidences,
                rule.SuggestedFixIds ?? [],
                rule.HardwareGuidance ?? []));
        }

        return output.OrderByDescending(h => h.ConfidencePercent).ToList();
    }

    private static bool MatchesEvent(RuleDefinition rule, CrashEvent ev)
    {
        var idMatch = rule.EventIds.Length > 0 && rule.EventIds.Contains(ev.EventId);
        var provMatch = rule.ProviderContains.Length > 0 &&
                        rule.ProviderContains.Any(p =>
                            ev.ProviderName.Contains(p, StringComparison.OrdinalIgnoreCase) ||
                            (ev.ModuleOrDriver?.Contains(p, StringComparison.OrdinalIgnoreCase) ?? false));

        if (rule.EventIds.Length > 0 && rule.ProviderContains.Length > 0)
        {
            if (idMatch && provMatch) return true;
        }
        else if (idMatch || provMatch)
        {
            return true;
        }

        if (rule.BugcheckPrefixes.Length > 0 &&
            ev.Metadata is not null &&
            ev.Metadata.TryGetValue("BugCheckCode", out var code))
        {
            if (rule.BugcheckPrefixes.Any(prefix => code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }

    private static void EvaluateThermalPeaks(
        RuleDefinition rule,
        IReadOnlyList<TelemetrySample> samples,
        List<DiagnosticEvidence> evidences,
        ref int score)
    {
        if (samples.Count == 0) return;

        if (rule.MinCpuTempC.HasValue)
        {
            var maxCpu = samples.Where(s => s.CpuTempC.HasValue).Select(s => s.CpuTempC!.Value).DefaultIfEmpty().Max();
            if (maxCpu >= rule.MinCpuTempC.Value)
            {
                score += 45;
                evidences.Add(new DiagnosticEvidence(null, "Telemetria CPU", $"Pico de CPU atingiu {maxCpu:F1}°C (>= {rule.MinCpuTempC.Value:F0}°C)."));
            }
        }

        if (rule.MinGpuHotspotTempC.HasValue)
        {
            var maxHot = samples.Where(s => s.GpuHotspotTempC.HasValue).Select(s => s.GpuHotspotTempC!.Value).DefaultIfEmpty().Max();
            if (maxHot >= rule.MinGpuHotspotTempC.Value)
            {
                score += 45;
                evidences.Add(new DiagnosticEvidence(null, "Telemetria GPU", $"Pico de GPU Hotspot atingiu {maxHot:F1}°C (>= {rule.MinGpuHotspotTempC.Value:F0}°C)."));
            }
        }

        if (rule.MinVrmTempC.HasValue)
        {
            var maxVrm = samples.Where(s => s.VrmTempC.HasValue).Select(s => s.VrmTempC!.Value).DefaultIfEmpty().Max();
            if (maxVrm >= rule.MinVrmTempC.Value)
            {
                score += 40;
                evidences.Add(new DiagnosticEvidence(null, "Telemetria VRM", $"Pico de VRM atingiu {maxVrm:F1}°C (>= {rule.MinVrmTempC.Value:F0}°C)."));
            }
        }
    }
}
