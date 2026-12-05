-- Online Journal schema (idempotent: safe to re-run in Supabase SQL Editor)
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- 1. Core Tables + CHECK Constraints
CREATE TABLE IF NOT EXISTS public.journals (
    id          uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id     uuid        NOT NULL DEFAULT auth.uid() REFERENCES auth.users(id) ON DELETE CASCADE,
    title       text        NOT NULL CHECK (char_length(trim(title)) BETWEEN 1 AND 80),
    description text        NOT NULL DEFAULT '' CHECK (char_length(description) <= 240),
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS public.entries (
    id           uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    journal_id   uuid        NOT NULL REFERENCES public.journals(id) ON DELETE CASCADE,
    user_id      uuid        NOT NULL DEFAULT auth.uid() REFERENCES auth.users(id) ON DELETE CASCADE,
    title        text        NOT NULL CHECK (char_length(trim(title)) BETWEEN 1 AND 120),
    content_html text        NOT NULL DEFAULT '' CHECK (char_length(content_html) <= 200000),
    word_count   integer     NOT NULL DEFAULT 0 CHECK (word_count >= 0),
    created_at   timestamptz NOT NULL DEFAULT now(),
    updated_at   timestamptz NOT NULL DEFAULT now(),
    deleted_at   timestamptz NULL
);

CREATE TABLE IF NOT EXISTS public.entry_photos (
    id           uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
    entry_id     uuid        NOT NULL REFERENCES public.entries(id) ON DELETE CASCADE,
    user_id      uuid        NOT NULL DEFAULT auth.uid() REFERENCES auth.users(id) ON DELETE CASCADE,
    storage_path text        NOT NULL UNIQUE CHECK (char_length(storage_path) BETWEEN 5 AND 500),
    file_name    text        NOT NULL CHECK (char_length(trim(file_name)) BETWEEN 1 AND 180),
    content_type text        NOT NULL CHECK (content_type IN ('image/jpeg', 'image/png', 'image/webp')),
    size_bytes   bigint      NOT NULL CHECK (size_bytes > 0 AND size_bytes <= 5242880),
    caption      text        NOT NULL DEFAULT '' CHECK (char_length(caption) <= 160),
    created_at   timestamptz NOT NULL DEFAULT now()
);

-- 2. Anti-backdating & ownership preservation triggers
CREATE OR REPLACE FUNCTION public.enforce_entry_timestamps()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        -- Force server timestamp and caller id on API inserts so streaks cannot be backdated.
        IF auth.uid() IS NOT NULL THEN
            NEW.user_id := auth.uid();
            NEW.created_at := now();
        END IF;
        NEW.updated_at := COALESCE(NEW.updated_at, now());
    ELSE
        NEW.user_id := OLD.user_id;
        NEW.created_at := OLD.created_at;
        NEW.updated_at := now();
    END IF;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_entries_timestamps ON public.entries;
CREATE TRIGGER trg_entries_timestamps
    BEFORE INSERT OR UPDATE ON public.entries
    FOR EACH ROW EXECUTE FUNCTION public.enforce_entry_timestamps();

CREATE OR REPLACE FUNCTION public.enforce_journal_timestamps()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    NEW.user_id := OLD.user_id;
    NEW.created_at := OLD.created_at;
    NEW.updated_at := now();
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_journals_timestamps ON public.journals;
CREATE TRIGGER trg_journals_timestamps
    BEFORE UPDATE ON public.journals
    FOR EACH ROW EXECUTE FUNCTION public.enforce_journal_timestamps();

-- 3. Indexes on filtered and sorted columns
CREATE INDEX IF NOT EXISTS idx_journals_user_updated
    ON public.journals (user_id, updated_at DESC);

CREATE INDEX IF NOT EXISTS idx_entries_journal_active
    ON public.entries (journal_id, created_at DESC)
    WHERE deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_entries_user_active
    ON public.entries (user_id, created_at DESC)
    WHERE deleted_at IS NULL;

CREATE INDEX IF NOT EXISTS idx_entries_user_deleted
    ON public.entries (user_id, deleted_at DESC)
    WHERE deleted_at IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_entry_photos_entry_created
    ON public.entry_photos (entry_id, created_at ASC);

CREATE INDEX IF NOT EXISTS idx_entry_photos_user
    ON public.entry_photos (user_id);

-- 4. Streak & Single-Request Dashboard Views (Asia/Manila UTC+8, RLS via security_invoker)
CREATE OR REPLACE VIEW public.user_streak_summary
WITH (security_invoker = true) AS
WITH daily AS (
    SELECT DISTINCT (e.created_at AT TIME ZONE 'Asia/Manila')::date AS d
    FROM public.entries e
    WHERE e.user_id = auth.uid()
      AND e.deleted_at IS NULL
),
islands AS (
    SELECT d, d - (ROW_NUMBER() OVER (ORDER BY d))::int AS grp
    FROM daily
),
runs AS (
    SELECT COUNT(*)::int AS run_len, MAX(d) AS run_end
    FROM islands
    GROUP BY grp
)
SELECT
    auth.uid() AS user_id,
    COALESCE((
        SELECT run_len
        FROM runs
        WHERE run_end >= ((now() AT TIME ZONE 'Asia/Manila')::date - 1)
        ORDER BY run_end DESC
        LIMIT 1
    ), 0) AS current_streak,
    COALESCE((SELECT MAX(run_len) FROM runs), 0) AS longest_streak,
    EXISTS (
        SELECT 1
        FROM daily
        WHERE d = (now() AT TIME ZONE 'Asia/Manila')::date
    ) AS wrote_today;

CREATE OR REPLACE VIEW public.journal_dashboard
WITH (security_invoker = true) AS
SELECT
    j.id,
    j.user_id,
    j.title,
    j.description,
    j.created_at,
    j.updated_at,
    COUNT(e.id)::int AS entry_count,
    MAX(e.created_at) AS last_entry_at,
    COALESCE(MAX(e.created_at), j.updated_at) AS last_activity_at,
    s.current_streak,
    s.longest_streak,
    s.wrote_today
FROM public.journals j
LEFT JOIN public.entries e
    ON e.journal_id = j.id
   AND e.deleted_at IS NULL
CROSS JOIN public.user_streak_summary s
GROUP BY
    j.id, j.user_id, j.title, j.description, j.created_at, j.updated_at,
    s.current_streak, s.longest_streak, s.wrote_today;

-- 4b. Username -> email lookup for username-only sign-in
CREATE OR REPLACE FUNCTION public.get_email_for_username(p_username text)
RETURNS text
LANGUAGE sql
SECURITY DEFINER
SET search_path = ''
AS $$
    SELECT u.email
    FROM auth.users u
    WHERE lower(u.raw_user_meta_data ->> 'username') = lower(trim(p_username))
    LIMIT 1;
$$;

REVOKE ALL ON FUNCTION public.get_email_for_username(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.get_email_for_username(text) TO anon, authenticated;

-- 5. Lock 1: Explicit GRANTs
REVOKE ALL ON public.journals, public.entries, public.entry_photos,
    public.user_streak_summary, public.journal_dashboard FROM anon, public;
GRANT USAGE ON SCHEMA public TO authenticated;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.journals, public.entries, public.entry_photos TO authenticated;
GRANT SELECT ON public.user_streak_summary, public.journal_dashboard TO authenticated;

-- 6. Lock 2: Row Level Security (RLS)
ALTER TABLE public.journals ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.entries ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.entry_photos ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS "journals_owner" ON public.journals;
CREATE POLICY "journals_owner" ON public.journals
    FOR ALL TO authenticated
    USING (auth.uid() = user_id)
    WITH CHECK (auth.uid() = user_id);

DROP POLICY IF EXISTS "entries_owner" ON public.entries;
CREATE POLICY "entries_owner" ON public.entries
    FOR ALL TO authenticated
    USING (auth.uid() = user_id)
    WITH CHECK (
        auth.uid() = user_id
        AND EXISTS (
            SELECT 1 FROM public.journals j
            WHERE j.id = journal_id AND j.user_id = auth.uid()
        )
    );

DROP POLICY IF EXISTS "photos_owner" ON public.entry_photos;
CREATE POLICY "photos_owner" ON public.entry_photos
    FOR ALL TO authenticated
    USING (auth.uid() = user_id)
    WITH CHECK (
        auth.uid() = user_id
        AND EXISTS (
            SELECT 1 FROM public.entries e
            WHERE e.id = entry_id AND e.user_id = auth.uid()
        )
    );

-- 7. Private Storage bucket + folder policies ({user_id}/{entry_id}/{photo_id}.{ext})
INSERT INTO storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
VALUES ('journal-photos', 'journal-photos', false, 5242880, ARRAY['image/jpeg', 'image/png', 'image/webp'])
ON CONFLICT (id) DO UPDATE
SET public = EXCLUDED.public,
    file_size_limit = EXCLUDED.file_size_limit,
    allowed_mime_types = EXCLUDED.allowed_mime_types;

DROP POLICY IF EXISTS "storage_photos_owner" ON storage.objects;
CREATE POLICY "storage_photos_owner" ON storage.objects
    FOR ALL TO authenticated
    USING (
        bucket_id = 'journal-photos'
        AND (storage.foldername(name))[1] = auth.uid()::text
    )
    WITH CHECK (
        bucket_id = 'journal-photos'
        AND (storage.foldername(name))[1] = auth.uid()::text
    );
