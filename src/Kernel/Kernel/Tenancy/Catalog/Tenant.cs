using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Kernel.Tenancy.Catalog;

/// <summary>
/// A tenant (organizer) in the platform catalog. Catalog rows are platform data, not tenant data:
/// tenant resolution has to read them before any tenant is known.
/// </summary>
[TenantCatalog]
public sealed class Tenant
{
    private Tenant()
    {
        Slug = string.Empty;
        Name = string.Empty;
    }

    public Tenant(TenantId id, string slug, string name, TenantStatus status, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Id = id;
        Slug = slug;
        Name = name;
        Status = status;
        CreatedAt = createdAt;
    }

    public TenantId Id { get; private set; }

    /// <summary>Stable, URL-safe short name, unique across the platform.</summary>
    public string Slug { get; private set; }

    /// <summary>The organizer's name as buyers see it on the storefront.</summary>
    public string Name { get; private set; }

    public TenantStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
