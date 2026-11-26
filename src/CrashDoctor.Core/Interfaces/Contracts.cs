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
