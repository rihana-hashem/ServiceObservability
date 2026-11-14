using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Serilog;

/// <summary>
/// Serilog enricher that scrubs sensitive patterns out of string values on a
/// log event — the safety net for values that reached a message template as a
/// plain argument rather than through an annotated, destructured object.
/// </summary>
/// <remarks>
/// <para>
/// Built-in patterns cover email addresses, payment card numbers
/// (Luhn-validated to suppress false positives on arbitrary digit runs), and
/// IBANs. Apps may add domain patterns via
/// <see cref="RedactionOptions.AdditionalScrubPatterns"/>. Each match is
/// replaced with <see cref="RedactionOptions.Mask"/>.
/// </para>
/// <para>
/// The enricher rewrites scalar string property values (recursing through
/// sequences, structures, and dictionaries). It does NOT rewrite literal text
/// baked into a message template, nor the rendered body of a logged
/// <see cref="Exception"/> — pass sensitive values as structured properties,
/// and keep them out of exception messages.
/// </para>
/// </remarks>
public sealed class SensitiveTextMaskingEnricher : ILogEventEnricher
{
    private static readonly Regex EmailPattern = new(
        @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", RegexOptions.Compiled);

    private static readonly Regex IbanPattern = new(
        @"\b[A-Z]{2}\d{2}[A-Z0-9]{11,30}\b", RegexOptions.Compiled);

    // Candidate card number: 13–19 digits, optionally separated by spaces or
    // dashes. Confirmed by a Luhn check in the evaluator before masking.
    private static readonly Regex CardCandidatePattern = new(
        @"\b(?:\d[ -]?){13,19}\b", RegexOptions.Compiled);

    private readonly RedactionOptions _options;
    private readonly Regex[] _additionalPatterns;

    /// <summary>Creates the enricher from the supplied redaction options.</summary>
    /// <param name="options">The redaction configuration.</param>
    public SensitiveTextMaskingEnricher(RedactionOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _additionalPatterns = _options.AdditionalScrubPatterns
            .Select(p => new Regex(p, RegexOptions.Compiled))
            .ToArray();
    }

    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (!_options.Enabled || !_options.ScrubFreeText || logEvent is null)
        {
            return;
        }

        foreach (var property in logEvent.Properties.ToArray())
        {
            if (TryScrub(property.Value, out var scrubbed))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(property.Key, scrubbed));
            }
        }
    }

    private bool TryScrub(LogEventPropertyValue value, out LogEventPropertyValue result)
    {
        switch (value)
        {
            case ScalarValue { Value: string text }:
                var scrubbed = ScrubString(text);
                if (!string.Equals(scrubbed, text, StringComparison.Ordinal))
                {
                    result = new ScalarValue(scrubbed);
                    return true;
                }
                break;

            case SequenceValue sequence:
                var elements = sequence.Elements;
                List<LogEventPropertyValue>? newElements = null;
                for (var i = 0; i < elements.Count; i++)
                {
                    if (TryScrub(elements[i], out var scrubbedElement))
                    {
                        newElements ??= new List<LogEventPropertyValue>(elements);
                        newElements[i] = scrubbedElement;
                    }
                }
                if (newElements is not null)
                {
                    result = new SequenceValue(newElements);
                    return true;
                }
                break;

            case StructureValue structure:
                List<LogEventProperty>? newProps = null;
                var props = structure.Properties;
                for (var i = 0; i < props.Count; i++)
                {
                    if (TryScrub(props[i].Value, out var scrubbedProp))
                    {
                        newProps ??= new List<LogEventProperty>(props);
                        newProps[i] = new LogEventProperty(props[i].Name, scrubbedProp);
                    }
                }
                if (newProps is not null)
                {
                    result = new StructureValue(newProps, structure.TypeTag);
                    return true;
                }
                break;

            case DictionaryValue dictionary:
                List<KeyValuePair<ScalarValue, LogEventPropertyValue>>? newPairs = null;
                var pairs = dictionary.Elements;
                var index = 0;
                foreach (var pair in pairs)
                {
                    if (TryScrub(pair.Value, out var scrubbedValue))
                    {
                        newPairs ??= new List<KeyValuePair<ScalarValue, LogEventPropertyValue>>(pairs);
                        newPairs[index] = new KeyValuePair<ScalarValue, LogEventPropertyValue>(pair.Key, scrubbedValue);
                    }
                    index++;
                }
                if (newPairs is not null)
                {
                    result = new DictionaryValue(newPairs);
                    return true;
                }
                break;
        }

        result = value;
        return false;
    }

    private string ScrubString(string input)
    {
        var output = EmailPattern.Replace(input, _options.Mask);
        output = IbanPattern.Replace(output, _options.Mask);
        output = CardCandidatePattern.Replace(output, MaskCardIfValid);

        foreach (var pattern in _additionalPatterns)
        {
            output = pattern.Replace(output, _options.Mask);
        }

        return output;
    }

    private string MaskCardIfValid(Match match)
    {
        var digits = new string(match.Value.Where(char.IsDigit).ToArray());
        return digits.Length is >= 13 and <= 19 && IsLuhnValid(digits)
            ? _options.Mask
            : match.Value;
    }

    private static bool IsLuhnValid(string digits)
    {
        var sum = 0;
        var alternate = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i] - '0';
            if (alternate)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            sum += d;
            alternate = !alternate;
        }

        return sum % 10 == 0;
    }
}
