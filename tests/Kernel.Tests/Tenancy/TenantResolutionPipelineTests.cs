using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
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
        // 403 can only come from tenant resolution. (404 could also mean no such page.)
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
    [InlineData("tickets.example\n")]
    [InlineData("-tickets.example")]
    [InlineData("xn--tickets-9xa.example")]
    [InlineData("tickets.xn--node.example")]
    [InlineData("ბილეთები.example")]
    public void HostsNoRequestCouldMatch_CannotBeStored(string host)
    {
        Assert.Throws<ArgumentException>(() => new TenantDomain(host, database.TenantA));
    }

    [Theory]
    [InlineData("tickets.example", true)]
    [InlineData("localhost", true)]
    [InlineData("my-xn--tickets.example", true)]
    [InlineData("xn--tickets-9xa.example", false)]
    [InlineData("tickets.xn--node.example", false)]
    [InlineData("Tickets.example", false)]
    [InlineData("tickets.example.", false)]
    [InlineData("tickets.example:8080", false)]
    [InlineData("https://tickets.example", false)]
    [InlineData("tickets example", false)]
    [InlineData("tickets.example\n", false)]
    [InlineData("-tickets.example", false)]
    [InlineData("ბილეთები.example", false)]
    [InlineData("", false)]
    public async Task Database_AcceptsOnlyHostsInTheStoredForm(string host, bool accepted)
    {
        // Operators add hosts with SQL, past TenantDomain. Both must agree on what a host is, or one of
        // them stores an address that answers 404 forever.
        await using var owner = database.CreateOwnerDataSource();
        await using var connection = await owner.OpenConnectionAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var insert = new NpgsqlCommand("INSERT INTO tenant_domains (host, tenant_id) VALUES ($1, $2)", connection, transaction);
        insert.Parameters.Add(new NpgsqlParameter { Value = host });
        insert.Parameters.Add(new NpgsqlParameter { Value = database.TenantA.Value });

        var error = await Record.ExceptionAsync(() => insert.ExecuteNonQueryAsync(Ct));

        if (accepted)
        {
            Assert.Null(error);
            Assert.Equal(host, new TenantDomain(host, database.TenantA).Host);
        }
        else
        {
            Assert.Equal("ck_tenant_domains_host_normalized", Assert.IsType<PostgresException>(error).ConstraintName);
        }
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
