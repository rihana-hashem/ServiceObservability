namespace ServiceObservability;

/// <summary>
/// Marks a property whose value must be masked before it reaches any log sink.
/// Recognised by the Serilog destructuring policy when the owning object
/// is captured with the destructuring operator (<c>{@object}</c>).
/// </summary>
/// <remarks>
/// <para>
/// This is a library-owned seam: applications annotate their DTOs with this
/// attribute and never reference the underlying redaction engine directly. The
/// engine behind it can be swapped (Serilog destructuring today, a future
/// platform redactor) without touching annotated code.
/// </para>
/// <para>
/// By default the whole value is replaced with
/// <see cref="RedactionOptions.Mask"/>. Set <see cref="ShowFirst"/> and/or
/// <see cref="ShowLast"/> to leave a few leading/trailing characters visible
/// (useful for card or document numbers where the last four digits aid support
/// without exposing the full value).
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class SensitiveDataAttribute : Attribute
{
    /// <summary>Number of leading characters left visible. <c>0</c> (default) masks the whole value.</summary>
    public int ShowFirst { get; set; }

    /// <summary>Number of trailing characters left visible. <c>0</c> (default) masks the whole value.</summary>
    public int ShowLast { get; set; }
}
