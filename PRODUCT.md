# Product

<!-- impeccable:product-schema 1 -->

## Platform

web (this record covers the Ledge marketing website; the product itself is a Windows desktop app, WPF on .NET 10)

## Stack

Website: plain static HTML/CSS (user's choice), served by a Cloudflare Worker (static assets) on its workers.dev domain. The installer download is hosted on GitHub Releases (user's choice), not on the Worker, because Worker static assets are capped at 25 MiB per file and the installer is about 70 MB.

## Users

Everyday Windows 10/11 users, mostly non-technical, who jot quick notes (to-dos, phone numbers, reminders, snippets) while working and want them visible without clutter. They decide on the site whether to download, then later whether to buy Pro.

## Product Purpose

Ledge is a sticky-notes app whose notes live as a slim stack on the edge of the screen: hover to peek, click to open a floating note. Free to use; a one-time Ledge Pro upgrade (US$9) adds extra features. Success on the site: a visitor downloads the free app; later, Pro buyers find the price and what it adds.

## Positioning

Notes dock to the screen edge instead of covering the desktop: 20px when collapsed, slide out on hover, hide during fullscreen apps. Private by design: no account, no cloud, no telemetry; notes never leave the PC (only Pro licence checks go online, sending the key and PC name).

## Operating Context

Installed per-user with a Windows installer (Ledge-Setup.exe), no admin rights or .NET runtime needed. Keyboard shortcuts: Ctrl+Alt+N new note, Ctrl+Alt+A all notes, Ctrl+Alt+D focus dock. Dock edge left, right or top. Tray icon. Light/Dark follows Windows.

## Capabilities and Constraints

Free: edge dock with hover peek, floating resizable notes, 8 muted paper colours (Butter, Clay, Moss, Sky, Blush, Slate, Sand, Ink), pin and archive, 10-second undo on delete, inline images, clickable links, file attachments, lists, search, light/dark, fullscreen-aware dock.

Pro (one-time, US$9, sold through Dodo Payments with a licence key): daily backups (30 days) and version history, reminders, tags, password-locked notes (AES-256-GCM; a forgotten password cannot be recovered), any note colour plus Midnight, Paper and Custom themes, portable mode (USB stick).

The installer is currently unsigned (Windows SmartScreen may warn). Windows only. Dodo product ID and checkout link are not yet set.

## Brand Commitments

Name: Ledge. Tagline in use: "Sticky notes that live on the edge of your screen." App icon at assets/icon.png. App palette: paper #ECEAE5, ink #24272B, copper accent #A45423; note colours as listed above.

## Evidence on Hand

Real: the app itself (screenshots can be captured from its test harness), feature list, price, download link (https://github.com/chuakhaiyi/Ledge/releases/latest/download/Ledge-Setup.exe).
Absent, never to be invented: user counts, download numbers, ratings, testimonials, press, customer logos.

## Product Principles

- Private by default: nothing leaves the PC except Pro licence checks.
- Out of the way until wanted: the edge, not the middle of the screen.
- Plain words for non-technical people.
- Pay once, own it: no subscription.
