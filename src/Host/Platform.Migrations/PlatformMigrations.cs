using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Kernel.Contracts.Modules;
using Platform.Kernel.Contracts.Persistence;
using Platform.Kernel.Persistence;
using Platform.Kernel.Tenancy;
using Platform.Packs.Ticketing;

namespace Platform.Migrations;

/// <summary>
/// Creates the context migrations are generated from and applied with: every pack's tables, whichever
/// packs an instance enables, so all instances share one schema (ADR 0006).
/// </summary>
public static class PlatformMigrations
{
    /// <summary>Every pack. An architecture test fails when one is missing.</summary>
    public static IReadOnlyList<IModule> Modules { get; } = [new TicketingModule()];

    /// <param name="connectionString">
    /// The schema owner's connection, never the application's. Not used when only building the model.
    /// </param>
    public static PlatformDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(PlatformMigrations).Assembly))
            .Options;

        return new PlatformDbContext(options, new TenantContext(), EntityMappings());
    }

    // Modules declare their mappings while registering services, so let them register into a collection
    // that is only read. Nothing is built from it, and there is no configuration to read here.
    private static List<EntityMappingRegistration> EntityMappings()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        foreach (var module in Modules)
        {
            module.Register(services, configuration);
        }

        return services
            .Select(service => service.ImplementationInstance)
            .OfType<EntityMappingRegistration>()
            .ToList();
    }
}

/// <summary>
/// Used only by the <c>dotnet ef</c> tools. <c>migrations add</c> never connects, so the connection
/// string is a placeholder; <c>database update</c> is always given <c>--connection</c> for the owner
/// role (AGENTS.md section 2).
/// </summary>
public sealed class PlatformDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args) => PlatformMigrations.CreateContext("Host=localhost");
}
