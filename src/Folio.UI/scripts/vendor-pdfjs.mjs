// Copies the pinned pdfjs-dist runtime into wwwroot/lib/pdfjs: renderer, worker, character maps (CJK and other
// non-embedded encodings), standard fonts (PDFs that do not embed Helvetica/Times/Courier), ICC profiles and the
// WebAssembly image decoders (JPEG 2000, JBIG2, colour management). Run after changing the pdfjs-dist version:
//   npm ci && npm run vendor:pdfjs
import { cp, mkdir, rm } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { resolve, dirname } from 'node:path';

export const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
export const source = resolve(root, 'node_modules/pdfjs-dist');
export const target = resolve(root, 'wwwroot/lib/pdfjs');
// The scripting sandbox (quickjs) is left out: Folio never runs JavaScript from PDFs. The no-wasm fallbacks are left
// out: WebView2 always has WebAssembly.
export const folders = ['cmaps', 'standard_fonts', 'iccs', 'wasm'];
export const skip = /^(quickjs-eval\.|.*_nowasm_fallback\.js$)/;

if (process.argv[1] === fileURLToPath(import.meta.url)) {
    await mkdir(target, { recursive: true });
    for (const name of ['pdf.min.mjs', 'pdf.worker.min.mjs'])
        await cp(resolve(source, 'build', name), resolve(target, name));
    for (const folder of folders) {
        await rm(resolve(target, folder), { recursive: true, force: true });
        await cp(resolve(source, folder), resolve(target, folder), { recursive: true, filter: path => !skip.test(path.split(/[\\/]/).pop()) });
    }
    console.log(`Copied PDF.js runtime files to ${target}`);
}
