using CrashDoctor.Core.Models;

namespace CrashDoctor.Engine;

public static class TimelineCorrelator
{
    public static IReadOnlyList<CrashTimelineCluster> Correlate(
        IReadOnlyList<CrashEvent> events,
        IReadOnlyList<TelemetrySample> samples,
        TimeSpan? window = null)
    {
        var span = window ?? TimeSpan.FromSeconds(60);
        var anchors = events
            .Where(e => e.Severity is EventSeverity.Critical or EventSeverity.Error || e.EventId == 4101)
            .OrderByDescending(e => e.TimestampUtc)
            .ToList();

        var clusters = new List<CrashTimelineCluster>();
        var usedAnchors = new HashSet<string>();

        foreach (var anchor in anchors)
        {
            if (usedAnchors.Contains(anchor.Id)) continue;

            var related = events
                .Where(e => e.Id != anchor.Id && Math.Abs((e.TimestampUtc - anchor.TimestampUtc).TotalSeconds) <= span.TotalSeconds)
                .OrderBy(e => e.TimestampUtc)
                .ToList();

            foreach (var rel in related)
            {
                if (rel.Severity is EventSeverity.Critical or EventSeverity.Error)
                    usedAnchors.Add(rel.Id);
            }

            var preCrash = samples
                .Where(s => s.TimestampUtc >= anchor.TimestampUtc.Subtract(span) && s.TimestampUtc <= anchor.TimestampUtc.AddSeconds(2))
                .OrderBy(s => s.TimestampUtc)
                .ToList();

            clusters.Add(new CrashTimelineCluster(anchor.TimestampUtc, anchor, related, preCrash));
        }

        return clusters;
    }
}
