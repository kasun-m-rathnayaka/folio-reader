# Releasing Folio

Folio ships two ways from one tag: a **Microsoft Store** package (MSIX) and an **auto-updating download** (Velopack, from
GitHub Releases). The website (`site/`) is published by GitHub Pages. Decisions: ADR-011 in `decisions.md`.

## One-time setup (only the owner can do these)

1. **Merge to `main`.** The Pages workflow only deploys from `main`; releases are tagged on `main`.
2. **Enable GitHub Pages:** repository Settings → Pages → Build and deployment → Source: **GitHub Actions**. Run the
   "Website" workflow (Actions → Website → Run workflow) or push a change under `site/`. The site appears at
   `https://kasun-m-rathnayaka.github.io/folio-reader/`.
3. **Microsoft Partner Center:** create a developer account (individual accounts have a one-time registration fee),
   then Apps and games → New product → MSIX or PWA app → reserve the name **Folio Reader**.
4. **Store identity.** In Partner Center, Product management → Product identity shows three values. Save them as
   repository **variables** (Settings → Secrets and variables → Actions → Variables):

   | Variable | Partner Center field |
   |---|---|
   | `STORE_IDENTITY_NAME` | Package/Identity/Name (e.g. `12345Name.FolioReader`) |
   | `STORE_PUBLISHER` | Package/Identity/Publisher (e.g. `CN=…`) |
   | `STORE_PUBLISHER_DISPLAY_NAME` | Package/Properties/PublisherDisplayName |

   Until they are set the MSIX is built with placeholder identity: fine for CI, rejected by the Store.
5. **Optional, later:** a code-signing certificate for the download. Store the signtool arguments as the secret
   `SIGN_PARAMS` (Velopack's `--signParams`); with it SmartScreen stops warning once reputation builds. Partner Center API
   credentials would allow automatic Store submissions; today the upload is manual.

## Releasing a version

1. Make sure `main` is green (build, tests, Windows job).
2. Tag and push: `git tag v1.0.0 && git push origin v1.0.0` (version = tag without the `v`; `major.minor.patch`).
3. `release.yml` runs the full verification again, then on Windows: self-contained publish → `vpk pack` (pack id
   `FolioReader`, deltas from earlier releases) → MSIX → GitHub release with generated notes. Assets: `FolioReader-win-Setup.exe`
   (stable name used by the website link), `*-full.nupkg`, `*-delta.nupkg`, `releases.win.json`, and
   `FolioReader-<version>.0-x64.msix`.
4. Installed copies of the download find the release within a day and offer "Restart to update".
5. **Store:** Partner Center → the app → Start update / Start submission → Packages: upload the `.msix` from the GitHub
   release (Partner Center signs it). First submission also needs the listing, age rating, pricing and privacy URL from
   `store-listing.md`. Certification usually takes up to a few business days.
6. After the first Store approval, copy the product URL (`https://apps.microsoft.com/detail/<product id>`) into
   `site/index.html` (replace the "Microsoft Store: Coming soon" button's `href` and remove its `aria-disabled`), run
   `node src/Folio.UI/scripts/check-site.mjs`, and push to `main`. `apps.microsoft.com` is already allowed by the check.

Never reuse a version number, and never use `Folio` as the pack id (it is the library folder).

## Custom domain for the website

Choose and buy a domain, then:

1. Add `site/CNAME` containing only the domain (for example `folioreader.example`). `src/Folio.UI/scripts/check-site.mjs` rejects a `CNAME`
   file on purpose, so nobody adds it before the domain exists: remove that rule (the `CNAME` line in the script) in the
   same commit.
2. At the DNS provider:
   - subdomain (`www`): a `CNAME` record to `kasun-m-rathnayaka.github.io`;
   - apex domain: `A` records to `185.199.108.153`, `185.199.109.153`, `185.199.110.153`, `185.199.111.153` (and `AAAA`
     `2606:50c0:8000::153`, `2606:50c0:8001::153`, `2606:50c0:8002::153`, `2606:50c0:8003::153`).
3. Settings → Pages → Custom domain: enter it, wait for the DNS check, tick **Enforce HTTPS**.
4. Update the absolute `og:image` URL in `site/*.html`, the privacy URL in the Store listing, and `AboutLinks`
   (`src/Folio.UI/Services/AboutLinks.cs`) if it should point to the new domain.

## Checks that need a Windows PC

CI proves the packages build; it cannot click through them. Before the first public release, on a clean Windows 10/11 PC:

- Install `FolioReader-win-Setup.exe`; Folio starts; Start menu entry exists; Settings → About shows the version and the
  channel "Direct download".
- Publish a newer tag; within a day (or Settings → Check now) the sidebar shows **Restart to update**; restart lands on the
  new version with the library intact.
- With Folio running, "Open with → Folio" on a PDF imports into the running window instead of starting a second one.
- Uninstall: program and WebView2 cache removed, `%LocalAppData%\Folio` kept.
- Sideload the MSIX (Developer Mode, `Add-AppxPackage`, needs a test certificate) or use the Store flight; About shows the
  channel "Microsoft Store"; data is under the package's LocalState folder.
- Open the website: pages load, no console errors, download link starts the download.
