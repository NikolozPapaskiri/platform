using Platform.Kernel.Contracts.Tenancy;

namespace Platform.Packs.Ticketing.Domain;

/// <summary>One occurrence of an event: a start time at a venue, with the tickets sold for it.</summary>
public sealed class Performance : ITenantOwned
{
    private readonly List<TicketType> _ticketTypes = [];

    private Performance(string venue, string timeZone, string currency)
    {
        Venue = venue;
        TimeZone = timeZone;
        Currency = currency;
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid EventId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    /// <summary>
    /// The venue's IANA time zone, for example <c>Asia/Tbilisi</c>. PostgreSQL stores only the instant,
    /// and buyers need the time on the clock at the venue.
    /// </summary>
    public string TimeZone { get; private set; }

    /// <summary>Name and address as shown to buyers. Venues become their own entity with seating (M2).</summary>
    public string Venue { get; private set; }

    /// <summary>
    /// ISO 4217 code for every price of this performance. It is here and not on the ticket type, so one
    /// performance cannot be priced in two currencies.
    /// </summary>
    public string Currency { get; private set; }

    public IReadOnlyCollection<TicketType> TicketTypes => _ticketTypes;
}
