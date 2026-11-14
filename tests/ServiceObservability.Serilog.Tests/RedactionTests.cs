using System.Collections.Generic;
using System.Linq;
using ServiceObservability;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ServiceObservability.Serilog.Tests;

public class RedactionTests
{
    private const string Mask = "***REDACTED***";

    // ----- destructuring policy (attributes + property names) -----

    [Fact]
    public void Drops_NotLogged_property_entirely()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("{@Payload}", new PaymentRequest());

        var payload = Structure(sink);
        payload.Properties.Select(p => p.Name).Should().NotContain(nameof(PaymentRequest.Cvv));
    }

    [Fact]
    public void Masks_SensitiveData_property()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("{@Payload}", new PaymentRequest());

        Value(sink, nameof(PaymentRequest.SecurityAnswer)).Should().Be(Mask);
    }

    [Fact]
    public void Masks_SensitiveData_partially_with_ShowLast()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("{@Payload}", new PaymentRequest { CardNumber = "4111111111111111" });

        // ShowLast = 4 -> last four visible, the rest masked.
        Value(sink, nameof(PaymentRequest.CardNumber)).Should().Be("***1111");
    }

    [Fact]
    public void Masks_by_property_name_without_attribute()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("{@Payload}", new PaymentRequest { Password = "hunter2" });

        Value(sink, nameof(PaymentRequest.Password)).Should().Be(Mask);
    }

    [Fact]
    public void Leaves_non_sensitive_properties_intact()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("{@Payload}", new PaymentRequest { PassengerName = "Sara" });

        Value(sink, nameof(PaymentRequest.PassengerName)).Should().Be("Sara");
    }

    [Fact]
    public void Masks_nested_sensitive_objects()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("{@Order}", new Order { Payment = new PaymentRequest { Password = "x" } });

        var order = Structure(sink);
        var nested = (StructureValue)order.Properties.Single(p => p.Name == nameof(Order.Payment)).Value;
        ((ScalarValue)nested.Properties.Single(p => p.Name == nameof(PaymentRequest.Password)).Value)
            .Value.Should().Be(Mask);
    }

    [Fact]
    public void Honours_custom_masked_property_names()
    {
        var options = new RedactionOptions();
        options.MaskedPropertyNames.Add(nameof(PaymentRequest.PassengerName));

        var (log, sink) = BuildLogger(options);
        log.Information("{@Payload}", new PaymentRequest { PassengerName = "Sara" });

        Value(sink, nameof(PaymentRequest.PassengerName)).Should().Be(Mask);
    }

    [Fact]
    public void Disabled_options_leave_everything_intact()
    {
        var (log, sink) = BuildLogger(new RedactionOptions { Enabled = false });
        log.Information("{@Payload}", new PaymentRequest { Password = "hunter2", PassengerName = "Sara" });

        Value(sink, nameof(PaymentRequest.Password)).Should().Be("hunter2");
        // NotLogged is also ignored when disabled.
        Structure(sink).Properties.Select(p => p.Name).Should().Contain(nameof(PaymentRequest.Cvv));
    }

    // ----- free-text scrubbing enricher -----

    [Fact]
    public void Scrubs_email_from_message_argument()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("login for {User}", "sample@example.com");

        Scalar(sink, "User").Should().Be(Mask);
    }

    [Fact]
    public void Scrubs_valid_card_number_from_text()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("charged {Card}", "4111 1111 1111 1111");

        Scalar(sink, "Card").Should().Be(Mask);
    }

    [Fact]
    public void Leaves_non_card_digit_run_untouched()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        // 16 digits that fail the Luhn check — e.g. an order id, not a card.
        log.Information("order {Id}", "1234567812345678");

        Scalar(sink, "Id").Should().Be("1234567812345678");
    }

    [Fact]
    public void Scrubs_iban_from_text()
    {
        var (log, sink) = BuildLogger(new RedactionOptions());
        log.Information("refund to {Account}", "SA0380000000608010167519");

        Scalar(sink, "Account").Should().Be(Mask);
    }

    [Fact]
    public void Applies_additional_scrub_patterns()
    {
        var options = new RedactionOptions();
        options.AdditionalScrubPatterns.Add(@"\bPNR-[A-Z0-9]{6}\b");

        var (log, sink) = BuildLogger(options);
        log.Information("booking {Ref}", "PNR-AB12CD");

        Scalar(sink, "Ref").Should().Be(Mask);
    }

    [Fact]
    public void ScrubFreeText_off_leaves_text_intact()
    {
        var (log, sink) = BuildLogger(new RedactionOptions { ScrubFreeText = false });
        log.Information("login for {User}", "sample@example.com");

        Scalar(sink, "User").Should().Be("sample@example.com");
    }

    // ----- helpers -----

    private static (ILogger log, CapturingSink sink) BuildLogger(RedactionOptions options)
    {
        var sink = new CapturingSink();
        var log = new LoggerConfiguration()
            .Destructure.With(new SensitiveDataDestructuringPolicy(options))
            .Enrich.With(new SensitiveTextMaskingEnricher(options))
            .WriteTo.Sink(sink)
            .CreateLogger();
        return (log, sink);
    }

    private static StructureValue Structure(CapturingSink sink)
        => (StructureValue)sink.Events.Single().Properties.Values.OfType<StructureValue>().Single();

    private static object? Value(CapturingSink sink, string propertyName)
        => ((ScalarValue)Structure(sink).Properties.Single(p => p.Name == propertyName).Value).Value;

    private static object? Scalar(CapturingSink sink, string propertyName)
        => ((ScalarValue)sink.Events.Single().Properties[propertyName]).Value;

    private sealed class CapturingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private sealed class PaymentRequest
    {
        public string PassengerName { get; set; } = "passenger";

        [SensitiveData(ShowLast = 4)]
        public string CardNumber { get; set; } = "4111111111111111";

        [NotLogged]
        public string Cvv { get; set; } = "123";

        [SensitiveData]
        public string SecurityAnswer { get; set; } = "my first pet";

        public string Password { get; set; } = "pw";
    }

    private sealed class Order
    {
        public PaymentRequest Payment { get; set; } = new();
    }
}
