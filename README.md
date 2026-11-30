# Keepsake — Personal Online Journal

Keepsake is a private online journaling platform built with **Blazor (.NET 8, Interactive Server)**, **Tailwind CSS v4**, and **Supabase** (Postgres, Auth, and Private Storage via the Supabase C# SDK — no EF Core and no custom REST API).

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js 20+](https://nodejs.org/) (used by the Tailwind CSS v4 CLI build target)
- A [Supabase](https://supabase.com) project

## Setup & Run

1. **Create the database schema**
   Open your Supabase project → **SQL Editor**, paste [database/schema.sql](database/schema.sql), and run it. It is idempotent and safe to re-run.
   - **Required for username + password login:** In Supabase **Authentication → Sign In / Providers → Email**, disable **Confirm email** and click **Save** so username accounts sign in immediately without waiting for email verification.

2. **Configure Supabase credentials (never commit secrets)**
   Copy [appsettings.Example.json](appsettings.Example.json) to `appsettings.Development.json` (already listed in `.gitignore`) and fill in your Supabase URL and publishable/anon key:
   ```json
   {
     "Supabase": {
       "Url": "https://your-project-ref.supabase.co",
       "AnonKey": "sb_publishable_your_publishable_or_anon_key"
     }
   }
   ```
   Alternatively, use `dotnet user-secrets`:
   ```bash
   dotnet user-secrets set "Supabase:Url" "https://your-project-ref.supabase.co"
   dotnet user-secrets set "Supabase:AnonKey" "sb_publishable_your_publishable_or_anon_key"
   ```

3. **Build CSS and run the app**
   ```bash
   npm install
   npm run build:css
   dotnet run
   ```
   *(Optional)* After signing up your first account in the app, you can run [database/seed_sample.sql](database/seed_sample.sql) in the Supabase SQL Editor to populate realistic student journals and a multi-day streak.

## Architecture Overview

```
Browser (Razor DOM + Blazor SignalR + site.js selection/download + encrypted ProtectedLocalStorage)
   │
   │  UI events over SignalR WebSocket circuit
   ▼
ASP.NET Core / Blazor Server (.NET 8 Interactive Server)
   ├── AuthGuard + SupabaseAuthStateProvider (per-circuit auth gate)
   ├── Scoped Supabase.Client (via AddSupabase -> isolated JWT per user circuit)
   ├── Services (AuthService, JournalService, EntryService, PhotoService, StreakService, ExportService)
   │     ├── HtmlSanitizer + AngleSharp (whitelist sanitization on save & render + DOM walk for export)
   │     └── QuestPDF (Community) + DocumentFormat.OpenXml (MIT) for server-side PDF / .docx export
   ▼
Supabase ("Route C" — verified Bearer JWT on every call)
   ├── GoTrue Auth (Sign up / Sign in / Sign out / Refresh)
   ├── PostgREST + Postgres (GRANT + RLS auth.uid() + CHECK constraints + Asia/Manila streak/dashboard views)
   └── Private Storage Bucket (`journal-photos`, folder-scoped RLS `{user_id}/{entry_id}/{photo_id}.{ext}`, signed URLs)
```

## Why `entries` Uses Soft Delete (`deleted_at`)

Personal journal entries are irreplaceable, so deleting an entry sets a `deleted_at` timestamp instead of immediately removing the database row and Storage photos. This gives users a safety net in **Recently deleted** (`/trash`) where mistaken deletions can be restored in one click without breaking streak history. Keeping active queries fast only requires a partial index (`WHERE deleted_at IS NULL`) and a matching filter before `Get()`. When an entry is permanently deleted from `/trash`, Keepsake removes its Storage files first and then deletes the row.

## Known Limitations

- **Single-editor workflow:** Saving is explicit (**Save entry**) with an in-flight lock rather than real-time multi-tab collaborative editing.
- **Signed photo URL lifetime:** Private photo URLs expire after 1 hour (`3600s`) and are refreshed whenever the entry page loads.
- **Whole-journal exports:** Exporting a journal downloads its attached photos sequentially on the server before building the `.pdf` or `.docx`, so very photo-heavy journals take a few seconds.
- **Licensing note:** PDF export uses `QuestPDF` under `LicenseType.Community` (free for students, individuals, academic institutions, and organizations under $1M USD annual revenue).

## Demo Script (5 Minutes)

1. **Auth & isolation:** Open `/` signed out → redirected to `/sign-in`. Create an account on `/sign-up` (or sign in) → lands on `/` Dashboard.
2. **Journals & pagination:** Click **New journal**, create `"School"`, `"Gratitude"`, and `"Travel"`. Confirm each card shows title, entry count, last entry date, and streak in one query.
3. **Rich text + photos:** Open `"School"` → **New entry** → type a title, apply **H1**, **Bold**, font size, and font family → click **Create entry** → attach a JPEG/PNG/WebP photo under **Photos** and verify it renders via a signed URL.
4. **Streak tracker:** Return to `/` → verify the current streak and **Checked in today** (`Asia/Manila` UTC+8) indicator updated in the database view.
5. **Export:** Open the entry (or journal) and click **PDF** and **Word** → open both downloaded files to verify headings, bold text, font sizes, and the embedded photo.
6. **Soft delete & restore:** Delete the entry → verify it disappears from the journal → open **Recently deleted** (`/trash`), click **Restore**, and confirm both the entry and streak return.
