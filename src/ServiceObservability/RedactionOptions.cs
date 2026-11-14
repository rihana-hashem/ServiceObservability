namespace ServiceObservability;

/// <summary>
/// Configuration for sensitive-data redaction across the logging pipeline.
/// Drives both the attribute/property-name masking (applied when objects are
/// destructured) and the free-text scrubbing safety net (applied to string
/// values such as message arguments).
/// </summary>
/// <remarks>
/// Defaults are deliberately secure-by-default: redaction is on, a set of
/// universally sensitive property names is pre-seeded, and free-text scrubbing
/// is enabled. Apps add their domain-specific names (e.g. <c>pnr</c>,
/// <c>passport</c>) and patterns; explicit configuration always wins.
/// </remarks>
public sealed class RedactionOptions
{
    /// <summary>
    /// Property names (case-insensitive) whose values are always masked when an
    /// object is destructured, regardless of attributes. Seeded with names that
    /// are sensitive in any domain; add your own (e.g. <c>pnr</c>,
    /// <c>passport</c>, <c>frequentflyernumber</c>).
    /// </summary>
    public static readonly IReadOnlyCollection<string> DefaultMaskedPropertyNames = new[]
    {
        "password", "pwd", "passwd",
        "authorization", "auth",
        "token", "accesstoken", "refreshtoken", "idtoken", "bearer",
        "secret", "clientsecret", "apikey", "api_key",
        "cookie", "setcookie",
        "ssn", "nationalid",
        "creditcard", "cardnumber", "cardno", "pan", "cvv", "cvc", "pin",
        "iban",
    };

    /// <summary>Master switch. When <c>false</c>, no masking or scrubbing is applied. Defaults to <c>true</c>.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The replacement token written in place of a redacted value. Defaults to <c>"***REDACTED***"</c>.</summary>
    public string Mask { get; set; } = "***REDACTED***";

    /// <summary>
    /// When <c>true</c> (default), destructured properties whose name appears in
    /// <see cref="MaskedPropertyNames"/> are masked even without an attribute.
    /// </summary>
    public bool MaskByPropertyName { get; set; } = true;

    /// <summary>
    /// The case-insensitive set of property names masked on destructuring,
    /// pre-seeded from <see cref="DefaultMaskedPropertyNames"/>. Mutate it to add
    /// or remove names.
    /// </summary>
    public ISet<string> MaskedPropertyNames { get; } =
        new HashSet<string>(DefaultMaskedPropertyNames, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// When <c>true</c> (default), a regex safety net scrubs sensitive patterns
    /// (emails, Luhn-valid card numbers, IBANs, plus
    /// <see cref="AdditionalScrubPatterns"/>) out of string values such as
    /// message-template arguments — catching values that were never modelled as
    /// an annotated property.
    /// </summary>
    public bool ScrubFreeText { get; set; } = true;

    /// <summary>
    /// Extra regular-expression patterns applied by the free-text scrubber on
    /// top of the built-in email/card/IBAN patterns. Use for domain formats
    /// (e.g. a PNR or passport pattern). Each match is replaced with
    /// <see cref="Mask"/>.
    /// </summary>
    public IList<string> AdditionalScrubPatterns { get; } = new List<string>();
}
