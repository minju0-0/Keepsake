---
name: Keepsake
description: Paper & Ink tactile notebook design system for personal journaling
colors:
  desk-linen: "#EDE5D5"
  paper-cream: "#FAF6EE"
  paper-raised: "#FFFDF8"
  ink-charcoal: "#241E17"
  ink-soft: "#5D5346"
  hairline-border: "#DDD3C0"
  control-border: "#847765"
  prussian-accent: "#2B4C74"
  accent-paper-ink: "#FCF9F2"
  sage-success: "#2D6A4F"
  brick-danger: "#A33F16"
  danger-wash: "#F9EAE3"
  dark-desk: "#000000"
  dark-paper: "#0A0A09"
  dark-paper-raised: "#141412"
  dark-ink: "#F8F3E8"
  dark-ink-soft: "#C9C0B1"
  dark-accent: "#9CC0EB"
  dark-accent-ink: "#060B12"
  dark-sage: "#8AD4B4"
  dark-danger: "#F5976E"
typography:
  display:
    fontFamily: "Fraunces, Georgia, serif"
    fontSize: "2.25rem"
    fontWeight: 600
    lineHeight: 1.15
    letterSpacing: "-0.01em"
  headline:
    fontFamily: "Fraunces, Georgia, serif"
    fontSize: "1.75rem"
    fontWeight: 600
    lineHeight: 1.15
    letterSpacing: "-0.01em"
  title:
    fontFamily: "Fraunces, Georgia, serif"
    fontSize: "1.375rem"
    fontWeight: 600
    lineHeight: 1.25
  body:
    fontFamily: "Hanken Grotesk, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 400
    lineHeight: 1.6
  prose:
    fontFamily: "Literata, Georgia, serif"
    fontSize: "1.125rem"
    fontWeight: 400
    lineHeight: 1.778
  mono:
    fontFamily: "Courier Prime, ui-monospace, Menlo, monospace"
    fontSize: "0.875rem"
    fontWeight: 400
    lineHeight: 1.4
  handwritten:
    fontFamily: "Caveat, cursive"
    fontSize: "1.125rem"
    fontWeight: 400
    lineHeight: 1.778
rounded:
  paper: "4px"
  control: "6px"
  modal: "8px"
  sheet: "16px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "16px"
  lg: "24px"
  line-mobile: "28px"
  line-desktop: "32px"
components:
  button-primary:
    backgroundColor: "{colors.prussian-accent}"
    textColor: "{colors.accent-paper-ink}"
    rounded: "{rounded.control}"
    padding: "0 16px"
    height: "44px"
  button-primary-hover:
    backgroundColor: "{colors.prussian-hover}"
    textColor: "{colors.accent-paper-ink}"
  button-secondary:
    backgroundColor: "{colors.paper-raised}"
    textColor: "{colors.ink-charcoal}"
    rounded: "{rounded.control}"
    padding: "0 16px"
    height: "44px"
  field-input:
    backgroundColor: "{colors.paper-sunk}"
    textColor: "{colors.ink-charcoal}"
    rounded: "{rounded.control}"
    padding: "10px 14px"
    height: "44px"
  index-tab:
    backgroundColor: "{colors.paper-cream}"
    textColor: "{colors.ink-charcoal}"
    padding: "8px 16px"
    height: "44px"
---

# Design System: Keepsake

## Overview

**Creative North Star: "Paper & Ink"**

Paper & Ink treats Keepsake as a cloth-bound linen and ruled-paper notebook resting on a warm study desk. Content lives on textured warm cream rag paper in daylight (`Day desk`) and warms into lamp-lit charcoal stationery at night (`Night desk`), keeping every interactive affordance quiet and deliberate.

Navigation travels through rectangular top index tabs sharing the paper ground below, notebooks appear as portrait cloth covers with stitched spines and elastic straps, streaks stamp onto small-square graph paper, and writing snaps cleanly onto continuous 32px desktop / 28px mobile notebook lines.

**Key Characteristics:**
- Warm Day desk linen (`#E9E1D1` / `#F8F3E8`) paired with Night desk warm charcoal (`#161412` / `#211E1A`).
- Fountain-pen Prussian blue action ink (`#25476E` light / `#8FB1DB` dark) paired with marigold highlights and brick-orange destructive accents.
- Crisp rectangular geometry (`4px` paper cards, `6px` buttons and inputs, `8px` desktop modals, `16px` top mobile sheets) with zero pill buttons.
- `Fraunces` display headings (`SOFT 50`, `WONK 0`), `Instrument Sans` UI copy, `Literata` serif prose, plus `Caveat` and `Courier Prime` editor voices.

## Colors

All colors resolve through runtime CSS variables on `:root` and `:root[data-theme="dark"]` (plus `@media (prefers-color-scheme: dark)` when mode is `system`) and pass WCAG 2.2 AA (`>= 4.5:1` text, `>= 3.0:1` borders and UI components).

### Primary
- **Prussian Blue Ink** (`#25476E` light / `#8FB1DB` dark): Primary buttons, inline active underlines, bookmark brand emblem, active focus rings, and completed streak stamps.
- **Accent Wash** (`#E5EDF4` light / `rgb(143 177 219 / 0.18)` dark): Soft tint behind toggled Lines controls and accent panels.

### Secondary
- **Marigold Highlight** (`#F0C65A` light / `#E4B94E` dark): Highlighter swipe behind the active streak number, index-card modal top stripe, washi tape detail, and unsaved dot.

### Neutral
- **Linen Desk** (`#E9E1D1` light / `#161412` dark): Desk backdrop behind centered paper container.
- **Paper & Raised Paper** (`#F8F3E8`, `#FCF9F1` light / `#211E1A`, `#2A2622` dark): Active tab surface, notebook pages, cards, and modals carrying subtle SVG paper grain (`3.5-4.5%`).
- **Sunk Input Well** (`#F0E9D9` light / `#1B1815` dark): Recessed inputs and secondary hover wells.
- **Ink & Soft Ink** (`#231F1A`, `#5E564A` light / `#EEE7D8`, `#B0A692` dark): Primary headings/body and muted metadata (`>= 5.5:1` / `>= 6.2:1` verified).
- **Hairline & Control Border** (`#CFC4AE`, `#8A7E6A` light / `#4A4339`, `#857A69` dark): Hairline card edges and `>= 3.29:1` accessible button/input borders.

### Semantic
- **Botanical Sage** (`#4A6349` light / `#9DB89B` dark): Checked-in streak status, saved stamp, and success alerts.
- **Brick Danger** (`#A33F16` light / `#F08A5D` dark): Permanent deletion controls and inline validation messages (`>= 5.2:1`).

### Named Rules
**The Paper-and-Ink Contrast Rule.** Subtle borders (`#CFC4AE` / `#4A4339`) separate passive paper sheets, while every interactive field, secondary button, and focus indicator uses strong borders (`>= 3.29:1`) and text passes `>= 4.5:1` in both Day and Night desk themes.

## Typography

**Display Font:** `Fraunces` (variable `SOFT 50`, `WONK 0`)
**UI & Body Font:** `Instrument Sans` (400 / 500 / 600 / 700)
**Editor Voices:** `Literata` (Serif), `Instrument Sans` (Sans), `Caveat` (Handwritten), `Courier Prime` (Typewriter)

### Hierarchy
- **Display** (`2.25rem` / `36px` to `4rem` / `64px`, `Fraunces`, `1.15` leading): Greeting headers and large streak numeral (`tabular-nums`).
- **Headline** (`1.75rem`, `Fraunces`, `1.15` leading): Auth headings and entry titles.
- **Title** (`1.375rem`, `Fraunces`, `1.25` leading): Journal table-of-contents titles and notebook label titles.
- **Body** (`1rem` / `16px`, `Instrument Sans`, `1.6` leading): Forms, descriptions, alerts, and navigation labels.
- **Meta Caps** (`0.875rem`, `all-small-caps`, `0.06em` tracking, `tabular-nums`): Dates, entry counts, weekday stamps, and streak metrics.

### Named Rules
**The Baseline-Locked Page Rule.** Within `.writing-paper.is-ruled`, `--line` steps cleanly at `32px` on desktop (`28px` mobile), matching paragraph/heading heights and `calc(var(--line) * 10)` inline mounted photo figures.

## Layout

Centered `1180px` desk book sheet on desktop with connected top index tabs; flat full-width `48px` mobile bottom tab bar (`env(safe-area-inset-bottom)`); `760px` centered single-sheet writing workspace with mobile bottom pencil-case toolbar; responsive cloth notebook cover grid collapsing `3 -> 2 -> 1` cleanly without horizontal overflow.

## Elevation & Depth

Warm-tinted two-layer paper shadows (`--shadow-paper`, `--shadow-lift`) paired with `2px/5px` stacked-page edge slivers (`--shadow-stack`) on cloth notebooks and desktop editor sheets. Zero pure black shadows, blur glassmorphism, or neon glows.

## Shapes

Sharp stationery geometry: `4px` paper sheets and photo frames, `6px` buttons/inputs/popovers, `8px` desktop modals, `16px` top corners on mobile bottom sheets, `6px 6px 0 0` top-rounded index tabs, and circular ink-stamp week indicators.

## Components

### Buttons
- Primary Prussian ink pill-free `6px` rectangular controls (`44px` min height) with pressed `1px` bottom ink shadow (`scale(0.97)` on `:active`), raised paper Secondary, underlined Quiet links, and outlined Brick Danger buttons.

### Navigation
- Desktop rectangular `.index-tab` links that merge directly into the connected `.bg-paper` book body below; sticky mobile top bar + flat full-width bottom tab bar with underline + bold label + icon indicator.

### Cloth Notebook Covers
- Deterministic 8-color linen bookcloth (`cover-moss` through `cover-oatmeal`) with fine diagonal `.cloth-weave`, recessed left spine, elastic strap, inset paper title plate, `rotateY(-6deg)` hinge lift on desktop hover/focus, and accessible `44x44px` Rename & Delete buttons.

### Index-Card Modals & Perforated Trash
- Marigold-topped `.modal-card` with focus trapping and trigger focus restoration (`Escape` / button close), collapsing to a draggable-handle bottom sheet on `< 640px`. Trash entries divide with perforated `.tear-divider` circles.

## Do's and Don'ts

### Do:
- **Do** keep every interactive border (`--border-strong`) >= 3:1 and text >= 4.5:1 across both Day desk and Night desk.
- **Do** preserve all existing Blazor `@bind`, `@ref`, IDs, `data-*` attributes, and `site.js` hooks untouched.
- **Do** respect `prefers-reduced-motion: reduce` by removing transforms, staggers, shimmers, and hinge animations cleanly.

### Don't:
- **Don't** use crimson/oxblood accents, pill buttons, pill navbars, `Inter`/`Roboto`, emoji icons, or gradient text blobs.
- **Don't** allow `HtmlSanitizer` tags/attributes to drift from the whitelist; keep all entry styling scoped under `.editor-prose`.
