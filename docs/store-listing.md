# Microsoft Store listing — Folio Reader

Paste into Partner Center. Everything here is accurate for the current build; update with the features.

## Basics
- **Product name:** Folio Reader (the window title is "Folio")
- **Category:** Books & reference (alternative: Productivity)
- **Price:** Free · **Markets:** all available · **Visibility:** public
- **Privacy policy URL:** `https://kasun-m-rathnayaka.github.io/folio-reader/privacy.html` (or the custom domain)
- **Website / support URL:** `https://kasun-m-rathnayaka.github.io/folio-reader/` and `.../support.html`
- **Copyright:** © 2026 Kasun Rathnayaka. All rights reserved.
- **Device family:** Windows desktop, 10 version 2004 (10.0.19041.0) or later, x64
- **Capabilities declared:** `runFullTrust` only (desktop app; needed for WebView2 and file access). Explain in
  certification notes: "Folio is a WPF desktop app packaged as MSIX. It reads PDFs the user chooses and stores its library
  in the app's local data folder. It makes no network requests."

## Short description (≤ 100 characters)
A calm, private PDF library and reader. Shelves, highlights, bookmarks and search, all on your PC.

## Description
Folio Reader turns every PDF into a book on your shelf and opens it in a sharp, quiet reader.

Your library
• Every PDF gets a cover, title and author
• Currently reading, want to read and finished, plus shelves you create and reorder
• Continue reading opens the last book on the exact page you left
• Add PDFs or whole folders, or drop them onto the window; duplicates are skipped
• Trash with restore, so a mistake never costs you a book

Reading
• Smooth, sharp pages with zoom, fit width, fit page and go to page
• Contents, page previews and bookmarks in a side panel
• Highlight or underline selected text; your PDFs are never rewritten
• Find in a book (Ctrl F) and search across the whole library, highlights and bookmarks

Private by design
• No account, no ads, no analytics, no telemetry
• Everything stays on your PC; Folio opens no network connections
• Export the whole library to one backup file and restore it anywhere

Made to be calm
• Dark and light appearance, one clean typeface, adjustable text size
• Animations follow your system setting, or turn them off

Note: scanned PDFs open normally, but Folio does not do text recognition, so they cannot be searched. Uninstalling the
Store version removes its data: export a backup first (Settings → Library backup).

## Features (up to 20 bullets)
- Library with covers, shelves and reading status
- Resume on the exact page
- Highlights, underlines and bookmarks
- Search inside PDFs and the whole library
- Drag-and-drop import of files and folders
- Dark and light themes
- Library backup and restore
- Private: no account, no tracking, works offline

## Search terms (up to 7 × 30 characters)
pdf reader · pdf library · bookshelf · ebook organizer · highlight pdf · offline reader · bookmarks

## What's new template
```
• <headline change in one line>
• <fixes, one line each>
Folio Reader updates through the Store. Your library is kept.
```

## Age rating (IARC questionnaire)
Category: Utility / reference. Answer **No** to violence, fear, sexual content, language, controlled substances, gambling,
user-generated content shared with others, location sharing, unrestricted web access and in-app purchases. Folio only
shows documents the user opens. Expected rating: 3+/Everyone.

## Screenshots (min. 1, recommended 4; 1366×768 or larger, PNG/JPG)
Generated from the bundled demo fixtures (never personal PDFs). Source images: `site/assets/img/*.webp` (1600 px). For the
Store, re-export at 2400×1700 from the Blazor harness or crop a real Windows capture:
1. Library, dark — `library-dark`
2. Reader with contents panel — `reader-dark`
3. Book details — `details-dark`
4. Library, light — `library-light`

Captions: "Your PDFs as a bookshelf", "A focused reader", "Progress and shelves for every book", "Light mode".

## Logos
`packaging/store/StoreListingLogo-300.png` (300×300). Package tile assets are in `packaging/msix/Assets/` and are
regenerated with `python packaging/msix/make-assets.py`.

## Submission notes
- Test accounts: none needed. Folio has no sign-in.
- The direct-download build is separate (Velopack) and is not part of the Store package.
