# Folio — working rules for Claude Code

Folio is a Windows-only PDF library and reader (WPF + WebView2 + Blazor + PDF.js + SQLite). Architecture:
docs/how-folio-works.md. Decisions: docs/decisions.md (ADR-010 describes the current shape). Original product spec:
docs/Folio-PDF-Reader-Spec.md (superseded where the decision log differs).

## Workflow
- After each step: build, run the tests that apply, commit. Record any change to a decision in docs/decisions.md with the reason.
- A change is done only when CI passes, including the Windows job (it also publishes self-contained, packs the Velopack installer and builds the MSIX).
- If a gate fails twice for the same reason, stop, write down what failed and why, and ask.

## Commands
- Build (Linux): dotnet build Folio.sln -c Release -m:1 -warnaserror -p:EnableWindowsTargeting=true
- .NET tests (Linux): dotnet test tests/Folio.Domain.Tests; dotnet test tests/Folio.Infrastructure.Tests
- .NET tests (Windows only): tests/Folio.Desktop.Tests, tests/Folio.Platform.Windows.Tests
- JS: cd src/Folio.UI && npm ci && npm run check && npm test
- Reader engine: cd src/Folio.UI && npm run test:reader (set FOLIO_BROWSER_PATH to a Chromium binary on Linux)
- PDF.js update: change the pinned pdfjs-dist, then npm run vendor:pdfjs
- Website check: cd src/Folio.UI && node scripts/check-site.mjs (also part of `npm run check`)
- Release (Windows CI, on a `v<x.y.z>` tag): Velopack installer + MSIX; see docs/releasing.md. Local MSIX: pwsh packaging/msix/build-msix.ps1 -Version <x.y.z> -PublishDir <publish folder> -OutDir <out>

## Rules
- Shared projects target net10.0 only. Windows code lives in Folio.Platform.Windows or Folio.Desktop.
- No 3D, WebGL or CSS 3D transforms; no web host. Motion is limited to the 150 ms library/reader crossfade and the hover
  lift, and both respect the Motion setting.
- One typeface: Inter (no serif, no monospace). Use `var(--folio-font)`; do not add another `font-family`.
- Overall size: change `UiScale.Base` (WebView2 zoom factor, set from the shell's `ui-scale` message), not individual sizes or CSS `zoom`.
- WebView2 zoom stays off for the user (`IsZoomControlEnabled`/`IsPinchZoomEnabled` off; only the app sets `ZoomFactor`); the reader handles Ctrl+wheel itself.
- No component libraries: use FolioButton, IconButton, Menu, DialogService/FolioDialog and the tokens in folio.css.
  Every icon-only button needs a Label (accessible name and tooltip). Sentence-case labels; one primary action per screen.
- Never query SQLite or parse PDFs on the UI thread: go through OffUiThreadLibraryService, ScopedWork or Task.Run.
- Runtime files stay on the system drive under %LocalAppData%\Folio (WebView2 cache in %LocalAppData%\Folio\WebView2);
  nothing is written next to the executable.
- No runtime network requests: fonts, scripts, PDF.js data and workers are bundled. The one exception is the Velopack update
  check against GitHub Releases in the direct-download build (off-switchable in Settings; ADR-011). The website (`site/`) loads nothing remote either.
- Velopack pack id stays `FolioReader` (program folder `%LocalAppData%\FolioReader`); never `Folio`, which is the library folder.
- Licence is proprietary (LICENSE); do not add code or assets whose licence conflicts, and list new third-party components in THIRD-PARTY-NOTICES.md.
- No Stripe Press assets, fonts or copied layouts.
- Marginalia, the Notebook, OCR and quote with citation are removed: do not reintroduce them.
- Pin exact versions for pdfjs-dist and playwright.

## Environment notes (cloud container)
- The .NET 10.0.4xx SDK is not reachable from builds.dotnet.microsoft.com here. Install it from Microsoft's Debian 12 apt
  repo (packages.microsoft.com/debian/12/prod: dotnet-sdk-10.0 and its runtime/targeting/host packages), extracted into ~/.dotnet.
- Cloud sessions may be restricted to one development branch.
