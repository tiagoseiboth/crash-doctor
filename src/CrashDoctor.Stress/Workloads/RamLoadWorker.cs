namespace CrashDoctor.Stress.Workloads;

public static class RamLoadWorker
{
    public static Task<int> RunAsync(int targetMb, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            const int blockBytes = 4 * 1024 * 1024; // 4 MB por bloco
            var blockCount = Math.Clamp(targetMb / 4, 4, 256);
            var blocks = new List<uint[]>(blockCount);
            int errors = 0;

            try
            {
                for (int b = 0; b < blockCount && !cancellationToken.IsCancellationRequested; b++)
                    blocks.Add(new uint[blockBytes / sizeof(uint)]);

                while (!cancellationToken.IsCancellationRequested)
                {
                    foreach (var arr in blocks)
                    {
                        if (cancellationToken.IsCancellationRequested) break;
                        Array.Fill(arr, 0xAA55AA55u);
                        for (int i = 0; i < arr.Length; i += 64)
                        {
                            if (arr[i] != 0xAA55AA55u) errors++;
                        }
                    }
                }
            }
            catch (OutOfMemoryException)
            {
                blocks.Clear();
            }

            return errors;
        }, cancellationToken);
    }
}
