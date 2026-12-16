using System.Collections.Concurrent;

namespace LivenCenter.Module.SMDownloader.Services;

/// <summary>
/// Per-platform concurrency limiter and request spacing scheduler.
/// Guarantees that queuing 2 YouTube + 2 Twitch + 2 TikTok runs all 6 concurrently without cross-platform blocking,
/// while strictly pacing requests to the same platform (e.g. TikTok / TikWM API 1 req/sec rate limit).
/// </summary>
public sealed class PlatformDownloadScheduler : IDisposable
{
    private sealed class PlatformBucket : IDisposable
    {
        public SemaphoreSlim ConcurrencyGate { get; }
        public SemaphoreSlim PacingGate { get; } = new(1, 1);
        public TimeSpan MinSpacing { get; }
        public DateTime LastStartUtc { get; set; } = DateTime.MinValue;

        public PlatformBucket(int maxConcurrent, TimeSpan minSpacing)
        {
            ConcurrencyGate = new SemaphoreSlim(maxConcurrent, maxConcurrent);
            MinSpacing = minSpacing;
        }

        public void Dispose()
        {
            ConcurrencyGate.Dispose();
            PacingGate.Dispose();
        }
    }

    private readonly ConcurrentDictionary<string, PlatformBucket> _buckets = new(StringComparer.OrdinalIgnoreCase);

    public static string NormalizePlatformKey(string? platform)
    {
        if (string.IsNullOrWhiteSpace(platform))
            return "Other";
        var p = platform.Trim();
        if (p.StartsWith("YouTube", StringComparison.OrdinalIgnoreCase)) return "YouTube";
        if (p.StartsWith("Twitch", StringComparison.OrdinalIgnoreCase)) return "Twitch";
        if (p.StartsWith("TikTok", StringComparison.OrdinalIgnoreCase)) return "TikTok";
        return p;
    }

    private PlatformBucket GetBucket(string platform)
    {
        var key = NormalizePlatformKey(platform);
        return _buckets.GetOrAdd(key, k => k switch
        {
            // TikTok / TikWM public API enforces ~1 request/sec; allow 2 concurrent streams but space starts by 1.5s
            "TikTok" => new PlatformBucket(maxConcurrent: 2, minSpacing: TimeSpan.FromMilliseconds(1500)),
            "YouTube" => new PlatformBucket(maxConcurrent: 2, minSpacing: TimeSpan.FromMilliseconds(350)),
            "Twitch" => new PlatformBucket(maxConcurrent: 2, minSpacing: TimeSpan.FromMilliseconds(350)),
            _ => new PlatformBucket(maxConcurrent: 2, minSpacing: TimeSpan.FromMilliseconds(350))
        });
    }

    /// <summary>
    /// Executes work within the target platform's independent concurrency limit and request pacing window.
    /// </summary>
    public async Task<T> RunAsync<T>(string platform, Func<CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        var bucket = GetBucket(platform);
        await bucket.ConcurrencyGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await WaitSpacingAsync(bucket, ct).ConfigureAwait(false);
            return await work(ct).ConfigureAwait(false);
        }
        finally
        {
            bucket.ConcurrencyGate.Release();
        }
    }

    public async Task WaitSpacingOnlyAsync(string platform, CancellationToken ct = default)
    {
        var bucket = GetBucket(platform);
        await WaitSpacingAsync(bucket, ct).ConfigureAwait(false);
    }

    private static async Task WaitSpacingAsync(PlatformBucket bucket, CancellationToken ct)
    {
        await bucket.PacingGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var elapsed = DateTime.UtcNow - bucket.LastStartUtc;
            if (elapsed < bucket.MinSpacing)
            {
                var delay = bucket.MinSpacing - elapsed;
                await Task.Delay(delay, ct).ConfigureAwait(false);
            }
            bucket.LastStartUtc = DateTime.UtcNow;
        }
        finally
        {
            bucket.PacingGate.Release();
        }
    }

    public void Dispose()
    {
        foreach (var bucket in _buckets.Values)
            bucket.Dispose();
        _buckets.Clear();
    }
}
