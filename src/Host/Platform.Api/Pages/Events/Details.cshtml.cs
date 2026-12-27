using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Platform.Packs.Ticketing.Storefront;

namespace Platform.Api.Pages.Events;

public sealed class DetailsModel(PublishedEvents events) : PageModel
{
    // Set before the page renders: OnGetAsync returns 404 instead when there is no event.
    public EventDetails Event { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(string slug, CancellationToken cancellationToken)
    {
        if (await events.FindAsync(slug, cancellationToken) is not { } found)
        {
            return NotFound();
        }

        Event = found;
        return Page();
    }
}
