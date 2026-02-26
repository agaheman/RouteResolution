using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;

namespace RouteResolution.Core.Context;

/// <summary>
/// <see cref="AsyncLocal{T}"/>-backed implementation of <see cref="IRouteContextAccessor"/>.
///
/// Mirrors the pattern used by ASP.NET Core's own <c>HttpContextAccessor</c>:
/// <list type="bullet">
///   <item><c>AsyncLocal</c> flows the value down the async call tree automatically.</item>
///   <item>We store the context inside a <b>holder object</b> rather than directly in the
///         <c>AsyncLocal</c>. This prevents "backwards propagation" — when a child
///         continuation replaces its holder, it does NOT corrupt the parent's context.</item>
/// </list>
///
/// Registered as <b>Scoped</b> — one DI instance per HTTP request.
/// The actual per-request isolation is guaranteed by <c>AsyncLocal</c>.
/// </summary>
public sealed class RouteContextAccessor : IRouteContextAccessor
{
    private static readonly AsyncLocal<RouteContextHolder> _holder = new();

    /// <inheritdoc/>
    public RouteContext? RouteContext
    {
        get => _holder.Value?.Context;
        set
        {
            var existing = _holder.Value;

            // Null out the previous holder so callers that captured it see null,
            // preventing stale data leaking between logical operations.
            if (existing is not null)
                existing.Context = null;

            if (value is not null)
                _holder.Value = new RouteContextHolder { Context = value };
        }
    }

    private sealed class RouteContextHolder
    {
        // Mutable field — changes are visible to all captures of the same holder instance.
        public RouteContext? Context;
    }
}
