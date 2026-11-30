# Keepsake — Implementation Plan (`PLAN.md`)

## 1. Requirements, Assumptions & Settled Ambiguities

Build a personal online journaling platform in **Blazor (.NET 8, Interactive Server)** using **Tailwind CSS v4** (CLI + MSBuild target matching SlowBurn) and **Supabase** (Postgres + Auth + Private Storage via `Supabase` C# SDK; no EF Core, no custom REST API). Every route except Sign In and Sign Up requires a signed-in user; every user only accesses their own data.

**Proposed Defaults for Ambiguities:**
- **Streak scope:** **One streak per user** across all active (`deleted_at IS NULL`) entries. Writing in any journal sustains the daily habit.
- **Definition of a "day":** **`Asia/Manila` (UTC+8)** local calendar date (`(created_at AT TIME ZONE 'Asia/Manila')::date`). Counts at most once per day; breaks only after a **full** missed local day (if you wrote yesterday but not yet today, your streak stays alive until 23:59 UTC+8 today).
- **"Multiple journals at once":** **One user owning many journals** (create, rename, delete), each holding many entries—not simultaneous split-pane editors.
- **Backdating entries:** **Disallowed.** `created_at` is assigned by Postgres (`now()`) on insert and locked by a trigger on update so edits update `updated_at` without faking streaks. Restoring a soft-deleted entry restores its original day into the streak.
- **Export scope:** **Single entry** and **whole journal** (PDF + `.docx`), preserving headings, bold, font sizes, font families, and photos. Exporting all journals combined is out of scope.
- **Save & delete rules:** Manual **Save** + `Ctrl/Cmd+S` with an `isSaving` lock (disables Save while in flight). Soft delete (`deleted_at`) applies only to `entries` (with `/trash` restore); `journals` uses hard delete with confirmation.

---

## 2. Architecture

**Click Flow (`Browser -> Blazor -> Service -> Supabase -> Back`):**
1. User triggers an action in the browser (e.g., Save entry), sent over the **SignalR** WebSocket circuit to Blazor Server.
2. Component validates `EditForm` (`DataAnnotations`), sets `isBusy = true`, and invokes a scoped service (e.g., `IEntryService`).
3. Service sanitizes HTML (`HtmlSanitizer`), uploads/signs photos or queries Supabase through the circuit-scoped `Supabase.Client` (attaching the user's `Bearer` JWT).
4. Supabase verifies the JWT, enforces `GRANT` + **RLS (`auth.uid()`)** + SQL `CHECK` constraints, and returns rows/signed URLs.
5. Service maps `BaseModel` records (`Models/Records`) to domain entities (`Models/Entities`), and Blazor pushes the minimal DOM diff back over SignalR.

**Server vs. Browser & Per-User Session Isolation:**
- **Browser:** Renders Tailwind UI, runs SignalR, executes minimal `wwwroot/js/site.js` (`contenteditable` toolbar + Blob file download), and stores Data-Protection-encrypted tokens via `ProtectedLocalStorage`.
- **Server (.NET 8):** Runs components, validation, HTML sanitization (on save and render), Supabase queries, photo validation, and PDF/Word export. Supabase URL + **anon key** live in `dotnet user-secrets` or untracked `appsettings.Development.json` (with `appsettings.Example.json` committed); no secret key is ever used or sent to the browser, and you run `database/schema.sql` directly in your Supabase SQL Editor.
- **Fixing SlowBurn's Singleton:** Instead of a static/singleton client, `builder.Services.AddSupabase(...)` registers `Supabase.Client` as **Scoped** (isolated per SignalR circuit, with pooled `IHttpClientFactory` handlers). `AuthService` persists `(AccessToken, RefreshToken)` in `ProtectedLocalStorage` and `AuthGuard` restores them via `Auth.SetSession(...)` on reconnect/refresh (`InteractiveServerRenderMode(prerender: false)` + `AddCascadingAuthenticationState`).

---

## 3. Database (`database/schema.sql`, idempotent & re-runnable)

```sql
CREATE EXTENSION IF NOT EXISTS pgcrypto;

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

-- Prevent backdating created_at or reassigning ownership via API
CREATE OR REPLACE FUNCTION public.enforce_entry_timestamps() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF auth.uid() IS NOT NULL THEN NEW.user_id := auth.uid(); NEW.created_at := now(); END IF;
        NEW.updated_at := COALESCE(NEW.updated_at, now());
    ELSE
        NEW.user_id := OLD.user_id; NEW.created_at := OLD.created_at; NEW.updated_at := now();
    END IF;
    RETURN NEW;
END; $$;
DROP TRIGGER IF EXISTS trg_entries_timestamps ON public.entries;
CREATE TRIGGER trg_entries_timestamps BEFORE INSERT OR UPDATE ON public.entries
    FOR EACH ROW EXECUTE FUNCTION public.enforce_entry_timestamps();

CREATE OR REPLACE FUNCTION public.enforce_journal_timestamps() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN NEW.user_id := OLD.user_id; NEW.created_at := OLD.created_at; NEW.updated_at := now(); RETURN NEW; END; $$;
DROP TRIGGER IF EXISTS trg_journals_timestamps ON public.journals;
CREATE TRIGGER trg_journals_timestamps BEFORE UPDATE ON public.journals
    FOR EACH ROW EXECUTE FUNCTION public.enforce_journal_timestamps();

-- Indexes for filtering & sorting
CREATE INDEX IF NOT EXISTS idx_journals_user_updated      ON public.journals (user_id, updated_at DESC);
CREATE INDEX IF NOT EXISTS idx_entries_journal_active     ON public.entries (journal_id, created_at DESC) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS idx_entries_user_active        ON public.entries (user_id, created_at DESC) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS idx_entries_user_deleted       ON public.entries (user_id, deleted_at DESC) WHERE deleted_at IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_entry_photos_entry_created ON public.entry_photos (entry_id, created_at ASC);
CREATE INDEX IF NOT EXISTS idx_entry_photos_user          ON public.entry_photos (user_id);

-- Streak & Dashboard Views (Asia/Manila UTC+8, RLS-enforced via security_invoker)
CREATE OR REPLACE VIEW public.user_streak_summary WITH (security_invoker = true) AS
WITH daily AS (
    SELECT DISTINCT (e.created_at AT TIME ZONE 'Asia/Manila')::date AS d
    FROM public.entries e WHERE e.user_id = auth.uid() AND e.deleted_at IS NULL
), islands AS (
    SELECT d, d - (ROW_NUMBER() OVER (ORDER BY d))::int AS grp FROM daily
), runs AS (
    SELECT COUNT(*)::int AS run_len, MAX(d) AS run_end FROM islands GROUP BY grp
)
SELECT auth.uid() AS user_id,
    COALESCE((SELECT run_len FROM runs WHERE run_end >= ((now() AT TIME ZONE 'Asia/Manila')::date - 1) ORDER BY run_end DESC LIMIT 1), 0) AS current_streak,
    COALESCE((SELECT MAX(run_len) FROM runs), 0) AS longest_streak,
    EXISTS (SELECT 1 FROM daily WHERE d = (now() AT TIME ZONE 'Asia/Manila')::date) AS wrote_today;

CREATE OR REPLACE VIEW public.journal_dashboard WITH (security_invoker = true) AS
SELECT j.id, j.user_id, j.title, j.description, j.created_at, j.updated_at,
       COUNT(e.id)::int AS entry_count, MAX(e.created_at) AS last_entry_at,
       COALESCE(MAX(e.created_at), j.updated_at) AS last_activity_at,
       s.current_streak, s.longest_streak, s.wrote_today
FROM public.journals j
LEFT JOIN public.entries e ON e.journal_id = j.id AND e.deleted_at IS NULL
CROSS JOIN public.user_streak_summary s
GROUP BY j.id, j.user_id, j.title, j.description, j.created_at, j.updated_at, s.current_streak, s.longest_streak, s.wrote_today;

-- Lock 1: GRANTs + Lock 2: RLS Policies
REVOKE ALL ON public.journals, public.entries, public.entry_photos, public.user_streak_summary, public.journal_dashboard FROM anon, public;
GRANT USAGE ON SCHEMA public TO authenticated;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.journals, public.entries, public.entry_photos TO authenticated;
GRANT SELECT ON public.user_streak_summary, public.journal_dashboard TO authenticated;

ALTER TABLE public.journals ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.entries ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.entry_photos ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS "journals_owner" ON public.journals;
CREATE POLICY "journals_owner" ON public.journals FOR ALL TO authenticated
    USING (auth.uid() = user_id) WITH CHECK (auth.uid() = user_id);

DROP POLICY IF EXISTS "entries_owner" ON public.entries;
CREATE POLICY "entries_owner" ON public.entries FOR ALL TO authenticated
    USING (auth.uid() = user_id)
    WITH CHECK (auth.uid() = user_id AND EXISTS (SELECT 1 FROM public.journals j WHERE j.id = journal_id AND j.user_id = auth.uid()));

DROP POLICY IF EXISTS "photos_owner" ON public.entry_photos;
CREATE POLICY "photos_owner" ON public.entry_photos FOR ALL TO authenticated
    USING (auth.uid() = user_id)
    WITH CHECK (auth.uid() = user_id AND EXISTS (SELECT 1 FROM public.entries e WHERE e.id = entry_id AND e.user_id = auth.uid()));

-- Private Storage bucket + folder policies ({user_id}/{entry_id}/{photo_id}.{ext})
INSERT INTO storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
VALUES ('journal-photos', 'journal-photos', false, 5242880, ARRAY['image/jpeg', 'image/png', 'image/webp'])
ON CONFLICT (id) DO UPDATE SET public = EXCLUDED.public, file_size_limit = EXCLUDED.file_size_limit, allowed_mime_types = EXCLUDED.allowed_mime_types;

DROP POLICY IF EXISTS "storage_photos_owner" ON storage.objects;
CREATE POLICY "storage_photos_owner" ON storage.objects FOR ALL TO authenticated
    USING (bucket_id = 'journal-photos' AND (storage.foldername(name))[1] = auth.uid()::text)
    WITH CHECK (bucket_id = 'journal-photos' AND (storage.foldername(name))[1] = auth.uid()::text);
```

---

## 4. Folder Structure & Service Interfaces

- **Root:** `Keepsake.csproj`, `package.json`, `Program.cs`, `appsettings.json`, `appsettings.Example.json`, `.gitignore`, `database/schema.sql`, `Styles/app.css`, `wwwroot/{css/app.css,js/site.js}`, `README.md`.
- **Common/:** `Formatters.cs` (Asia/Manila dates, word count, sizes, `Labels.On`), `HtmlContentHelper.cs` (`HtmlSanitizer` whitelist: `p,br,strong,b,h1,h2,span[style]` + text preview).
- **Models/:** `Entities/` (`Journal`, `JournalCard`, `Entry`, `EntryPhoto`, `StreakSummary`), `Records/` (`BaseModel` classes for tables + views), `Forms/` (`SignInForm`, `SignUpForm`, `JournalForm`, `EntryForm` with `DataAnnotations`).
- **Services/:** `SupabaseAuthStateProvider` + 6 scoped services (`IAuthService`, `IJournalService`, `IEntryService`, `IPhotoService`, `IStreakService`, `IExportService`).
- **Components/:** `App.razor`, `Routes.razor`, `_Imports.razor`; `Layout/` (`MainLayout`, `NavMenu`, `AuthGuard`); `Shared/` (`Icons`, `JournalCardItem`, `RichTextEditor`, `PhotoGallery`, `StatusBanner`, `ConfirmDialog`, `EmptyState`); `Pages/` (`SignIn`, `SignUp`, `Dashboard`, `JournalDetail`, `EntryEditor`, `RecentlyDeleted`).

```csharp
public interface IAuthService {
    event Action? Changed; UserSession? CurrentUser { get; }
    Task<bool> EnsureInitializedAsync();
    Task<ServiceResult> SignUpAsync(SignUpForm form);
    Task<ServiceResult> SignInAsync(SignInForm form);
    Task SignOutAsync();
}
public interface IJournalService {
    Task<ServiceResult<PagedResult<JournalCard>>> GetDashboardAsync(int page, int pageSize); // ONE Range() query
    Task<ServiceResult<Journal>> GetByIdAsync(Guid journalId);
    Task<ServiceResult<Journal>> CreateAsync(JournalForm form);
    Task<ServiceResult<Journal>> RenameAsync(Guid journalId, JournalForm form);
    Task<ServiceResult> DeleteAsync(Guid journalId);
}
public interface IEntryService {
    Task<ServiceResult<PagedResult<Entry>>> GetByJournalAsync(Guid journalId, int page, int pageSize);
    Task<ServiceResult<Entry>> GetByIdAsync(Guid entryId);
    Task<ServiceResult<Entry>> SaveAsync(Guid journalId, Guid? entryId, EntryForm form);
    Task<ServiceResult> SoftDeleteAsync(Guid entryId);
    Task<ServiceResult<List<Entry>>> GetDeletedAsync(int page, int pageSize);
    Task<ServiceResult> RestoreAsync(Guid entryId);
    Task<ServiceResult> PermanentDeleteAsync(Guid entryId);
}
public interface IPhotoService {
    Task<ServiceResult<List<EntryPhoto>>> GetForEntryAsync(Guid entryId);
    Task<ServiceResult<EntryPhoto>> UploadAsync(Guid entryId, IBrowserFile file, string caption);
    Task<ServiceResult> DeleteAsync(EntryPhoto photo);
    Task<ServiceResult<byte[]>> DownloadBytesAsync(string storagePath);
}
public interface IStreakService { Task<ServiceResult<StreakSummary>> GetSummaryAsync(); }
public interface IExportService {
    Task<ServiceResult<ExportFile>> ExportEntryPdfAsync(Guid entryId);
    Task<ServiceResult<ExportFile>> ExportEntryDocxAsync(Guid entryId);
    Task<ServiceResult<ExportFile>> ExportJournalPdfAsync(Guid journalId);
    Task<ServiceResult<ExportFile>> ExportJournalDocxAsync(Guid journalId);
}
```

---

## 5. Route Map & Wireframes

Routes: `/sign-in` (`SignIn`), `/sign-up` (`SignUp`) [Public]; `/` (`Dashboard`), `/journals/{JournalId:guid}` (`JournalDetail`), `/journals/{JournalId:guid}/entries/new` & `/entries/{EntryId:guid}` (`EntryEditor`), `/trash` (`RecentlyDeleted`) [Protected].

```
[/sign-in | /sign-up]           [/ Dashboard]                              [/journals/{id}]
+------------------------+      +------------------------------------+     +----------------------------------+
| Brand       [Sign up]  |      | Brand  Journals  Trash  [Sign out] |     | <- Dashboard  School             |
| Sign in                |      | Current: 4d | Best: 9d [+ Journal] |     | [Rename][PDF][DOCX][Delete]      |
| [Email               ] |      | +--------------+ +--------------+  |     | [+ New entry]                    |
| [Password            ] |      | | School       | | Gratitude    |  |     | Nov 25 · Lab notes · 2 photos    |
| [ Sign in (44px)     ] |      | | 12 entries   | | 8 entries    |  |     | Nov 24 · Algorithms · 0 photos   |
+------------------------+      | +--------------+ +--------------+  |     +----------------------------------+
                                | [< Prev]   Page 1   [Next >]       |
[/trash]                        +------------------------------------+     [/entries/{id} Editor]
+------------------------------------+                                     +----------------------------------+
| Entry · Deleted Nov 24 [Restore][X]|                                     | <- School  Saved  [PDF][DOCX][X] |
+------------------------------------+                                     | [B] [H1] [H2] [Body] [Size] [Font]|
                                                                           | Entry title...                   |
                                                                           | Calm 65ch writing column (18px)  |
                                                                           | [Photos + Add]           [Save]  |
                                                                           +----------------------------------+
```

---

## 6. Design Direction

1. **Option A — "Swiss Field Notes" (Archival Grid & Cobalt Ink) [RECOMMENDED]:** Paper `#F8F9FA`, surface `#FFFFFF`, border `#D5DBE3`, muted `#525E6E`, ink `#161B22`, brand Cobalt `#1D4ED8` (hover `#1E40AF`), semantics Green `#15803D` / Ochre `#B45309` / Crimson `#B91C1C`. Headings in `Newsreader` (`Georgia` fallback), UI & 18px/1.6 entry body in `Inter` (`system-ui`). Crisp 1px hairlines, subtle 24px dot-grid only in headers, calm daylight legibility.
2. **Option B — "Night Desk" (Deep Slate & Terracotta Lamp):** Desk `#111418`, surface `#191E24`, border `#2B333E`, muted `#9CA7B5`, text `#EEF1F5`, brand Terracotta `#E07A2B`. `Fraunces` + `Plus Jakarta Sans`. Built for low-glare evening writing.
3. **Option C — "Botanical Press" (Linen White & Deep Pine):** Linen `#FCFCFA`, sage surface `#F2F5F2`, border `#D3DDD4`, ink `#141A15`, brand Pine `#1B5E3C`. `Source Serif 4` + `IBM Plex Sans`. Sharp 4px corners, monograph restraint.

---

## 7. Export Libraries, Build Phases, Test Checklist & Risks

**Export Libraries:** `QuestPDF` (Community License — free for students, individuals, academic projects, and <\$1M revenue) for PDF; `DocumentFormat.OpenXml` (MIT License) for `.docx`; `HtmlSanitizer` + its `AngleSharp` dependency (both MIT) to sanitize and walk DOM nodes cleanly into PDF/Word runs with embedded photo bytes.

**Build Phases:** (1) Schema + Auth (`appsettings.Example.json` + `appsettings.Development.json`/`dotnet user-secrets` + `schema.sql`) -> (2) Journals + Dashboard (`Range`) -> (3) Editor + Entries + `/trash` -> (4) Private Photos + Signed URLs -> (5) DB Streak Tracker -> (6) PDF/DOCX Export -> (7) Mobile/WCAG/Motion polish + Sample seed + `README.md` + Demo script.

**Test Checklist & Key Risks:**
- **Verify:** 2-user RLS isolation; anonymous redirect to `/sign-in`; XSS stripping (`<script>`, `onerror=`); double-Save click lock; >5 MB / invalid MIME rejection; UTC+8 streak rollover & Trash restore recalculation; PDF/`.docx` formatting + photos.
- **Risks:** SSR/`ProtectedLocalStorage` race (solved via `prerender: false` + `AuthGuard`); `contenteditable` cursor jumps (solved by syncing HTML on toolbar/Save, not every keystroke); signed URL expiry during export (solved by downloading image bytes server-side).

---
**Awaiting your approval before writing any code:**
1. Which art direction do you prefer (**Option A — Swiss Field Notes** recommended, B, or C)?
2. Do you approve the settled defaults in Section 1?
