using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Kernel.Contracts.Tenancy;
using Platform.Kernel.Persistence;
using Platform.Kernel.Tenancy;
using Platform.Kernel.Tests.Support;

namespace Platform.Kernel.Tests.Tenancy;

/// <summary>
/// The paths of <see cref="TenantSessionInterceptor"/> the contract tests do not reach: synchronous EF
/// Core calls, and failing to set the tenant. Both would fail open, with the previous user's tenant.
/// Every test uses one physical connection that is never reset, so anything left behind is visible.
/// </summary>
[Collection(TenancyDatabaseCollection.Name)]
public sealed class TenantSessionInterceptorTests(TenancyDatabase database)
{
    [Fact]
    public async Task SynchronousCalls_DoNotSeeThePreviousUsersTenant()
    {
        await using var services = database.CreateServices(maxPoolSize: 1, noResetOnClose: true);

        var seenByB = ReadAs(services, database.TenantB);
        var seenByA = ReadAs(services, database.TenantA);
        var seenWithoutTenant = ReadAs(services, tenant: null);

        Assert.NotEmpty(seenByB);
        Assert.All(seenByB, tenant => Assert.Equal(database.TenantB.Value, tenant));
        Assert.NotEmpty(seenByA);
        Assert.All(seenByA, tenant => Assert.Equal(database.TenantA.Value, tenant));
        Assert.Empty(seenWithoutTenant);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenSettingTheTenantFails_TheConnectionIsClosed_AndTheNextUseSetsItAgain(bool synchronous)
    {
        await using var services = database.CreateServices(maxPoolSize: 1, noResetOnClose: true);
        Assert.NotEmpty(ReadAs(services, database.TenantB)); // leaves tenant B on the only connection

        var tenant = new FailingTenantContext(database.TenantA) { Fails = true };
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(services.GetRequiredService<NpgsqlDataSource>())
            .AddInterceptors(new TenantSessionInterceptor(tenant))
            .Options;
        await using var db = new PlatformDbContext(options, tenant, []);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync(db, synchronous));
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);

        // Had the connection stayed open, this would reuse it without setting the tenant: B's rows.
        tenant.Fails = false;
        var seen = await ReadAsync(db, synchronous);

        Assert.NotEmpty(seen);
        Assert.All(seen, id => Assert.Equal(database.TenantA.Value, id));
    }

    private static List<Guid> ReadAs(IServiceProvider services, TenantId? tenant)
    {
        using var scope = services.CreateScope();
        if (tenant is { } id)
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().Set(id);
        }

        return [.. Rows(scope.ServiceProvider.GetRequiredService<PlatformDbContext>())];
    }

    private static async Task<List<Guid>> ReadAsync(PlatformDbContext db, bool synchronous) =>
        synchronous ? [.. Rows(db)] : await Rows(db).ToListAsync(TestContext.Current.CancellationToken);

    // Raw SQL, so only row-level security filters, not EF Core. Enumerating it directly is EF Core's
    // synchronous path.
    private static IQueryable<Guid> Rows(PlatformDbContext db) =>
        db.Database.SqlQueryRaw<Guid>("SELECT tenant_id AS \"Value\" FROM outbox_messages");

    private sealed class FailingTenantContext(TenantId tenant) : ITenantContext
    {
        public bool Fails { get; set; }

        public bool IsResolved => true;

        public TenantId TenantId => Fails ? throw new InvalidOperationException("Simulated failure.") : tenant;
    }
}
