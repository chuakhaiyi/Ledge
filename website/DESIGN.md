---
name: Ledge website
description: Marketing site for Ledge, sticky notes that wait at the edge of a Windows screen.
colors:
  paper: "oklch(97% 0.010 72)"
  paper-2: "oklch(94.6% 0.013 70)"
  paper-3: "oklch(91.5% 0.016 66)"
  sheet: "oklch(98.7% 0.007 78)"
  ink: "oklch(21% 0.024 40)"
  ink-2: "oklch(31% 0.022 46)"
  muted: "oklch(49% 0.02 56)"
  rule: "oklch(88% 0.014 64)"
  accent: "oklch(53% 0.145 36)"
  accent-2: "oklch(66% 0.10 55)"
  accent-ink: "oklch(98.5% 0.008 72)"
  rubber: "oklch(55% 0.15 34)"
  rubber-hi: "oklch(66% 0.125 42)"
  rubber-lo: "oklch(43% 0.125 31)"
  bezel: "oklch(92.5% 0.014 68)"
typography:
  hero:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "clamp(3rem, 5.2vw + 1rem, 6rem)"
    fontWeight: 600
    lineHeight: 1.02
    letterSpacing: "-0.024em"
  display:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "clamp(2.75rem, 5vw + 1rem, 5.25rem)"
    fontWeight: 600
    lineHeight: 1.02
    letterSpacing: "-0.024em"
  section:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "clamp(2rem, 2.5vw + 1rem, 3.5rem)"
    fontWeight: 600
    lineHeight: 1.05
    letterSpacing: "-0.024em"
  title:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "clamp(1.25rem, 0.75vw + 0.875rem, 1.625rem)"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "-0.024em"
  lead:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "clamp(1.125rem, 0.35vw + 1rem, 1.375rem)"
    fontWeight: 400
    lineHeight: 1.45
  body:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "1.0625rem"
    fontWeight: 400
    lineHeight: 1.55
  small:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 400
    lineHeight: 1.4
  price:
    fontFamily: "Gambarino, Georgia, serif"
    fontSize: "clamp(8rem, 12vw, 13rem)"
    fontWeight: 400
    lineHeight: 0.85
    letterSpacing: "-0.02em"
  wordmark:
    fontFamily: "Ranade, ui-sans-serif, system-ui, sans-serif"
    fontSize: "clamp(5rem, 15vw, 13rem)"
    fontWeight: 600
    lineHeight: 0.8
    letterSpacing: "-0.04em"
  ruler:
    fontFamily: "Geist Mono, ui-monospace, monospace"
    fontSize: "0.8125rem"
    fontWeight: 400
    lineHeight: 1
rounded:
  clip: "6px"
  inner: "10px"
  card: "18px"
  pill: "999px"
spacing:
  3xs: "2px"
  2xs: "4px"
  xs: "8px"
  sm: "12px"
  md: "16px"
  lg: "24px"
  xl: "40px"
  2xl: "64px"
  3xl: "96px"
  4xl: "144px"
components:
  button-download:
    backgroundColor: "{colors.sheet}"
    textColor: "{colors.ink}"
    rounded: "{rounded.pill}"
    padding: "4px 24px 4px 4px"
    height: "52px"
  button-download-cap:
    backgroundColor: "{colors.rubber}"
    textColor: "{colors.accent-ink}"
    size: "40px"
  pill:
    backgroundColor: "{colors.sheet}"
    textColor: "{colors.ink}"
    rounded: "{rounded.pill}"
    padding: "0 24px"
    height: "44px"
  text-link:
    textColor: "{colors.accent}"
  seg-track:
    backgroundColor: "{colors.paper-2}"
    rounded: "{rounded.pill}"
    padding: "4px"
  seg-tab:
    textColor: "{colors.ink-2}"
    rounded: "{rounded.pill}"
    padding: "0 24px"
    height: "44px"
  seg-tab-selected:
    backgroundColor: "{colors.sheet}"
    textColor: "{colors.ink}"
  map-pin:
    backgroundColor: "{colors.ink}"
    textColor: "{colors.paper}"
    size: "32px"
  map-screen:
    backgroundColor: "{colors.sheet}"
    rounded: "{rounded.card}"
  edge-strip:
    backgroundColor: "{colors.rubber}"
    width: "20px"
    height: "260px"
---

# Design System: Ledge website

Covers the marketing site in `website/public` only. The Ledge Windows app has its own look and is not described here.

## Overview

**Creative North Star: "A copper strip on warm paper"**

The page is a sheet of warm paper with one copper object on it: the same strip the app puts on the side of a Windows screen. Everything else is quiet. Ink-brown text, soft paper tones, a faint grain, and two very faint warm glows fixed to the corners. A fine pixel grid sits behind the hero and fades out from the middle, so the page reads a little like a drawing board for a screen.

The copper is rubbery and physical: a pressable cap on the download button, the strip on the hero's right edge, the strip inside the map diagram. It is the only strong colour on the page. Type is one grotesk sans (Ranade) at every size, with a single serif moment (Gambarino) for the Pro price.

Density is calm. Big section gaps, a 12-column grid, one idea per section, real product screenshots only.

**Key Characteristics:**
- Warm paper ground with grain and two fixed corner glows.
- One copper/terracotta signal, used on objects you can press or point at.
- One sans for everything; one serif numeral for the price.
- A pixel grid that fades out of the hero and returns inside the map diagram.
- Real screenshots of the app; no invented numbers, quotes or logos.

## Colors

Warm, low-chroma paper and ink, with one saturated copper family.

### Primary
- **Copper** (accent): text links, link hover in nav and footer, focus ring, caret, selection tint.
- **Rubber** (rubber, rubber-hi, rubber-lo): the three-stop gradient for the pressable cap, the hero edge strip and the map strip. Always lit from the top or left, with grain blended in soft-light.

### Secondary
- **Warm sand** (accent-2): only in the faint bottom-left page glow (6% mix). Not for text or fills.

### Neutral
- **Paper** (paper): page background.
- **Paper 2** (paper-2): the closing section's change of paper; the track behind the look tabs.
- **Paper 3** (paper-3): deepest paper, inside the download button's well.
- **Sheet** (sheet): raised surfaces: pills, the download button, the selected tab, the map screen.
- **Ink** (ink): headings and strong text; map pins.
- **Ink 2** (ink-2): leads and body copy in lists.
- **Muted** (muted): captions, hints, button meta line, the price's currency mark.
- **Rule** (rule): 1px hairlines between list rows and under the footer wordmark.
- **Bezel** (bezel): the light rim of the download button's well.

### Named Rules
**The One Copper Rule.** Copper means "this is the thing to touch". It appears on the download cap, the edge strip and links, and nowhere as decoration.

**The Warm Shadow Rule.** Every shadow and tint is mixed from ink-brown or copper, never neutral grey or black.

## Typography

**Display Font:** Ranade (fallback ui-sans-serif, system-ui)
**Body Font:** Ranade, the same family
**Price Font:** Gambarino (fallback Georgia), one use only
**Mono:** Geist Mono, only for the map's pixel ruler

**Character:** A friendly grotesk with tight tracking (-0.024em) at weight 600 for headings, set balanced; plain 400 for reading. The serif numeral is the one moment of ceremony.

### Hierarchy
- **Hero** (600, fluid 3 to 6rem, 1.02): the single h1, max 17ch, centred.
- **Display** (600, fluid 2.75 to 5.25rem, 1.02): the privacy statement line and the 404 line, max 18ch.
- **Section** (600, fluid 2 to 3.5rem, 1.05): section h2s, max 30ch.
- **Title** (600, fluid 1.25 to 1.625rem, 1.2): row labels, legend terms.
- **Lead** (400, fluid 1.125 to 1.375rem, 1.45): one line under each heading, ink-2, max 52ch.
- **Body** (400, 1.0625rem, 1.55): paragraphs, max 65ch.
- **Small** (400, 0.875rem): captions, hints, button meta, legal line, in muted.
- **Price** (Gambarino 400, fluid 8 to 13rem, 0.85, tabular numerals): the Pro price only, with a small sans "US$" set top-left in muted.
- **Wordmark** (600, fluid 5 to 13rem, 0.8, -0.04em): the footer mast.

### Named Rules
**The One Serif Rule.** Gambarino appears once per page, on the Pro price. Any other serif use breaks the system.

**The No Kicker Rule.** Headings stand alone. No small uppercase labels or eyebrows above them.

## Layout

A 1440px max container with a 64px gutter, on a 12-column grid with 32px column gaps. Sections alternate heading-left/content-right splits (4+8, 6+5, 5+6, 8+4). Section padding comes from three gaps: 120px, 144px and 176px (the Pro section gets the largest top gap).

The hero is centred and fills the first screen (full height minus the nav and 96px). Headings and copy are centred in the hero only; everything below is left-aligned.

Spacing follows the token scale (2px to 144px); 24px and 40px carry most in-component rhythm.

**Breakpoints.**
- **Up to 60rem:** gutter 24px; section gaps 80/96/120px; every split collapses to one column; the edge strip shrinks to 180px tall and its tabs to 90px wide; requirement rows stack.
- **Up to 40rem:** gutter 16px; section gaps 56/72/96px; column gap 16px; Pro features go to one column; map pins shrink to 24px; the map ruler and the nav's text link hide (the Download pill stays).

## Elevation & Depth

Depth is tactile, not floating. Raised controls use a stack: a 1px ink-tint ring, a soft warm drop below, and a 1px light inset on top, so they read as pressed paper or rubber. Screenshots float with a soft drop-shadow. The page itself is flat paper with grain.

### Shadow Vocabulary
- **Control ring** (`0 0 0 1px shade-1, 0 8px 18px -10px shade-2, inset 0 1px 0 hi`): pills and the selected tab. Hover darkens one step.
- **Primary lift** (`0 0 0 1px shade-1, 0 14px 28px -14px shade-3, inset 0 1px 0 hi`): the download button.
- **Well** (`inset 0 2px 3px shade-2`): the recess the rubber cap sits in.
- **Lift** (`0 2px 4px ink/7%, 0 36px 72px -32px copper/34%`): the map screen.
- **Screenshot float** (`drop-shadow(0 30px 40px shade-2 or shade-3)`): product images.

### Named Rules
**The Pressed Not Floating Rule.** Controls get a ring and an inset highlight, and move 1px down on press. They never hover upward.

## Shapes

Round and soft. Buttons, tabs and pills are full pills (999px). Cards and the map screen use 18px; inner pieces 10px; small clips and focus targets 6px. The download cap, its well and the map pins are full circles. The edge strip is rounded only on its inner side, as if it grows out of the page edge. Dividers are 1px hairlines in rule colour; no boxed cards around text lists.

## Components

### Download button (primary)
Tactile: a copper rubber cap sitting in a recessed well, on a sheet-coloured pill.
- **Shape:** pill, 52px tall; the well is a 52px circle, the cap a 40px circle.
- **Content:** download arrow in the cap; label "Download for Windows" in 600; one meta line in small muted text (size or supported Windows).
- **States:** hover deepens the shadow; press moves the cap down 1px; focus ring sits 4px out.
- **Target:** always a GitHub Releases download link. Used in the hero and the closing section.

### Pill (secondary)
The compact Download link in the nav. Sheet background, control ring, 44px tall, 24px side padding. Press moves it 1px down.

### Text link
Copper, weight 500, underline hidden until hover. Used for "Pro is US$9, once" and on the 404 page.

### Look tabs (segmented control)
A paper-2 pill track with an inset shadow, holding pill tabs 44px tall. The selected tab lifts onto sheet with the control ring. Arrow keys move between tabs. Without JavaScript the tabs hide and all three screenshots show in order.

### Edge strip dock (signature)
A 20px by 260px copper strip fixed to the hero's right edge, holding a real screenshot of Ledge's note tabs. On hover, focus, or a tap (click toggles, a tap elsewhere closes) the tabs slide out from the edge over 420ms. Without JavaScript the tabs are simply visible.

### Map diagram (signature)
A sheet-coloured 16:10 screen with an 18px grid, an 18px radius and a Geist Mono pixel ruler along the top. Real captures of a note and the dock sit on it, with a copper strip on its right edge. Numbered ink pins (32px circles with a paper halo) mark the parts. A matching numbered list sits beside it in the same circle style, followed by a short definition list.

### Rows and definition lists
Feature and requirement lists are `dl` rows separated by 1px hairlines: a title-size term and an ink-2 description. Pro features sit in two columns, each with a top hairline. No cards, no icons.

### Mast footer
A huge Ranade "Ledge" wordmark across the full width over a hairline, then links on the left and the legal line on the right in small muted text. Links turn copper on hover.

### Navigation
72px tall, brand (28px icon plus wordmark) left, links right. Text links are ink-2, weight 500, copper on hover.

### Motion
Ease-out (cubic-bezier(0.16, 1, 0.3, 1)) for everything. Three durations: 120ms for presses, 220ms for colour and shadow, 420ms for the dock slide and pin reveal. Map pins pop in once when the diagram scrolls into view, 90ms apart. With reduced motion turned on, all transitions stop and pins and tabs show at once.

## Do's and Don'ts

### Do:
- **Do** keep copper for things you can press or point at: the download cap, the edge strip, links.
- **Do** mix every shadow and tint from ink-brown or copper.
- **Do** use real Ledge screenshots, tinted with the warm photo filter, and describe them fully in alt text.
- **Do** point every download at GitHub Releases (`releases/latest/download/Ledge-Setup.exe`).
- **Do** make every section work without JavaScript: content visible, tabs replaced by all panels in order.
- **Do** keep touch targets at least 44px and keep the 2px copper focus ring.
- **Do** keep Gambarino to the one price numeral.

### Don't:
- **Don't** invent metrics, download counts, ratings, testimonials or customer logos.
- **Don't** add eyebrow labels or small uppercase kickers above headings.
- **Don't** add a second accent colour, or use the sand glow colour for text or fills.
- **Don't** float controls upward on hover; they press down.
- **Don't** wrap text lists in boxed cards; use hairline rows.
- **Don't** use neutral grey or pure black shadows.
