namespace ServiceObservability.Hangfire.Tests;

/// <summary>
/// Test collection that serializes execution across test classes which mutate
/// the static <c>Serilog.Log.Logger</c>. Without this, parallel runs from
/// different test classes overwrite each other's loggers and capture sinks
/// observe zero events.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SerilogStaticCollection
{
    public const string Name = "SerilogStatic";
}
