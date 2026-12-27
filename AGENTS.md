# AGENTS.md

Canonical rules for every AI tool working in this repository (Claude Code, Codex, Copilot, others).
Tool-specific notes live in their own files (for example `CLAUDE.md`) and only add to this one.

## 1. What this is

A multi-tenant SaaS **kernel** with vertical **packs**. The first pack is event ticketing sold through
**white-label storefronts**: each organizer (tenant) sells from its own host name, buyers check out as
guests by default, and money goes straight to the organizer's own merchant account. There is no
cross-organizer marketplace in scope.

The same code runs as **one deployment per client instance** (ADR 0006). Each instance is a
client's own platform, with one or more organizers inside it. Instances differ only by
configuration, feature toggles, and which packs are enabled; custom code for one client is a pack
enabled only for that client.

- **Owner:** Nika (@NikolozPapaskiri). Under 10 hours per week, so scope discipline beats everything.
- **Goals, weighted equally:** ship the product, and Nika learning .NET/C# and Azure deeply.
- **Review:** Nika, helped by the reviewer agent. Every change is a pull request. Nothing is pushed to `main`.
- **Current milestone:** M1 (first ticket sale); M0 is done. Slices and order: `docs/playbook.md`.

## 2. Build, run, test

Prerequisites: the .NET SDK version pinned in `global.json` (install it with
`winget install --id Microsoft.DotNet.SDK.10 --exact`), Docker Desktop. The pin is raised by hand, not
by Dependabot, because every bump forces a local install.

```bash
dotnet tool restore                                    # local tools (dotnet-ef), pinned in dotnet-tools.json
docker compose up -d --wait                            # PostgreSQL on host port 5433
dotnet ef database update --project src/Host/Platform.Migrations \
  --connection "Host=localhost;Port=5433;Database=platform;Username=platform_owner;Password=platform_owner"
dotnet build Platform.slnx                             # warnings (including code style) are errors
dotnet test                                            # from the repo root; needs Docker (Testcontainers)
dotnet format Platform.slnx --verify-no-changes        # CI fails on formatting drift
dotnet run --project src/Host/Platform.Api             # http://localhost:5100/health/live and /health/ready;
                                                       # other paths are 404 until a tenant owns the host 'localhost' (next)
docker build -t platform-api .                         # production image (non-root, port 8080)
```

- **Publish an event** (no dashboard until M2). Copy `operator/event.example.json`, edit it, and run the
  command below. The example gives an organizer the host `localhost`, so http://localhost:5100 then shows
  its storefront. In Git Bash, put `MSYS_NO_PATHCONV=1` in front, or it rewrites the `/operator` paths.

  ```bash
  docker compose exec postgres psql -U platform_owner -d platform -v file=/operator/event.example.json -f /operator/publish-event.sql
  ```

- Host port **5433**, not 5432: the dev machine runs a native PostgreSQL on 5432.
- **Two database roles** (ADR 0003): `platform_owner` owns the schema and is the only role that runs
  migrations (always with an explicit `--connection`); `platform_app` is what the application connects
  as. `docker/postgres/init/` creates `platform_app` when the volume is first created, so after
  changing that script run `docker compose down -v` (this deletes local data).
  **The role name `platform_app` is a deployment contract:** migrations grant and revoke on it by
  name, so every environment (including Azure in M1) must create a role with exactly that name.
- New migration: `dotnet ef migrations add <Name> --project src/Host/Platform.Migrations`. Read the
  generated SQL (`dotnet ef migrations script --project src/Host/Platform.Migrations`) before committing.
  A migration that creates a tenant-owned table also gives it row-level security, as literal SQL
  copied from `AddTicketingEvents`; contract test 6 fails without it.
- Local database credentials live in `docker-compose.yml`, `docker/postgres/init/`, and
  `appsettings.Development.json`. They belong to the throwaway local container only; every other
  environment supplies `ConnectionStrings__Platform` from environment variables or a secret store.
- Tests run on **Microsoft.Testing.Platform** (xUnit v3), selected in `global.json`. Use
  `dotnet test` or `dotnet test --solution Platform.slnx`; the old positional
  `dotnet test Platform.slnx` form is VSTest-only and fails.
- Liveness checks no dependencies (a database outage must not trigger restarts); readiness checks
  PostgreSQL and returns 503 when it is unreachable.
- **Telemetry** (OpenTelemetry traces, metrics, logs). Once a tenant is resolved, `tenant.id` is on
  every span, every log record, the HTTP server metrics, and the outbox metrics (not on HttpClient
  or Npgsql metrics). `TenantTelemetryMiddleware` must stay first in the pipeline. Development
  prints traces and metrics to the console (`Telemetry:ConsoleExporter`). To use a UI instead, run
  an OTLP backend such as the standalone Aspire dashboard and set `OTEL_EXPORTER_OTLP_ENDPOINT`.
  New ActivitySources and Meters must be added in `TelemetryHostApplicationBuilderExtensions`.
- CI (`.github/workflows/ci.yml`) runs on every PR and push to `main`: restore, vulnerable-package
  scan, Release build, format check, architecture, unit, and integration tests, plus gitleaks over
  the full history. A red CI blocks merge; never skip a step to get green.

## 3. Structure

```
src/Kernel/Kernel.Contracts/   types packs may use (tenancy, domain events, IPaymentGateway, Money);
                               references nothing in the solution
src/Kernel/Kernel/             Tenancy, Persistence, Outbox, Telemetry implementations
src/Packs/<Pack>/              one project per vertical (Ticketing first)
src/Host/Platform.Migrations/  the database schema: every migration, for the Kernel and all packs
src/Host/Platform.Api/         composition root: wires kernel + packs, health endpoints, and the M1 storefront
                               pages (ADR 0007), which only format what pack read services return
operator/                      scripts an operator runs until there is a dashboard
tests/Architecture.Tests/      dependency rules, enforced in CI
tests/Kernel.Tests/            unit + integration (Testcontainers PostgreSQL)
tests/<Pack>.Tests/
docs/adr/                      architecture decision records
docs/hand-write/               learning guides for the parts Nika writes himself
docker/postgres/init/          local and test database roles (platform_app)
web/                           reserved for M2 (Next.js, ADR 0007)
infra/                         reserved for M1 slice 3 (Azure infrastructure as code)
```

Root namespace `Platform` (assemblies `Platform.Kernel`, `Platform.Packs.Ticketing`, ...).

## 4. Boundary rules (enforced by `tests/Architecture.Tests`)

1. Packs reference `Kernel.Contracts` only. Never the `Kernel` implementation, never another pack.
2. `Kernel` never references a pack.
3. `Kernel.Contracts` references nothing in the solution.
4. Pack domain code does not reference EF Core or ASP.NET Core. Domain code lives in
   `Platform.Packs.<Pack>.Domain` (and sub-namespaces); that namespace is what the rule checks.
5. The host (`Platform.Api`) and `Platform.Migrations` are the only projects that reference packs, and
   each references every pack; the host is the only composition root. Every pack project is named
   `Packs.<Name>`.

Changing a boundary requires an ADR first.

## 5. Tenancy rules

Decided in `docs/adr/0003-tenant-isolation-ef-plus-rls.md`. The short version:

- Shared database, shared schema. Every tenant-owned table has `TenantId` and implements `ITenantOwned`.
  Its DbContext derives from `TenantAwareDbContext`, which adds the tenant query filter, stamps
  `TenantId` on insert, and rejects writes without a tenant or with another tenant's id. An entity
  that has a `TenantId` but is platform catalog data must be marked `[TenantCatalog]`. There is no
  plain `DbContext` anywhere in the Kernel, the host, or a pack. Architecture tests enforce the
  query filter on every `ITenantOwned` entity, the `[TenantCatalog]` marking, and the no-plain-context
  rule.
- **Two isolation layers, both mandatory:** EF Core global query filters AND PostgreSQL row-level
  security. Neither is optional because the other exists.
- The tenant is resolved from the **request host** through the tenant catalog (`Tenants`,
  `TenantDomains`). Never from a header, query string, or request body.
- Code with no resolved tenant (background work) sees **zero** tenant-owned rows. Background work that
  needs tenant data runs **explicitly as a named tenant** through `TenantScopeRunner.RunAsTenantAsync`,
  one tenant at a time (the outbox dispatcher walks the tenant catalog).
- The application database role is not a table owner, not a superuser, and has no `BYPASSRLS`.
- `IgnoreQueryFilters()` is allowed only inside Kernel tenancy code, and always with a comment
  explaining why.
- Never hardcode a tenant id or branch on a specific tenant anywhere.
- `tenant.id` is on every span and log record, and on the HTTP server and outbox metrics, once resolved.

### Domain events and the outbox

- An entity that raises events implements `IHasDomainEvents`. `SaveChanges` on any
  `TenantAwareDbContext` turns its events into `outbox_messages` rows in the **same** transaction.
  Never publish an event any other way (no direct handler calls, no "save then publish").
- Declare every event with `services.AddDomainEvent<TEvent>("pack.event-name")` in the pack's
  `IModule.Register`. The name is stored with each message: **never rename it** once used.
  Saving an undeclared event fails.
- Handlers implement `IDomainEventHandler<TEvent>` and are added with `AddDomainEventHandler`.
  Delivery is at least once. Receipts stop a succeeded handler from running again, and database
  work done through the scope's `DbContext` commits together with the receipt. **Treat every other
  effect as possibly repeated and key it on `context.MessageId`**: that is, anything
  outside the database (an email, a payment call).
- **Pack storage (ADR 0005):** there is one context, the Kernel's `PlatformDbContext`. A pack maps its
  entities with `IEntityTypeConfiguration<T>` classes in `Platform.Packs.<Pack>.Persistence`, declares
  them with `services.AddEntityMappings(assembly)` in `IModule.Register`, and works through EF Core's
  `DbContext` type from its scope. Never a pack `DbContext`. `Platform.Migrations` creates the tables.
- **A pack's tables start with the pack's name** (`ticketing_events`), because all packs share one schema.
- Rules that data must never break are database check constraints as well: scripts write with SQL,
  past the domain code.
- **A foreign key between tenant-owned tables includes `TenantId`** (enforced by an architecture test).
  PostgreSQL checks foreign keys without row-level security, so a key on the id alone would accept
  another tenant's row.
- `IModule.Register` also runs with an empty configuration when migrations are generated: declare
  mappings and events unconditionally, and read settings later, through options.
- Every pack entity is `ITenantOwned` (enforced by an architecture test).
- Events are records of ids and values (JSON), never entities.

### Money and payments (ADR 0004)

- Money is `Money`: integer minor units plus an ISO 4217 code. Never `double`/`float` for money,
  and never combine currencies.
- Payments go through `IPaymentGateway` and each organizer's own merchant account. **Fulfil
  (issue tickets) only after `GetStatusAsync` reports `Succeeded` with the expected amount.** Never
  on the buyer's return URL, never on a webhook's contents: a webhook only triggers a status check.
- **Fulfil at most once per `PaymentId`.** `Succeeded` is final: it stays `Succeeded` after a refund
  or dispute, so a retry or reconciliation that sees it again must not issue tickets again. What has
  been refunded is the platform's own record, built from `RefundAsync` results.
- `PaymentId` and `RefundId` are idempotency keys. Reusing one with different details throws
  `PaymentIdempotencyConflictException`. A retry after `Failed` is a new payment with a new
  `PaymentId`. `PaymentProviderUnavailableException` means "unknown", never "not paid";
  `PaymentRequestRejectedException` means a definite "no".
- `Money` and `TenantId` serialize through their own JSON converters, which validate on read. Any
  new value type that goes into an event needs the same, plus a round-trip test.
- Every real adapter derives from `tests/Kernel.Tests/Payments/PaymentGatewayContractTests` and must
  pass it against the provider's sandbox. `FakePaymentGateway` is for tests only.

## 6. Hand-write boundary (critical)

Nika writes these parts himself, for learning. **Do not implement them**: not as an example, not in
comments, not in chat, not in a PR, unless Nika explicitly asks for a hint or hands a specific part
over. A handover covers that part only.

| Milestone | Nika hand-writes |
|---|---|
| M0 (done) | `TenantResolutionMiddleware`, `TenantSessionInterceptor`, the RLS policy SQL for every tenant-owned table (the `AddRowLevelSecurity` migration and any follow-up policy migration) |
| M1 | The payment state machine. (Hold concurrency and the RLS policy SQL for new tables were handed to agents on 2026-12-27.) |
| M2 | Offline check-in sync, duplicate-scan conflicts |
| M3 | Rate limiting under load |
| M4 | API and widget versioning |
| M5+ | Agent tool design |

Agents may write the tests, interfaces, stubs (`throw new NotImplementedException()` plus
`// TODO(nika)`), and learning guides in `docs/hand-write/`. Hand-write contract tests are the only
tests allowed to be skipped, and only with `Skip = "HAND-WRITE: Nika"`.

When Nika asks for help, give hints in increasing detail: the concept first, then the approach, and
code only if he explicitly asks for code.

## 7. Pull requests

- One PR per deliverable, small enough to review in one sitting.
- Branches `m<milestone>/<number>-<slug>` for milestone work, otherwise `feat/`, `fix/`, `chore/`, `docs/`.
- Conventional Commits (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`, `ci:`).
- Before opening a PR: build, format, run all tests, run the reviewer (`.claude/agents/reviewer.md`
  or equivalent), and fix every blocking finding.
- The PR description states what changed, why, how it was tested, and which lines the human reviewer
  should examine closely. Fill in `.github/pull_request_template.md`.
- A new dependency is justified in the PR description: purpose, alternatives considered, license.
  Prefer Microsoft or well-maintained, widely used libraries.

## 8. Never

- Commit secrets, or connection strings containing real credentials.
- Skip or disable tests to make CI pass. `Skip = "HAND-WRITE: Nika"` is the only allowed skip;
  any other skip reason, `SkipUnless`/`SkipWhen`/`SkipExceptions`, `Explicit = true`, `Assert.Skip`,
  `SkipException`, or a dynamic-skip message fails the architecture tests.
- Use `IgnoreQueryFilters()` outside Kernel tenancy code, or without a comment explaining why.
- Hardcode tenant ids or branch on a specific tenant.
- Branch on a specific client or instance name, or fork code for one client. Per-client behaviour
  is configuration, a feature toggle, or a pack enabled for that instance (ADR 0006).
- Add features beyond the current milestone.
- Push to `main`.
- Change a decision in `docs/adr/` silently. Propose a new ADR and ask.

When blocked or unsure about **security, tenancy, or money**: stop and ask with concrete options.
Do not guess.

## 9. Working with Nika

- He is a senior engineer (banking domain, OutSystems lead) building .NET depth. Skip generic
  concepts he owns; explain the non-obvious .NET-specific choices in code and PR descriptions.
- Always state the tradeoff and when a pattern is the wrong choice.
- Be direct. Cite sources for factual claims. No filler. If you made a mistake, say so and fix it.
- Nika chooses per task whether an agent implements or coaches. When unclear, ask once.
