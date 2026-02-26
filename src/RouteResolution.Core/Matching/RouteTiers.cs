using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using RouteResolution.Core.Models;

namespace RouteResolution.Core.Matching;

// ═══════════════════════════════════════════════════════════════════════════════
//  Tier 1 — Exact Route Tier   O(1)
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Resolves routes with zero parameters via a direct dictionary lookup.
/// Key = "METHOD:normalized/path".
/// Allocation-free on the hot path.
/// </summary>
internal static class ExactRouteTier
{
    internal static RouteEntry? TryMatch(
        RouteSnapshot snapshot,
        string normalizedMethod,
        string normalizedPath)
    {
        snapshot.ExactRoutes.TryGetValue(
            $"{normalizedMethod}:{normalizedPath}",
            out var route);

        return route;
    }
}


// ═══════════════════════════════════════════════════════════════════════════════
//  Tier 2 — Simple Parameterized Tier   O(k), k = bucket size (typically 1-5)
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Resolves routes with simple <c>{name}</c> or <c>{name:type}</c> parameters.
/// Selects a bucket by segment-count then linearly scans within it.
/// </summary>
internal static class SimpleParameterizedTier
{
    internal static (RouteEntry Route, Dictionary<string, object?> Values)? TryMatch(
        RouteSnapshot snapshot,
        string normalizedMethod,
        string rawPath)
    {
        var segments = rawPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var key      = $"{normalizedMethod}:{segments.Length}";

        if (!snapshot.SimpleRoutes.TryGetValue(key, out var candidates))
            return null;

        foreach (var candidate in candidates)
        {
            if (TryMatchEntry(candidate, segments, out var values))
                return (candidate.Route, values);
        }

        return null;
    }

    private static bool TryMatchEntry(
        SimpleRouteEntry entry,
        string[] requestSegments,
        out Dictionary<string, object?> values)
    {
        values = new Dictionary<string, object?>(entry.VariableCount, StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < entry.StaticSegments.Length; i++)
        {
            var literal = entry.StaticSegments[i];

            if (literal is not null)
            {
                if (!literal.Equals(requestSegments[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            else
            {
                var variable = entry.Variables.First(v => v.Position == i);

                if (!TryParseTypedValue(requestSegments[i], variable.TypeName, out var parsed))
                    return false;

                values[variable.Name] = parsed;
            }
        }

        return true;
    }

    internal static bool TryParseTypedValue(string raw, string typeName, out object? parsed)
    {
        parsed = null;

        switch (typeName.ToLowerInvariant())
        {
            case "int" or "int32":
                if (int.TryParse(raw, out var intVal)) { parsed = intVal; return true; }
                return false;

            case "long" or "int64":
                if (long.TryParse(raw, out var longVal)) { parsed = longVal; return true; }
                return false;

            case "guid":
                if (Guid.TryParse(raw, out var guidVal)) { parsed = guidVal; return true; }
                return false;

            case "decimal":
                if (decimal.TryParse(raw, out var decVal)) { parsed = decVal; return true; }
                return false;

            case "double":
                if (double.TryParse(raw, out var dblVal)) { parsed = dblVal; return true; }
                return false;

            case "bool" or "boolean":
                if (bool.TryParse(raw, out var boolVal)) { parsed = boolVal; return true; }
                return false;

            default: // "string" or unknown → accept as-is
                parsed = raw;
                return true;
        }
    }
}


// ═══════════════════════════════════════════════════════════════════════════════
//  Tier 3 — Complex Route Tier   O(n) via TemplateMatcher
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Fallback tier for routes with optional parameters, catch-alls, or compound constraints.
/// Uses ASP.NET Core's <see cref="TemplateMatcher"/>.
/// Only reached when Tier 1 and Tier 2 both miss — uncommon in typical API traffic.
/// </summary>
internal static class ComplexRouteTier
{
    internal static (RouteEntry Route, RouteValueDictionary Values)? TryMatch(
        RouteSnapshot snapshot,
        string normalizedMethod,
        string rawPath)
    {
        var segments = rawPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length < 2)
            return null;

        // Subsystem is derived from path segment[1] per the established gateway convention.
        var subsystem = segments[1];
        var key       = $"{subsystem}:{normalizedMethod}:{segments.Length}";

        if (!snapshot.ComplexRoutes.TryGetValue(key, out var candidates))
            return null;

        foreach (var route in candidates)
        {
            var values   = new RouteValueDictionary();
            var template = TemplateParser.Parse(route.DownstreamPath.TrimStart('/'));
            var matcher  = new TemplateMatcher(template, new RouteValueDictionary());

            if (matcher.TryMatch(rawPath, values))
                return (route, values);
        }

        return null;
    }
}
