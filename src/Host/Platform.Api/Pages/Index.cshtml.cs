using Microsoft.AspNetCore.Mvc.RazorPages;
using Platform.Packs.Ticketing.Storefront;

namespace Platform.Api.Pages;

public sealed class IndexModel(PublishedEvents events) : PageModel
{
    public IReadOnlyList<EventSummary> Events { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Events = await events.ListUpcomingAsync(cancellationToken);
}
