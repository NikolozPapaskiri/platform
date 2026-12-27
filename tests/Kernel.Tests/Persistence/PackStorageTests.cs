using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Platform.Kernel.Contracts.Events;
using Platform.Kernel.Contracts.Persistence;
using Platform.Kernel.Contracts.Tenancy;
using Platform.Kernel.Outbox;
using Platform.Kernel.Persistence;
using Platform.Kernel.Tenancy;
using Platform.Kernel.Tests.Outbox.Support;
using Platform.Kernel.Tests.Support;

namespace Platform.Kernel.Tests.Persistence;

/// <summary>
/// What a pack gets by declaring its mappings (ADR 0005), using only what a pack can see: EF Core's
/// <see cref="DbContext"/> from its scope. <see cref="Widget"/> stands in for a pack's entity.
/// </summary>
[Collection(TenancyDatabaseCollection.Name)]
public sealed class PackStorageTests(TenancyDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PackEntities_AreIsolatedByTenant()
    {
        var (tenant, other) = (await database.CreateTenantAsync(), await database.CreateTenantAsync());
        await using var services = CreateServices();
        var id = Guid.CreateVersion7();
        await AddWidgetAsync(services, tenant, id);

        Assert.Equal([id], await WidgetIdsAsync(services, tenant));
        Assert.Empty(await WidgetIdsAsync(services, other));
    }

    [Fact]
    public async Task PackEntity_CannotBeMovedToAnotherTenant()
    {
        // The widget table has no row-level security, so this and the next test prove the EF Core layer
        // on its own.
        var (tenant, other) = (await database.CreateTenantAsync(), await database.CreateTenantAsync());
        await using var services = CreateServices();
        var id = Guid.CreateVersion7();
        await AddWidgetAsync(services, tenant, id);

        await RunAsync(services, tenant, async db =>
        {
            var widget = await db.Set<Widget>().SingleAsync(w => w.Id == id, Ct);
            db.Entry(widget).Property(w => w.TenantId).CurrentValue = other;
            return await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        });

        Assert.Equal([id], await WidgetIdsAsync(services, tenant));
    }

    [Theory]
    [InlineData(EntityState.Modified)]
    [InlineData(EntityState.Deleted)]
    public async Task ForgedPackEntity_WithAnotherTenantsId_ChangesNothing(EntityState forgedState)
    {
        // A detached entity that claims the current tenant but carries another tenant's row id. Only
        // TenantId as a concurrency token stops EF Core from writing by id alone.
        var (tenant, victim) = (await database.CreateTenantAsync(), await database.CreateTenantAsync());
        await using var services = CreateServices();
        var id = Guid.CreateVersion7();
        await AddWidgetAsync(services, victim, id);

        await RunAsync(services, tenant, async db =>
        {
            var forged = new Widget(id, "forged");
            forged.ClearDomainEvents();
            db.Entry(forged).Property(w => w.TenantId).CurrentValue = tenant;
            db.Entry(forged).State = forgedState;
            return await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));
        });

        Assert.Equal(["original"], await RunAsync(services, victim, db => db.Set<Widget>().Select(w => w.Name).ToListAsync(Ct)));
    }

    [Fact]
    public async Task NewParentWithNewChildren_AreSavedTogether()
    {
        // The tenant is part of the key that links them, and SaveChanges stamps it on each entity in
        // turn, so for a moment the keys disagree. The link has to survive that.
        var tenant = await database.CreateTenantAsync();
        await using var services = CreateServices();
        var crate = new Crate();
        crate.Add("first");
        crate.Add("second");

        await RunAsync(services, tenant, async db =>
        {
            db.Set<Crate>().Add(crate);
            return await db.SaveChangesAsync(Ct);
        });

        Assert.Equal(2, crate.Items.Count);
        Assert.All(crate.Items, item => Assert.Equal((tenant, crate.Id), (item.TenantId, item.CrateId)));
        var stored = await RunAsync(services, tenant, db =>
            db.Set<Crate>().Where(c => c.Id == crate.Id).SelectMany(c => c.Items).Select(item => item.Name).Order().ToListAsync(Ct));
        Assert.Equal(["first", "second"], stored);
    }

    [Fact]
    public async Task ChildAddedToAStoredParent_IsSaved()
    {
        var tenant = await database.CreateTenantAsync();
        await using var services = CreateServices();
        var id = await RunAsync(services, tenant, async db =>
        {
            var crate = new Crate();
            db.Set<Crate>().Add(crate);
            await db.SaveChangesAsync(Ct);
            return crate.Id;
        });

        await RunAsync(services, tenant, async db =>
        {
            var crate = await db.Set<Crate>().Include(c => c.Items).SingleAsync(c => c.Id == id, Ct);
            crate.Add("late");
            return await db.SaveChangesAsync(Ct);
        });

        Assert.Equal(1, await RunAsync(services, tenant, db => db.Set<CrateItem>().CountAsync(item => item.CrateId == id, Ct)));
    }

    [Fact]
    public async Task HandlerThatWritesPackData_CommitsItTogetherWithItsReceipt()
    {
        var tenant = await database.CreateTenantAsync();
        await using var services = CreateServices(handlerFails: false);
        await AddWidgetAsync(services, tenant, Guid.CreateVersion7());

        await services.GetRequiredService<OutboxProcessor>().ProcessTenantAsync(tenant, Ct);

        Assert.Equal(2, (await WidgetIdsAsync(services, tenant)).Count); // the original and the handler's
        Assert.Equal(2, await ReceiptsAsync(services, tenant)); // one per event: the original's and the copy's
    }

    [Fact]
    public async Task HandlerThatFailsAfterSavingPackData_LeavesNeitherDataNorReceipt()
    {
        // This is what one shared context buys. With a context per pack, the handler's save would have
        // committed on its own, and the retry would have applied it twice.
        var tenant = await database.CreateTenantAsync();
        await using var services = CreateServices(handlerFails: true);
        await AddWidgetAsync(services, tenant, Guid.CreateVersion7());

        await services.GetRequiredService<OutboxProcessor>().ProcessTenantAsync(tenant, Ct);

        Assert.Single(await WidgetIdsAsync(services, tenant));
        Assert.Equal(0, await ReceiptsAsync(services, tenant));
    }

    [Fact]
    public async Task ContextsWithDifferentPacks_DoNotShareAModel()
    {
        // EF Core caches one model per context type; the enabled packs must be part of that key.
        await using var with = CreateServices();
        await using var without = database.CreateServices();
        await using var withScope = with.CreateAsyncScope();
        await using var withoutScope = without.CreateAsyncScope();

        Assert.NotNull(withScope.ServiceProvider.GetRequiredService<DbContext>().Model.FindEntityType(typeof(Widget)));
        Assert.Null(withoutScope.ServiceProvider.GetRequiredService<DbContext>().Model.FindEntityType(typeof(Widget)));
    }

    [Fact]
    public async Task ReceiptForAnotherTenantsMessage_IsRejectedByTheForeignKey()
    {
        // The row carries the current tenant, so row-level security accepts it. Only the tenant inside
        // the foreign key stops it from pointing at another tenant's message.
        await using var services = database.CreateServices();
        var foreignMessage = database.TenantBRows[0];

        var error = await services.GetRequiredService<TenantScopeRunner>().RunAsTenantAsync(database.TenantA, scope =>
        {
            var db = scope.GetRequiredService<PlatformDbContext>();
            return Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync(
                $"INSERT INTO outbox_handler_receipts (message_id, handler, tenant_id, processed_at) VALUES ({foreignMessage}, 'Probe', {database.TenantA.Value}, now())",
                Ct));
        });

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
    }

    private ServiceProvider CreateServices(bool? handlerFails = null) =>
        database.CreateServices(configure: services =>
        {
            services.AddEntityMappings(typeof(WidgetConfiguration).Assembly);
            services.AddDomainEvent<WidgetRenamed>(WidgetRenamed.EventName);
            if (handlerFails is { } fails)
            {
                services.AddSingleton(new CopyWidgetOptions(fails));
                services.AddDomainEventHandler<WidgetRenamed, CopyWidgetHandler>();
            }
        });

    private static Task AddWidgetAsync(IServiceProvider services, TenantId tenant, Guid id) =>
        RunAsync(services, tenant, async db =>
        {
            db.Set<Widget>().Add(new Widget(id, "original"));
            return await db.SaveChangesAsync(Ct);
        });

    private static Task<List<Guid>> WidgetIdsAsync(IServiceProvider services, TenantId tenant) =>
        RunAsync(services, tenant, db => db.Set<Widget>().Select(widget => widget.Id).ToListAsync(Ct));

    private static Task<int> ReceiptsAsync(IServiceProvider services, TenantId tenant) =>
        RunAsync(services, tenant, db => db.Set<OutboxHandlerReceipt>().CountAsync(Ct));

    private static Task<T> RunAsync<T>(IServiceProvider services, TenantId tenant, Func<DbContext, Task<T>> work) =>
        services.GetRequiredService<TenantScopeRunner>().RunAsTenantAsync(tenant, scope =>
            work(scope.GetRequiredService<DbContext>()));

    private sealed record CopyWidgetOptions(bool FailAfterSaving);

    /// <summary>Saves a second widget, as a pack handler would, and then succeeds or fails.</summary>
    private sealed class CopyWidgetHandler(DbContext db, CopyWidgetOptions options) : IDomainEventHandler<WidgetRenamed>
    {
        public async Task HandleAsync(WidgetRenamed domainEvent, DomainEventContext context, CancellationToken cancellationToken)
        {
            if (domainEvent.Name == "copy")
            {
                return; // its own event, not another round
            }

            db.Set<Widget>().Add(new Widget(Guid.CreateVersion7(), "copy"));
            await db.SaveChangesAsync(cancellationToken);
            if (options.FailAfterSaving)
            {
                throw new InvalidOperationException("Simulated failure after saving.");
            }
        }
    }
}
