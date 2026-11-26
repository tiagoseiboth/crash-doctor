# CrashDoctor Implementation Plan

> **Execution:** Follow this plan task-by-task within the user-authorized scope. Use `@test-driven-development` for behavioral code and `@verification-before-completion` before any completion claim.

**Goal:** Construir o executável portátil Windows `CrashDoctor.exe` (.NET 8 Self-Contained, WPF + CLI, 100% User-Mode compatível com Riot Vanguard e FACEIT AC) capaz de diagnosticar crashes de PC (logs do Windows, minidumps, GPU, configurações e fonte/tensões via Caixa-Preta + Verificador Sob Carga) e aplicar correções assistidas por script com rollback em 1 clique.

**Architecture:** Solução modular em 8 projetos C#/.NET 8 (`Core`, `Collectors`, `Engine`, `Recorder`, `Stress`, `Remediation`, `Reports`, `App`) + suíte `xUnit` (`tests/CrashDoctor.Tests`), com base declarativa externa de assinaturas (`rules/*.json`) e correções versionadas (`fixes/*.json`). Toda telemetria opera em 100% User-Mode (APIs oficiais `nvml.dll`/`atiadlxx.dll`/WMI/EventLog + leitura passiva de HWiNFO64 Shared Memory e CSV) sem instalar nenhum driver `.sys`, com Caixa-Preta crash-safe em SQLite WAL (`synchronous = FULL`).

**Tech Stack:** C# 12, .NET 8 (`net8.0` / `net8.0-windows`, Self-Contained `win-x64`), WPF + `CommunityToolkit.Mvvm` (8.3.2), `System.Diagnostics.EventLog` (8.0.1), `System.Management` (8.0.0), `Microsoft.Data.Sqlite` (8.0.11), `Vortice.Direct3D11` / `Vortice.DXGI` / `Vortice.D3DCompiler` (3.5.0), `xUnit` (2.9.2), Git (`C:\Program Files\Git\bin\git.exe`).

**Referência de Design:** [DESIGN.md](../DESIGN.md)

---

### Task 0: Ambiente (.NET 8 SDK), Git e Scaffolding da Solução

**Files:**
- Create: `e:\projetos\crash-doctor\.gitignore`
- Create: `e:\projetos\crash-doctor\CrashDoctor.sln`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\CrashDoctor.Core.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\CrashDoctor.Collectors.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Engine\CrashDoctor.Engine.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Recorder\CrashDoctor.Recorder.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Stress\CrashDoctor.Stress.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Remediation\CrashDoctor.Remediation.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Reports\CrashDoctor.Reports.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\CrashDoctor.App.csproj`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\app.manifest`
- Create: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\CrashDoctor.Tests.csproj`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Security\AntiCheatComplianceTests.cs`

**Step 1: Instalar o .NET 8 SDK (pré-requisito local) e inicializar Git**

Opção A (Recomendada — local para o usuário, sem UAC):
```powershell
Invoke-WebRequest -Uri "https://dot.net/v1/dotnet-install.ps1" -OutFile "$env:TEMP\dotnet-install.ps1"
powershell -ExecutionPolicy Bypass -File "$env:TEMP\dotnet-install.ps1" -Channel 8.0 -InstallDir "$env:LOCALAPPDATA\Microsoft\dotnet"
$env:PATH = "$env:LOCALAPPDATA\Microsoft\dotnet;$env:PATH"
dotnet --version
```
Opção B (Global via winget):
```powershell
winget install Microsoft.DotNet.SDK.8 --accept-package-agreements --accept-source-agreements
```
Expected: `dotnet --version` imprime `8.0.xxx`.

Inicializar o repositório em `e:\projetos\crash-doctor`:
```powershell
cd e:\projetos\crash-doctor
& "C:\Program Files\Git\bin\git.exe" init
```

**Step 2: Criar `.gitignore`, arquivos `.csproj`, `CrashDoctor.sln` e `app.manifest`**

`.gitignore`:
```gitignore
bin/
obj/
publish/
smoke-out/
*.db
*.db-wal
*.db-shm
quarantine/
rollback/
symbols/
.vs/
*.user
```

`src/CrashDoctor.App/app.manifest`:
```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="CrashDoctor.App"/>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v2">
    <security>
      <requestedPrivileges xmlns="urn:schemas-microsoft-com:asm.v3">
        <requestedExecutionLevel level="requireAdministrator" uiAccess="false" />
      </requestedPrivileges>
    </security>
  </trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1">
    <application>
      <supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}" />
    </application>
  </compatibility>
</assembly>
```

`src/CrashDoctor.Core/CrashDoctor.Core.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
```

`src/CrashDoctor.Collectors/CrashDoctor.Collectors.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
    <PackageReference Include="System.Diagnostics.EventLog" Version="8.0.1" />
    <PackageReference Include="System.Management" Version="8.0.0" />
  </ItemGroup>
</Project>
```

`src/CrashDoctor.Engine/CrashDoctor.Engine.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
  </ItemGroup>
</Project>
```

`src/CrashDoctor.Recorder/CrashDoctor.Recorder.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
    <PackageReference Include="Microsoft.Data.Sqlite" Version="8.0.11" />
  </ItemGroup>
</Project>
```

`src/CrashDoctor.Stress/CrashDoctor.Stress.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
    <PackageReference Include="Vortice.Direct3D11" Version="3.5.0" />
    <PackageReference Include="Vortice.DXGI" Version="3.5.0" />
    <PackageReference Include="Vortice.D3DCompiler" Version="3.5.0" />
  </ItemGroup>
</Project>
```

`src/CrashDoctor.Remediation/CrashDoctor.Remediation.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
    <PackageReference Include="System.Management" Version="8.0.0" />
  </ItemGroup>
</Project>
```

`src/CrashDoctor.Reports/CrashDoctor.Reports.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
  </ItemGroup>
</Project>
```

`src/CrashDoctor.App/CrashDoctor.App.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <UseWindowsForms>true</UseWindowsForms>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AssemblyName>CrashDoctor</AssemblyName>
    <ApplicationManifest>app.manifest</ApplicationManifest>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\CrashDoctor.Core\CrashDoctor.Core.csproj" />
    <ProjectReference Include="..\CrashDoctor.Collectors\CrashDoctor.Collectors.csproj" />
    <ProjectReference Include="..\CrashDoctor.Engine\CrashDoctor.Engine.csproj" />
    <ProjectReference Include="..\CrashDoctor.Recorder\CrashDoctor.Recorder.csproj" />
    <ProjectReference Include="..\CrashDoctor.Stress\CrashDoctor.Stress.csproj" />
    <ProjectReference Include="..\CrashDoctor.Remediation\CrashDoctor.Remediation.csproj" />
    <ProjectReference Include="..\CrashDoctor.Reports\CrashDoctor.Reports.csproj" />
    <PackageReference Include="CommunityToolkit.Mvvm" Version="8.3.2" />
  </ItemGroup>
</Project>
```

`tests/CrashDoctor.Tests/CrashDoctor.Tests.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\CrashDoctor.Core\CrashDoctor.Core.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.Collectors\CrashDoctor.Collectors.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.Engine\CrashDoctor.Engine.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.Recorder\CrashDoctor.Recorder.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.Stress\CrashDoctor.Stress.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.Remediation\CrashDoctor.Remediation.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.Reports\CrashDoctor.Reports.csproj" />
    <ProjectReference Include="..\..\src\CrashDoctor.App\CrashDoctor.App.csproj" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
  </ItemGroup>
</Project>
```

Criar a solution ligando todos os projetos:
```powershell
dotnet new sln -n CrashDoctor
dotnet sln CrashDoctor.sln add src\CrashDoctor.Core\CrashDoctor.Core.csproj src\CrashDoctor.Collectors\CrashDoctor.Collectors.csproj src\CrashDoctor.Engine\CrashDoctor.Engine.csproj src\CrashDoctor.Recorder\CrashDoctor.Recorder.csproj src\CrashDoctor.Stress\CrashDoctor.Stress.csproj src\CrashDoctor.Remediation\CrashDoctor.Remediation.csproj src\CrashDoctor.Reports\CrashDoctor.Reports.csproj src\CrashDoctor.App\CrashDoctor.App.csproj tests\CrashDoctor.Tests\CrashDoctor.Tests.csproj
```

**Step 3: Criar o guardrail estático `tests/CrashDoctor.Tests/Security/AntiCheatComplianceTests.cs`**

```csharp
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace CrashDoctor.Tests.Security;

public sealed class AntiCheatComplianceTests
{
    private static readonly string[] ForbiddenTokens =
    [
        "OpenProcess(",
        "WriteProcessMemory(",
        "ReadProcessMemory(",
        "SetWindowsHookEx(",
        "CreateService(",
        "WinRing0.sys",
        "PawnIO.sys"
    ];

    [Fact]
    public void SourceCode_MustNotContainForbiddenKernelOrProcessInjectionApis()
    {
        var repoRoot = FindRepoRoot();
        var srcDir = Path.Combine(repoRoot, "src");
        var csFiles = Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories);

        foreach (var file in csFiles)
        {
            var content = File.ReadAllText(file);
            foreach (var token in ForbiddenTokens)
            {
                Assert.False(
                    content.Contains(token, StringComparison.Ordinal),
                    $"Token proibido '{token}' encontrado em '{file}'. Viola a politica 100% User-Mode / Anti-Cheat.");
            }
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrashDoctor.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("CrashDoctor.sln nao encontrado.");
    }
}
```

**Step 4: Verificar build e teste de guardrail**

Run:
```powershell
dotnet build CrashDoctor.sln
dotnet test CrashDoctor.sln --filter AntiCheatComplianceTests
```
Expected: `Build succeeded` (0 errors) e `Passed! - Failed: 0, Passed: 1`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add .gitignore CrashDoctor.sln docs/ src/ tests/
& "C:\Program Files\Git\bin\git.exe" commit -m "chore: scaffold .NET 8 solution and anti-cheat guardrail test"
```

---

### Task 1: `CrashDoctor.Core` — Modelos de Domínio, Contratos e `AntiCheatGuard`

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\CollectorStatus.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\CrashEvent.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\TelemetrySample.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\ConfigAuditItem.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\DiagnosisModels.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\RemediationModels.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Models\WatchdogThresholds.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Interfaces\Contracts.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Core\Security\AntiCheatGuard.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Core\AntiCheatGuardAndThresholdsTests.cs`

**Step 1: Escrever o teste que falha (`AntiCheatGuardAndThresholdsTests.cs`)**

```csharp
using CrashDoctor.Core.Models;
using CrashDoctor.Core.Security;
using Xunit;

namespace CrashDoctor.Tests.Core;

public sealed class AntiCheatGuardAndThresholdsTests
{
    [Theory]
    [InlineData("vgc", true)]
    [InlineData("vgtray.exe", true)]
    [InlineData("FACEITService", true)]
    [InlineData("notepad.exe", false)]
    public void IsProtectedProcessName_IdentifiesAntiCheatProcesses(string processName, bool expected)
    {
        Assert.Equal(expected, AntiCheatGuard.IsProtectedProcessName(processName));
    }

    [Theory]
    [InlineData("WinRing0_1_2_0", true)]
    [InlineData("PawnIO", true)]
    [InlineData("nvlddmkm", false)]
    public void IsFlaggedKernelDriver_IdentifiesDriversBlockedByAntiCheat(string driverName, bool expected)
    {
        Assert.Equal(expected, AntiCheatGuard.IsFlaggedKernelDriver(driverName));
    }

    [Fact]
    public void WatchdogThresholds_DefaultValuesMatchDesignSpecification()
    {
        var t = WatchdogThresholds.Default;
        Assert.Equal(92.0, t.MaxCpuTempC);
        Assert.Equal(88.0, t.MaxGpuEdgeTempC);
        Assert.Equal(102.0, t.MaxGpuHotspotTempC);
        Assert.Equal(100.0, t.MaxVrmTempC);
        Assert.Equal(11.45, t.MinRail12V);
        Assert.Equal(11.40, WatchdogThresholds.Atx12VMin);
        Assert.Equal(12.60, WatchdogThresholds.Atx12VMax);
        Assert.Equal(4.75, WatchdogThresholds.Atx5VMin);
        Assert.Equal(5.25, WatchdogThresholds.Atx5VMax);
        Assert.Equal(3.135, WatchdogThresholds.Atx3V3Min);
        Assert.Equal(3.465, WatchdogThresholds.Atx3V3Max);
    }
}
```

**Step 2: Rodar o teste para confirmar falha de compilação**

Run: `dotnet test CrashDoctor.sln --filter AntiCheatGuardAndThresholdsTests`
Expected: FAIL (`CS0234`/`CS0246`: tipos em `CrashDoctor.Core` ainda não existem).

**Step 3: Implementar modelos, contratos e `AntiCheatGuard` em `CrashDoctor.Core`**

`src/CrashDoctor.Core/Models/CollectorStatus.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public enum CollectorAvailability
{
    Ok,
    Partial,
    Unavailable
}

public sealed record CollectorResult<T>(
    string CollectorName,
    CollectorAvailability Availability,
    T Data,
    string? DiagnosticNote = null,
    TimeSpan Duration = default);
```

`src/CrashDoctor.Core/Models/CrashEvent.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public enum CrashEventSource
{
    SystemLog,
    ApplicationLog,
    WerReport,
    Minidump,
    LiveKernelReport,
    SystemConfig,
    Telemetry
}

public enum EventSeverity
{
    Info,
    Warning,
    Error,
    Critical
}

public sealed record KernelPower41Details(
    int BugcheckCode,
    long PowerButtonTimestamp,
    bool SleepInProgress)
{
    public bool IsSuddenPowerLossSignature => BugcheckCode == 0 && PowerButtonTimestamp == 0 && !SleepInProgress;
}

public sealed record CrashEvent(
    string Id,
    DateTimeOffset TimestampUtc,
    CrashEventSource Source,
    string ProviderName,
    int EventId,
    EventSeverity Severity,
    string Summary,
    string? Details = null,
    string? ModuleOrDriver = null,
    KernelPower41Details? KernelPower41 = null,
    IReadOnlyDictionary<string, string>? Metadata = null);
```

`src/CrashDoctor.Core/Models/TelemetrySample.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public enum SensorCategory
{
    Temperature,
    Voltage,
    Power,
    Clock,
    Load,
    Fan,
    Data,
    Other
}

public sealed record SensorReading(
    string Provider,
    string HardwareName,
    string SensorName,
    SensorCategory Category,
    double Value,
    string Unit,
    string? HardwareId = null);

public sealed record TelemetrySample(
    DateTimeOffset TimestampUtc,
    double? CpuTempC,
    double? CpuPowerW,
    double? CpuLoadPercent,
    double? GpuEdgeTempC,
    double? GpuHotspotTempC,
    double? GpuPowerW,
    double? GpuLoadPercent,
    double? VrmTempC,
    double? Rail12V,
    double? Rail5V,
    double? Rail3V3,
    double? GpuInput12V,
    bool HasAtxVoltageCoverage,
    IReadOnlyList<SensorReading> RawReadings);

public sealed record RailTelemetrySummary(
    double? Min12V,
    double? Max12V,
    double? Idle12V,
    double? Load12V,
    double? DroopPercent12V,
    double? Min5V,
    double? Max5V,
    double? Min3V3,
    double? Max3V3,
    double? MinGpuInput12V,
    bool HasAtxVoltageCoverage);
```

`src/CrashDoctor.Core/Models/ConfigAuditItem.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public enum ConfigRiskLevel
{
    Healthy,
    Advisory,
    Risk
}

public sealed record ConfigAuditItem(
    string Key,
    string DisplayName,
    string CurrentValue,
    string RecommendedValue,
    ConfigRiskLevel RiskLevel,
    string Explanation,
    string? SuggestedFixId = null);

public sealed record GpuAdapterInfo(
    string Name,
    string Vendor,
    string DriverVersion,
    string PciBusId,
    bool IsDiscrete);

public sealed record StorageHealthInfo(
    string DeviceName,
    double? TemperatureC,
    int? WearPercent,
    int? ReadErrorsUncorrected,
    int? WriteErrorsUncorrected);

public sealed record HardwareSummary(
    string OsVersion,
    string BiosVersion,
    string CpuName,
    string RamSummary,
    bool IsSafeMode,
    bool IsHvciEnabled,
    IReadOnlyList<GpuAdapterInfo> Gpus,
    IReadOnlyList<StorageHealthInfo> StorageDevices);
```

`src/CrashDoctor.Core/Models/DiagnosisModels.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public enum DiagnosisCategory
{
    PowerSupply,
    GpuDriver,
    CpuOcWhea,
    MemoryRam,
    StorageNvme,
    ThermalVrm,
    OsConfiguration
}

public enum ConfidenceLevel
{
    Low,
    Medium,
    High
}

public sealed record DiagnosticEvidence(
    DateTimeOffset? TimestampUtc,
    string Source,
    string Description);

public sealed record DiagnosticHypothesis(
    string RuleId,
    string Title,
    DiagnosisCategory Category,
    int ConfidencePercent,
    ConfidenceLevel ConfidenceLevel,
    string Summary,
    IReadOnlyList<DiagnosticEvidence> Evidences,
    IReadOnlyList<string> SuggestedFixIds,
    IReadOnlyList<string> HardwareGuidance);

public sealed record CrashTimelineCluster(
    DateTimeOffset AnchorTimestampUtc,
    CrashEvent PrimaryEvent,
    IReadOnlyList<CrashEvent> CorrelatedEvents,
    IReadOnlyList<TelemetrySample> PreCrashSamples);

public sealed record DiagnosticReport(
    DateTimeOffset GeneratedAtUtc,
    HardwareSummary Hardware,
    IReadOnlyList<CollectorResult<int>> CollectorStatuses,
    IReadOnlyList<ConfigAuditItem> ConfigAudit,
    IReadOnlyList<CrashTimelineCluster> TimelineClusters,
    IReadOnlyList<DiagnosticHypothesis> Hypotheses,
    RailTelemetrySummary? PsuSummary,
    IReadOnlyList<string> CoverageWarnings);
```

`src/CrashDoctor.Core/Models/RemediationModels.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public enum FixRiskLevel
{
    Low,
    Medium,
    RequiresReboot
}

public enum FixStepKind
{
    RegistrySet,
    PowerShellCommand,
    GuidanceOnly
}

public sealed record FixStep(
    FixStepKind Kind,
    string Description,
    string? RegistryHive = null,
    string? RegistrySubKey = null,
    string? RegistryValueName = null,
    string? RegistryValueKind = null,
    string? RegistryTargetValue = null,
    string? PowerShellApply = null,
    string? PowerShellRollback = null);

public sealed record FixAction(
    string Id,
    string Title,
    DiagnosisCategory Category,
    FixRiskLevel RiskLevel,
    bool RequiresReboot,
    string Rationale,
    IReadOnlyList<FixStep> Steps,
    bool GuidanceOnly = false);

public sealed record RegistryBackupEntry(
    string Hive,
    string SubKey,
    string ValueName,
    bool DidNotExist,
    string? PreviousValueKind,
    string? PreviousValueSerialized);

public sealed record RollbackSnapshot(
    string SnapshotId,
    string FixId,
    string FixTitle,
    DateTimeOffset AppliedAtUtc,
    bool RestorePointCreated,
    string? RestorePointNote,
    IReadOnlyList<RegistryBackupEntry> RegistryBackups,
    IReadOnlyList<string> PowerShellRollbackCommands);

public sealed record FixExecutionResult(
    string FixId,
    bool Success,
    string? SnapshotPath,
    string OutputLog,
    string? ErrorMessage = null);
```

`src/CrashDoctor.Core/Models/WatchdogThresholds.cs`:
```csharp
namespace CrashDoctor.Core.Models;

public sealed record WatchdogThresholds(
    double MaxCpuTempC = 92.0,
    double MaxGpuEdgeTempC = 88.0,
    double MaxGpuHotspotTempC = 102.0,
    double MaxVrmTempC = 100.0,
    double MinRail12V = 11.45)
{
    public const double Atx12VMin = 11.40;
    public const double Atx12VMax = 12.60;
    public const double Atx5VMin = 4.75;
    public const double Atx5VMax = 5.25;
    public const double Atx3V3Min = 3.135;
    public const double Atx3V3Max = 3.465;
    public const double MaxAllowedDroopPercent = 3.5;

    public static WatchdogThresholds Default { get; } = new();
}
```

`src/CrashDoctor.Core/Interfaces/Contracts.cs`:
```csharp
using CrashDoctor.Core.Models;

namespace CrashDoctor.Core.Interfaces;

public interface ICollector<T>
{
    string Name { get; }
    Task<CollectorResult<T>> CollectAsync(CancellationToken cancellationToken);
}

public interface ISensorProvider
{
    string ProviderName { get; }
    bool IsAvailable { get; }
    Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken);
}

public interface ITelemetryStore
{
    Task InitializeAsync(CancellationToken cancellationToken);
    Task AppendAsync(TelemetrySample sample, CancellationToken cancellationToken);
    Task<IReadOnlyList<TelemetrySample>> QueryRangeAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
}
```

`src/CrashDoctor.Core/Security/AntiCheatGuard.cs`:
```csharp
namespace CrashDoctor.Core.Security;

public static class AntiCheatGuard
{
    private static readonly string[] ProtectedProcessPrefixes =
    [
        "vgc",
        "vgtray",
        "valorant",
        "faceitservice",
        "faceitclient",
        "easyanticheat",
        "bedaisy"
    ];

    private static readonly string[] FlaggedDrivers =
    [
        "winring0",
        "pawnio",
        "rtcore64",
        "inpoutx64"
    ];

    public static bool IsProtectedProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        var clean = Path.GetFileNameWithoutExtension(processName.Trim());
        return ProtectedProcessPrefixes.Any(p => clean.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsFlaggedKernelDriver(string? driverName)
    {
        if (string.IsNullOrWhiteSpace(driverName)) return false;
        var clean = Path.GetFileNameWithoutExtension(driverName.Trim());
        return FlaggedDrivers.Any(d => clean.Contains(d, StringComparison.OrdinalIgnoreCase));
    }
}
```

**Step 4: Rodar testes para validar PASS**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 8`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Core tests/CrashDoctor.Tests/Core
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(core): add domain models, contracts, ATX thresholds and AntiCheatGuard"
```

---

### Task 2: `CrashDoctor.Collectors` (Parte 1) — Logs do Windows, WER e Auditoria de Configurações

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\EventLogs\EventXmlParser.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\EventLogs\WindowsEventLogCollector.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\EventLogs\WerReportCollector.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Audit\SystemConfigCollector.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Collectors\EventXmlParserTests.cs`

**Step 1: Escrever teste TDD (`EventXmlParserTests.cs`)**

```csharp
using CrashDoctor.Collectors.EventLogs;
using CrashDoctor.Core.Models;
using Xunit;

namespace CrashDoctor.Tests.Collectors;

public sealed class EventXmlParserTests
{
    [Fact]
    public void ParseXml_KernelPower41WithoutBugcheck_ExtractsSuddenPowerLossSignature()
    {
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <Provider Name="Microsoft-Windows-Kernel-Power" />
                <EventID>41</EventID>
                <Level>1</Level>
                <TimeCreated SystemTime="2026-11-26T20:10:00.0000000Z" />
              </System>
              <EventData>
                <Data Name="BugcheckCode">0</Data>
                <Data Name="PowerButtonTimestamp">0</Data>
                <Data Name="SleepInProgress">false</Data>
              </EventData>
            </Event>
            """;

        var ev = EventXmlParser.Parse(xml, CrashEventSource.SystemLog);

        Assert.NotNull(ev);
        Assert.Equal(41, ev!.EventId);
        Assert.Equal(EventSeverity.Critical, ev.Severity);
        Assert.NotNull(ev.KernelPower41);
        Assert.True(ev.KernelPower41!.IsSuddenPowerLossSignature);
    }

    [Fact]
    public void ParseXml_Display4101_ExtractsGpuDriverName()
    {
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <Provider Name="Display" />
                <EventID>4101</EventID>
                <Level>3</Level>
                <TimeCreated SystemTime="2026-11-26T20:09:40.0000000Z" />
              </System>
              <EventData>
                <Data>nvlddmkm</Data>
                <Data></Data>
              </EventData>
            </Event>
            """;

        var ev = EventXmlParser.Parse(xml, CrashEventSource.SystemLog);

        Assert.NotNull(ev);
        Assert.Equal(4101, ev!.EventId);
        Assert.Equal("nvlddmkm", ev.ModuleOrDriver);
    }

    [Fact]
    public void ParseXml_WheaLogger18_MarksCriticalHardwareError()
    {
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <Provider Name="Microsoft-Windows-WHEA-Logger" />
                <EventID>18</EventID>
                <Level>2</Level>
                <TimeCreated SystemTime="2026-11-26T19:00:00.0000000Z" />
              </System>
              <EventData>
                <Data Name="ErrorSource">3</Data>
                <Data Name="ApicId">8</Data>
                <Data Name="MCABank">5</Data>
              </EventData>
            </Event>
            """;

        var ev = EventXmlParser.Parse(xml, CrashEventSource.SystemLog);

        Assert.NotNull(ev);
        Assert.Equal(18, ev!.EventId);
        Assert.Equal("Microsoft-Windows-WHEA-Logger", ev.ProviderName);
        Assert.Equal(EventSeverity.Error, ev.Severity);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter EventXmlParserTests`
Expected: FAIL (`EventXmlParser` não existe).

**Step 3: Implementar `EventXmlParser`, `WindowsEventLogCollector`, `WerReportCollector` e `SystemConfigCollector`**

`src/CrashDoctor.Collectors/EventLogs/EventXmlParser.cs`:
```csharp
using System.Globalization;
using System.Xml.Linq;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Collectors.EventLogs;

public static class EventXmlParser
{
    public static CrashEvent? Parse(string eventXml, CrashEventSource source)
    {
        if (string.IsNullOrWhiteSpace(eventXml)) return null;

        var doc = XDocument.Parse(eventXml);
        var ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;
        var sys = doc.Root?.Element(ns + "System");
        if (sys is null) return null;

        var provider = sys.Element(ns + "Provider")?.Attribute("Name")?.Value ?? "Unknown";
        if (!int.TryParse(sys.Element(ns + "EventID")?.Value, out var eventId)) return null;

        var timeAttr = sys.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value;
        var timestamp = DateTimeOffset.TryParse(timeAttr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var ts)
            ? ts.ToUniversalTime()
            : DateTimeOffset.UtcNow;

        _ = int.TryParse(sys.Element(ns + "Level")?.Value, out var level);
        var severity = level switch
        {
            1 => EventSeverity.Critical,
            2 => EventSeverity.Error,
            3 => EventSeverity.Warning,
            _ => EventSeverity.Info
        };

        var dataElements = doc.Root?.Element(ns + "EventData")?.Elements(ns + "Data").ToList() ?? [];
        var namedData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var unnamedData = new List<string>();
        foreach (var d in dataElements)
        {
            var name = d.Attribute("Name")?.Value;
            if (!string.IsNullOrWhiteSpace(name))
                namedData[name] = d.Value.Trim();
            else if (!string.IsNullOrWhiteSpace(d.Value))
                unnamedData.Add(d.Value.Trim());
        }

        KernelPower41Details? kp41 = null;
        string? module = null;
        var summary = $"{provider} (ID {eventId})";

        if (eventId == 41 && provider.Contains("Kernel-Power", StringComparison.OrdinalIgnoreCase))
        {
            _ = int.TryParse(namedData.GetValueOrDefault("BugcheckCode"), out var bugcheck);
            _ = long.TryParse(namedData.GetValueOrDefault("PowerButtonTimestamp"), out var powerBtn);
            _ = bool.TryParse(namedData.GetValueOrDefault("SleepInProgress"), out var sleep);
            kp41 = new KernelPower41Details(bugcheck, powerBtn, sleep);
            summary = kp41.IsSuddenPowerLossSignature
                ? "Kernel-Power 41: desligamento subito sem BugCheck"
                : $"Kernel-Power 41 (Bugcheck={bugcheck}, PowerBtn={powerBtn})";
        }
        else if (eventId == 4101 && provider.Equals("Display", StringComparison.OrdinalIgnoreCase))
        {
            module = unnamedData.FirstOrDefault();
            summary = $"TDR de GPU recuperado ({module ?? "driver desconhecido"})";
        }
        else if (provider.Contains("WHEA-Logger", StringComparison.OrdinalIgnoreCase))
        {
            summary = $"Erro de Hardware WHEA (ID {eventId})";
        }
        else if (eventId == 1000 && unnamedData.Count > 0)
        {
            module = unnamedData.ElementAtOrDefault(3) ?? unnamedData.ElementAtOrDefault(0);
            summary = $"Falha de aplicacao: {unnamedData.ElementAtOrDefault(0)}";
        }

        return new CrashEvent(
            Id: $"{source}:{provider}:{eventId}:{timestamp.UtcTicks}",
            TimestampUtc: timestamp,
            Source: source,
            ProviderName: provider,
            EventId: eventId,
            Severity: severity,
            Summary: summary,
            Details: string.Join("; ", namedData.Select(kv => $"{kv.Key}={kv.Value}").Concat(unnamedData)),
            ModuleOrDriver: module,
            KernelPower41: kp41,
            Metadata: namedData);
    }
}
```

Implementar também:
- `WindowsEventLogCollector.cs`: implementa `ICollector<IReadOnlyList<CrashEvent>>`, consulta `System` (filtro XPath para `EventID=41,1001,4101` + `WHEA-Logger` + `Disk/stornvme/NTFS/volmgr`) e `Application` (`EventID=1000,1002`) dentro da janela de `daysBack` (padrão `14`), com `CancellationTokenSource` de timeout (8s) e tratamento de `EventLogException`/`UnauthorizedAccessException` retornando `Partial` ou `Unavailable`.
- `WerReportCollector.cs`: implementa `ICollector<IReadOnlyList<CrashEvent>>`, lê `Report.wer` em `C:\ProgramData\Microsoft\Windows\WER\ReportArchive` e `ReportQueue`, filtrando `EventType` (`BlueScreen`, `LiveKernelEvent`, `APPCRASH`, `AppHang`) e populando `CrashEventSource.WerReport`.
- `SystemConfigCollector.cs`: lê via `Microsoft.Win32.Registry` (`HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers` `TdrDelay`/`TdrLevel`; `HKLM\SOFTWARE\Microsoft\Windows\Dwm` `OverlayTestMode`; `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power` `HiberbootEnabled`; `HKLM\SYSTEM\CurrentControlSet\Control\CrashControl` `CrashDumpEnabled`; `EnableUlps`; `HwSchMode`), WMI/CIM (`Win32_OperatingSystem`, `Win32_BIOS`, `Win32_Processor`, `Win32_PhysicalMemory`, `Win32_VideoController`, `Win32_PnPEntity`, `Win32_SystemDriver` usando `AntiCheatGuard.IsFlaggedKernelDriver`, `MSFT_StorageReliabilityCounter`) e `powercfg /q` para PCIe ASPM, retornando `(HardwareSummary, IReadOnlyList<ConfigAuditItem>)`.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 11`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Collectors/EventLogs src/CrashDoctor.Collectors/Audit tests/CrashDoctor.Tests/Collectors/EventXmlParserTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(collectors): add Windows event log XML parser, WER and system config audit"
```

---

### Task 3: `CrashDoctor.Collectors` (Parte 2) — Parser Offline de Minidumps & Símbolos PDB Opt-In

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Dumps\MinidumpBinaryParser.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Dumps\MinidumpCollector.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Dumps\OptInSymbolResolver.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Collectors\MinidumpBinaryParserTests.cs`

**Step 1: Escrever teste TDD (`MinidumpBinaryParserTests.cs`)**

```csharp
using System.Text;
using CrashDoctor.Collectors.Dumps;
using Xunit;

namespace CrashDoctor.Tests.Collectors;

public sealed class MinidumpBinaryParserTests
{
    [Fact]
    public void ParseStream_Pagedu64KernelDump_ExtractsBugCheckCodeAndParameters()
    {
        var buffer = new byte[0x2000];
        Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(buffer, 0);
        BitConverter.GetBytes(0x00000116u).CopyTo(buffer, 0x38); // VIDEO_TDR_FAILURE
        BitConverter.GetBytes(0xFFFFAA0011223344UL).CopyTo(buffer, 0x40);
        BitConverter.GetBytes(0x0000000000000004UL).CopyTo(buffer, 0xF88); // Small dump

        using var ms = new MemoryStream(buffer);
        var info = MinidumpBinaryParser.Parse(ms, "112626-10000-01.dmp", DateTimeOffset.UtcNow);

        Assert.NotNull(info);
        Assert.Equal("PAGEDU64", info!.Signature);
        Assert.Equal(0x116u, info.BugCheckCode);
        Assert.Equal("VIDEO_TDR_FAILURE", info.BugCheckName);
        Assert.Equal(0xFFFFAA0011223344UL, info.Parameter1);
    }

    [Fact]
    public void ParseStream_MdmpLiveKernelDump_ExtractsSignature()
    {
        var buffer = new byte[64];
        Encoding.ASCII.GetBytes("MDMP").CopyTo(buffer, 0);
        BitConverter.GetBytes(0xA793u).CopyTo(buffer, 4);

        using var ms = new MemoryStream(buffer);
        var info = MinidumpBinaryParser.Parse(ms, "WATCHDOG-2026.dmp", DateTimeOffset.UtcNow);

        Assert.NotNull(info);
        Assert.Equal("MDMP", info!.Signature);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter MinidumpBinaryParserTests`
Expected: FAIL (`MinidumpBinaryParser` não existe).

**Step 3: Implementar `MinidumpBinaryParser`, `MinidumpCollector` e `OptInSymbolResolver`**

- `MinidumpBinaryParser.cs`: identifica `"PAGEDU64"` (lê `BugCheckCode` em `0x38`, `Param1..4` em `0x40..0x5F` e mapeia tabela dos principais Stop Codes: `0x116 VIDEO_TDR_FAILURE`, `0x117 VIDEO_TDR_TIMEOUT_DETECTED`, `0x119 VIDEO_SCHEDULER_INTERNAL_ERROR`, `0x124 WHEA_UNCORRECTABLE_ERROR`, `0x1A MEMORY_MANAGEMENT`, `0x0A IRQL_NOT_LESS_OR_EQUAL`, `0x3B SYSTEM_SERVICE_EXCEPTION`, `0x9F DRIVER_POWER_STATE_FAILURE`, `0x133 DPC_WATCHDOG_VIOLATION`, `0xEF CRITICAL_PROCESS_DIED`) e `"MDMP"` (lê header `MINIDUMP_HEADER` e varre strings `.sys` ASCII/UTF-16LE como pistas auxiliares).
- `MinidumpCollector.cs`: varre `C:\Windows\Minidump\*.dmp`, `C:\Windows\MEMORY.DMP` (apenas os primeiros 8 KB do cabeçalho) e `C:\Windows\LiveKernelReports\WATCHDOG\*.dmp` em modo `FileShare.ReadWrite`, convertendo em `CrashEvent` (`Minidump` / `LiveKernelReport`).
- `OptInSymbolResolver.cs`: só executa se `allowOnlineSymbols == true`; verifica presença de `cdb.exe` (Windows Debugging Tools) ou usa `srv*<localCache>*https://msdl.microsoft.com/download/symbols` em cache local `symbols/`, retornando `null` graciosamente se offline/indisponível.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 13`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Collectors/Dumps tests/CrashDoctor.Tests/Collectors/MinidumpBinaryParserTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(collectors): add offline minidump header parser and opt-in PDB resolver"
```

---

### Task 4: `CrashDoctor.Collectors` (Parte 3) — Provedores de Sensores 100% User-Mode

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Sensors\HWiNFOSharedMemoryProvider.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Sensors\HWiNFOCsvImporter.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Sensors\NvidiaNvmlProvider.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Sensors\AmdAdlProvider.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Sensors\WindowsWmiSensorProvider.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Collectors\Sensors\SensorAggregator.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Collectors\HWiNFOCsvImporterTests.cs`

**Step 1: Escrever teste TDD (`HWiNFOCsvImporterTests.cs`)**

```csharp
using CrashDoctor.Collectors.Sensors;
using Xunit;

namespace CrashDoctor.Tests.Collectors;

public sealed class HWiNFOCsvImporterTests
{
    [Fact]
    public void ParseCsv_ExtractsRailsTemperaturesAndMarksAtxCoverage()
    {
        const string csv = """
            Date,Time,CPU (Tctl/Tdie) [°C],+12V [V],+5V [V],+3.3V [V],GPU Temperature [°C],GPU Hot Spot Temperature [°C],Total System Power [W]
            26.11.2026,18:00:00.000,52.1,12.048,5.020,3.312,41.0,49.0,95.2
            26.11.2026,18:00:05.000,79.4,11.280,4.960,3.290,74.5,89.2,412.8
            """;

        using var reader = new StringReader(csv);
        var samples = HWiNFOCsvImporter.Parse(reader);

        Assert.Equal(2, samples.Count);
        Assert.True(samples[0].HasAtxVoltageCoverage);
        Assert.Equal(12.048, samples[0].Rail12V);
        Assert.Equal(11.280, samples[1].Rail12V);
        Assert.Equal(79.4, samples[1].CpuTempC);
        Assert.Equal(89.2, samples[1].GpuHotspotTempC);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter HWiNFOCsvImporterTests`
Expected: FAIL (`HWiNFOCsvImporter` não existe).

**Step 3: Implementar todos os provedores User-Mode e `SensorAggregator`**

- `HWiNFOSharedMemoryProvider.cs`: lê `Global\HWiNFO_SENS_SM2` com `MemoryMappedFileRights.Read` e assinatura `0x53695748` (reaproveitando o parsing binário validado de `e:\projetos\pc-monitor\src\Sensors\HWiNFOReader.cs`), sempre tratando `FileNotFoundException`/`UnauthorizedAccessException` sem exceção.
- `HWiNFOCsvImporter.cs`: suporta CSV separado por `,` ou `;`, formatos de data `dd.MM.yyyy`/`yyyy-MM-dd`/`MM/dd/yyyy`, normaliza `+12V`, `+5V`, `+3.3V`, `GPU 12V` (`12VHPWR`/`8-pin`), CPU temp, GPU Edge/Hotspot, VRM temp e potência.
- `NvidiaNvmlProvider.cs`: P/Invoke para `nvml.dll` (`nvmlInit_v2`, `nvmlDeviceGetCount_v2`, `nvmlDeviceGetHandleByIndex_v2`, `nvmlDeviceGetTemperature`, `nvmlDeviceGetPowerUsage`, `nvmlDeviceGetUtilizationRates`, `nvmlDeviceGetPciInfo_v3`), protegendo chamadas com `try/catch (DllNotFoundException)` e `EntryPointNotFoundException`.
- `AmdAdlProvider.cs`: P/Invoke para `atiadlxx.dll` (adaptação multi-GPU de `e:\projetos\pc-monitor\src\Sensors\AmdAdlReader.cs`, enumerando todas as GPUs AMD e etiquetando cada leitura com `PCI:{Bus}:{Device}`).
- `WindowsWmiSensorProvider.cs`: temperaturas NVMe/SSD via `ROOT\Microsoft\Windows\Storage` (`MSFT_StorageReliabilityCounter`) e fallback térmico ACPI (`MSAcpi_ThermalZoneTemperature`).
- `SensorAggregator.cs`: executa `ISensorProvider.ReadAsync` em paralelo, consolida em `TelemetrySample`, calcula `HasAtxVoltageCoverage = Rail12V.HasValue || Rail5V.HasValue || Rail3V3.HasValue` e registra quais provedores estão ativos.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 14`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Collectors/Sensors tests/CrashDoctor.Tests/Collectors/HWiNFOCsvImporterTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(collectors): add 100% user-mode sensor providers and HWiNFO CSV importer"
```

---

### Task 5: `CrashDoctor.Recorder` — Caixa-Preta Crash-Safe (SQLite WAL + Quarentena + Retenção)

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Recorder\SqliteTelemetryStore.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Recorder\BlackBoxRecorderService.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Recorder\ScheduledTaskHelper.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Recorder\SqliteTelemetryStoreTests.cs`

**Step 1: Escrever teste TDD (`SqliteTelemetryStoreTests.cs`)**

```csharp
using CrashDoctor.Core.Models;
using CrashDoctor.Recorder;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CrashDoctor.Tests.Recorder;

public sealed class SqliteTelemetryStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "CrashDoctorRecorder_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task AppendAndQueryRange_ReturnsSamplesAndPrunesOldRows()
    {
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "blackbox.db");
        await using var store = new SqliteTelemetryStore(dbPath, retentionHours: 24, maxSizeMb: 50);
        await store.InitializeAsync(CancellationToken.None);

        var now = DateTimeOffset.UtcNow;
        var oldSample = new TelemetrySample(now.AddHours(-30), 50, 30, 10, 40, 45, 20, 5, 45, 12.01, 5.01, 3.31, null, true, []);
        var recentSample = new TelemetrySample(now.AddMinutes(-2), 75, 90, 60, 70, 84, 210, 95, 68, 11.82, 4.98, 3.30, 11.85, true, []);

        await store.AppendAsync(oldSample, CancellationToken.None);
        await store.AppendAsync(recentSample, CancellationToken.None);
        await store.PruneAsync(CancellationToken.None);

        var rows = await store.QueryRangeAsync(now.AddHours(-48), now.AddMinutes(1), CancellationToken.None);
        Assert.Single(rows);
        Assert.Equal(11.82, rows[0].Rail12V);
    }

    [Fact]
    public async Task Initialize_CorruptedDatabase_QuarantinesFileAndCreatesCleanDatabase()
    {
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "blackbox.db");
        await File.WriteAllBytesAsync(dbPath, System.Text.Encoding.ASCII.GetBytes("NOT A SQLITE DATABASE - CORRUPTED POWER LOSS"));

        await using var store = new SqliteTelemetryStore(dbPath);
        await store.InitializeAsync(CancellationToken.None);

        var quarantineDir = Path.Combine(_tempDir, "quarantine");
        Assert.True(Directory.Exists(quarantineDir));
        Assert.NotEmpty(Directory.GetFiles(quarantineDir, "*_corrupt.db"));
        Assert.True(store.RecoveredFromCorruption);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter SqliteTelemetryStoreTests`
Expected: FAIL (`SqliteTelemetryStore` não existe).

**Step 3: Implementar `SqliteTelemetryStore`, `BlackBoxRecorderService` e `ScheduledTaskHelper`**

- `SqliteTelemetryStore.cs`: configura `PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;`, valida integridade com `PRAGMA quick_check;` no `InitializeAsync` (capturando `SqliteException` ou retorno diferente de `"ok"`, chamando `SqliteConnection.ClearAllPools()`, movendo `.db`, `-wal`, `-shm` para `quarantine/<timestamp>_corrupt.db` e recriando o schema). Implementa `PruneAsync` por `retentionHours` (padrão 48h) e teto de tamanho em disco (`maxSizeMb`, padrão 150 MB, removendo blocos mais antigos).
- `BlackBoxRecorderService.cs`: `PeriodicTimer` com intervalo configurável (padrão 1s), coleta via `SensorAggregator` e grava via `ITelemetryStore` mantendo status (`IsRunning`, `SamplesRecorded`, `LastSample`).
- `ScheduledTaskHelper.cs`: encapsula `schtasks.exe` para criar/consultar/remover a tarefa `CrashDoctor_BlackBox` (`ONLOGON`, `RL HIGHEST`, `--minimized`).

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 16`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Recorder tests/CrashDoctor.Tests/Recorder/SqliteTelemetryStoreTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(recorder): add crash-safe SQLite WAL black-box store with quarantine recovery"
```

---

### Task 6: `CrashDoctor.Engine` — Linha do Tempo Unificada, Motor de Regras (`rules/`) e Detector de PSU

**Files:**
- Create: `e:\projetos\crash-doctor\rules\default-rules.json`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Engine\TimelineCorrelator.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Engine\PsuVoltageAnalyzer.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Engine\DeclarativeRuleEngine.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Engine\DiagnosticOrchestrator.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Engine\PsuAndRuleEngineTests.cs`

**Step 1: Escrever teste TDD (`PsuAndRuleEngineTests.cs`)**

```csharp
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
            new ConfigAuditItem("mpo_status", "MPO", "Ativado", "Desativado", ConfigRiskLevel.Advisory, "MPO pode causar TDR")
        };

        var hypotheses = engine.Evaluate(events, audit, []);

        Assert.Contains(hypotheses, h => h.Category == DiagnosisCategory.GpuDriver && h.SuggestedFixIds.Contains("disable-mpo"));
    }

    private static string FindRulesPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrashDoctor.sln")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "rules", "default-rules.json");
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter PsuAndRuleEngineTests`
Expected: FAIL (`PsuVoltageAnalyzer` e `DeclarativeRuleEngine` não existem).

**Step 3: Criar `rules/default-rules.json` e implementar `CrashDoctor.Engine`**

- `rules/default-rules.json`: define regras declarativas com `id`, `title`, `category`, `baseWeight`, `matchConditions` (`eventIds`, `providerContains`, `bugcheckCodes`, `configKeys`, `minTempC`), `suggestedFixIds` e `hardwareGuidance`. Inclui regras para TDR/GPU (`4101`, `0x116`, `0x117`), CPU/WHEA (`18`, `19`, `0x124`), PCIe/WHEA (`17`), RAM (`0x1A`, `0x0A`, XMP), Armazenamento (`stornvme`, SMART errors), Térmico/VRM (CPU ≥ 92°C, Hotspot ≥ 102°C, VRM ≥ 100°C), Driver bloqueado por Anti-Cheat (`WinRing0`/`PawnIO`) e Dump desabilitado.
- `TimelineCorrelator.cs`: agrupa eventos críticos/erro em clusters cronológicos (`±60s`) anexando amostras da Caixa-Preta/CSV nos 60 segundos anteriores.
- `PsuVoltageAnalyzer.cs`: aplica exatamente as 4 regras de PSU do design (KP41 sem BugCheck/PowerButton + carga alta; faixas ATX ±5%; *voltage droop* > 3,5% Idle → Carga; limitação de confiança ≤ 55% + `CoverageWarning` quando `HasAtxVoltageCoverage == false`).
- `DeclarativeRuleEngine.cs` e `DiagnosticOrchestrator.cs`: unificam tudo em `DiagnosticReport` ordenado por `ConfidencePercent` decrescente.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 19`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add rules/ src/CrashDoctor.Engine tests/CrashDoctor.Tests/Engine/PsuAndRuleEngineTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(engine): add timeline correlator, declarative rule engine and PSU voltage analyzer"
```

---

### Task 7: `CrashDoctor.Stress` — Verificador Ativo Sob Carga + Watchdog Independente

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Stress\LoadWatchdog.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Stress\Workloads\CpuLoadWorker.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Stress\Workloads\RamLoadWorker.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Stress\Workloads\GpuComputeLoadWorker.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Stress\LoadVerifierRunner.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Stress\LoadWatchdogTests.cs`

**Step 1: Escrever teste TDD (`LoadWatchdogTests.cs`)**

```csharp
using CrashDoctor.Core.Models;
using CrashDoctor.Stress;
using Xunit;

namespace CrashDoctor.Tests.Stress;

public sealed class LoadWatchdogTests
{
    [Fact]
    public void EvaluateSample_HotspotExceedsLimit_TriggersImmediateTripWithReason()
    {
        var watchdog = new LoadWatchdog(WatchdogThresholds.Default);
        var sample = new TelemetrySample(
            DateTimeOffset.UtcNow, 75, 90, 80, 84, 104.5, 250, 99, 72, 12.01, 5.00, 3.31, 12.00, true, []);

        var trip = watchdog.Evaluate(sample);

        Assert.True(trip.ShouldAbort);
        Assert.Contains("Hotspot", trip.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EvaluateSample_Rail12VBelowSafetyFloor_TriggersImmediateTrip()
    {
        var watchdog = new LoadWatchdog(WatchdogThresholds.Default);
        var sample = new TelemetrySample(
            DateTimeOffset.UtcNow, 70, 90, 80, 70, 82, 240, 99, 68, 11.30, 4.99, 3.30, 11.30, true, []);

        var trip = watchdog.Evaluate(sample);

        Assert.True(trip.ShouldAbort);
        Assert.Contains("+12V", trip.Reason, StringComparison.OrdinalIgnoreCase);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter LoadWatchdogTests`
Expected: FAIL (`LoadWatchdog` não existe).

**Step 3: Implementar `LoadWatchdog`, Workers e `LoadVerifierRunner`**

- `LoadWatchdog.cs`: avalia cada `TelemetrySample` contra `WatchdogThresholds`, retornando `WatchdogTripResult(bool ShouldAbort, string? Reason)` e acionando `CancellationTokenSource.Cancel()` no loop de monitoramento.
- `CpuLoadWorker.cs`: workload matemático controlado em user-mode respeitando `CancellationToken`.
- `RamLoadWorker.cs`: alocação em blocos com escrita/leitura de padrão `0xAA55AA55` e verificação de integridade.
- `GpuComputeLoadWorker.cs`: compila e executa um Compute Shader HLSL leve via `Vortice.Direct3D11` / `Vortice.D3DCompiler` selecionando adaptador DXGI discreto (com fallback gracioso caso sem GPU D3D11).
- `LoadVerifierRunner.cs`: antes de rodar, checa passivamente `Process.GetProcesses()` (apenas nomes, **sem `OpenProcess`**) cruzando com `AntiCheatGuard.IsProtectedProcessName` para alertar se jogo/anti-cheat estiver aberto; executa Baseline Idle (5s) → Carga (30s configurável) → Cooldown (5s) e devolve `LoadTestReport` (com Delta `+12V` Idle → Pico e picos térmicos).

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 21`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Stress tests/CrashDoctor.Tests/Stress/LoadWatchdogTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(stress): add controlled user-mode load workers and thermal/voltage watchdog"
```

---

### Task 8: `CrashDoctor.Remediation` — Catálogo `fixes/`, Backup/Rollback e Ponto de Restauração

**Files:**
- Create: `e:\projetos\crash-doctor\fixes\catalog.json`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Remediation\RestorePointService.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Remediation\RegistryStepExecutor.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Remediation\PowerShellStepExecutor.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Remediation\RemediationManager.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Remediation\RemediationRollbackTests.cs`

**Step 1: Escrever teste TDD (`RemediationRollbackTests.cs`)**

```csharp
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

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(TestSubKey, throwOnMissingSubKey: false);
        if (Directory.Exists(_rollbackDir))
            Directory.Delete(_rollbackDir, recursive: true);
    }

    private sealed class NullRestorePointService : IRestorePointService
    {
        public Task<(bool Created, string Note)> TryCreateRestorePointAsync(string description, CancellationToken cancellationToken)
            => Task.FromResult((false, "Desativado em teste"));
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter RemediationRollbackTests`
Expected: FAIL (`RemediationManager` e `IRestorePointService` não existem).

**Step 3: Criar `fixes/catalog.json` e implementar `CrashDoctor.Remediation`**

- `fixes/catalog.json`: catálogo com todas as 10 correções/orientações definidas no design (`disable-mpo`, `set-tdr-delay`, `disable-ulps-amd`, `clear-shader-cache`, `toggle-hags`, `disable-pcie-aspm`, `disable-fast-startup`, `enable-small-minidump`, `repair-dism-sfc`, `psu-hardware-checklist`).
- `RestorePointService.cs`: implementa `IRestorePointService` chamando `ROOT\DEFAULT:SystemRestore` (`CreateRestorePoint`), tratando o limite de 24h do Windows como aviso não bloqueante.
- `RegistryStepExecutor.cs`: suporta `HKLM`/`HKCU`, salva valor anterior + `RegistryValueKind` + `DidNotExist` antes de escrever, e restaura ou remove no rollback.
- `PowerShellStepExecutor.cs`: gera preview textual (`BuildPreview(FixAction)`) e executa `powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command ...` com modo `dryRun` opcional.
- `RemediationManager.cs`: salva `rollback/<timestamp>_<fixId>.json`, executa passos e expõe `ListSnapshots()` + `RollbackAsync(snapshotPath)`.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 22`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add fixes/ src/CrashDoctor.Remediation tests/CrashDoctor.Tests/Remediation/RemediationRollbackTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(remediation): add fixes catalog, registry/PowerShell backup and 1-click rollback"
```

---

### Task 9: `CrashDoctor.Reports` — Exportação HTML Autocontido, Markdown e JSON

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Reports\JsonReportExporter.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Reports\MarkdownReportExporter.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.Reports\HtmlReportExporter.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\Reports\ReportExportersTests.cs`

**Step 1: Escrever teste TDD (`ReportExportersTests.cs`)**

```csharp
using System.Text.Json;
using CrashDoctor.Core.Models;
using CrashDoctor.Reports;
using Xunit;

namespace CrashDoctor.Tests.Reports;

public sealed class ReportExportersTests
{
    [Fact]
    public void Exporters_ProduceValidJsonMarkdownAndSelfContainedHtml()
    {
        var report = new DiagnosticReport(
            DateTimeOffset.UtcNow,
            new HardwareSummary("Windows 11", "F12", "Ryzen 7", "32 GB", false, true, [], []),
            [], [], [],
            [new DiagnosticHypothesis("psu-droop", "Queda de tensao +12V", DiagnosisCategory.PowerSupply, 85, ConfidenceLevel.High, "Queda sob carga", [], ["psu-hardware-checklist"], [])],
            new RailTelemetrySummary(11.30, 12.05, 12.04, 11.32, 5.98, 4.98, 5.02, 3.29, 3.31, 11.30, true),
            []);

        var json = JsonReportExporter.Export(report);
        var md = MarkdownReportExporter.Export(report);
        var html = HtmlReportExporter.Export(report);

        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Queda de tensao +12V", doc.RootElement.GetProperty("hypotheses")[0].GetProperty("title").GetString());
        Assert.Contains("# Relatorio CrashDoctor", md);
        Assert.Contains("<svg", html);
        Assert.DoesNotContain("https://", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http://", html, StringComparison.OrdinalIgnoreCase);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter ReportExportersTests`
Expected: FAIL (`JsonReportExporter`/`MarkdownReportExporter`/`HtmlReportExporter` não existem).

**Step 3: Implementar os 3 exportadores em `CrashDoctor.Reports`**

- `JsonReportExporter.cs`: serialização `System.Text.Json` camelCase indentada.
- `MarkdownReportExporter.cs`: resumo de hardware, cobertura de coletores, hipóteses ranqueadas, resumo PSU (`+12V`/`+5V`/`+3.3V`/droop), auditoria de configuração e correções recomendadas.
- `HtmlReportExporter.cs`: HTML5 + CSS escuro inline + gráfico `<svg>` inline para trilhas `+12V` e temperaturas pré-crash + escape HTML (`WebUtility.HtmlEncode`), zero dependências externas.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 23`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.Reports tests/CrashDoctor.Tests/Reports/ReportExportersTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(reports): add JSON, Markdown and self-contained HTML exporters"
```

---

### Task 10: `CrashDoctor.App` (Parte 1) — Roteador CLI e Modo Headless

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Cli\CliOptions.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Cli\CliRouter.cs`
- Test: `e:\projetos\crash-doctor\tests\CrashDoctor.Tests\App\CliRouterTests.cs`

**Step 1: Escrever teste TDD (`CliRouterTests.cs`)**

```csharp
using CrashDoctor.App.Cli;
using Xunit;

namespace CrashDoctor.Tests.App;

public sealed class CliRouterTests
{
    [Fact]
    public void Parse_ScanWithMultipleExportFormats_ReturnsValidCommand()
    {
        var parsed = CliOptions.Parse(["scan", "--export", "html,json,md", "--out", @"C:\temp\laudo", "--days", "7"]);

        Assert.Equal(CliCommand.Scan, parsed.Command);
        Assert.Equal(["html", "json", "md"], parsed.ExportFormats);
        Assert.Equal(@"C:\temp\laudo", parsed.OutputDirectory);
        Assert.Equal(7, parsed.DaysBack);
        Assert.False(parsed.AllowOnlineSymbols);
    }

    [Fact]
    public void Parse_ImportHwinfoCsv_ExtractsPath()
    {
        var parsed = CliOptions.Parse(["import-hwinfo", @"E:\logs\sensor.csv"]);

        Assert.Equal(CliCommand.ImportHWiNFO, parsed.Command);
        Assert.Equal(@"E:\logs\sensor.csv", parsed.InputFile);
    }
}
```

**Step 2: Rodar teste para confirmar falha**

Run: `dotnet test CrashDoctor.sln --filter CliRouterTests`
Expected: FAIL (`CliOptions` não existe).

**Step 3: Implementar `CliOptions` e `CliRouter`**

- Suporta `scan [--export html,json,md] [--out <dir>] [--days <n>] [--pdb-online]`, `import-hwinfo <csv>`, `recorder start|stop|status`, `--help`.
- `CliRouter.cs` anexa console pai via `AttachConsole(-1)` (ou `AllocConsole()`) quando chamado via terminal a partir do `WinExe`.

**Step 4: Rodar testes**

Run: `dotnet test CrashDoctor.sln`
Expected: `Passed! - Failed: 0, Passed: 25`.

**Step 5: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.App/Cli tests/CrashDoctor.Tests/App/CliRouterTests.cs
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(cli): add CLI argument parser and headless command router"
```

---

### Task 11: `CrashDoctor.App` (Parte 2) — Interface Gráfica WPF (Tema Escuro Técnico, 6 Abas, System Tray)

**Files:**
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\App.xaml`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\App.xaml.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Themes\DarkTechTheme.xaml`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\MainViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\OverviewViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\TimelineViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\PsuStressViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\BlackBoxViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\RemediationViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\ViewModels\SettingsExportViewModel.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\MainWindow.xaml`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\MainWindow.xaml.cs`
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\OverviewView.xaml` (+ `.xaml.cs`)
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\TimelineView.xaml` (+ `.xaml.cs`)
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\PsuStressView.xaml` (+ `.xaml.cs`)
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\BlackBoxView.xaml` (+ `.xaml.cs`)
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\RemediationView.xaml` (+ `.xaml.cs`)
- Create: `e:\projetos\crash-doctor\src\CrashDoctor.App\Views\SettingsExportView.xaml` (+ `.xaml.cs`)

**Step 1: Implementar `App.xaml(.cs)` com roteamento CLI vs GUI e tema escuro**

`App.xaml.cs`:
```csharp
protected override async void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    if (e.Args.Length > 0)
    {
        var exitCode = await CliRouter.RunAsync(e.Args);
        Shutdown(exitCode);
        return;
    }

    var window = new MainWindow { DataContext = MainViewModel.CreateDefault() };
    window.Show();
}
```

**Step 2: Implementar os ViewModels (`CommunityToolkit.Mvvm` `ObservableObject` / `[RelayCommand]`) e as 6 abas WPF**

- *Visão Geral & Diagnóstico*: botão **Executar Varredura Completa**, cards de hardware, status dos coletores, banner de cobertura PSU e lista ranqueada de hipóteses com evidências.
- *Linha do Tempo & Evidências*: filtro por fonte/severidade e visualização de `CrashTimelineCluster` (±60s).
- *Fonte & Verificador Sob Carga*: gauges de `+12V`/`+5V`/`+3.3V`/GPU 12V, seleção de perfil (CPU, RAM, GPU, Combinado PSU), limites do Watchdog editáveis e botão de Abort imediato.
- *Caixa-Preta*: iniciar/parar gravação contínua SQLite WAL, minimizar para bandeja (`NotifyIcon`), ativar/desativar Tarefa Agendada no logon e botão **Importar CSV do HWiNFO**.
- *Correções & Rollback*: seleção de `FixAction`, painel de **Preview do Script/Chaves**, checkbox de Ponto de Restauração, confirmação individual e lista de snapshots para **Rollback em 1 clique**.
- *Configurações / Exportação*: opt-in de símbolos PDB, retenção da Caixa-Preta e botões de exportação HTML/JSON/Markdown.

**Step 3: Compilar e rodar todos os testes**

Run:
```powershell
dotnet build CrashDoctor.sln -c Release
dotnet test CrashDoctor.sln -c Release
```
Expected: `Build succeeded` (0 errors) e `Passed! - Failed: 0, Passed: 25`.

**Step 4: Commit**

```powershell
& "C:\Program Files\Git\bin\git.exe" add src/CrashDoctor.App
& "C:\Program Files\Git\bin\git.exe" commit -m "feat(ui): add dark-theme WPF shell with 6 diagnostic tabs and system tray"
```

---

### Task 12: Publicação Self-Contained (`win-x64`), Smoke Test e Documentação (`README.md`)

**Files:**
- Create: `e:\projetos\crash-doctor\scripts\publish.ps1`
- Create: `e:\projetos\crash-doctor\README.md`

**Step 1: Criar `scripts/publish.ps1` e `README.md`**

`scripts/publish.ps1`:
```powershell
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root "publish\CrashDoctor-win-x64"

dotnet test (Join-Path $root "CrashDoctor.sln") -c Release
if ($LASTEXITCODE -ne 0) { throw "Testes falharam." }

if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
dotnet publish (Join-Path $root "src\CrashDoctor.App\CrashDoctor.App.csproj") `
    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $outDir
if ($LASTEXITCODE -ne 0) { throw "Falha no publish." }

Copy-Item (Join-Path $root "rules") (Join-Path $outDir "rules") -Recurse -Force
Copy-Item (Join-Path $root "fixes") (Join-Path $outDir "fixes") -Recurse -Force
Write-Host "Pacote portatil gerado em: $outDir" -ForegroundColor Green
```

`README.md`: documentar arquitetura 100% User-Mode, compatibilidade com Riot Vanguard e FACEIT AC, uso via GUI e CLI (`scan`, `import-hwinfo`, `recorder`), como obter trilhas completas de `+12V/+5V/+3.3V` via HWiNFO64 Shared Memory ou CSV, funcionamento do Watchdog e instruções de compilação/publicação.

**Step 2: Executar verificação completa (`@verification-before-completion`)**

Run:
```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
Get-ChildItem publish\CrashDoctor-win-x64 -Filter *.sys -Recurse
.\publish\CrashDoctor-win-x64\CrashDoctor.exe scan --export json,md,html --out .\smoke-out
Get-ChildItem .\smoke-out
Remove-Item .\smoke-out -Recurse -Force
```
Expected:
1. `dotnet test` 100% PASS (0 falhas).
2. `Get-ChildItem ... *.sys` retorna **vazio** (nenhum driver de kernel empacotado).
3. `CrashDoctor.exe scan` termina com exit code 0 e gera os 3 relatórios (`.json`, `.md`, `.html`) em `.\smoke-out`.

**Step 3: Commit final**

```powershell
& "C:\Program Files\Git\bin\git.exe" add scripts/publish.ps1 README.md
& "C:\Program Files\Git\bin\git.exe" commit -m "docs: add README and self-contained win-x64 publish script"
```
