# RouteResolution — Class Library Solution

A production-grade, zero-external-framework C# class library for resolving incoming HTTP requests to route configurations using a three-tier, lock-free, snapshot-swapped in-memory index.

---

## Solution Structure

```
RouteResolution/
├── RouteResolution.sln
│
├── src/
│   ├── RouteResolution.Core/                  ← Core logic (no DB, no EF, no Dapper)
│   │   ├── Abstractions/
│   │   │   └── Interfaces.cs                  ← IRouteRepository, IRouteListLoader,
│   │   │                                         IRouteListMatcher, IRouteContextAccessor
│   │   ├── Models/
│   │   │   ├── RouteEntry.cs                  ← Immutable route record (all required props)
│   │   │   ├── RouteContext.cs                ← Per-request resolved context
│   │   │   ├── RouteMatchResult.cs            ← Discriminated union (Found/NotFound/Error)
│   │   │   ├── RouteSnapshot.cs               ← Immutable 3-tier index
│   │   │   └── TransformationDetail.cs        ← Self-contained (remove if shared kernel)
│   │   ├── Matching/
│   │   │   ├── RouteSnapshotBuilder.cs        ← Builds frozen snapshot from flat list
│   │   │   ├── RouteTiers.cs                  ← ExactRouteTier, SimpleParameterizedTier,
│   │   │   │                                     ComplexRouteTier (Strategy pattern)
│   │   │   └── RouteListMatcher.cs            ← Orchestrates tiers, no exceptions thrown
│   │   ├── Loading/
│   │   │   ├── RouteListLoader.cs             ← Singleton: DB→cache→snapshot→atomic swap
│   │   │   └── RouteLoaderHostedService.cs    ← IHostedService: triggers load at startup
│   │   ├── Context/
│   │   │   └── RouteContextAccessor.cs        ← AsyncLocal<T>-backed per-request accessor
│   │   ├── Middleware/
│   │   │   └── RouteContextMiddleware.cs      ← Fills IRouteContextAccessor per request
│   │   └── RouteResolutionOptions.cs          ← Strongly-typed options (appsettings binding)
│   │
│   ├── RouteResolution.Infrastructure/         ← Data-access (add Dapper/EF Core here)
│   │   └── Repositories/
│   │       └── RouteRepository.cs             ← IRouteRepository skeleton with Dapper example
│   │
│   └── RouteResolution.DependencyInjection/    ← DI wiring (host app touches only this)
│       └── ServiceCollectionExtensions.cs      ← AddRouteResolution() + UseRouteContext()
│
└── tests/
    ├── RouteResolution.Core.Tests/             ← Unit tests (xUnit + FluentAssertions + NSubstitute)
    │   ├── Builders/
    │   │   └── RouteEntryBuilder.cs            ← Fluent test-data builder (Object Mother)
    │   ├── Matching/
    │   │   ├── RouteSnapshotBuilderTests.cs    ← All 3 tiers, key format, sorting
    │   │   ├── RouteListMatcherTests.cs        ← Exact/simple/complex match, priority, guards
    │   │   ├── TypedValueParserTests.cs        ← int/long/guid/decimal/bool/string parsing
    │   │   └── RouteMatchResultTests.cs        ← Discriminated union helpers
    │   ├── Loading/
    │   │   ├── RouteListLoaderTests.cs         ← Cache hit/miss, reload, stale fallback
    │   │   └── RouteLoaderHostedServiceTests.cs← Startup success/failure scenarios
    │   ├── Context/
    │   │   └── RouteContextAccessorTests.cs    ← AsyncLocal propagation and isolation
    │   └── Middleware/
    │       └── RouteContextMiddlewareTests.cs  ← All RouteMatchResult cases, always-calls-next
    │
    └── RouteResolution.Integration.Tests/      ← End-to-end with real ASP.NET Core test host
        ├── Fixtures/
        │   └── RouteResolutionTestFixture.cs
        └── Scenarios/
            └── RouteResolutionPipelineTests.cs ← Full pipeline, concurrent requests, hot reload
```

---

## Thread-Safety Model

```
Writers (Load/ReloadAsync):               Readers (Match — hot path):
─────────────────────────────────────     ────────────────────────────────────────
1. Acquire SemaphoreSlim(1,1)             1. volatile-read _snapshot ref  ← ZERO LOCK
2. Fetch from DB / cache                  2. Tier-1: dictionary TryGetValue  O(1)
3. Build NEW RouteSnapshot (immutable)    3. Tier-2: segment-count bucket scan  O(k)
4. Interlocked.Exchange(_snapshot, new)   4. Tier-3: TemplateMatcher fallback  O(n)
5. Release semaphore                      5. Return RouteMatchResult (no throw)
```

Readers are **never blocked**. The snapshot swap is a single atomic pointer write.

---

## Route Matching Tiers

| Tier | Condition | Key Format | Complexity |
|------|-----------|-----------|------------|
| **Exact** | `VariableCount == 0` | `"METHOD:normalized/path"` | O(1) |
| **Simple Param** | `{name}` or `{name:type}` tokens only | `"METHOD:segmentCount"` | O(k) |
| **Complex** | Optional `?`, catch-all `*`, compound constraints | `"subsystem:METHOD:segmentCount"` | O(n) |

---

## Usage

### 1. Register services

```csharp
// Program.cs
builder.Services.AddRouteResolution(builder.Configuration, options =>
{
    options.ThrowOnStartupLoadFailure = true;
    options.CacheAbsoluteExpiry = TimeSpan.FromHours(12);
});

// Register your IRouteRepository implementation:
builder.Services.AddScoped<IRouteRepository, RouteRepository>();
```

### 2. Add middleware

```csharp
app.UseRouting();
app.UseRouteContext();      // ← after UseRouting, before UseAuthentication
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

### 3. Consume in your services

```csharp
public class MyService
{
    private readonly IRouteContextAccessor _accessor;

    public MyService(IRouteContextAccessor accessor) => _accessor = accessor;

    public void DoWork()
    {
        var context = _accessor.RouteContext;
        if (context?.IsRouteMatched == true)
        {
            var route    = context.MatchedRoute!;
            var upstream = context.ResolvedUpstreamPath!;
            // forward request to upstream...
        }
    }
}
```

### 4. Hot reload (e.g. from a management controller)

```csharp
[ApiController, Route("admin/routes")]
public class RouteAdminController : ControllerBase
{
    private readonly IRouteListLoader _loader;
    public RouteAdminController(IRouteListLoader loader) => _loader = loader;

    [HttpPost("reload")]
    public async Task<IActionResult> Reload(CancellationToken ct)
    {
        await _loader.ReloadAsync(ct);
        return Ok(new { routes = _loader.CurrentSnapshot.TotalRouteCount });
    }
}
```

---

## Running Tests

```bash
cd RouteResolution
dotnet test --verbosity normal
```

---

## Design Patterns Applied

| Pattern | Where |
|---------|-------|
| Snapshot / Immutable Swap | `RouteListLoader` → `Interlocked.Exchange` |
| Strategy | `ExactRouteTier`, `SimpleParameterizedTier`, `ComplexRouteTier` |
| Chain of Responsibility | `RouteListMatcher` dispatches Tier 1 → 2 → 3 |
| Discriminated Union | `RouteMatchResult` (Found / NotFound / NotInitialized / Error) |
| Object Mother + Builder | `RouteEntryBuilder` in tests |
| Ambient Context / Accessor | `RouteContextAccessor` backed by `AsyncLocal<T>` |
| Options | `RouteResolutionOptions` bound from `appsettings.json` |
| Hosted Service | `RouteLoaderHostedService` for startup load |
| Stale-While-Revalidate | `RouteListLoader.FetchRoutesAsync` cache fallback on DB error |
