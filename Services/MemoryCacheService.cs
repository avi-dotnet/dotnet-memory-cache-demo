using System.Collections.Concurrent;
using System.Text.Json;
using MemoryCacheDemo.Models;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace MemoryCacheDemo.Services;

/// <summary>
/// Demonstrates .NET's built-in caching:
/// - IMemoryCache: live objects in this process, zero serialization, fastest option.
/// - IDistributedCache (in-memory implementation): serialized entries behind the
///   distributed-cache abstraction, so the backing store can change without code changes.
/// - Expiration policies: absolute, sliding, priority, size limits, eviction callbacks.
/// - Stampede protection: concurrent misses for one key trigger a single source load.
/// </summary>
public sealed class MemoryCacheService
{
    private readonly IMemoryCache _memoryCache;
    private readonly IDistributedCache _distributedCache;
    private readonly ILogger<MemoryCacheService> _logger;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new();
    private long _hits;
    private long _misses;

    public MemoryCacheService(
        IMemoryCache memoryCache,
        IDistributedCache distributedCache,
        ILogger<MemoryCacheService> logger)
    {
        _memoryCache = memoryCache;
        _distributedCache = distributedCache;
        _logger = logger;
    }

    /// <summary>
    /// Cache-aside with stampede protection: if 100 requests miss the same key at
    /// once, only the first loads from the source; the rest wait and reuse its result.
    /// </summary>
    public async Task<(T? Value, bool FromCache)> GetOrSetAsync<T>(
        string key, Func<Task<T?>> factory, MemoryCacheEntryOptions? options = null)
    {
        if (_memoryCache.TryGetValue(key, out T? cached))
        {
            Interlocked.Increment(ref _hits);
            return (cached, true);
        }

        var gate = _keyLocks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            // Double-check: another request may have filled the cache while we waited.
            if (_memoryCache.TryGetValue(key, out cached))
            {
                Interlocked.Increment(ref _hits);
                return (cached, true);
            }

            Interlocked.Increment(ref _misses);
            var value = await factory();
            if (value is not null)
            {
                _memoryCache.Set(key, value, options ?? DefaultOptions(key));
            }
            return (value, false);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Default policy: 60 s absolute expiration, 20 s sliding, normal priority, size counted.</summary>
    private MemoryCacheEntryOptions DefaultOptions(string key) =>
        new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(TimeSpan.FromSeconds(60))
            .SetSlidingExpiration(TimeSpan.FromSeconds(20))
            .SetPriority(CacheItemPriority.Normal)
            .SetSize(1)
            .RegisterPostEvictionCallback((evictedKey, _, reason, _) =>
                _logger.LogInformation("Cache entry {Key} evicted: {Reason}", evictedKey, reason));

    /// <summary>Same cache-aside flow through IDistributedCache (JSON-serialized entries).</summary>
    public async Task<(T? Value, bool FromCache)> GetOrSetDistributedAsync<T>(
        string key, Func<Task<T?>> factory)
    {
        var cached = await _distributedCache.GetStringAsync(key);
        if (cached is not null)
        {
            Interlocked.Increment(ref _hits);
            return (JsonSerializer.Deserialize<T>(cached), true);
        }

        Interlocked.Increment(ref _misses);
        var value = await factory();
        if (value is not null)
        {
            await _distributedCache.SetStringAsync(key, JsonSerializer.Serialize(value),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60),
                    SlidingExpiration = TimeSpan.FromSeconds(20)
                });
        }
        return (value, false);
    }

    public void Invalidate(params string[] keys)
    {
        foreach (var key in keys)
        {
            _memoryCache.Remove(key);
            _distributedCache.Remove(key);
        }
    }

    public CacheStats GetStats()
    {
        var hits = Interlocked.Read(ref _hits);
        var misses = Interlocked.Read(ref _misses);
        var total = hits + misses;
        return new CacheStats(hits, misses, total == 0 ? 0 : Math.Round(100.0 * hits / total, 1));
    }
}
