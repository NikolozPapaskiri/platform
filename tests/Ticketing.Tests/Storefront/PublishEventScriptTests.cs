using System.Text.Json;
using Npgsql;
using Platform.Ticketing.Tests.Support;

namespace Platform.Ticketing.Tests.Storefront;

/// <summary>
/// The operator script is the only way events get in before the dashboard, so its mistakes would reach
/// buyers. A file it refuses must change nothing at all.
/// </summary>
[Collection(TicketingDatabaseCollection.Name)]
public sealed class PublishEventScriptTests(TicketingDatabase database)
{
    [Fact]
    public async Task ExampleFile_Publishes()
    {
        var result = await database.RunPublishScriptAsync(
            await File.ReadAllTextAsync(
                TicketingDatabase.RepositoryFile("operator", "event.example.json"), TestContext.Current.CancellationToken));

        Assert.True(result.ExitCode == 0, result.Stderr);
        Assert.Contains("host localhost, path /events/summer-night", result.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SecondEvent_JoinsTheExistingOrganizer()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "one", "One", EventFile.Performance()));
        await database.PublishAsync(EventFile.Create(organizer, "two", "Two", EventFile.Performance()));

        Assert.Equal(1, await database.CountAsync("SELECT count(*) FROM tenants WHERE slug = $1", organizer));
        Assert.Equal(2, await EventsOfAsync(organizer));
    }

    [Fact]
    public async Task ExistingEvent_IsNeverChanged()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "gala", "Original", EventFile.Performance()));

        var error = await RefusedAsync(EventFile.Create(organizer, "gala", "Changed", EventFile.Performance()));

        Assert.Contains("ix_ticketing_events_tenant_id_slug", error, StringComparison.Ordinal);
        Assert.Equal(1, await database.CountAsync(
            "SELECT count(*) FROM ticketing_events e JOIN tenants t ON t.id = e.tenant_id WHERE t.slug = $1 AND e.name = 'Original'",
            organizer));
    }

    [Fact]
    public async Task HostOfAnotherOrganizer_IsRefused()
    {
        var (owner, intruder) = (EventFile.NewOrganizer(), EventFile.NewOrganizer());
        await database.PublishAsync(EventFile.Create(owner, "gala", "Gala", EventFile.Performance()));

        var error = await RefusedAsync(new
        {
            organizer = new { slug = intruder, name = "Intruder", hosts = new[] { EventFile.HostOf(owner) } },
            @event = new { slug = "gala", name = "Gala", performances = new[] { EventFile.Performance() } },
        });

        Assert.Contains("already belongs to another organizer", error, StringComparison.Ordinal);
        Assert.Equal(0, await database.CountAsync("SELECT count(*) FROM tenants WHERE slug = $1", intruder));
    }

    public static TheoryData<string, string, string> Mistakes => new()
    {
        { "time with an offset", Performance(EventFile.Performance("2099-06-12T20:00+04:00")), "startsAt must look like" },
        { "time zone abbreviation", Performance(EventFile.Performance(timeZone: "GMT+4")), "Unknown time zone" },
        { "time that the clocks skip", Performance(EventFile.Performance("2027-03-28T02:30", "Europe/Berlin")), "clocks skip it" },
        { "misspelled key", """[{"startsAt":"2099-06-12T20:00","timeZone":"UTC","venu":"Hall","currency":"GEL"}]""", "Unknown key in the file: venu" },
        { "misspelled ticket key", """[{"ticketTypes":[{"name":"A","price":2500,"capacity":1}]}]""", "Unknown key in the file: price" },
        { "no ticket types", """[{"startsAt":"2099-06-12T20:00","timeZone":"UTC","venue":"Hall","currency":"GEL","ticketTypes":[]}]""", "at least one ticket type" },
        { "no performances", "[]", "at least one performance" },
        { "missing time zone", """[{"startsAt":"2099-06-12T20:00","venue":"Hall","currency":"GEL"}]""", "Unknown time zone" },
        { "missing venue", """[{"startsAt":"2099-06-12T20:00","timeZone":"UTC","currency":"GEL"}]""", "\"venue\"" },
        { "lower-case currency", Performance(EventFile.Performance(currency: "gel")), "ck_currency_format" },
        { "free ticket", Performance(EventFile.Performance(ticketTypes: EventFile.TicketType(priceMinor: 0))), "ck_price_positive" },
        { "price with decimals", Performance(EventFile.Performance(ticketTypes: EventFile.TicketType(priceMinor: "25.00"))), "bigint" },
        { "no capacity", Performance(EventFile.Performance(ticketTypes: EventFile.TicketType(capacity: 0))), "ck_capacity_positive" },
        {
            "same ticket type twice",
            Performance(EventFile.Performance(ticketTypes: [EventFile.TicketType(), EventFile.TicketType()])),
            "ix_ticketing_ticket_types_tenant_id_performance_id_name"
        },
    };

    [Theory]
    [MemberData(nameof(Mistakes))]
    public async Task Mistake_IsRefused_AndLeavesNothingBehind(string mistake, string performances, string expectedError)
    {
        var organizer = EventFile.NewOrganizer();

        var error = await RefusedAsync(new
        {
            organizer = new { slug = organizer, name = "Organizer", hosts = new[] { EventFile.HostOf(organizer) } },
            @event = new { slug = "gala", name = "Gala", performances = JsonDocument.Parse(performances).RootElement },
        });

        Assert.True(error.Contains(expectedError, StringComparison.Ordinal), $"{mistake}: {error}");
        Assert.Equal(0, await database.CountAsync("SELECT count(*) FROM tenants WHERE slug = $1", organizer));
        Assert.Equal(0, await database.CountAsync("SELECT count(*) FROM tenant_domains WHERE host = $1", EventFile.HostOf(organizer)));
    }

    [Theory]
    [InlineData("Tickets.Platform.Test", "ck_tenant_domains_host_normalized")]
    [InlineData(null, "has no host")]
    public async Task OrganizerNobodyCouldReach_IsRefused(string? host, string expectedError)
    {
        var error = await RefusedAsync(new
        {
            organizer = new { slug = EventFile.NewOrganizer(), name = "Organizer", hosts = host is null ? [] : new[] { host } },
            @event = new { slug = "gala", name = "Gala", performances = new[] { EventFile.Performance() } },
        });

        Assert.Contains(expectedError, error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExistingOrganizer_CanGetAnotherHost()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "one", "One", EventFile.Performance()));
        await database.PublishAsync(Document(organizer, "Organizer " + organizer, "www." + EventFile.HostOf(organizer)));

        Assert.Equal(2, await database.CountAsync(
            "SELECT count(*) FROM tenant_domains d JOIN tenants t ON t.id = d.tenant_id WHERE t.slug = $1", organizer));
    }

    [Fact]
    public async Task WrongOrganizer_IsRefused()
    {
        // A slug typed wrong can still be somebody's. The name gives the mistake away.
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "one", "One", EventFile.Performance()));

        var error = await RefusedAsync(Document(organizer, "Someone Else", "else-" + EventFile.HostOf(organizer)));

        Assert.Contains("is the slug right?", error, StringComparison.Ordinal);
        Assert.Equal(1, await EventsOfAsync(organizer));
    }

    [Fact]
    public async Task SuspendedOrganizer_IsRefused()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "one", "One", EventFile.Performance()));
        await database.ExecuteAsync("UPDATE tenants SET status = 'Suspended' WHERE slug = $1", organizer);

        var error = await RefusedAsync(Document(organizer, "Organizer " + organizer, EventFile.HostOf(organizer)));

        Assert.Contains("is Suspended", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OrganizerSlug_MustBeUrlSafe() => Assert.Contains(
        "ck_tenants_slug_format",
        await RefusedAsync(Document("Demo Org", "Demo", EventFile.HostOf(EventFile.NewOrganizer()))),
        StringComparison.Ordinal);

    [Fact]
    public async Task PastPerformance_IsPublishedWithAWarning()
    {
        var organizer = EventFile.NewOrganizer();
        var result = await database.RunPublishScriptAsync(JsonSerializer.Serialize(
            EventFile.Create(organizer, "gala", "Gala", EventFile.Performance("2020-01-01T20:00"))));

        Assert.True(result.ExitCode == 0, result.Stderr);
        Assert.Contains("WARNING:  The performance on 2020-01-01T20:00 is in the past", result.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownTimeZone_CannotBeStored_ByAnyRoute()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "gala", "Gala", EventFile.Performance()));

        var error = await Assert.ThrowsAsync<PostgresException>(() => database.ExecuteAsync(
            "UPDATE ticketing_performances SET time_zone = 'Nowhere/City' FROM tenants WHERE tenants.id = tenant_id AND tenants.slug = $1",
            organizer));

        Assert.Equal(PostgresErrorCodes.InvalidParameterValue, error.SqlState);
    }

    [Fact]
    public async Task MissingFile_IsNamedAsTheProblem()
    {
        var unnamed = await database.RunPsqlAsync();
        var unreadable = await database.RunPsqlAsync("-v", "file=/operator/no-such-file.json");

        Assert.NotEqual(0, unnamed.ExitCode);
        Assert.Contains("Name the event file", unnamed.Stderr, StringComparison.Ordinal);
        Assert.NotEqual(0, unreadable.ExitCode);
        Assert.Contains("Cannot read the event file", unreadable.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BrokenFile_IsRefused()
    {
        var result = await database.RunPublishScriptAsync("{ not json");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("invalid input syntax for type json", result.Stderr, StringComparison.Ordinal);
    }

    private static object Document(string organizer, string name, string host) => new
    {
        organizer = new { slug = organizer, name, hosts = new[] { host } },
        @event = new { slug = "another", name = "Another", performances = new[] { EventFile.Performance() } },
    };

    private static string Performance(object performance) => JsonSerializer.Serialize(new[] { performance });

    private async Task<string> RefusedAsync(object document)
    {
        var result = await database.RunPublishScriptAsync(JsonSerializer.Serialize(document));
        Assert.NotEqual(0, result.ExitCode);
        return result.Stderr;
    }

    private Task<long> EventsOfAsync(string organizer) => database.CountAsync(
        "SELECT count(*) FROM ticketing_events e JOIN tenants t ON t.id = e.tenant_id WHERE t.slug = $1", organizer);
}
