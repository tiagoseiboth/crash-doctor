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
    public void ParseXml_KernelPower41WithPowerButtonTimestamp_IsNotSuddenPowerLoss()
    {
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <Provider Name="Microsoft-Windows-Kernel-Power" />
                <EventID>41</EventID>
                <Level>1</Level>
                <TimeCreated SystemTime="2026-11-26T20:12:00.0000000Z" />
              </System>
              <EventData>
                <Data Name="BugcheckCode">0</Data>
                <Data Name="PowerButtonTimestamp">133769512000000000</Data>
                <Data Name="SleepInProgress">false</Data>
              </EventData>
            </Event>
            """;

        var ev = EventXmlParser.Parse(xml, CrashEventSource.SystemLog);

        Assert.NotNull(ev);
        Assert.NotNull(ev!.KernelPower41);
        Assert.False(ev.KernelPower41!.IsSuddenPowerLossSignature);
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

    [Fact]
    public void ParseXml_StorageStornvmeError_ExtractsStorageSummary()
    {
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <Provider Name="stornvme" />
                <EventID>11</EventID>
                <Level>2</Level>
                <TimeCreated SystemTime="2026-11-26T18:30:00.0000000Z" />
              </System>
              <EventData>
                <Data>\Device\RaidPort0</Data>
              </EventData>
            </Event>
            """;

        var ev = EventXmlParser.Parse(xml, CrashEventSource.SystemLog);

        Assert.NotNull(ev);
        Assert.Equal("stornvme", ev!.ProviderName);
        Assert.Contains("stornvme", ev.Summary, StringComparison.OrdinalIgnoreCase);
    }
}
