using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Packs.Ticketing.Domain;

/// <summary>A kind of general-admission ticket for one performance, for example "Standard" or "Student".</summary>
public sealed class TicketType : ITenantOwned
{
    private TicketType(string name)
    {
        Name = name;
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid PerformanceId { get; private set; }

    public string Name { get; private set; }

    /// <summary>Price in minor units of the performance's <see cref="Performance.Currency"/>.</summary>
    public long PriceMinor { get; private set; }

    /// <summary>How many exist in total. What is left is derived from holds and orders, never stored here.</summary>
    public int Capacity { get; private set; }

    /// <summary>Position in the list buyers see.</summary>
    public int SortOrder { get; private set; }
}
