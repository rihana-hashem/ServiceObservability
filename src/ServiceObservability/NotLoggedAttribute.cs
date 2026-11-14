namespace ServiceObservability;

/// <summary>
/// Marks a property that must be omitted entirely from structured logs. Unlike
/// <see cref="SensitiveDataAttribute"/> (which masks the value), a property
/// annotated with this attribute is dropped — it never appears in the log
/// event at all. Use it for values that have no diagnostic worth and only carry
/// risk (raw passwords, CVVs, full card numbers, secrets).
/// </summary>
/// <remarks>
/// Recognised by the Serilog destructuring policy when the owning object
/// is captured with the destructuring operator (<c>{@object}</c>).
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class NotLoggedAttribute : Attribute
{
}
