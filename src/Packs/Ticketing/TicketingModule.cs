using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Kernel.Contracts.Modules;
using Platform.Kernel.Contracts.Persistence;
using Platform.Packs.Ticketing.Storefront;

namespace Platform.Packs.Ticketing;

/// <summary>Event ticketing: what organizers sell and what buyers see of it.</summary>
public sealed class TicketingModule : IModule
{
    public string Name => "Ticketing";

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEntityMappings(typeof(TicketingModule).Assembly);
        services.AddScoped<PublishedEvents>();
    }
}
