using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Kernel.Tests.Persistence;

/// <summary>A tenant-owned parent with children, linked the way pack entities must be: tenant included.</summary>
public sealed class Crate : ITenantOwned
{
    private readonly List<CrateItem> _items = [];

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public TenantId TenantId { get; private set; }

    public IReadOnlyCollection<CrateItem> Items => _items;

    public void Add(string name) => _items.Add(new CrateItem(name));
}

public sealed class CrateItem(string name) : ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public TenantId TenantId { get; private set; }

    public Guid CrateId { get; private set; }

    public string Name { get; private set; } = name;
}

public sealed class CrateConfiguration : IEntityTypeConfiguration<Crate>, IEntityTypeConfiguration<CrateItem>
{
    public void Configure(EntityTypeBuilder<Crate> builder)
    {
        builder.ToTable("test_crates");
        builder.Property(crate => crate.Id).ValueGeneratedNever();
        builder.HasMany(crate => crate.Items).WithOne()
            .HasForeignKey(item => new { item.TenantId, item.CrateId })
            .HasPrincipalKey(crate => new { crate.TenantId, crate.Id });
    }

    public void Configure(EntityTypeBuilder<CrateItem> builder)
    {
        builder.ToTable("test_crate_items");
        builder.Property(item => item.Id).ValueGeneratedNever();
    }
}
