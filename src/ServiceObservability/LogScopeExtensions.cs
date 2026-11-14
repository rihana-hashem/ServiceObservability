using Microsoft.Extensions.Logging;

namespace ServiceObservability;

/// <summary>
/// Helpers that make it ergonomic to push a small bag of structured properties
/// into an <see cref="ILogger"/> scope without allocating a dictionary at every call site.
/// </summary>
public static class LogScopeExtensions
{
    /// <summary>
    /// Begins a logging scope from the supplied (key, value) tuples. Entries
    /// whose value is <c>null</c> or an empty string are filtered out so the
    /// resulting scope only contains meaningful properties.
    /// </summary>
    /// <returns>
    /// The disposable scope handle, or <c>null</c> if no properties survived
    /// filtering (matching <see cref="ILogger.BeginScope{TState}"/> semantics).
    /// </returns>
    public static IDisposable? BeginScope(
        this ILogger logger,
        params (string Key, object? Value)[] properties)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (properties is null || properties.Length == 0) return null;

        var dict = new Dictionary<string, object>(properties.Length);
        foreach (var (key, value) in properties)
        {
            if (string.IsNullOrEmpty(key)) continue;
            if (value is null) continue;
            if (value is string s && string.IsNullOrEmpty(s)) continue;
            dict[key] = value;
        }

        return dict.Count == 0 ? null : logger.BeginScope(dict);
    }
}
