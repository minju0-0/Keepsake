-- Optional sample student data for Keepsake.
-- Run this in the Supabase SQL Editor AFTER signing up your first account in the app.
-- It picks your most recently created auth.users account and seeds 3 journals + 5 entries
-- across consecutive Asia/Manila days so the dashboard and streak tracker look realistic.

DO $$
DECLARE
    target_user uuid;
    j_school    uuid := gen_random_uuid();
    j_gratitude uuid := gen_random_uuid();
    j_travel    uuid := gen_random_uuid();
    today_mnl   timestamptz := (date_trunc('day', now() AT TIME ZONE 'Asia/Manila') + interval '19 hours') AT TIME ZONE 'Asia/Manila';
BEGIN
    SELECT id INTO target_user FROM auth.users ORDER BY created_at DESC LIMIT 1;
    IF target_user IS NULL THEN
        RAISE EXCEPTION 'Sign up at least one account in Keepsake before running seed_sample.sql.';
    END IF;

    INSERT INTO public.journals (id, user_id, title, description, created_at, updated_at)
    VALUES
        (j_school, target_user, 'CSIT321 & Lab Notes', 'Architecture notes, bug postmortems, and class reflections.', today_mnl - interval '4 days', today_mnl),
        (j_gratitude, target_user, 'Evening Gratitude', 'Three quiet things worth remembering before sleep.', today_mnl - interval '3 days', today_mnl - interval '1 day'),
        (j_travel, target_user, 'Weekend Walks', 'Neighborhood spots, coffee runs, and short Cebu day trips.', today_mnl - interval '2 days', today_mnl - interval '2 days');

    INSERT INTO public.entries (journal_id, user_id, title, content_html, word_count, created_at, updated_at)
    VALUES
        (
            j_school,
            target_user,
            'Scoped Supabase Clients in Blazor Server',
            '<h1>Why singleton clients break auth</h1><p>A singleton client shares one JWT across every SignalR circuit. Moving <strong>AddSupabase</strong> to scoped lifetime isolates each student session so Row Level Security applies cleanly per user.</p>',
            34,
            today_mnl - interval '3 days',
            today_mnl - interval '3 days'
        ),
        (
            j_travel,
            target_user,
            'Late afternoon walk around IT Park',
            '<h2>After lab dismissal</h2><p>Took the long way back before the rain started. Kept notes in <span style="font-family: Newsreader, Georgia, serif;">serif type</span> while waiting for the jeepney.</p>',
            26,
            today_mnl - interval '2 days',
            today_mnl - interval '2 days'
        ),
        (
            j_gratitude,
            target_user,
            'Small wins before finals week',
            '<p>Grateful for <strong>clear requirements</strong>, working Postgres RLS policies on the first run, and hot pandesal before 8 AM class.</p>',
            21,
            today_mnl - interval '1 day',
            today_mnl - interval '1 day'
        ),
        (
            j_school,
            target_user,
            'PDF and Word export check',
            '<h2>Formatting preserved</h2><p>Verified that headings, <strong>bold emphasis</strong>, and <span style="font-size: 22px;">larger callout text</span> convert cleanly without needing a headless browser.</p>',
            21,
            today_mnl,
            today_mnl
        );
END $$;
