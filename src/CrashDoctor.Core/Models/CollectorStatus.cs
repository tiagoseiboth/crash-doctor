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
