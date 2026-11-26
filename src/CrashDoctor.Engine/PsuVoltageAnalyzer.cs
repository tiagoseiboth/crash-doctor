using CrashDoctor.Core.Models;

namespace CrashDoctor.Engine;

public sealed record PsuAnalysisResult(
    DiagnosticHypothesis? Hypothesis,
    RailTelemetrySummary Summary,
    string? CoverageWarning);

public static class PsuVoltageAnalyzer
{
    public static PsuAnalysisResult Analyze(
        IReadOnlyList<CrashEvent> events,
        IReadOnlyList<TelemetrySample> samples)
    {
        var r12Values = samples.Where(s => s.Rail12V.HasValue).Select(s => s.Rail12V!.Value).ToList();
        var r5Values = samples.Where(s => s.Rail5V.HasValue).Select(s => s.Rail5V!.Value).ToList();
        var r33Values = samples.Where(s => s.Rail3V3.HasValue).Select(s => s.Rail3V3!.Value).ToList();
        var gpu12Values = samples.Where(s => s.GpuInput12V.HasValue).Select(s => s.GpuInput12V!.Value).ToList();

        var hasCoverage = r12Values.Count > 0 || r5Values.Count > 0 || r33Values.Count > 0;

        double? min12 = r12Values.Count > 0 ? r12Values.Min() : null;
        double? max12 = r12Values.Count > 0 ? r12Values.Max() : null;
        double? idle12 = null;
        double? load12 = null;
        double? droopPct = null;

        if (r12Values.Count > 0)
        {
            var idleList = samples.Where(s => s.Rail12V.HasValue && (s.GpuLoadPercent ?? 0) < 25 && (s.CpuLoadPercent ?? 0) < 30)
                .Select(s => s.Rail12V!.Value).ToList();
            var loadList = samples.Where(s => s.Rail12V.HasValue && ((s.GpuLoadPercent ?? 0) >= 60 || (s.CpuLoadPercent ?? 0) >= 60))
                .Select(s => s.Rail12V!.Value).ToList();

            idle12 = idleList.Count > 0 ? idleList.Average() : max12;
            load12 = loadList.Count > 0 ? loadList.Min() : min12;
            if (idle12 is > 0.1 && load12.HasValue)
                droopPct = Math.Round(((idle12.Value - load12.Value) / idle12.Value) * 100.0, 2);
        }

        var summary = new RailTelemetrySummary(
            Min12V: min12,
            Max12V: max12,
            Idle12V: idle12,
            Load12V: load12,
            DroopPercent12V: droopPct,
            Min5V: r5Values.Count > 0 ? r5Values.Min() : null,
            Max5V: r5Values.Count > 0 ? r5Values.Max() : null,
            Min3V3: r33Values.Count > 0 ? r33Values.Min() : null,
            Max3V3: r33Values.Count > 0 ? r33Values.Max() : null,
            MinGpuInput12V: gpu12Values.Count > 0 ? gpu12Values.Min() : null,
            HasAtxVoltageCoverage: hasCoverage);

        var suddenKp41 = events.Where(e => e.KernelPower41?.IsSuddenPowerLossSignature == true).ToList();
        var evidences = new List<DiagnosticEvidence>();
        int score = 0;

        if (suddenKp41.Count > 0)
        {
            score += 40;
            foreach (var kp in suddenKp41.Take(3))
            {
                evidences.Add(new DiagnosticEvidence(kp.TimestampUtc, kp.ProviderName,
                    "Kernel-Power 41 sem BugCheck e sem botao Power (assinatura de corte subito de energia)."));

                var peakBeforeCrash = samples
                    .Where(s => s.TimestampUtc >= kp.TimestampUtc.AddSeconds(-15) && s.TimestampUtc <= kp.TimestampUtc.AddSeconds(2))
                    .Any(s => (s.GpuPowerW ?? 0) + (s.CpuPowerW ?? 0) >= 200 || (s.GpuLoadPercent ?? 0) >= 75);
                if (peakBeforeCrash)
                {
                    score += 15;
                    evidences.Add(new DiagnosticEvidence(kp.TimestampUtc, "Caixa-Preta",
                        "Pico de carga/potencia detectado nos segundos anteriores ao corte subito."));
                }
            }
        }

        if (min12 is < WatchdogThresholds.Atx12VMin || max12 is > WatchdogThresholds.Atx12VMax)
        {
            score += 35;
            evidences.Add(new DiagnosticEvidence(null, "Sensor +12V",
                $"Trilha +12V fora da tolerancia ATX ±5% ({WatchdogThresholds.Atx12VMin:F2}V–{WatchdogThresholds.Atx12VMax:F2}V): Min={min12:F3}V, Max={max12:F3}V."));
        }

        if (summary.Min5V is < WatchdogThresholds.Atx5VMin || summary.Max5V is > WatchdogThresholds.Atx5VMax)
        {
            score += 25;
            evidences.Add(new DiagnosticEvidence(null, "Sensor +5V",
                $"Trilha +5V fora da faixa ATX ({WatchdogThresholds.Atx5VMin:F2}V–{WatchdogThresholds.Atx5VMax:F2}V): Min={summary.Min5V:F3}V."));
        }

        if (summary.Min3V3 is < WatchdogThresholds.Atx3V3Min || summary.Max3V3 is > WatchdogThresholds.Atx3V3Max)
        {
            score += 20;
            evidences.Add(new DiagnosticEvidence(null, "Sensor +3.3V",
                $"Trilha +3.3V fora da faixa ATX ({WatchdogThresholds.Atx3V3Min:F3}V–{WatchdogThresholds.Atx3V3Max:F3}V): Min={summary.Min3V3:F3}V."));
        }

        if (summary.MinGpuInput12V is < WatchdogThresholds.Atx12VMin)
        {
            score += 25;
            evidences.Add(new DiagnosticEvidence(null, "GPU 12V Input",
                $"Entrada 12V da GPU caiu para {summary.MinGpuInput12V:F3}V (abaixo de {WatchdogThresholds.Atx12VMin:F2}V)."));
        }

        if (droopPct is > WatchdogThresholds.MaxAllowedDroopPercent)
        {
            score += 25;
            evidences.Add(new DiagnosticEvidence(null, "Voltage Droop",
                $"Queda de tensao +12V de {droopPct:F2}% entre Idle ({idle12:F3}V) e Carga ({load12:F3}V), acima do limite de {WatchdogThresholds.MaxAllowedDroopPercent:F1}%."));
        }

        string? warning = hasCoverage
            ? null
            : "Cobertura de trilhas ATX (+12V/+5V/+3.3V): Indisponivel. Abra o HWiNFO64 (Shared Memory) ou importe um CSV para confirmar problemas de fonte.";

        if (score == 0)
            return new PsuAnalysisResult(null, summary, warning);

        if (!hasCoverage)
            score = Math.Min(score, 55);
        else
            score = Math.Min(score, 98);

        var level = score >= 75 ? ConfidenceLevel.High : score >= 45 ? ConfidenceLevel.Medium : ConfidenceLevel.Low;

        var hypothesis = new DiagnosticHypothesis(
            RuleId: "psu-voltage-analysis",
            Title: hasCoverage
                ? "Suspeita de Fonte de Alimentacao (PSU) / Queda de Tensao"
                : "Desligamento Subito (Possivel Fonte/PSU — Sem Leitura de Trilhas ATX)",
            Category: DiagnosisCategory.PowerSupply,
            ConfidencePercent: score,
            ConfidenceLevel: level,
            Summary: hasCoverage
                ? "Evidencias de corte subito e/ou variacao fora de especificacao nas trilhas de tensao."
                : "Ha eventos Kernel-Power 41 sem BugCheck, mas faltam leituras das trilhas +12V/+5V/+3.3V para confirmacao eletrica.",
            Evidences: evidences,
            SuggestedFixIds: ["disable-fast-startup", "psu-hardware-checklist"],
            HardwareGuidance:
            [
                "Verifique encaixe firme dos cabos ATX 24-pin, EPS CPU e PCIe/12VHPWR; evite adaptadores molex/SATA ou daisy-chain.",
                "Execute o Verificador Sob Carga com HWiNFO64 aberto ou teste com outra fonte conhecida."
            ]);

        return new PsuAnalysisResult(hypothesis, summary, warning);
    }
}
