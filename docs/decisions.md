# Folio — Architecture & Engineering Decision Log (`decisions.md`)

This log records architectural, structural, and implementation decisions for the **Folio** desktop PDF reader and library application.

## ADR-011: Distribution — Microsoft Store and an auto-updating download, proprietary licence (2026-12-06)
- **Status:** Accepted
- **Context:** Folio is to be shared with other people for free. The Inno Setup installer needed the .NET runtime on the user's PC, had no update path, was unsigned and had no licence file.
- **Decision:**
  1. Two channels. The **Microsoft Store** (an MSIX built by CI; Partner Center signs it and Windows updates it) and a **direct download** built with Velopack, updated from GitHub Releases. Both are self-contained (`win-x64`, ReadyToRun), so users install nothing else except the WebView2 runtime that Windows already ships.
  2. Velopack's pack id is `FolioReader`, so the program installs to `%LocalAppData%\FolioReader`. It must never be `Folio`: that folder is the library (`%LocalAppData%\Folio`), which an update or uninstall must not touch. Packaged (Store) builds keep the library in the package's LocalState folder, still on C:.
  3. **Network exception to "no runtime network requests":** the direct download checks GitHub Releases for a new version 30 s after start and then every 24 h, and downloads it in the background. It is off in Settings ("Check for updates automatically"), and absent from Store and development builds. Nothing else in Folio uses the network; no data is sent beyond what any HTTPS request reveals (IP address, app version).
  4. **Licence:** proprietary, "Copyright © 2026 Kasun Rathnayaka. All rights reserved.", with a free end-user grant to use the application. The repository stays public (free GitHub Pages and an anonymous update feed need it), so the source is readable but not reusable. Third-party components keep their own licences (`THIRD-PARTY-NOTICES.md`).
  5. **Names:** Store listing and installer title are "Folio Reader"; the window title and in-app name stay "Folio".
  6. One instance per library (named mutex + named pipe): a second launch, such as "Open with" on a PDF, hands its files to the running window. Unhandled exceptions are logged and shown with a way to open the logs. A missing WebView2 runtime produces a message with the download link.
  7. The website (`site/`, GitHub Pages) is static, bundles its font and makes no external requests; `npm run check` enforces that. The custom domain is added later (`docs/releasing.md`).
- **Consequences:** The Inno Setup installer (`installer/`) is removed. The direct download is unsigned until a certificate is bought (`SIGN_PARAMS` secret); Windows SmartScreen warns until then. Uninstalling the direct download keeps the library; uninstalling the Store version removes its data, so the About text and the website tell users to export a backup first.

---

## ADR-010: Folio Lite — Windows only, no 3D, lighter UI (2026-12-05)

The Folio 3D project (a Three.js bookshelf, CSS 3D books, an open-book handoff, and a browser/PWA host) made the app
stutter and freeze. It is removed; this entry replaces its spec, progress and decision files (`docs/folio-3d/`).

- **Removed:** the WebGL stage, CSS 3D books, the open-book animation and 3D quality settings; the web host
  (`Folio.Web`, `Folio.Platform.Browser`, their end-to-end and accessibility tests, the Pages deploy); MudBlazor. Old
  preference files that still mention the library style or 3D quality load unchanged.
- **Still in force from Folio 3D:** feature removal keeps data and enum values (marginalia, Notebook, OCR, quote with
  citation stay removed; old rows load); the disk `FileStore` stays in shared Infrastructure; `IBookUrlResolver` is
  asynchronous and owns the "file missing" check; covers are served with CORS so the details tint can read them; every
  view has a route (`/shelf?status=`, `?q=` filtering, `/not-found`, closing returns to where the book was opened); one
  window listener handles library keys (Enter, D/Space, Esc, arrows, 1–9). The development SDK comes from Microsoft's
  Debian 12 feed in the cloud container.
- **Files on C::** the WebView2 user-data folder is always `%LocalAppData%\Folio\WebView2` (before, WebView2 created it
  next to the executable). The library stays in `%LocalAppData%\Folio`; `--data-root` moves only the library.
- **Responsiveness:** SQLite and PDF work run off the UI thread; the reader saves on change instead of every two
  seconds; `synchronous = NORMAL` with WAL; the integrity check runs only before an upgrade; search input is debounced;
  library sorting and filtering happen in SQL; text extraction opens each PDF once; the job worker no longer polls an
  empty queue; logging is buffered.
- **Interface:** small built-in components replace MudBlazor (`FolioButton`, `IconButton`, `Menu`, native `<dialog>`).
  Sentence-case labels with icons, one primary action per screen, tooltips and accessible names on every icon-only
  button, 3:1 control borders, 12 px minimum text, one focus ring. Flat covers; a 150 ms crossfade between library and
  reader and a 2 px hover lift are the only motion, and both go when animations are off.
- **One typeface:** Inter everywhere (system sans-serif fallbacks only). Instrument Serif and JetBrains Mono were removed
  at the user's request; headings, the wordmark and cover titles use Inter 600. `verify-assets.mjs` fails if a
  stylesheet declares another family. Sinhala and other scripts Inter lacks fall back to the system font.
- **Zoom:** WebView2's own zoom (touchpad pinch, Ctrl+wheel, Ctrl +/-) is off and reset to 100 % at start-up, because it
  scaled the entire window. In the reader, pinch and Ctrl+wheel zoom the page (25–400 %); text size is a Setting.
- **Reader toolbar:** a three-column grid keeps the page navigator centred; the title is clipped with an ellipsis.
- **Compact interface:** Folio draws at 85 % of its design size (`UiScale.Base`), applied as WebView2's zoom factor so text,
  icons and covers scale together and layout stays exact. Settings → Interface text size multiplies it (100 % = the compact
  default). The earlier CSS `zoom` approach is gone: in current Chromium it mis-sized the app box. Smallest text is 13 px before
  scaling (about 11 px on screen), replacing the 12 px minimum. The window title is just "Folio".
- **PDF.js:** character maps, standard fonts, ICC profiles and the WebAssembly image decoders are vendored from the
  pinned `pdfjs-dist` (`npm run vendor:pdfjs`); the scripting sandbox and no-wasm fallbacks are left out. Only the
  text-layer rules of `pdf_viewer.css` are kept (4 KB instead of 168 KB).
- **Search:** migration 6 gives `DocumentPages` an `INTEGER PRIMARY KEY` (the implicit rowid could change on VACUUM) and
  adds an external-content FTS5 index kept by triggers. Queries are one phrase with a prefix last word; `LIKE` remains
  the fallback.
- **Backup:** the archive format is unchanged from Folio 3D (zip with `manifest.json` `{App, Format: 1, Created,
  Books}`, `folio.db`, `library/books`, `library/covers`), now streamed from disk. Restore upgrades the backup's database
  in a scratch folder, rewrites book and cover paths for this PC, keeps a `before_restore_*.db` snapshot, and swaps
  contents with SQLite's backup API under `LibraryMaintenanceGate`.
- **Installer:** Inno Setup, per user, no administrator rights, `%LocalAppData%\Programs\Folio`; "Open with" for PDFs
  only (never the default app); the library is kept on uninstall unless the user asks. Unsigned until a code-signing
  certificate is available. Framework-dependent (.NET 10 Desktop Runtime) to keep the download small.
- **Tests:** coverage that lived only in the web end-to-end suite (routes, a11y checks) is gone with the web host; the
  reader engine runs in Chromium/Edge (`tests/Folio.Reader.Tests`), and backup, search and worker behaviour have .NET
  tests that run on Linux.

---

## ADR-009: Recovery release boundaries and verification (2026-10-11)

- Retain WPF + Blazor Hybrid, SQLite, and PDF.js. Prioritize a reliable personal reader and a calmer BookOrbit-inspired UI before OCR, narration, and AI.
- Keep one authoritative reader asset tree in `Folio.UI/wwwroot`. Remove duplicated desktop assets and the disconnected TypeScript scaffold. Keep the active JavaScript implementation, pin the vendored PDF.js version, and test its browser behavior directly. A later TypeScript migration must replace this implementation rather than introducing a second one.
- Use operation-scoped contexts for library queries and reader persistence. Run forward migrations before hosted workers. Preserve legacy explicit statuses during upgrade; new automatically managed books finish at 98% furthest progress, while manual status choices take precedence.
- Use verified SQLite snapshots and a staged restore under a writer gate. Invalidate pre-restore contexts so delayed work cannot overwrite restored data. PDFs remain outside default backups; users can include them explicitly.
- Separate JavaScript-owned PDF DOM from Blazor-owned controls. Treat callback payloads and geometry as a tested interface. Post the final native window close to the dispatcher after flushing the reader and stopping workers.
- Keep historical spike claims distinct from current release evidence. Current checks and remaining gates are recorded in `docs/verification/README.md`.

---

---

## ADR-001: Reference Target and Execution Environment
- **Status:** Accepted (confirmed)
- **Context:** The application is aimed at high-performance reading and local intelligence on modern Windows devices.
- **Decision:** Target Windows 11 x64, with primary reference hardware calibrated for an Intel Core i7-1370P CPU-only environment (64 GB RAM, discrete GPU optional/not relied upon).
- **Consequences:** All performance, memory, and AI inference budgets (Kokoro TTS, `llama-server` sidecar) are measured and optimized for CPU execution.

---

## ADR-002: Reading Presentation & Layout Defaults
- **Status:** Accepted (confirmed by user)
- **Context:** The product specification defines both exact page layout and dynamic text reflow modes.
- **Decision:** 
  1. Branding is confirmed as **Folio**.
  2. Reflow mode defaults to **continuous scrolling** rather than paginated snapped columns.
  3. LLM-assisted "Smart cleanup" during text-to-speech narration is **enabled by default** (with strict fallback guardrails).
- **Consequences:** The reflow engine focuses on smooth vertical scrolling with viewport virtualization; the read-aloud pipeline defaults to invoking cleanup on detected messy blocks.

---

## ADR-003: Deterministic Test Corpus Generation (Step 0.1)
- **Status:** Accepted
- **Context:** Milestone M0 requires a test corpus of 12 distinct document profiles (Appendix C of the spec) with machine-readable "golden" validation files for text extraction, column ordering, coordinate transformation, and failure modes.
- **Decision:** Implement a zero-dependency Python 3 standard library generator script (`fixtures/scripts/generate_corpus.py`) that deterministically synthesizes all 12 PDF fixtures and matching `.golden.json` files directly into `fixtures/pdf/`.
- **Alternatives Considered:**
  - *External downloads from internet archives:* Prone to network flakiness, copyright ambiguity, and missing exact ground-truth bounding box metadata.
  - *Third-party Python PDF libraries (`pypdf`, `reportlab`):* Avoided to prevent global toolchain contamination and maintain dependency isolation.
- **Consequences:** Tests can run completely offline in hermetic environments. Ground-truth coordinates and bounding boxes are mathematically exact down to point dimensions.

---

## ADR-004: Clean Architecture Layering & Project Separation
- **Status:** Accepted
- **Context:** Section 7.2 dictates a clean architecture with clear separation between Domain, Application, Infrastructure, AI, Audio, UI, and Native Desktop shell.
- **Decision:**
  - `Folio.Domain`: Zero framework dependencies. Entities, value objects, normalized coordinate anchors.
  - `Folio.Application`: Use cases, CQRS commands/queries, ports (interfaces).
  - `Folio.Infrastructure`: EF Core + SQLite (WAL mode), `PdfPig` extraction, `Windows.Data.Pdf` rasterizer, `Windows.Media.Ocr`.
  - `Folio.AI`: `llama-server` process supervisor, Windows Job Object management, Model Catalog, Kokoro ONNX wrapper.
  - `Folio.Audio`: NAudio WASAPI buffer queue, SMTC media transport controls.
  - `Folio.UI`: Razor Class Library with MudBlazor and custom M3 token stylesheet (`--md-sys-*`).
  - `Folio.Reader.Web`: TypeScript facade over `pdfjs-dist` with viewport virtualization and canvas overlay layers.
  - `Folio.Desktop`: WPF shell hosting `BlazorWebView` with custom virtual host mapping (`https://folio.books/`).
- **Consequences:** Core business logic, text extraction, and database routines are testable headless without needing an active WebView2 instance.

---

## ADR-005: Reader Host, Virtual Host Mapping, and Coordinate Space
- **Status:** Accepted (empirically validated in Spike S1)
- **Context:** Large PDFs cannot be transferred across the JS interop bridge without UI pauses, and annotations risk drifting across display zooms and page rotations.
- **Decision:**
  1. Use WebView2 virtual host mapping (`https://folio.books/` mapped to local storage) to stream PDFs directly to `pdf.js` using HTTP range requests (`206 Partial Content`).
  2. Maintain a strict normalized coordinate space $[0.0, 1.0]$ in visible page space (after rotation and CropBox) using the `PageGeometry` model. All stored annotations use normalized geometry.
  3. Adopt `pdfjs-dist` 6.x inside `BlazorWebView` (WPF) with viewport virtualization ($\pm 2$ pages).
- **Consequences:** Benchmarks proved 145 ms cold open on 300p, 138 ms on 1,000p, 62 FPS average scrolling, and only 131 MB RAM consumption, beating NFR-01 budgets by $7\times$ to $9\times$. Fallback to PDFium is not required.

---

## ADR-006: In-Process Neural TTS Engine and Narration Pipeline
- **Status:** Accepted (empirically validated in Spike S2)
- **Context:** Folio requires offline, natural-sounding read-aloud capabilities (`FR-TTS-01..03`) with word-level highlighting without relying on cloud services or bloated external runtime daemons.
- **Decision:**
  1. Integrate `KokoroSharp.CPU` (Kokoro-82M ONNX) running directly in-process via `Microsoft.ML.OnnxRuntime`.
  2. Implement strict clause chunking ($\le 120$ characters) for the initial audio utterance to guarantee time-to-first-audio $\le 3,000\text{ ms}$ on CPU (measured ~1.4s), followed by asynchronous ring-buffering 1–2 chunks ahead for non-blocking playback ($\text{RTF} = 1.03\times$ FP16).
  3. Pipe synthesized 24 kHz 16-bit mono PCM into NAudio `BufferedWaveProvider` driving WASAPI audio endpoints.
  4. Use sentence-exact chunk boundaries combined with character-ratio duration interpolation for word-highlight visual synchronization.
  5. Enforce an aggressive 5-minute idle disposal policy to release the ONNX engine (+218 MB RAM) back to the OS when reading is paused.
- **Consequences:** High-quality neural narration runs completely offline with zero Python dependencies, modest memory footprint (~218 MB), and responsive startup.

---

## ADR-007: `llama-server` Process Lifecycle & Resource Governor
- **Status:** Accepted (empirically validated in Spike S3)
- **Context:** Folio requires local LLM/VLM execution (`FR-AIR-01..07`) without zombie processes, network exposure, or audio starvation during concurrent reading and text-to-speech narration.
- **Decision:**
  1. Manage `llama-server` as an isolated child process tied to a Win32 Job Object with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE (0x2000)`. When the Folio parent process exits or crashes, the OS kernel unconditionally terminates the server process tree.
  2. Enforce loopback isolation: bind exclusively to `127.0.0.1` on a dynamically assigned free port, authenticated via a per-session 128-bit cryptographically random bearer token. Unauthenticated requests are rejected with HTTP 401 Unauthorized.
  3. Enforce the Resource Governor RAM guard before spawning or loading models: verify `GlobalMemoryStatusEx` has $\ge \text{modelRAM} + 2.0\text{ GB}$ free physical RAM.
  4. Implement dynamic thread and priority governance: allocate $\approx \text{cores}/2$ threads by default, and drop server priority to `ProcessPriorityClass.BelowNormal` whenever TTS narration is active to protect audio playback from buffer starvation.
  5. Model weights must be verified against their SHA-256 catalog checksum on download, and support HTTP Range resuming.
- **Consequences:** Measured 57.47 tokens/sec on CPU for Qwen2.5-0.5B (TTFT 269 ms) with 495 MB RAM footprint. Zero zombie processes guaranteed by the Windows kernel.

---

## ADR-008: Document Layout Analysis & Content Classification Engine
- **Status:** Accepted (empirically validated in Spike S4)
- **Context:** Text reflow (`FR-RFL-01`) and read-aloud smart skipping (`FR-TTS-05`) require high-accuracy header/footer exclusion ($\ge 95\%$) and reading order reconstruction without horizontal column interleaving.
- **Decision:**
  1. Adopt `UglyToad.PdfPig` (0.1.16) for headless text extraction, font metrics, and page geometry.
  2. Implement horizontal whitespace gutter detection (> 15 points) during line assembly to prevent cross-column text merging.
  3. Apply normalized margin boundary detection (top/bottom 12%) combined with repetition heuristics across sampled pages to exclude running headers, running footers, and page numbers.
  4. Detect footnotes and citations using regex pattern classifiers and font-size differential rules.
- **Consequences:** Measured 192.2 pages/sec extraction throughput on a 300-page book with 100% header/footer recall, 100% multi-column reading order accuracy, and resilient error recovery on corrupt documents. No native C++ PDF library is needed for document text analysis.





