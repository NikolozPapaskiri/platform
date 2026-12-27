using System.Net;
using Platform.Ticketing.Tests.Support;

namespace Platform.Ticketing.Tests.Storefront;

/// <summary>
/// The whole path a buyer uses: the real host, tenant resolution by host name, the application's
/// database role with row-level security, and events added by the operator script.
/// </summary>
[Collection(TicketingDatabaseCollection.Name)]
public sealed class StorefrontPageTests(TicketingDatabase database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublishedEvent_IsShownOnItsOrganizersHost()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "gala", "საღამო Gala", EventFile.Performance(
            venue: "Opera House, Tbilisi",
            ticketTypes: [EventFile.TicketType("Standard", 4550), EventFile.TicketType("Student", 2500)])));

        var (status, page) = await GetAsync(organizer, "/events/gala");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<h1>საღამო Gala</h1>", page, StringComparison.Ordinal);
        Assert.Contains("Organizer " + organizer, page, StringComparison.Ordinal);
        Assert.Contains("About საღამო Gala", page, StringComparison.Ordinal);
        Assert.Contains("Opera House, Tbilisi", page, StringComparison.Ordinal);
        Assert.Contains("45.50 GEL", page, StringComparison.Ordinal);
        Assert.True(
            page.IndexOf("Standard", StringComparison.Ordinal) < page.IndexOf("Student", StringComparison.Ordinal),
            "ticket types are not in the order of the file");
    }

    [Theory]
    [InlineData("Asia/Tbilisi", "2099-06-12T20:00:00+04:00")]
    [InlineData("Europe/Berlin", "2099-06-12T20:00:00+02:00")]
    [InlineData("America/New_York", "2099-06-12T20:00:00-04:00")]
    [InlineData("America/Coyhaique", "2099-06-12T20:00:00-03:00")] // since 2025; .NET on some machines lacks it
    public async Task StartTime_IsTheTimeAtTheVenue(string timeZone, string machineTime)
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "gala", "Gala", EventFile.Performance(timeZone: timeZone)));

        foreach (var path in new[] { "/", "/events/gala" })
        {
            var (_, page) = await GetAsync(organizer, path);
            Assert.Contains($"<time datetime=\"{machineTime}\">Friday, 12 June 2099, 20:00</time>", page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AnotherOrganizersHost_ShowsNothingOfIt()
    {
        var (owner, other) = (EventFile.NewOrganizer(), EventFile.NewOrganizer());
        await database.PublishAsync(EventFile.Create(owner, "only-here", "Owner's event", EventFile.Performance()));
        await database.PublishAsync(EventFile.Create(owner, "same-slug", "Owner's version", EventFile.Performance()));
        await database.PublishAsync(EventFile.Create(other, "same-slug", "Other's version", EventFile.Performance()));

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(other, "/events/only-here")).Status);
        Assert.Contains("Other's version", (await GetAsync(other, "/events/same-slug")).Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Owner's", (await GetAsync(other, "/")).Body, StringComparison.Ordinal);
        Assert.Contains("Owner's event", (await GetAsync(owner, "/")).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DraftEvent_IsHidden_LikeOneThatDoesNotExist()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "secret", "Secret event", EventFile.Performance()));
        await database.ExecuteAsync(
            "UPDATE ticketing_events SET status = 'Draft' FROM tenants WHERE tenants.id = tenant_id AND tenants.slug = $1", organizer);

        var draft = await GetAsync(organizer, "/events/secret");
        var missing = await GetAsync(organizer, "/events/no-such-event");
        var (listStatus, list) = await GetAsync(organizer, "/");

        Assert.Equal(HttpStatusCode.NotFound, draft.Status);
        Assert.Equal(missing, draft);
        Assert.Equal(HttpStatusCode.OK, listStatus);
        Assert.DoesNotContain("Secret event", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PastPerformances_AreNotOffered()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(
            organizer, "run", "Long run",
            EventFile.Performance("2020-01-01T20:00", venue: "Old venue"),
            EventFile.Performance("2099-02-02T20:00", venue: "Later venue"),
            EventFile.Performance("2099-01-01T20:00", venue: "Next venue")));
        await database.PublishAsync(EventFile.Create(
            organizer, "over", "Finished event", EventFile.Performance("2020-01-01T20:00", ticketTypes: EventFile.TicketType("Old ticket"))));

        var (_, list) = await GetAsync(organizer, "/");
        var (_, run) = await GetAsync(organizer, "/events/run");
        var (overStatus, over) = await GetAsync(organizer, "/events/over");

        Assert.Contains("Next venue", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Old venue", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Later venue", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Finished event", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Old venue", run, StringComparison.Ordinal);
        Assert.True(
            run.IndexOf("Next venue", StringComparison.Ordinal) is var next and > 0 &&
            next < run.IndexOf("Later venue", StringComparison.Ordinal),
            "performances are not in order of time");
        Assert.Equal(HttpStatusCode.OK, overStatus);
        Assert.Contains("This event is over.", over, StringComparison.Ordinal);
        Assert.DoesNotContain("Old ticket", over, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_IsInOrderOfTheNextPerformance()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "a-late", "Late event", EventFile.Performance("2099-03-01T20:00")));
        await database.PublishAsync(EventFile.Create(organizer, "b-early", "Early event", EventFile.Performance("2099-01-01T20:00")));

        var (_, list) = await GetAsync(organizer, "/");

        Assert.True(
            list.IndexOf("Early event", StringComparison.Ordinal) is var early and > 0 &&
            early < list.IndexOf("Late event", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OrganizersText_CannotAddMarkupToThePage()
    {
        var organizer = EventFile.NewOrganizer();
        const string markup = "<script>alert(1)</script>";
        await database.PublishAsync(EventFile.Create(organizer, "gala", markup, EventFile.Performance(
            venue: markup, ticketTypes: EventFile.TicketType(markup))));

        foreach (var path in new[] { "/", "/events/gala" })
        {
            var (_, page) = await GetAsync(organizer, path, decode: false);
            Assert.DoesNotContain("<script", page, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("&lt;script&gt;", page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Stylesheet_IsServed()
    {
        var organizer = EventFile.NewOrganizer();
        await database.PublishAsync(EventFile.Create(organizer, "gala", "Gala", EventFile.Performance()));

        var (status, css) = await GetAsync(organizer, "/storefront.css");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("--accent", css, StringComparison.Ordinal);
    }

    private async Task<(HttpStatusCode Status, string Body)> GetAsync(string organizer, string path, bool decode = true)
    {
        using var client = database.Host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = EventFile.HostOf(organizer);
        using var response = await client.SendAsync(request, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);

        // Razor writes non-ASCII letters as character references; browsers show the letters.
        return (response.StatusCode, decode ? WebUtility.HtmlDecode(body) : body);
    }
}
