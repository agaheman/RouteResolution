using System.ComponentModel.DataAnnotations;

namespace RouteResolution.Core;

/// <summary>
/// Strongly-typed options for the RouteResolution library.
/// Bind from <c>appsettings.json</c> under the section <c>"RouteResolution"</c>.
/// </summary>
/// <example>
/// appsettings.json:
/// <code>
/// "RouteResolution": {
///   "CacheAbsoluteExpiryMinutes": 1440,
///   "ReloadLockTimeoutSeconds":   30,
///   "ThrowOnStartupLoadFailure":  true
/// }
/// </code>
/// </example>
public sealed class RouteResolutionOptions
{
    /// <summary>Configuration section name for IOptions binding.</summary>
    public const string SectionName = "RouteResolution";

    /// <summary>
    /// Absolute expiry for the raw route list in <c>IMemoryCache</c>.
    /// After this period the next load re-fetches from the database.
    /// Default: 24 hours.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "7.00:00:00",
        ErrorMessage = "CacheAbsoluteExpiry must be between 1 minute and 7 days.")]
    public TimeSpan CacheAbsoluteExpiry { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Maximum wait time for the write semaphore during Load/Reload.
    /// If exceeded the operation is skipped with a warning and the existing snapshot is retained.
    /// Default: 30 seconds.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:05:00",
        ErrorMessage = "ReloadLockTimeout must be between 5 seconds and 5 minutes.")]
    public TimeSpan ReloadLockTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// When true, a failure or empty result during startup load causes
    /// <see cref="RouteResolution.Core.Loading.RouteLoaderHostedService"/> to throw and abort startup.
    /// Recommended: true in production — no point accepting traffic with zero routes.
    /// Default: true.
    /// </summary>
    public bool ThrowOnStartupLoadFailure { get; set; } = true;
}
