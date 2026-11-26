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
        else if (eventId == 1001 && provider.Contains("BugCheck", StringComparison.OrdinalIgnoreCase))
        {
            summary = $"BugCheck registrado ({unnamedData.FirstOrDefault() ?? "param1"})";
        }
        else if (eventId == 1000 && unnamedData.Count > 0)
        {
            module = unnamedData.ElementAtOrDefault(3) ?? unnamedData.ElementAtOrDefault(0);
            summary = $"Falha de aplicacao: {unnamedData.ElementAtOrDefault(0)}";
        }
        else if (eventId == 1002 && unnamedData.Count > 0)
        {
            module = unnamedData.ElementAtOrDefault(0);
            summary = $"Travamento de aplicacao (Hang): {module}";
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
