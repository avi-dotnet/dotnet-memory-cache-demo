# .NET Memory Cache Demo — ASP.NET Core Web API

A small, production-style demo of **.NET's built-in caching** (`IMemoryCache` and `IDistributedCache`) in ASP.NET Core (.NET 8), by [Abhishek Rana](https://github.com/avi-dotnet) — Senior Full Stack .NET Developer with 7+ years of experience. No external cache server is needed.

The product data source is deliberately slow (about 800 ms per read, simulating a busy database). With in-memory cache-aside in front of it, repeat requests return in under a millisecond.

## What this demo shows

- **`IMemoryCache`** — live objects in the application process; no serialization, the fastest cache .NET offers.
- **`IDistributedCache` (in-memory implementation)** — JSON-serialized entries behind the distributed-cache abstraction. Swapping in Redis or SQL Server later is a one-line registration change.
- **Expiration policies** — 60-second absolute expiration combined with a 20-second sliding window, so hot data stays fresh and idle data disappears.
- **Size limit and priority** — the cache is capped (1,024 size units); least-used, low-priority entries are evicted first under memory pressure.
- **Eviction callbacks** — every eviction is logged with its reason (expired, capacity, removed).
- **Cache stampede protection** — concurrent misses for the same key trigger a single source load (per-key `SemaphoreSlim` with double-checked locking); the other requests reuse the result instead of hammering the database.
- **Invalidation on write** — updating a product removes its cache entries, so reads are never stale after a change.
- **Observable results** — `X-Cache: HIT/MISS` and `X-Elapsed-Ms` headers, a benchmark endpoint, and hit/miss statistics.

## Architecture

```text
Client
  │
  ▼
ASP.NET Core Web API ──► MemoryCacheService ──► IMemoryCache (objects, in-process)
  │                            │                 IDistributedCache (JSON, in-memory store)
  │                            │ miss (stampede-protected)
  │                            ▼
  └──────────────────► ProductRepository (simulated slow database, ~800 ms)
```

## How to run

Prerequisite: .NET 8 SDK. Nothing else — no Docker, no Redis.

```bash
dotnet run
```

Then open Swagger at `http://localhost:5000/swagger` (the exact port is printed on startup), or call the endpoints directly:

```bash
curl -i http://localhost:5000/api/products             # first call: X-Cache MISS, ~800 ms
curl -i http://localhost:5000/api/products             # second call: X-Cache HIT, <1 ms
curl -i http://localhost:5000/api/products/distributed # IDistributedCache variant
curl http://localhost:5000/api/products/benchmark      # side-by-side timing
curl http://localhost:5000/api/cache/policies          # expiration/eviction policies
curl http://localhost:5000/api/cache/stats             # hits, misses, hit ratio
```

## Endpoints

| Method | Route | Description |
| --- | --- | --- |
| GET | `/api/products` | Product list via `IMemoryCache` |
| GET | `/api/products/{id}` | Single product (cached per id) |
| GET | `/api/products/distributed` | Product list via `IDistributedCache` |
| PUT | `/api/products/{id}` | Update a product and invalidate its cache entries |
| GET | `/api/products/benchmark` | Direct vs cached response time |
| GET | `/api/cache/stats` | Cache hit/miss statistics |
| GET | `/api/cache/policies` | Expiration and eviction policies in use |
| DELETE | `/api/cache/products` | Manually clear the product caches |

## Memory cache or Redis?

Built-in memory caching is ideal for a single application instance: it is the fastest option and needs no infrastructure. Its limits are equally clear — the cache dies with the process, each server holds its own copy, and large entries compete with the application for RAM. When several instances must share one cache, or cached data must survive restarts, use Redis — see the companion project [redis-caching-demo-dotnet](https://github.com/avi-dotnet/redis-caching-demo-dotnet).

## Author

**Abhishek Rana** — Senior Full Stack .NET Developer (C#, ASP.NET Core, Angular, SQL Server, Redis, SignalR, RabbitMQ).
GitHub: [github.com/avi-dotnet](https://github.com/avi-dotnet) · LinkedIn: [abhishek-rana-85bb8a18a](https://www.linkedin.com/in/abhishek-rana-85bb8a18a)
