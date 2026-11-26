using CrashDoctor.Core.Models;
using CrashDoctor.Remediation;
using Microsoft.Win32;
using Xunit;

namespace CrashDoctor.Tests.Remediation;

public sealed class RemediationRollbackTests : IDisposable
{
    private const string TestSubKey = @"Software\CrashDoctorTest_" + nameof(RemediationRollbackTests);
    private readonly string _rollbackDir = Path.Combine(Path.GetTempPath(), "CrashDoctorRollback_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ApplyAndRollback_RegistryValueDidNotExist_RestoresAbsenceAfterRollback()
    {
        var fix = new FixAction(
            Id: "test-reg-new",
            Title: "Teste Criacao Registro",
            Category: DiagnosisCategory.OsConfiguration,
            RiskLevel: FixRiskLevel.Low,
            RequiresReboot: false,
            Rationale: "Teste",
            Steps:
            [
                new FixStep(FixStepKind.RegistrySet, "Define TestValue=5", "HKCU", TestSubKey, "TestValue", "DWord", "5")
            ]);

        var manager = new RemediationManager(_rollbackDir, new NullRestorePointService());
        var result = await manager.ApplyAsync(fix, createRestorePoint: false, CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.SnapshotPath);
        Assert.True(File.Exists(result.SnapshotPath));
        using (var key = Registry.CurrentUser.OpenSubKey(TestSubKey))
        {
            Assert.Equal(5, Convert.ToInt32(key?.GetValue("TestValue")));
        }

        var rolledBack = await manager.RollbackAsync(result.SnapshotPath!, CancellationToken.None);
        Assert.True(rolledBack);
        using (var key = Registry.CurrentUser.OpenSubKey(TestSubKey))
        {
            Assert.Null(key?.GetValue("TestValue"));
        }
    }

    [Fact]
    public async Task ApplyAndRollback_ExistingRegistryValue_RestoresOriginalValue()
    {
        using (var key = Registry.CurrentUser.CreateSubKey(TestSubKey))
            key.SetValue("ExistingVal", 2, RegistryValueKind.DWord);

        var fix = new FixAction(
            Id: "test-reg-update",
            Title: "Teste Alteracao Registro",
            Category: DiagnosisCategory.GpuDriver,
            RiskLevel: FixRiskLevel.Low,
            RequiresReboot: false,
            Rationale: "Teste",
            Steps:
            [
                new FixStep(FixStepKind.RegistrySet, "Atualiza ExistingVal=10", "HKCU", TestSubKey, "ExistingVal", "DWord", "10")
            ]);

        var manager = new RemediationManager(_rollbackDir, new NullRestorePointService());
        var result = await manager.ApplyAsync(fix, createRestorePoint: false, CancellationToken.None);

        Assert.True(result.Success);
        using (var key = Registry.CurrentUser.OpenSubKey(TestSubKey))
            Assert.Equal(10, Convert.ToInt32(key?.GetValue("ExistingVal")));

        var rolledBack = await manager.RollbackAsync(result.SnapshotPath!, CancellationToken.None);
        Assert.True(rolledBack);
        using (var key = Registry.CurrentUser.OpenSubKey(TestSubKey))
            Assert.Equal(2, Convert.ToInt32(key?.GetValue("ExistingVal")));
    }

    [Fact]
    public void LoadCatalog_ContainsExpected10FixesWithNonEmptyPreviews()
    {
        var catalogPath = FindCatalogPath();
        var fixes = RemediationManager.LoadCatalog(catalogPath);

        string[] expectedIds =
        [
            "disable-mpo", "set-tdr-delay", "disable-ulps-amd", "clear-shader-cache",
            "toggle-hags", "disable-pcie-aspm", "disable-fast-startup",
            "enable-small-minidump", "repair-dism-sfc", "psu-hardware-checklist"
        ];

        Assert.Equal(10, fixes.Count);
        foreach (var id in expectedIds)
        {
            var fix = Assert.Single(fixes, f => f.Id == id);
            Assert.False(string.IsNullOrWhiteSpace(RemediationManager.BuildPreview(fix)));
        }
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(TestSubKey, throwOnMissingSubKey: false);
        if (Directory.Exists(_rollbackDir))
            Directory.Delete(_rollbackDir, recursive: true);
    }

    private static string FindCatalogPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrashDoctor.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "fixes", "catalog.json");
    }

    private sealed class NullRestorePointService : IRestorePointService
    {
        public Task<(bool Created, string Note)> TryCreateRestorePointAsync(string description, CancellationToken cancellationToken)
            => Task.FromResult((false, "Desativado em teste"));
    }
}
