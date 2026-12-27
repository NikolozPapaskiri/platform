using Platform.Kernel.Contracts.Payments;

namespace Platform.Packs.Ticketing.Storefront;

// Every StartsAt here is in the venue's local time: its offset is the venue's, not the server's.

/// <summary>An event in a list, with its next performance's start and venue.</summary>
public sealed record EventSummary(string Slug, string Name, DateTimeOffset StartsAt, string Venue);

/// <summary>One event with its performances still to come, the soonest first; none once it is over.</summary>
public sealed record EventDetails(
    string Slug,
    string Name,
    string? Description,
    IReadOnlyList<PerformanceDetails> Performances);

public sealed record PerformanceDetails(
    Guid Id,
    DateTimeOffset StartsAt,
    string Venue,
    IReadOnlyList<TicketTypeDetails> TicketTypes);

public sealed record TicketTypeDetails(Guid Id, string Name, Money Price);
