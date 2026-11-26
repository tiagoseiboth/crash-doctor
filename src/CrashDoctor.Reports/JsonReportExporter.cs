using System.Text.Json;
using System.Text.Json.Serialization;
using CrashDoctor.Core.Models;

namespace CrashDoctor.Reports;

public static class JsonReportExporter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Export(DiagnosticReport report) => JsonSerializer.Serialize(report, Options);
}
