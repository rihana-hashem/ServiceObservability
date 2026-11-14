using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ServiceObservability.Tests;

public class LogScopeExtensionsTests
{
    [Fact]
    public void Filters_null_and_empty_values()
    {
        var logger = new CapturingLogger();

        using var scope = logger.BeginScope(
            ("Keep", (object?)"value"),
            ("DropNull", null),
            ("DropEmpty", string.Empty),
            ("KeepZero", 0));

        scope.Should().NotBeNull();
        var captured = logger.LastScope as IReadOnlyDictionary<string, object>;
        captured.Should().NotBeNull();
        captured!.Keys.Should().BeEquivalentTo(new[] { "Keep", "KeepZero" });
    }

    [Fact]
    public void Returns_null_when_no_meaningful_properties()
    {
        var logger = new CapturingLogger();

        var scope = logger.BeginScope(("Drop", (object?)null), ("DropEmpty", string.Empty));

        scope.Should().BeNull();
    }

    [Fact]
    public void Returns_null_when_no_properties_supplied()
    {
        var logger = NullLogger.Instance;
        logger.BeginScope().Should().BeNull();
    }

    private sealed class CapturingLogger : ILogger
    {
        public object? LastScope { get; private set; }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            LastScope = state;
            return new Disposable();
        }

        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }

        private sealed class Disposable : IDisposable { public void Dispose() { } }
    }
}
