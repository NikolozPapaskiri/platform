using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Platform.Kernel.Contracts.Persistence;
using Platform.Kernel.Contracts.Tenancy;
using Platform.Kernel.Outbox;
using Platform.Kernel.Tenancy.Catalog;

namespace Platform.Kernel.Persistence;

/// <summary>
/// The platform's one database context (ADR 0005): the tenant catalog, the outbox (mapped by the base
/// class), and the entities of every enabled pack. One context means one transaction for a change, its
/// events, and a handler's receipt.
/// </summary>
/// <remarks>Packs see it only as EF Core's <see cref="DbContext"/>; they cannot reference this type.</remarks>
public sealed class PlatformDbContext(
    DbContextOptions<PlatformDbContext> options,
    ITenantContext tenantContext,
    IEnumerable<EntityMappingRegistration> entityMappings)
    : TenantAwareDbContext(options, tenantContext)
{
    // Ordered, so the same packs always give the same model whatever order they were registered in.
    private readonly EntityMappingRegistration[] _entityMappings =
        [.. entityMappings.Distinct().OrderBy(mapping => mapping.Assembly.FullName, StringComparer.Ordinal)];

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantDomain> TenantDomains => Set<TenantDomain>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<OutboxHandlerReceipt> OutboxHandlerReceipts => Set<OutboxHandlerReceipt>();

    internal string EntityMappingKey => string.Join('|', _entityMappings.Select(mapping => mapping.Assembly.FullName));

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.ReplaceService<IModelCacheKeyFactory, EntityMappingModelCacheKeyFactory>();
    }

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(tenant =>
        {
            tenant.ToTable(table =>
            {
                table.HasCheckConstraint("ck_tenants_slug_format", """slug COLLATE "C" ~ '^[a-z0-9]+(-[a-z0-9]+)*$'""");
                table.HasCheckConstraint("ck_tenants_name_not_blank", "btrim(name) <> ''");
            });
            tenant.HasKey(t => t.Id);
            tenant.Property(t => t.Id).ValueGeneratedNever();
            tenant.Property(t => t.Slug).HasMaxLength(63);
            tenant.HasIndex(t => t.Slug).IsUnique();
            tenant.Property(t => t.Name).HasMaxLength(200);
            tenant.Property(t => t.Status).HasConversion<string>().HasMaxLength(16);
        });

        modelBuilder.Entity<TenantDomain>(domain =>
        {
            // Hosts are also added with SQL, past TenantDomain's own check. One that is not in the stored
            // form would match no request: the organizer's site would answer 404 with nothing to explain
            // it. COLLATE "C" makes [a-z] mean the ASCII letters in every database.
            domain.ToTable(table => table.HasCheckConstraint(
                "ck_tenant_domains_host_normalized",
                $"host COLLATE \"C\" ~ '{TenantDomain.HostPattern}'"));
            domain.HasKey(d => d.Host);
            domain.Property(d => d.Host).HasMaxLength(253); // longest valid DNS name
            domain.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
            domain.HasIndex(d => d.TenantId);
        });

        foreach (var mapping in _entityMappings)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(mapping.Assembly);
        }
    }
}
