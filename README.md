# Folio

A calm, local-first PDF library and reader for Windows, built with .NET 10, WPF + WebView2, Blazor, PDF.js and SQLite.
Every PDF becomes a book with its own cover; reading happens in a sharp 2D reader. No server, no account, no telemetry,
and no network requests at run time (apart from the optional update check in the downloaded version).

Folio includes shelves, highlights, bookmarks, folder and drag-and-drop import, Trash, search inside PDFs, and library
backup. Reflow, read-aloud, AI study tools, marginalia, the Notebook, OCR and quote-with-citation are not included;
existing library data from earlier versions stays readable.

## Where Folio keeps files

Everything lives in your Windows profile on the system drive (C:), never next to the program:

| What | Folder |
|---|---|
| Program (downloaded version) | `%LocalAppData%\FolioReader` |
| Library: database, PDFs, covers, text cache, logs | `%LocalAppData%\Folio` |
| Browser cache (WebView2) | `%LocalAppData%\Folio\WebView2` |

Settings → Troubleshooting shows these folders, opens them in Explorer and can clear the browser cache. Uninstalling the
downloaded version removes the program and the browser cache and keeps the library; the Store version removes its data.

## Using Folio

- The library opens on the book you read last (**Continue reading**, or **Enter**). **Details** (or **D**) shows a
  book's details; **Esc** goes back. **1–9** jump to a shelf.
- **Add books** or **Add a folder of PDFs** in the header, or drop PDFs and folders onto the window. Folder imports
  include nested folders and skip duplicates.
- Each book's **⋯** menu opens it, shows details, sets its reading status, edits details and shelves, or moves it to
  Trash. **Manage shelves** beside the Shelves heading renames, reorders and deletes shelves without deleting books.
- Type in the search box to filter titles and authors; press **Enter** to search inside your PDFs, highlights and
  bookmarks. The first search builds a local text index; scans without a text layer are listed separately.
- In the reader: **Contents and bookmarks** opens the side panel (contents, page previews, bookmarks); the toolbar has
  page, zoom, fit width / fit page, find (**Ctrl F**), go to page (**Ctrl G**) and bookmark (**Ctrl D**). Select text to
  highlight or underline it; double-click a highlight to remove it. PDFs are never rewritten.
- Settings: dark or light appearance, interface text size, animations (match system, full, reduced, off), library backup
  and restore, troubleshooting.

## Install

- **Microsoft Store:** search for "Folio Reader" (link on the website once published).
- **Download:** get `FolioReader-win-Setup.exe` from the [latest release](https://github.com/kasun-m-rathnayaka/folio-reader/releases/latest).
  It installs for your user only, needs no administrator rights and no .NET install, and updates itself (switch off in
  Settings). It is not code-signed yet, so Windows SmartScreen may ask you to choose More info, then Run anyway.

Folio needs Windows 10 version 2004 or later (x64) and the WebView2 Runtime (part of Windows 11 and most Windows 10 PCs).
Folio is free; see [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The
[website](site/) and [privacy statement](docs/privacy.md) are in this repository.

## Develop

Requires Windows 10 version 2004 or later, or Windows 11 (x64), the .NET 10 SDK, and Node 24 for the JavaScript checks.

```powershell
dotnet build Folio.sln -m:1
dotnet run --project src/Folio.Desktop
```

To use a separate development library:

```powershell
dotnet run --project src/Folio.Desktop -- --data-root "D:\Folio-Test-Library"
```

PDF paths passed as arguments are imported. A published executable can also read an adjacent `folio-profile.json`
containing `{"DataRoot":"D:/Folio-Test-Library"}`; the command line takes precedence. The browser cache stays in
`%LocalAppData%\Folio\WebView2` whatever the data root.

On Linux the whole solution builds with `-p:EnableWindowsTargeting=true`; the Windows-only parts are tested by the
`windows` CI job.

## Verify

```powershell
dotnet test tests/Folio.Domain.Tests
dotnet test tests/Folio.Infrastructure.Tests
dotnet test tests/Folio.Desktop.Tests
dotnet test tests/Folio.Platform.Windows.Tests
npm --prefix src/Folio.UI ci --ignore-scripts
npm --prefix src/Folio.UI run check
npm --prefix src/Folio.UI test
npm --prefix src/Folio.UI run test:reader
```

Reader integration tests use installed Microsoft Edge in headless mode (or any Chromium through `FOLIO_BROWSER_PATH`),
an HTTP server bound only to loopback, and repository fixtures. They write results and screenshots into
`.artifacts/reader-tests`. `npm run check` verifies that the vendored PDF.js files match the pinned `pdfjs-dist`; after
changing its version run `npm --prefix src/Folio.UI run vendor:pdfjs`.

## Release

Tag `v<major>.<minor>.<patch>` on `main`. CI verifies, publishes self-contained, packs the Velopack installer, builds the
MSIX, creates the GitHub release and uploads everything. Steps for the Store, the website and the custom domain are in
[docs/releasing.md](docs/releasing.md); the Store listing text is in [docs/store-listing.md](docs/store-listing.md).

Read [how the application works](docs/how-folio-works.md), the [decision log](docs/decisions.md), the
[verification record](docs/verification/README.md), and the original [product specification](docs/Folio-PDF-Reader-Spec.md).
