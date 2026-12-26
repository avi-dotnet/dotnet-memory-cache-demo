using System.Diagnostics;
using MemoryCacheDemo.Models;
using MemoryCacheDemo.Services;
using Microsoft.AspNetCore.Mvc;

namespace MemoryCacheDemo.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ProductsController : ControllerBase
{
    private const string AllProductsKey = "products:all";
    private static string ProductKey(int id) => $"products:{id}";

    private readonly ProductRepository _repository;
    private readonly MemoryCacheService _cache;

    public ProductsController(ProductRepository repository, MemoryCacheService cache)
    {
        _repository = repository;
        _cache = cache;
    }

    /// <summary>First call ~800 ms (source), later calls under a millisecond (IMemoryCache).</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var (products, fromCache) = await _cache.GetOrSetAsync(
            AllProductsKey, () => _repository.GetAllAsync(ct));
        stopwatch.Stop();

        Response.Headers["X-Cache"] = fromCache ? "HIT" : "MISS";
        Response.Headers["X-Elapsed-Ms"] = stopwatch.ElapsedMilliseconds.ToString();
        return Ok(products);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var (product, fromCache) = await _cache.GetOrSetAsync(
            ProductKey(id), () => _repository.GetByIdAsync(id, ct));
        stopwatch.Stop();

        if (product is null) return NotFound(new { message = $"Product {id} was not found." });
        Response.Headers["X-Cache"] = fromCache ? "HIT" : "MISS";
        Response.Headers["X-Elapsed-Ms"] = stopwatch.ElapsedMilliseconds.ToString();
        return Ok(product);
    }

    /// <summary>Same data through IDistributedCache (in-memory store, JSON entries).</summary>
    [HttpGet("distributed")]
    public async Task<IActionResult> GetAllDistributed(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var (products, fromCache) = await _cache.GetOrSetDistributedAsync(
            "distributed:products:all", () => _repository.GetAllAsync(ct));
        stopwatch.Stop();

        Response.Headers["X-Cache"] = fromCache ? "HIT" : "MISS";
        Response.Headers["X-Elapsed-Ms"] = stopwatch.ElapsedMilliseconds.ToString();
        return Ok(products);
    }

    /// <summary>Update a product and invalidate its cache entries.</summary>
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, [FromBody] ProductUpdateRequest request)
    {
        var updated = _repository.Update(id, request);
        if (updated is null) return NotFound(new { message = $"Product {id} was not found." });

        _cache.Invalidate(ProductKey(id), AllProductsKey, "distributed:products:all");
        return Ok(new { product = updated, cacheInvalidated = true });
    }

    /// <summary>Side-by-side timing: direct source read vs cached read.</summary>
    [HttpGet("benchmark")]
    public async Task<IActionResult> Benchmark(CancellationToken ct)
    {
        var direct = Stopwatch.StartNew();
        await _repository.GetAllAsync(ct);
        direct.Stop();

        await _cache.GetOrSetAsync(AllProductsKey, () => _repository.GetAllAsync(ct)); // warm the cache
        var cached = Stopwatch.StartNew();
        var (_, fromCache) = await _cache.GetOrSetAsync(AllProductsKey, () => _repository.GetAllAsync(ct));
        cached.Stop();

        return Ok(new
        {
            withoutCacheMs = direct.ElapsedMilliseconds,
            withMemoryCacheMs = cached.ElapsedMilliseconds,
            servedFromCache = fromCache
        });
    }
}

[ApiController]
[Route("api/cache")]
public sealed class CacheController : ControllerBase
{
    private readonly MemoryCacheService _cache;

    public CacheController(MemoryCacheService cache) => _cache = cache;

    [HttpGet("stats")]
    public IActionResult Stats() => Ok(_cache.GetStats());

    /// <summary>The expiration and eviction policies used by this demo.</summary>
    [HttpGet("policies")]
    public IActionResult Policies() => Ok(new
    {
        absoluteExpirationSeconds = 60,
        slidingExpirationSeconds = 20,
        priority = "Normal",
        sizeLimitEntries = 1024,
        stampedeProtection = "Per-key SemaphoreSlim with double-checked locking",
        evictionCallback = "Logs every eviction with its reason"
    });

    [HttpDelete("products")]
    public IActionResult ClearProducts()
    {
        _cache.Invalidate("products:all", "distributed:products:all");
        return Ok(new { message = "Product caches cleared. The next request will reload from the source." });
    }
}
