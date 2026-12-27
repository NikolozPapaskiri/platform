using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Platform.Kernel.Contracts.Modules;

/// <summary>
/// A pack's entry point. The host lists every module explicitly and calls <see cref="Register"/>
/// once at startup, so a pack never needs a reference to the Kernel implementation or the host.
/// </summary>
public interface IModule
{
    /// <summary>Stable module name, used in logs and diagnostics.</summary>
    string Name { get; }

    /// <summary>Adds the module's services. Runs once, before the application is built.</summary>
    /// <remarks>
    /// It also runs with an <b>empty</b> configuration when migrations are generated and applied. So
    /// declare entity mappings and events unconditionally, never behind a setting (its tables would not
    /// exist), and read settings through options when they are used, not here (a missing one would break
    /// the migrations).
    /// </remarks>
    void Register(IServiceCollection services, IConfiguration configuration);
}
