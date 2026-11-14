using System.Net.Http.Headers;
using ServiceObservability;
using ServiceObservability.HttpClient;
using Microsoft.Extensions.Options;

namespace ServiceObservability.HttpClient.Tests;

public class CorrelationIdDelegatingHandlerTests
{
    [Fact]
    public async Task Sets_header_when_accessor_has_value()
    {
        var (sender, captured) = BuildSender(currentCid: "abc-123");
        var req = new HttpRequestMessage(HttpMethod.Get, "https://example.org/");

        await sender.SendAsync(req, default);

        captured.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be("abc-123");
    }

    [Fact]
    public async Task Does_not_overwrite_existing_header()
    {
        var (sender, captured) = BuildSender(currentCid: "abc-123");
        var req = new HttpRequestMessage(HttpMethod.Get, "https://example.org/");
        req.Headers.Add("X-Correlation-ID", "explicit");

        await sender.SendAsync(req, default);

        captured.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be("explicit");
    }

    [Fact]
    public async Task No_op_when_accessor_returns_null()
    {
        var (sender, captured) = BuildSender(currentCid: null);
        var req = new HttpRequestMessage(HttpMethod.Get, "https://example.org/");

        await sender.SendAsync(req, default);

        captured.Contains("X-Correlation-ID").Should().BeFalse();
    }

    [Fact]
    public async Task Honors_custom_header_name()
    {
        var (sender, captured) = BuildSender(
            currentCid: "abc",
            options: new CorrelationIdOptions { HeaderName = "X-My-Trace" });
        var req = new HttpRequestMessage(HttpMethod.Get, "https://example.org/");

        await sender.SendAsync(req, default);

        captured.GetValues("X-My-Trace").Should().ContainSingle().Which.Should().Be("abc");
    }

    private static (HttpMessageInvoker sender, CapturingHeaders headers) BuildSender(
        string? currentCid,
        CorrelationIdOptions? options = null)
    {
        var captured = new CapturingHeaders();
        var inner = new CapturingInnerHandler(captured);
        var handler = new CorrelationIdDelegatingHandler(
            new StaticAccessor(currentCid),
            new OptionsWrapper<CorrelationIdOptions>(options ?? new CorrelationIdOptions()))
        {
            InnerHandler = inner
        };
        return (new HttpMessageInvoker(handler), captured);
    }

    private sealed class StaticAccessor : ICorrelationIdAccessor
    {
        public StaticAccessor(string? current) => Current = current;
        public string? Current { get; }
    }

    private sealed class CapturingInnerHandler : HttpMessageHandler
    {
        private readonly CapturingHeaders _captured;
        public CapturingInnerHandler(CapturingHeaders captured) => _captured = captured;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            foreach (var h in request.Headers)
            {
                _captured.TryAddWithoutValidation(h.Key, h.Value);
            }
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }

    private sealed class CapturingHeaders : HttpHeaders { }
}
