# 0007. Server-rendered storefront first, Next.js from M2

- **Status:** Proposed. M1 slice 2 is built this way; Nika confirms or changes it on that pull request.
- **Date:** 2026-12-27

## Context

The playbook settled on Next.js for the storefront and the organizer dashboard. M1 needs only a page
that shows an event, a checkout button that redirects to the payment provider, and a confirmation
page. Nika was offered a simple .NET page or Next.js now, and asked for a design that is future-proof
and ready for changes. So the question is less which tool draws the first page than what must not
have to change when the tool does.

## Options

| | A. Pages from the .NET app first, Next.js from M2 | B. Next.js from M1 slice 2 |
|---|---|---|
| To deploy in M1 | One container | Two, plus the routing between them |
| Tenant resolution by host | Already works | The original host must be forwarded and trusted between the two |
| HTTP API | None until something calls it | Needed now, with its own versioning rules |
| Thrown away later | Two pages and one stylesheet | Nothing |
| Good at | Forms, redirects, text | Live seat maps, rich dashboards |

## Decision

1. **M1's storefront is Razor Pages in `Platform.Api`.** Next.js stays the choice for the interactive
   parts, and starts in M2 with the first of them (the seat map and the organizer dashboard).
2. **The pack's read services are the boundary, not the pages.** `PublishedEvents` in
   `Platform.Packs.Ticketing.Storefront` decides what a buyer may see and returns plain records. A page
   formats them and holds no rules. When Next.js arrives, HTTP endpoints return the same records.
3. **Addresses are permanent.** `/` and `/events/{slug}` stay the same whatever draws them, because
   organizers print and share them.
4. **Colours are CSS variables,** so branding an instance (slice 3) replaces values, not rules.

## Consequences

- **Good:** slice 3 deploys one container. Replacing the pages touches no rule, table, or address.
- **Bad:** the two pages are rewritten in M2, and the .NET host holds HTML until then.
- **Before slice 5 (checkout):** forms need ASP.NET Core's data protection keys to outlive a container
  restart and be shared by all replicas. Today's pages have no forms, so losing the keys is harmless.
- **Languages:** the page is in English and formats dates and money the same way everywhere. Which
  languages buyers get is a product decision still to be made; event text itself can be in any script.
- **When this is the wrong choice:** if the first pilot needed a live seat map, the pages would be
  thrown away before they were used.
