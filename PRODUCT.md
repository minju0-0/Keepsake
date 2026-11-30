# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

University computer science students (BSCS-3) and everyday personal writers organizing class logs, gratitude notes, travel dispatches, and daily reflections across laptops and mobile phones during both daylight study hours and late-night writing sessions.

## Product Purpose

Keepsake is a private multi-notebook journaling platform built in C# Blazor (.NET 8 Interactive Server), Tailwind CSS v4, and Supabase (Auth, Postgres with RLS, and private Storage). Writers create distinct notebooks, compose rich-text pages with headings, bold text, curated sizes and type voices, insert private photographs inline inside the journal body, maintain an unbroken daily streak in Asia/Manila (UTC+8), recover deleted entries from Recently deleted, and export individual entries or entire notebooks to PDF and Word (.docx).

## Positioning

A focused digital writing instrument crafted around real page alignment and inline photographic mounting: text snaps to a steady baseline grid, photographs upload straight into the page canvas via short-lived private signed URLs rather than a disconnected attachment box below the fold, timestamps lock server-side against streak backdating, and exports preserve typography and inline photo order without relying on external web editors.

## Operating Context

Authenticated Blazor Server web workspace running on desktop viewports (`1440px+`) and mobile phones (`390px`). Supports both light mode (daylight stationery workspace) and dark mode (low-light evening study workspace) via user toggle and OS preference. Readability and mobile touch ergonomics (`>= 44px` controls, no mobile input zoom) are daily operational requirements.

## Capabilities and Constraints

- Stack fixed by coursework: Blazor `.NET 8` Interactive Server render mode, Tailwind CSS v4 CLI (`Styles/app.css` -> `wwwroot/css/app.css`), Supabase C# client (`Supabase` + scoped per-user sessions), `HtmlSanitizer`, `QuestPDF` (`LicenseType.Community`), and `DocumentFormat.OpenXml`.
- Authentication uses username + password (`{username}@keepsake.app` internal mapping, no email confirmation flow). Every route except `/sign-in` and `/sign-up` requires a signed-in user.
- Dashboard loads paginated journal cards in a single view request (`journal_dashboard` with `.Range()`).
- Entries support inline photo insertion directly at the editor cursor or insertion point inside the writing canvas: if a new entry has not yet been saved, Keepsake auto-saves an initial draft first so the photo uploads to `{userId}/{entryId}/{photoId}.{ext}` in a private bucket and embeds with a hydrated signed URL. No base64 images are stored in Postgres; `content_html` keeps `data-photo-id` references sanitized on save and render.
- Exports (`.pdf` and `.docx`) preserve inline photo order relative to headings and paragraphs, falling back safely for any non-inline entry photos.
- Soft delete on `entries` (`deleted_at`) powers the recoverable `/trash` ("Recently deleted") view.
- Two security locks on all tables and storage (`GRANT` + Postgres RLS with `auth.uid()`).

## Brand Commitments

- Brand name: **Keepsake**.
- Original visual identity required: must not imitate `orglegacy` colors, pill sidebar, crimson/oxblood accents, or pill-dock aesthetic.
- Must look crafted by a human design team: zero AI slop, zero em-dashes, consistent inline SVG icon family, explicit empty/loading/error states, WCAG AA contrast across both light and dark modes, and plain sentence-case copy.

## Evidence on Hand

- Existing .NET 8 codebase (`Components/`, `Services/`, `Models/`, `Common/`, `Styles/`, `database/schema.sql`, `README.md`).
- Self-hosted font licenses/assets may be updated under `wwwroot/fonts/`.
- Sample SQL fixtures (`database/seed_sample.sql`) and live local Supabase project configuration in untracked `appsettings.Development.json`.

## Product Principles

1. **Immediate trust in the cursor:** Typing, formatting, and inserting media must never lose state or flash backward on Blazor Server roundtrips.
2. **Baseline discipline:** Ruled paper lines, paragraphs, headings, and mounted photographs share one mathematical vertical rhythm so text sits cleanly on the page.
3. **In-flow memory keeping:** Photographs live inside the narrative where the writer placed them, backed by private Storage signed URLs.
4. **Honest privacy:** Ownership rules, anti-backdating triggers, and recoverable deletion work silently without noise.

## Accessibility & Inclusion

- Light and dark theme contrast >= 4.5:1 for body, captions, and placeholders, and >= 3:1 for large headings and graphical borders.
- Minimum `44x44px` tap targets on interactive controls and `>= 16px` mobile form controls.
- Full keyboard access (`Escape` dialogs/drawers, visible `:focus-visible` outlines, `Ctrl/Cmd+S` save shortcut) and state-preserving `prefers-reduced-motion`.
