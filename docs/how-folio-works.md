# How Folio works

Folio is a Windows app: a WPF window hosting WebView2, which renders one Blazor interface. Blazor components run on the
window's UI thread; SQLite and PDF parsing run on the thread pool; PDF.js draws pages inside WebView2.

```mermaid
flowchart LR
    Desktop[Folio.Desktop<br/>WPF + BlazorWebView] --> UI[Folio.UI<br/>pages, components, CSS, JS]
    Desktop --> Windows[Folio.Platform.Windows<br/>WinRT covers, battery, virtual hosts]
    UI --> App[Folio.Application<br/>ports and use cases]
    Windows --> App
    Infra[Folio.Infrastructure<br/>SQLite, files, search, jobs, backup] --> App
    App --> Domain[Folio.Domain]
    UI <-->|ReaderJsBridge| Reader[folio-reader.js<br/>PDF.js]
```

Shared projects (`Domain`, `Application`, `Infrastructure`, `UI`) target `net10.0`; only `Folio.Desktop` and
`Folio.Platform.Windows` target Windows.

## 1. Start-up and files

[App.xaml.cs](../src/Folio.Desktop/App.xaml.cs) builds the host, runs `IDatabaseSetup` (migrations) and starts the
background workers on the thread pool, then opens `MainWindow`. [DesktopPaths](../src/Folio.Desktop/Services/DesktopPaths.cs)
decides where files go:

- Library (`IFileStore`): `%LocalAppData%\Folio` by default — `db\folio.db`, `library\books\<sha256>.pdf`,
  `library\covers`, `cache`, `backups`, `logs`. `--data-root` or `folio-profile.json` moves it.
- WebView2 user data: always `%LocalAppData%\Folio\WebView2`, set before the BlazorWebView initialises, so nothing is
  written next to the executable. Settings → Troubleshooting can mark it for deletion at the next start.

PDFs and covers reach WebView2 through virtual hosts (`https://folio.books/…`, `https://folio.covers/…`), mapped to the
library folders by `MainWindow`; no local web server runs.

## 2. Keeping the window responsive

Microsoft.Data.Sqlite's async methods run synchronously, so any query on the UI thread freezes the window.
`OffUiThreadLibraryService` and `ScopedWork` run library, search, text and import work on the thread pool; components
only await results. The reader saves its position when it changes (debounced) and reading time every 30 seconds, not on a
fixed short loop. The background job worker sleeps on a signal when its queue is empty and re-queues jobs a crash left
running. The library grid is virtualised, and the reader keeps only a small window of rendered pages.

## 3. Routes and the layout

Every view has an address, so Back/Forward and reload work: `/`, `/shelf/{id?}`, `/book/{id}`, `/book/{id}/read?page=n`,
`/search?q=`, `/trash`, `/settings`. `FolioRoutes` builds them; `FolioNavigator` opens and closes books with a 150 ms
crossfade (View Transitions), cut entirely when animations are off.

`MainLayout` owns the sidebar, header, import progress, notifications and the dialog host. While a book is open the
library is hidden and inert, and the reader fills the window.

## 4. Interface building blocks

Folio uses small built-in components instead of a component library:

| Need | Component |
|---|---|
| Labelled button (primary, secondary, danger, ghost; optional icon and key hint) | `FolioButton` |
| Icon-only button (always has an accessible name and a tooltip) | `IconButton` |
| Menus (popover, arrow keys, Esc returns focus) | `Menu`, `MenuItem`, `MenuDivider` |
| Modal dialogs (native `<dialog>`, focus trap, Esc, focus restore) | `DialogService`, `DialogHost`, `FolioDialog` |
| Progress, spinner, icons | `ProgressBar`, `Spinner`, `Icon` + `Icons` (Material Symbols paths) |
| Book covers (flat image or title card) | `BookCover` |

Styles: [folio.css](../src/Folio.UI/wwwroot/css/folio.css) (tokens for both themes, fonts, buttons, inputs, menus,
dialogs, notifications), [folio-library.css](../src/Folio.UI/wwwroot/css/folio-library.css) (shell, library, details,
search, settings) and [folio-reader.css](../src/Folio.UI/wwwroot/css/folio-reader.css). Control borders keep 3:1 contrast
and text is at least 12 px in both themes.

## 5. Reading and JavaScript interop

Read [ReaderView.razor](../src/Folio.UI/Pages/ReaderView.razor) alongside
[folio-reader.js](../src/Folio.UI/wwwroot/js/folio-reader.js). Razor owns the toolbar, side panel and reading state;
JavaScript owns only the PDF viewport. `ReaderJsBridge` calls methods such as `goToPage`; JavaScript calls
`[JSInvokable]` methods such as `OnPositionChanged` with typed payloads. PDF.js loads on first open, together with its
bundled character maps, standard fonts and image decoders (`wwwroot/lib/pdfjs`), so every PDF renders without a network
request. Page previews in the side panel draw straight into canvases.

## 6. Highlights, bookmarks and search

Selecting text produces a page index and normalised rectangles (0–1 in page space). A highlight stores them and the
selected text in SQLite; it never edits the PDF. Bookmarks are dog-ears or named bookmarks.

Searching inside PDFs uses page text extracted once per book with PdfPig (`DocumentTextService`) and stored in
`DocumentPages`. An FTS5 index (`DocumentPagesFts`, kept in step by triggers) answers queries as a phrase with a prefix
last word, ignoring case and accents, with SQLite snippets. A `LIKE` scan is the fallback.

## 7. Migrations and backup

`DatabaseMigrator` runs forward-only SQL steps; before an upgrade it checks the database and keeps a `VACUUM INTO`
snapshot in `backups`. Settings → Library backup (`LibraryBackupService`) exports one `.zip` (manifest, database
snapshot, PDFs, covers) and restores it: the backup's database is checked and upgraded on its own first, paths are
pointed at this PC, files are copied, the current database is snapshotted, and the contents are swapped through SQLite's
backup API under the library's write gate.

## Where to change things

| Change | Starting place |
|---|---|
| Navigation, header, import UI | `MainLayout`, `FolioNavigator`, `FolioRoutes` |
| Library pages (continue reading, grid and list) | `LibraryPage`, `LibraryView`, `LibraryHero`, `BookCard`, `BookCover` |
| Book details | `BookDetailsPage` |
| Colours, type, buttons, dialogs | `folio.css`, `FolioButton`, `IconButton`, `FolioDialog` |
| Reader | `ReaderView`, `ReaderToolbar`, `ReaderSidebar`, `folio-reader.js` |
| Storage, SQL schema, search, backup | `Folio.Infrastructure` |
| Windows-only behaviour, folders, updates | `Folio.Platform.Windows`, `Folio.Desktop`; packaging in `packaging/`, website in `site/` |
