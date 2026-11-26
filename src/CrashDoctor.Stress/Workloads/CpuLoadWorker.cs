namespace CrashDoctor.Stress.Workloads;

public static class CpuLoadWorker
{
    public static Task RunAsync(int? threadCount, CancellationToken cancellationToken)
    {
        var workers = Math.Clamp(threadCount ?? Math.Max(1, Environment.ProcessorCount - 1), 1, Environment.ProcessorCount);
        var tasks = Enumerable.Range(0, workers).Select(_ => Task.Run(() =>
        {
            double acc = 1.0001;
            while (!cancellationToken.IsCancellationRequested)
            {
                for (int i = 0; i < 50_000; i++)
                {
                    acc = Math.Sqrt(acc * 1.000001 + 3.14159265);
                    if (acc > 1e9) acc = 1.0001;
                }
            }
        }, cancellationToken));

        return Task.WhenAll(tasks);
    }
}
