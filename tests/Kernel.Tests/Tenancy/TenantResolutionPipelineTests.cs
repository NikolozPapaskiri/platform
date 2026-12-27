using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Platform.Kernel.Tenancy.Catalog;
using Platform.Kernel.Tests.Support;

namespace Platform.Kernel.Tests.Tenancy;

/// <summary>
/// Tenant resolution as the application really wires it. The contract tests build their own pipeline,
/// so they would still pass if Program.cs forgot the middleware or sent the health probes through it.
/// </summary>
[Collection(TenancyDatabaseCollection.Name)]
public sealed class TenantResolutionPipelineTests(TenancyDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SuspendedTenantsHost_IsRefused_ButHealthProbesOnItAreNot()
    {
        // 403 can only come from tenant resolution. (404 would prove nothing: no route is mapped yet.)
        using var factory = CreateHost();

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(factory, TenancyDatabase.SuspendedHost, "/"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(factory, TenancyDatabase.SuspendedHost, "/health/live"));
        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(factory, TenancyDatabase.SuspendedHost, "/health/other"));
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthProbes_NeedNoTenant(string path)
    {
        using var factory = CreateHost();

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(factory, TenancyDatabase.UnknownHost, path));
    }

    [Fact]
    public async Task HostWithPortAndTrailingDot_IsTheSameHost()
    {
        using var factory = CreateHost();

        Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(factory, TenancyDatabase.SuspendedHost + ".:8080", "/"));
    }

    [Theory]
    [InlineData("tickets.example", "tickets.example")]
    [InlineData("Tickets.EXAMPLE", "tickets.example")]
    [InlineData("tickets.example.", "tickets.example")]
    [InlineData("", "")]
    public void StoredAndRequestedHosts_ShareOneForm(string host, string expected)
    {
        Assert.Equal(expected, TenantDomain.NormalizeHost(host));
        if (host.Length > 0)
        {
            Assert.Equal(expected, new TenantDomain(host, database.TenantA).Host);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("tickets.example:8080")]
    [InlineData("https://tickets.example")]
    public void HostsNoRequestCouldMatch_CannotBeStored(string host)
    {
        Assert.Throws<ArgumentException>(() => new TenantDomain(host, database.TenantA));
    }

    private WebApplicationFactory<Program> CreateHost() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:Platform", database.AppConnectionString));

    private static async Task<HttpStatusCode> StatusAsync(WebApplicationFactory<Program> factory, string host, string path)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }
}
