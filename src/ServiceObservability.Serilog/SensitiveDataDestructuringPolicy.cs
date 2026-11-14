using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Serilog;

/// <summary>
/// Serilog destructuring policy that masks or drops sensitive members when an
/// object is captured with the destructuring operator (<c>{@object}</c>). It
/// honours <see cref="SensitiveDataAttribute"/> and <see cref="NotLoggedAttribute"/>
/// and, when <see cref="RedactionOptions.MaskByPropertyName"/> is enabled, masks
/// properties whose name appears in <see cref="RedactionOptions.MaskedPropertyNames"/>.
/// </summary>
/// <remarks>
/// This is the swappable engine behind the library-owned attributes: apps depend
/// only on the attributes, never on this type or any third-party redaction
/// library. Per-type reflection is computed once and cached. Types with nothing
/// to redact are passed through to Serilog's default destructuring (this policy
/// returns <c>false</c>), so nested sensitive objects are still caught when the
/// factory re-enters the policy for them.
/// </remarks>
public sealed class SensitiveDataDestructuringPolicy : IDestructuringPolicy
{
    private readonly RedactionOptions _options;
    private readonly ConcurrentDictionary<Type, MemberPlan[]?> _cache = new();

    /// <summary>Creates the policy from the supplied redaction options.</summary>
    /// <param name="options">The redaction configuration.</param>
    public SensitiveDataDestructuringPolicy(RedactionOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public bool TryDestructure(
        object value,
        ILogEventPropertyValueFactory propertyValueFactory,
        [NotNullWhen(true)] out LogEventPropertyValue? result)
    {
        result = null;

        if (!_options.Enabled || value is null)
        {
            return false;
        }

        var type = value.GetType();
        var plans = _cache.GetOrAdd(type, BuildPlans);

        // null plan == nothing to redact on this type; let Serilog's default
        // destructuring handle it (and re-enter this policy for nested members).
        if (plans is null)
        {
            return false;
        }

        var properties = new List<LogEventProperty>(plans.Length);
        foreach (var plan in plans)
        {
            if (plan.Drop)
            {
                continue;
            }

            object? raw;
            try
            {
                raw = plan.Getter(value);
            }
            catch
            {
                // A throwing getter must never break logging; skip the member.
                continue;
            }

            var propertyValue = plan.Mask
                ? new ScalarValue(MaskValue(raw, plan))
                : propertyValueFactory.CreatePropertyValue(raw, destructureObjects: true);

            properties.Add(new LogEventProperty(plan.Name, propertyValue));
        }

        result = new StructureValue(properties, type.Name);
        return true;
    }

    private MemberPlan[]? BuildPlans(Type type)
    {
        // Skip primitives, strings, and other scalars — they are never
        // destructured into structures.
        if (type.IsPrimitive || type == typeof(string) || type.IsEnum)
        {
            return null;
        }

        var plans = new List<MemberPlan>();
        var anyRedaction = false;

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length != 0 || property.GetMethod is null)
            {
                continue;
            }

            var drop = property.IsDefined(typeof(NotLoggedAttribute), inherit: true);
            var sensitive = property.GetCustomAttribute<SensitiveDataAttribute>(inherit: true);
            var nameMatch = _options.MaskByPropertyName
                && _options.MaskedPropertyNames.Contains(property.Name);

            var mask = sensitive is not null || nameMatch;
            if (drop || mask)
            {
                anyRedaction = true;
            }

            var prop = property;
            plans.Add(new MemberPlan(
                property.Name,
                obj => prop.GetValue(obj),
                drop,
                mask,
                sensitive?.ShowFirst ?? 0,
                sensitive?.ShowLast ?? 0));
        }

        // Nothing on this type needs redacting — signal "use default destructuring".
        return anyRedaction ? plans.ToArray() : null;
    }

    private string MaskValue(object? raw, in MemberPlan plan)
    {
        if (plan.ShowFirst <= 0 && plan.ShowLast <= 0)
        {
            return _options.Mask;
        }

        var text = raw?.ToString();
        if (string.IsNullOrEmpty(text))
        {
            return _options.Mask;
        }

        var showFirst = Math.Max(0, plan.ShowFirst);
        var showLast = Math.Max(0, plan.ShowLast);

        // If the visible parts would reveal the whole value (or overlap), fall
        // back to a full mask rather than expose it.
        if (showFirst + showLast >= text.Length)
        {
            return _options.Mask;
        }

        var first = text.Substring(0, showFirst);
        var last = showLast > 0 ? text.Substring(text.Length - showLast) : string.Empty;
        return string.Concat(first, "***", last);
    }

    private readonly struct MemberPlan
    {
        public MemberPlan(string name, Func<object, object?> getter, bool drop, bool mask, int showFirst, int showLast)
        {
            Name = name;
            Getter = getter;
            Drop = drop;
            Mask = mask;
            ShowFirst = showFirst;
            ShowLast = showLast;
        }

        public string Name { get; }
        public Func<object, object?> Getter { get; }
        public bool Drop { get; }
        public bool Mask { get; }
        public int ShowFirst { get; }
        public int ShowLast { get; }
    }
}
