namespace RouteResolution.Core.Models;

// ═══════════════════════════════════════════════════════════════════════════════
//  Transformation pipeline types — self-contained in this library.
//  If you already have these types in a shared kernel, replace with a ProjectReference
//  and remove this file.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Governs what happens when an individual transform throws during pipeline execution.
/// </summary>
public enum FailureMode
{
    /// <summary>Abort the entire pipeline. Use for payment or safety-critical routes.</summary>
    StopPipeline = 0,

    /// <summary>Log the error and continue to the next transform.</summary>
    Continue = 1,

    /// <summary>Log a warning, skip the failing transform, and continue. Recommended default.</summary>
    LogAndSkip = 2
}

/// <summary>
/// Resolved per-request transformation configuration for a matched route.
/// </summary>
public sealed class TransformationDetail
{
    /// <summary>Per-transform execution timeout. Zero → use global default.</summary>
    public TimeSpan TransformationTimeout { get; init; } = TimeSpan.Zero;

    /// <summary>Failure handling mode. Only respected when <see cref="HasExplicitFailureMode"/> is true.</summary>
    public FailureMode FailureMode { get; init; } = FailureMode.LogAndSkip;

    /// <summary>
    /// Guards against a DB NULL silently becoming <see cref="FailureMode.StopPipeline"/> (ordinal 0).
    /// Set to true whenever <see cref="FailureMode"/> is intentionally configured.
    /// </summary>
    public bool HasExplicitFailureMode { get; init; }

    /// <summary>
    /// When true, independent (non-JSON-mutating) transforms execute concurrently.
    /// WARNING: Do NOT enable for routes with JSON-mutating transforms — not thread-safe.
    /// </summary>
    public bool AllowParallelNonDependentTransforms { get; init; }

    /// <summary>Per-route execution timeout in seconds. 0 → global default.</summary>
    public int TimeoutSeconds { get; init; }

    /// <summary>Pass-through: no transforms, global defaults applied.</summary>
    public static TransformationDetail Empty { get; } = new();
}
