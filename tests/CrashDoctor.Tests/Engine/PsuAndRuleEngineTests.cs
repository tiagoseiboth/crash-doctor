using CrashDoctor.Core.Models;
using CrashDoctor.Engine;
using Xunit;

namespace CrashDoctor.Tests.Engine;

public sealed class PsuAndRuleEngineTests
{
    [Fact]
    public void AnalyzePsu_SuddenPowerLossWith12VDroop_ProducesHighConfidencePsuHypothesis()
    {
        var t0 = DateTimeOffset.UtcNow;
        var kp41 = new CrashEvent(
            "kp1", t0, CrashEventSource.SystemLog, "Microsoft-Windows-Kernel-Power", 41,
            EventSeverity.Critical, "Sudden loss",
            KernelPower41: new KernelPower41Details(0, 0, false));

        var samples = new[]
        {
            new TelemetrySample(t0.AddSeconds(-20), 45, 35, 10, 40, 48, 25, 5, 42, 12.06, 5.02, 3.32, 12.05, true, []),
            new TelemetrySample(t0.AddSeconds(-3), 80, 125, 95, 76, 92, 260, 99, 72, 11.29, 4.95, 3.29, 11.24, true, [])
        };

        var result = PsuVoltageAnalyzer.Analyze([kp41], samples);

        Assert.NotNull(result.Hypothesis);
        Assert.Equal(DiagnosisCategory.PowerSupply, result.Hypothesis!.Category);
        Assert.True(result.Hypothesis.ConfidencePercent >= 80);
        Assert.True(result.Summary.DroopPercent12V > 3.5);
    }

    [Fact]
    public void AnalyzePsu_SuddenPowerLossWithoutAtxCoverage_CapsConfidenceAndAddsWarning()
    {
        var t0 = DateTimeOffset.UtcNow;
        var kp41 = new CrashEvent(
            "kp1", t0, CrashEventSource.SystemLog, "Microsoft-Windows-Kernel-Power", 41,
            EventSeverity.Critical, "Sudden loss",
            KernelPower41: new KernelPower41Details(0, 0, false));

        var samples = new[]
        {
            new TelemetrySample(t0.AddSeconds(-3), 75, 100, 80, 70, 85, 220, 95, 65, null, null, null, null, false, [])
        };

        var result = PsuVoltageAnalyzer.Analyze([kp41], samples);

        Assert.NotNull(result.Hypothesis);
        Assert.True(result.Hypothesis!.ConfidencePercent <= 55);
        Assert.NotNull(result.CoverageWarning);
    }

    [Fact]
    public void EvaluateRules_Display4101AndMpoEnabled_RanksGpuDriverHypothesis()
    {
        var engine = DeclarativeRuleEngine.LoadFromJson(File.ReadAllText(FindRulesPath()));
        var t0 = DateTimeOffset.UtcNow;
        var events = new[]
        {
            new CrashEvent("tdr1", t0, CrashEventSource.SystemLog, "Display", 4101, EventSeverity.Warning, "TDR", ModuleOrDriver: "nvlddmkm")
        };
        var audit = new[]
        {
            new ConfigAuditItem("mpo_status", "MPO", "Ativado (padrao)", "Desativado", ConfigRiskLevel.Advisory, "MPO pode causar TDR", "disable-mpo")
        };

        var hypotheses = engine.Evaluate(events, audit, []);

        Assert.Contains(hypotheses, h => h.Category == DiagnosisCategory.GpuDriver && h.SuggestedFixIds.Contains("disable-mpo"));
    }

    [Fact]
    public void EvaluateRules_Whea18_ProducesCpuOcHypothesisWithGuidance()
    {
        var engine = DeclarativeRuleEngine.LoadFromJson(File.ReadAllText(FindRulesPath()));
        var t0 = DateTimeOffset.UtcNow;
        var events = new[]
        {
            new CrashEvent("whea1", t0, CrashEventSource.SystemLog, "Microsoft-Windows-WHEA-Logger", 18, EventSeverity.Error, "WHEA 18 Cache Hierarchy Error")
        };

        var hypotheses = engine.Evaluate(events, [], []);

        var cpuHyp = Assert.Single(hypotheses, h => h.Category == DiagnosisCategory.CpuOcWhea);
        Assert.NotEmpty(cpuHyp.HardwareGuidance);
    }

    private static string FindRulesPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrashDoctor.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "rules", "default-rules.json");
    }
}
