using Microsoft.EntityFrameworkCore;
using Platform.Kernel.Contracts.Payments;
using Platform.Packs.Ticketing.Domain;

namespace Platform.Packs.Ticketing.Storefront;

/// <summary>
/// What buyers may see of the current organizer's events. This is the boundary between the ticketing
/// rules and whatever draws the storefront (ADR 0007): a frontend gets these records, never entities.
/// </summary>
/// <remarks>
/// There is no tenant condition in these queries because the tenant query filter adds it to every
/// table, and row-level security repeats it.
/// </remarks>
public sealed class PublishedEvents(DbContext db, TimeProvider clock)
{
    /// <summary>Published events that still have a performance to come, the soonest first.</summary>
    public async Task<IReadOnlyList<EventSummary>> ListUpcomingAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var events = await db.Set<Event>()
            .AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.Performances.Any(p => p.StartsAt > now))
            .Select(e => new
            {
                e.Slug,
                e.Name,
                Next = e.Performances
                    .Where(p => p.StartsAt > now)
                    .OrderBy(p => p.StartsAt)
                    .Select(p => new { p.StartsAt, AtVenue = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(p.StartsAt.UtcDateTime, p.TimeZone), p.Venue })
                    .First(),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. events
                .OrderBy(e => e.Next.StartsAt)
                .ThenBy(e => e.Slug, StringComparer.Ordinal)
                .Select(e => new EventSummary(e.Slug, e.Name, WithOffset(e.Next.AtVenue, e.Next.StartsAt), e.Next.Venue)),
        ];
    }

    /// <summary>
    /// One published event with its performances still to come, or null when there is no such event or
    /// it is not published. The caller cannot tell those apart, so a draft's address gives nothing away.
    /// </summary>
    public async Task<EventDetails?> FindAsync(string slug, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var found = await db.Set<Event>()
            .AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.Slug == slug)
            .Select(e => new
            {
                e.Slug,
                e.Name,
                e.Description,
                Performances = e.Performances
                    .Where(p => p.StartsAt > now)
                    .OrderBy(p => p.StartsAt).ThenBy(p => p.Id)
                    .Select(p => new
                    {
                        p.Id,
                        p.StartsAt,
                        AtVenue = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(p.StartsAt.UtcDateTime, p.TimeZone),
                        p.Venue,
                        p.Currency,
                        TicketTypes = p.TicketTypes
                            .OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
                            .Select(t => new { t.Id, t.Name, t.PriceMinor })
                            .ToList(),
                    })
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return found is null
            ? null
            : new EventDetails(
                found.Slug,
                found.Name,
                found.Description,
                [
                    .. found.Performances.Select(p => new PerformanceDetails(
                        p.Id,
                        WithOffset(p.AtVenue, p.StartsAt),
                        p.Venue,
                        [.. p.TicketTypes.Select(t => new TicketTypeDetails(t.Id, t.Name, Money.Of(t.PriceMinor, p.Currency)))])),
                ]);
    }

    // The queries above convert to venue time in PostgreSQL (AT TIME ZONE), which also decided that the
    // zone's name is valid. .NET's own list of zones differs between machines, and one name missing from
    // it would break every page that shows the performance.
    private static DateTimeOffset WithOffset(DateTime atVenue, DateTimeOffset instant) =>
        new(atVenue, atVenue - instant.UtcDateTime);
}
