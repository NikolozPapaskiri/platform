using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Platform.Kernel.Persistence;
using Platform.Kernel.Tenancy.Catalog;

namespace Platform.Kernel.Tenancy;

/// <summary>
/// Resolves the tenant for each request from its host name, through the tenant catalog, before any
/// endpoint runs. The host is the only input: a header, query string, or body could be forged by the
/// buyer to reach another organizer.
/// </summary>
/// <remarks>
/// <para>Unknown host: 404. Known tenant that is not active: 403. Both end the request here. Register
/// it after <see cref="Telemetry.TenantTelemetryMiddleware"/>, and keep the health endpoints out of
/// it: probes carry no organizer's host.</para>
/// <para>Behind a reverse proxy the original host arrives in a forwarded header. That must be handled
/// by ASP.NET Core's forwarded-headers middleware, trusting only the known proxy, never here.</para>
/// <para>One catalog query per request, uncached, so a suspension takes effect at once.</para>
/// </remarks>
public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    private readonly RequestDelegate _next = next;

    // Scoped services are parameters here, not in the constructor: the middleware is created once for
    // the application, so a DbContext taken there would be shared by every request.
    public async Task InvokeAsync(HttpContext context, PlatformDbContext db, TenantContext tenantContext)
    {
        // Normalised in C#, not in the query: lower(host) in SQL could not use the primary key.
        var host = TenantDomain.NormalizeHost(context.Request.Host.Host);

        // Catalog tables have no tenant filter and no row-level security, so this works before any
        // tenant is known. EF Core closes the connection afterwards; the next open carries the tenant.
        var match = await db.TenantDomains
            .AsNoTracking()
            .Where(domain => domain.Host == host)
            .Join(db.Tenants, domain => domain.TenantId, tenant => tenant.Id, (_, tenant) => new { tenant.Id, tenant.Status })
            .SingleOrDefaultAsync(context.RequestAborted);

        if (match is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // Anything but Active is refused, so a status added later is refused until someone decides.
        if (match.Status != TenantStatus.Active)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        tenantContext.Set(match.Id);
        await _next(context);
    }
}
