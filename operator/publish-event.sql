-- Publishes one event for an organizer, from a JSON file. An operator runs it until organizers have a
-- dashboard (M2). It creates the organizer and its hosts when they do not exist yet.
--
--   docker compose exec postgres psql -U platform_owner -d platform -v file=/operator/event.example.json -f /operator/publish-event.sql
--
-- Everything happens in one transaction: when it reports an error, the database is unchanged. It never
-- changes an event that exists, so check the file first: it cannot tell a wrong price, or a wrong but
-- well-formed currency, from a right one. Run it as the schema owner, never as platform_app, which may
-- not write the tenant catalog.
--
-- The file: startsAt is the time on the clock at the venue, without an offset, and priceMinor is in the
-- currency's minor units (2500 is 25.00 GEL).

\set ON_ERROR_STOP on
\encoding UTF8
\if :{?file}
\else
    DO $$ BEGIN RAISE EXCEPTION 'Name the event file: -v file=/operator/<name>.json'; END $$;
\endif
\set document `cat :'file'`
\if :SHELL_ERROR
    DO $$ BEGIN RAISE EXCEPTION 'Cannot read the event file'; END $$;
\endif

BEGIN;

-- A DO block takes no parameters, so the document goes in as a setting that ends with the transaction.
SELECT set_config('operator.document', :'document', true) \g /dev/null

DO $$
DECLARE
    document     jsonb := current_setting('operator.document')::jsonb;
    organizer    jsonb := document -> 'organizer';
    event        jsonb := document -> 'event';
    performance  jsonb;
    ticket_type  jsonb;
    organizer_id uuid;
    event_id     uuid := gen_random_uuid();
    performance_id uuid;
    host_name    text;
    position_no  int;
    starts_local timestamp;
    unknown_keys text;
    organizer_name text;
    organizer_status text;
BEGIN
    -- A misspelled key would otherwise be ignored, and the event published without what it held.
    SELECT string_agg(DISTINCT key, ', ') INTO unknown_keys FROM (
        (SELECT jsonb_object_keys(document) AS key
         EXCEPT SELECT unnest(ARRAY['organizer', 'event']))
        UNION ALL
        (SELECT jsonb_object_keys(organizer)
         EXCEPT SELECT unnest(ARRAY['slug', 'name', 'hosts']))
        UNION ALL
        (SELECT jsonb_object_keys(event)
         EXCEPT SELECT unnest(ARRAY['slug', 'name', 'description', 'performances']))
        UNION ALL
        (SELECT jsonb_object_keys(p) FROM jsonb_array_elements(event -> 'performances') p
         EXCEPT SELECT unnest(ARRAY['startsAt', 'timeZone', 'venue', 'currency', 'ticketTypes']))
        UNION ALL
        (SELECT jsonb_object_keys(t)
         FROM jsonb_array_elements(event -> 'performances') p, jsonb_array_elements(p -> 'ticketTypes') t
         EXCEPT SELECT unnest(ARRAY['name', 'priceMinor', 'capacity']))
    ) AS unknown;
    IF unknown_keys IS NOT NULL THEN
        RAISE EXCEPTION 'Unknown key in the file: %', unknown_keys;
    END IF;

    -- The organizer, found by slug.
    SELECT id, name, status INTO organizer_id, organizer_name, organizer_status FROM tenants WHERE slug = organizer ->> 'slug';
    IF organizer_id IS NULL THEN
        organizer_id := gen_random_uuid();
        INSERT INTO tenants (id, slug, name, status, created_at)
        VALUES (organizer_id, organizer ->> 'slug', organizer ->> 'name', 'Active', now());
        RAISE NOTICE 'Created organizer %', organizer ->> 'slug';
    ELSIF organizer_name IS DISTINCT FROM organizer ->> 'name' THEN
        -- A wrong slug would put this event, and any new host, on somebody else's storefront.
        RAISE EXCEPTION 'Organizer % is named "%", not "%": is the slug right?',
            organizer ->> 'slug', organizer_name, organizer ->> 'name';
    ELSIF organizer_status <> 'Active' THEN
        RAISE EXCEPTION 'Organizer % is %, so buyers could not open the event', organizer ->> 'slug', organizer_status;
    END IF;

    FOR host_name IN SELECT jsonb_array_elements_text(organizer -> 'hosts') LOOP
        INSERT INTO tenant_domains (host, tenant_id) VALUES (host_name, organizer_id)
        ON CONFLICT (host) DO NOTHING;
        IF NOT EXISTS (SELECT FROM tenant_domains WHERE host = host_name AND tenant_id = organizer_id) THEN
            RAISE EXCEPTION 'Host % already belongs to another organizer', host_name;
        END IF;
    END LOOP;
    IF NOT EXISTS (SELECT FROM tenant_domains WHERE tenant_id = organizer_id) THEN
        RAISE EXCEPTION 'Organizer % has no host, so nobody could open the event', organizer ->> 'slug';
    END IF;

    -- From here on this session acts as that organizer. Row-level security needs it wherever the owner is
    -- not a superuser (it is one locally), and then refuses any other tenant's id.
    PERFORM set_config('app.current_tenant_id', organizer_id::text, true);

    INSERT INTO ticketing_events (id, tenant_id, slug, name, description, status, created_at)
    VALUES (event_id, organizer_id, event ->> 'slug', event ->> 'name', event ->> 'description', 'Published', now());

    IF coalesce(jsonb_array_length(event -> 'performances'), 0) = 0 THEN
        RAISE EXCEPTION 'The event needs at least one performance';
    END IF;

    FOR performance IN SELECT jsonb_array_elements(event -> 'performances') LOOP
        -- PostgreSQL would silently drop an offset such as +04:00.
        IF performance ->> 'startsAt' IS NULL OR performance ->> 'startsAt' !~ '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$' THEN
            RAISE EXCEPTION 'startsAt must look like 2027-06-12T20:00 (venue time, no offset), not %', performance ->> 'startsAt';
        END IF;
        IF NOT EXISTS (SELECT FROM pg_timezone_names WHERE name = performance ->> 'timeZone') THEN
            RAISE EXCEPTION 'Unknown time zone %: use an IANA name such as Asia/Tbilisi', performance ->> 'timeZone';
        END IF;
        starts_local := (performance ->> 'startsAt')::timestamp;
        IF starts_local AT TIME ZONE (performance ->> 'timeZone') AT TIME ZONE (performance ->> 'timeZone') <> starts_local THEN
            RAISE EXCEPTION '% does not exist in %: clocks skip it when they change', performance ->> 'startsAt', performance ->> 'timeZone';
        END IF;
        IF starts_local AT TIME ZONE (performance ->> 'timeZone') <= now() THEN
            RAISE WARNING 'The performance on % is in the past, so buyers will not see it', performance ->> 'startsAt';
        END IF;

        performance_id := gen_random_uuid();
        INSERT INTO ticketing_performances (id, tenant_id, event_id, starts_at, time_zone, venue, currency)
        VALUES (
            performance_id, organizer_id, event_id,
            starts_local AT TIME ZONE (performance ->> 'timeZone'),
            performance ->> 'timeZone', performance ->> 'venue', performance ->> 'currency');

        IF coalesce(jsonb_array_length(performance -> 'ticketTypes'), 0) = 0 THEN
            RAISE EXCEPTION 'The performance on % needs at least one ticket type', performance ->> 'startsAt';
        END IF;

        -- Buyers see ticket types in the order of the file.
        FOR ticket_type, position_no IN SELECT * FROM jsonb_array_elements(performance -> 'ticketTypes') WITH ORDINALITY LOOP
            INSERT INTO ticketing_ticket_types (id, tenant_id, performance_id, name, price_minor, capacity, sort_order)
            VALUES (
                gen_random_uuid(), organizer_id, performance_id, ticket_type ->> 'name',
                (ticket_type ->> 'priceMinor')::bigint, (ticket_type ->> 'capacity')::int, position_no);
        END LOOP;
    END LOOP;

    FOR host_name IN SELECT host FROM tenant_domains WHERE tenant_id = organizer_id ORDER BY host LOOP
        RAISE NOTICE 'Published: % on host %, path /events/%', event ->> 'name', host_name, event ->> 'slug';
    END LOOP;
END
$$;

COMMIT;
