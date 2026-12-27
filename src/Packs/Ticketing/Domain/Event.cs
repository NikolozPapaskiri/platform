using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Packs.Ticketing.Domain;

/// <summary>
/// Something an organizer sells tickets to. It says what the event is; when and where it happens is on
/// its <see cref="Performances"/>, because one event can run on several dates or in several venues.
/// </summary>
/// <remarks>
/// Read-only for now: until the organizer dashboard (M2), the operator script creates events, and
/// database constraints keep them valid.
/// </remarks>
public sealed class Event : ITenantOwned
{
    private readonly List<Performance> _performances = [];

    private Event(string slug, string name)
    {
        Slug = slug;
        Name = name;
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    /// <summary>The event's part of its address, unique for the organizer. Links to it are shared, so it stays.</summary>
    public string Slug { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public EventStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyCollection<Performance> Performances => _performances;
}
