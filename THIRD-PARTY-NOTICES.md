# Third-party notices

Folio includes the components below. Each is used under its own licence; the full licence texts ship with the app
(`wwwroot/lib/...` and `wwwroot/fonts/` inside the program folder) and in the sources linked here.

| Component | Used for | Licence |
|---|---|---|
| [PDF.js](https://github.com/mozilla/pdf.js) (pdfjs-dist 6.4.299) © Mozilla and contributors | Drawing PDF pages, text layer, search | Apache-2.0 |
| PDF.js character maps © Adobe and contributors | Non-embedded CJK and other encodings | See `lib/pdfjs/cmaps/LICENSE` |
| Liberation Sans © Red Hat | Substitute for non-embedded Arial/Helvetica | Liberation Fonts licence: GPL-2.0 with font exception (`lib/pdfjs/standard_fonts/LICENSE_LIBERATION`) |
| Foxit standard fonts © PDFium Authors | Substitutes for non-embedded base-14 fonts | BSD-3-Clause (`lib/pdfjs/standard_fonts/LICENSE_FOXIT`) |
| OpenJPEG, PDFium JBIG2 and qcms decoders (WebAssembly builds in PDF.js) © their authors and Mozilla | JPEG 2000, JBIG2 and colour-managed images | BSD-2/3-Clause, Apache-2.0, MIT (`lib/pdfjs/wasm/LICENSE_*`) |
| ICC profile CGATS001Compat-v2-micro | Print-colour PDFs | CC0 1.0 (`lib/pdfjs/iccs/LICENSE`) |
| [Inter](https://github.com/rsms/inter) © The Inter Project Authors | Interface typeface | SIL OFL 1.1 (`fonts/OFL-Inter.txt`) |
| [Material Icons](https://github.com/google/material-design-icons) © Google | Button and menu icons | Apache-2.0 (`lib/material-icons/LICENSE.txt`) |
| [PdfPig](https://github.com/UglyToad/PdfPig) © UglyToad and contributors | Reading titles, text and covers from PDFs | Apache-2.0 |
| [SQLite](https://sqlite.org) with SQLitePCLRaw | Local database and full-text search | SQLite: public domain; SQLitePCLRaw: Apache-2.0 |
| .NET, ASP.NET Core Components, Entity Framework Core, Microsoft.Extensions.* © Microsoft | Application platform | MIT |
| Microsoft Edge WebView2 SDK and runtime © Microsoft | Embedded browser | WebView2 SDK licence / runtime terms (installed separately from Microsoft) |

Licences that require reproduction of their text (Apache-2.0, BSD, OFL, GPL font exception) are satisfied by the files named above, which are
distributed unchanged with Folio. The Folio application itself is covered by [LICENSE](LICENSE).
