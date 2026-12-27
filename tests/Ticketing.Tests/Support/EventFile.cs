namespace Platform.Ticketing.Tests.Support;

/// <summary>Event files for the operator script. Each organizer is new, so tests do not see each other's rows.</summary>
internal static class EventFile
{
    public static string NewOrganizer() => "org-" + Guid.NewGuid().ToString("N")[..12];

    public static string HostOf(string organizer) => organizer + ".platform.test";

    public static object Create(string organizer, string slug, string name, params object[] performances) => new
    {
        organizer = new { slug = organizer, name = "Organizer " + organizer, hosts = new[] { HostOf(organizer) } },
        @event = new { slug, name, description = "About " + name, performances },
    };

    public static object Performance(
        string startsAt = "2099-06-12T20:00",
        string timeZone = "Asia/Tbilisi",
        string currency = "GEL",
        string venue = "Main Hall",
        params object[] ticketTypes) => new
        {
            startsAt,
            timeZone,
            venue,
            currency,
            ticketTypes = ticketTypes is [] ? [TicketType()] : ticketTypes,
        };

    public static object TicketType(string name = "Standard", object? priceMinor = null, int capacity = 100) =>
        new { name, priceMinor = priceMinor ?? 2500, capacity };
}
