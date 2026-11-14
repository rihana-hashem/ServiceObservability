using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ServiceObservability.Tests;

/// <summary>
/// Locks the contract that <see cref="ObservabilityExceptionHandler"/> only leaks full
/// exception detail (which may contain PII) to callers when explicitly allowed:
/// in Development, or when <see cref="ObservabilityOptions.IncludeExceptionDetailsInResponse"/>
/// is set. The default (non-Development, option off) must not.
/// </summary>
public class ExceptionDetailGatingTests
{
    private static IHost BuildHost(string environment, bool includeDetails)
    {
        return new HostBuilder()
            .UseEnvironment(environment)
            .ConfigureWebHost(web =>
            {
                web.UseTestServer()
                   .ConfigureServices(services =>
                       services.AddServiceObservability(o => o.IncludeExceptionDetailsInResponse = includeDetails))
                   .Configure(app =>
                   {
                       app.UseServiceObservability();
                       app.Run(_ => throw new InvalidOperationException("super-secret-detail"));
                   });
            })
            .Start();
    }

    private static async Task<string> GetErrorBody(IHost host)
    {
        var response = await host.GetTestClient().GetAsync("/");
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.InternalServerError);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task Production_hides_exception_detail_by_default()
    {
        using var host = BuildHost(Environments.Production, includeDetails: false);

        (await GetErrorBody(host)).Should().NotContain("super-secret-detail");
    }

    [Fact]
    public async Task Production_includes_detail_when_explicitly_enabled()
    {
        using var host = BuildHost(Environments.Production, includeDetails: true);

        (await GetErrorBody(host)).Should().Contain("super-secret-detail");
    }

    [Fact]
    public async Task Development_includes_detail_by_default()
    {
        using var host = BuildHost(Environments.Development, includeDetails: false);

        (await GetErrorBody(host)).Should().Contain("super-secret-detail");
    }
}
