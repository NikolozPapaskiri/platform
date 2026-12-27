using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Platform.Api.Storefront;
using Platform.Kernel;
using Platform.Kernel.Contracts.Modules;
using Platform.Kernel.Telemetry;
using Platform.Kernel.Tenancy;
using Platform.Packs.Ticketing;

var builder = WebApplication.CreateBuilder(args);

// Every pack is listed here explicitly: adding one is a visible one-line change, not assembly
// scanning that silently picks up whatever is on disk.
IModule[] modules = [new TicketingModule()];

builder.AddPlatformTelemetry();
builder.Services.AddKernel(builder.Configuration);
foreach (var module in modules)
{
    module.Register(builder.Services, builder.Configuration);
}

// The first storefront: pages that only draw what the packs' read services return (ADR 0007).
builder.Services.AddRazorPages();
builder.Services.AddScoped<Organizer>();

var app = builder.Build();

// Must stay first: it binds the request's tenant context for telemetry before tenant resolution
// runs further in, and tags the HTTP metrics with tenant.id on the way out.
app.UseMiddleware<TenantTelemetryMiddleware>();

// Every request must name a tenant by its host, except the two health probes: an orchestrator calls
// them with no organizer's host, and a 404 would make it restart a healthy instance. The exception
// lives here, not in the middleware, so the pipeline shows at a glance what runs without a tenant.
// Exact paths, not everything under /health, so a later route there cannot skip it by accident.
const string livePath = "/health/live";
const string readyPath = "/health/ready";
app.UseWhen(
    context => context.Request.Path != livePath && context.Request.Path != readyPath,
    branch => branch.UseMiddleware<TenantResolutionMiddleware>());

// Liveness: the process is up and can serve HTTP. It deliberately checks no dependencies: if the
// database is down, restarting this process fixes nothing, and a liveness failure would make an
// orchestrator restart it in a loop.
app.MapHealthChecks(livePath, new HealthCheckOptions { Predicate = _ => false });

// Readiness: the dependencies this instance needs before it should receive traffic.
app.MapHealthChecks(readyPath, new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains(HealthTags.Ready),
});

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();

app.Run();
