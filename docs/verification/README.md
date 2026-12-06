# Folio recovery release verification

Original verification date: 2026-10-11. Feature update: 2026-10-26. Cleanup verification: 2026-10-27. Target: personal daily use on Windows; the full product specification remains the longer-term backlog.

## December 5 lite release (ADR-010)

3D, the web host and MudBlazor are removed; the UI uses built-in components; the WebView2 cache is fixed to
`%LocalAppData%\Folio\WebView2`; FTS5 search, desktop backup/restore, bundled PDF.js data, canvas page previews, an
idle-quiet job worker and a per-user installer are added.

Linux (cloud container): the solution builds with 0 warnings under `-warnaserror`; 10 domain and 54 infrastructure tests
pass (including FTS5 search and upgrade from schema 5, backup export/restore/rejection, and interrupted-job requeue);
12 JavaScript unit tests and 9 reader-engine scenarios pass on Chromium (including bundled standard fonts and canvas
previews). A scripted run of the shared UI in a Blazor Server harness covered menus (arrow keys, Esc, focus return),
dialogs (Esc, backdrop, focus return), shelf creation, theme switching, details, go to page, the reader menu and the
command palette with no console errors, and was reviewed in dark and light screenshots.

Windows (CI): build, Desktop and Platform.Windows tests, reader tests on Edge, a self-contained publish, the Velopack installer pack and the MSIX package run on
every push; the website check runs with `npm run check`. Still to check by hand on a Windows PC: `%LocalAppData%\Folio\WebView2` is created and nothing appears next
to the executable; importing a large folder and scrolling the library stay smooth; install `FolioReader-win-Setup.exe` and check Start menu and uninstall; a newer tag makes the app show "Restart to update"; "Open with" on a PDF while Folio runs imports into the running window; sideload the MSIX; backup and restore between two PCs.

Reader polish (Inter only, centred page navigator, clipped title, pinch zoom): the toolbar was measured in the harness at
1230, 1000 and 760 px (navigator centre equals window centre, long title ellipsised, no overflow), the computed
font-family of every text element is Inter, and a reader scenario checks that Ctrl+wheel is cancelled and zooms the page
between 25 % and 400 %. Check by hand on Windows: pinching on the touchpad never changes the size of the window's
contents (library, details, settings) and zooms the page smoothly in the reader; Ctrl +/- zoom the page only.

Compact interface (85 %): checked in the harness with an emulated 85 % browser zoom (library, reader, toolbar centring).
Check by hand on Windows: the title bar reads "Folio"; at Settings → Interface text size 100 % the library, details and
reader look about 15 % smaller than before and nothing is clipped; 125 % and larger still fill the window.

## October 26 feature update

Shelf rename/reorder/delete, recursive folder and drag/drop import, permanent Trash deletion, PDF-content search, scanned-page OCR text overlays, PDF reading and notebook workflows are now implemented. Reflow, read-aloud, notebook export, and disconnected AI scaffolding have been removed.

Regression coverage includes shelf ordering and deletion without losing books, permanent deletion of managed data while preserving originals, recursive import filtering and deduplication, native/OCR text caching and search exclusion for Trash, drag/drop message routing, and OCR overlay search/rotation in the browser reader. A separate native OCR smoke check recognized 29 words in the readable scanned fixture.

The older archive backup/restore feature and weekly worker have been removed. Internal database migration recovery snapshots remain. Earlier evidence below describes the original recovery release, not the complete current feature set.

## October 27 cleanup verification

The cleaned solution builds successfully. Remaining tests: 10 domain, 46 infrastructure (including startup composition, older settings, and copied citations), 10 desktop, 7 JavaScript unit tests, and 7 browser reader scenarios pass. Restored and built dependency graphs contain no Folio.Audio, Folio.AI, NAudio, Kokoro, or ONNX Runtime. Legacy study persistence models and migration history remain for data compatibility. Desktop smoke checks in light and dark modes verify the remaining reader menu, notebook contents, note creation/editing, highlights, and bookmarks; removed menu and export actions are absent. The notebook dialog uses theme colors in both modes.

## Original release evidence

| Check | Result and limits |
|---|---|
| Solution / release build | Compiles with warnings treated as errors. |
| Domain tests | 18 pass. |
| Infrastructure tests | 57 pass, including historical-schema upgrades, WAL-aware snapshots, restore rejection, trash/restore, paged queries, manual status, managed-file repair, and idle-worker behavior. |
| WPF close tests | 2 pass. A real WPF window closes correctly with immediate and delayed flushes; repeated close requests flush once. |
| JavaScript geometry tests | 4 pass. Quarter-turn round trips, page-edge clipping, and navigation bounds. |
| Browser reader integration | 7 scenarios pass, including a check against the existing-library PDF. These test the PDF engine; they do not substitute for the complete desktop workflow. |
| Native desktop inspection | Existing book opens; covers load; selection toolbar appears; highlight and note persist; Notebook shows the note and reopens its source page; Ctrl G navigates to page 42; stored page index is 41 after restart. |

The browser engine opened the synthetic 300-page fixture in 316 ms in the recorded run. Highlight alignment differed by less than 0.002 CSS pixels in width, with zero difference in top/left. Jumping to the final page retained two page canvases. **These are engine smoke measurements, not certification of the specification's native startup, FPS, latency, or memory budgets.**

The initial assessment had 62 passing .NET tests while opening a book failed with a missing bookmark column. The new tests exercise the actual startup migration path rather than relying only on `EnsureCreated()`.

## Desktop screenshots

The first two captures below show the user's existing library and book. Later captures were taken in an isolated verification profile containing repository fixtures and a separately imported book. Test annotations live in that profile.

- [Existing library with working cover](screenshots/library-dark.png)
- [Existing PDF opens](screenshots/reader-original.png)
- [Revised library with multiple books](screenshots/library-final.png)
- [Saved highlight](screenshots/highlight-desktop.png)
- [Saved note beside the highlighted passage](screenshots/reader-notes.png)
- [Global Notebook](screenshots/notebook.png)
- [Highlight after reopening](screenshots/highlight-reopened.png)
- [Go to page 42](screenshots/reader-page42.png)

Desktop automation sometimes required the user to bring Folio to the foreground. Black captures and captures of another foreground window were not treated as application evidence.

## Defects found during verification

- The entity model expected fields that the startup migration never created. Forward migrations repair the schema and preserve existing data.
- Cover URLs used `file:///` from a web origin. A local cover host fixes delivery.
- JavaScript replaced Blazor-owned children. The PDF engine now owns a dedicated viewport.
- Continuous scrolling repeatedly delayed autosave. Position reporting is throttled and persistence runs periodically.
- A PDF.js 6 link conversion API differed from the older implementation. Link geometry now converts both rectangle corners using the installed API; the existing-book regression verifies this path.
- WPF rejected `Close()` called recursively from `Closing` when an awaited save completed synchronously. A coordinator posts the final close to the dispatcher, with dedicated WPF tests for both timing cases.
- Background wakeup signals were not consumed, permitting idle busy loops after work. The worker drains stale signals and cancels timed-out waits; a regression test verifies it returns to idle.

## Release scope and remaining gates

| Area | Current scope |
|---|---|
| Library | PDF picker/file-argument import, de-duplication, per-file results, cancellation, grid/list, sorting, status filters, shelves, metadata edits, recoverable Trash. |
| Reader | Continuous/single page, zoom/fit, rotation, text selection, find, contents, page previews, bookmarks, focus mode, persisted position. |
| Notes | Highlights, underlines, typed comments, Notebook, page links, and copied quote citations. |
| Recovery | Internal migration snapshots and matching-hash relink. User archive backup/restore and weekly backups were removed. |
| Added workflows | Shelf management; recursive folder/drag-drop import; permanent deletion/empty Trash; PDF-text search with a local extraction cache; OCR selection/search. |
| Deferred features | Customizable shortcuts, automatic Trash expiry, and richer reading statistics. |
| Qualification still required | Long-session soak testing, native 5,000-book/DPI benchmarks, forced-kill/power-cut stress, full accessibility audit, network-block verification, coverage measurement against the specification's 80% target, and public installer/licensing/upgrade qualification. |

The release is a tested core reader recovery. It is **not a claim that every requirement in the original specification is production-qualified**.

## Reproduce

Use the commands in the root README. Browser tests write machine-readable results to `.artifacts/reader-tests/results.json` and an engine screenshot to `.artifacts/reader-tests/highlight-alignment.png`.

For desktop checks, start a separate profile with `--data-root`, import the synthetic fixtures, then select text, highlight, edit its note, return to the library, open Notebook, and follow its page link. Navigate to another page and close/reopen the app. Compare the displayed page with the stored zero-based index. Never use a real user's notes as disposable test data.
