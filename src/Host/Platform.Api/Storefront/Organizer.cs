using Microsoft.EntityFrameworkCore;
using Platform.Kernel.Contracts.Tenancy;
using Platform.Kernel.Persistence;

namespace Platform.Api.Storefront;

/// <summary>The organizer whose storefront this request is on, for the page header.</summary>
public sealed class Organizer(PlatformDbContext db, ITenantContext tenant)
{
    public Task<string> GetNameAsync(CancellationToken cancellationToken)
    {
        // The catalog has no tenant filter, so this names the resolved tenant itself.
        var id = tenant.TenantId;
        return db.Tenants.Where(t => t.Id == id).Select(t => t.Name).SingleAsync(cancellationToken);
    }
}
