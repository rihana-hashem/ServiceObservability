namespace ServiceObservability.Tests;

public class RedactionOptionsTests
{
    [Fact]
    public void Is_secure_by_default()
    {
        var options = new RedactionOptions();

        options.Enabled.Should().BeTrue();
        options.MaskByPropertyName.Should().BeTrue();
        options.ScrubFreeText.Should().BeTrue();
        options.Mask.Should().Be("***REDACTED***");
    }

    [Fact]
    public void Seeds_masked_property_names_case_insensitively()
    {
        var options = new RedactionOptions();

        options.MaskedPropertyNames.Should().Contain("password");
        // Seeded set is case-insensitive, so casing variations all match.
        options.MaskedPropertyNames.Contains("PASSWORD").Should().BeTrue();
        options.MaskedPropertyNames.Contains("CardNumber").Should().BeTrue();
    }

    [Fact]
    public void Exposes_correlation_and_redaction_off_the_root_options()
    {
        var options = new ObservabilityOptions();

        options.Redaction.Should().NotBeNull();
        options.IncludeExceptionDetailsInResponse.Should().BeFalse();
    }
}
