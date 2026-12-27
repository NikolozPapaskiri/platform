using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Kernel.Contracts.Persistence;

/// <summary>
/// How a pack stores data (ADR 0005), from <c>IModule.Register</c>. There is one database context for the
/// platform, owned by the Kernel. A pack maps its entities with EF Core
/// <c>IEntityTypeConfiguration&lt;T&gt;</c> classes, declares the assembly holding them here, and works
/// through EF Core's <c>DbContext</c> base type, resolved from its scope.
/// </summary>
/// <remarks>
/// That gives pack entities everything the Kernel's have: the tenant filter and write checks for each
/// <see cref="Tenancy.ITenantOwned"/>, row-level security underneath, events saved with the change, and,
/// inside a domain event handler, a commit together with the handler's receipt.
/// </remarks>
public static class EntityMappingServiceCollectionExtensions
{
    /// <summary>Adds every <c>IEntityTypeConfiguration&lt;T&gt;</c> in the assembly to the platform's model.</summary>
    public static IServiceCollection AddEntityMappings(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        services.AddSingleton(new EntityMappingRegistration(assembly));
        return services;
    }
}

/// <summary>An assembly declared with <see cref="EntityMappingServiceCollectionExtensions.AddEntityMappings"/>.</summary>
public sealed record EntityMappingRegistration(Assembly Assembly);
