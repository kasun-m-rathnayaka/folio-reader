// Asset gate (SPEC: testing — "All referenced assets present; no remote URLs").
import { readFile, readdir } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { resolve, dirname, join } from 'node:path';
import { existsSync } from 'node:fs';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repo = resolve(root, '../..');
const fail = message => { console.error(`✗ ${message}`); process.exitCode = 1; };

// 1. PDF.js renderer and worker share the pinned version.
const manifest = JSON.parse(await readFile(resolve(root, 'package.json'), 'utf8'));
const version = manifest.dependencies['pdfjs-dist'];
for (const name of ['pdf.min.mjs', 'pdf.worker.min.mjs']) {
    const source = await readFile(resolve(root, 'wwwroot/lib/pdfjs', name), 'utf8');
    if (!source.includes(`pdfjsVersion = ${version}`)) fail(`${name} does not match PDF.js ${version}`);
}
const pdfjsDir = resolve(root, 'wwwroot/lib/pdfjs');
const required = { cmaps: ['UniGB-UCS2-H.bcmap', 'UniJIS-UCS2-H.bcmap', 'Adobe-Japan1-UCS2.bcmap'], standard_fonts: ['FoxitSerif.pfb', 'LiberationSans-Regular.ttf', 'LICENSE_FOXIT'], iccs: ['CGATS001Compat-v2-micro.icc'], wasm: ['openjpeg.wasm', 'jbig2.wasm', 'qcms_bg.wasm'] };
for (const [folder, names] of Object.entries(required))
    for (const name of names) if (!existsSync(join(pdfjsDir, folder, name))) fail(`missing PDF.js asset ${folder}/${name} (run npm run vendor:pdfjs)`);
// When node_modules is present (CI runs npm ci first) the vendored copies must match the pinned package byte for byte.
const pdfjsSource = resolve(root, 'node_modules/pdfjs-dist');
if (existsSync(pdfjsSource)) {
    const { folders, skip } = await import('./vendor-pdfjs.mjs');
    const same = async (a, b) => existsSync(b) && Buffer.compare(await readFile(a), await readFile(b)) === 0;
    for (const name of ['pdf.min.mjs', 'pdf.worker.min.mjs'])
        if (!await same(join(pdfjsSource, 'build', name), join(pdfjsDir, name))) fail(`${name} differs from pdfjs-dist ${version}`);
    for (const folder of folders)
        for (const name of await readdir(join(pdfjsSource, folder)))
            if (!skip.test(name) && !await same(join(pdfjsSource, folder, name), join(pdfjsDir, folder, name))) fail(`${folder}/${name} differs from pdfjs-dist ${version}`);
}
console.log(`Verified PDF.js ${version}: renderer, worker, character maps, standard fonts and decoders match.`);

// 2. Every font the stylesheets reference is present.
const css = await readFile(resolve(root, 'wwwroot/css/folio.css'), 'utf8');
const fonts = [...css.matchAll(/url\(\.\.\/fonts\/([^)]+)\)/g)].map(m => m[1]);
for (const font of fonts) if (!existsSync(resolve(root, 'wwwroot/fonts', font))) fail(`missing font ${font}`);
if (!existsSync(resolve(root, 'wwwroot/fonts', 'OFL-Inter.txt'))) fail('missing font licence OFL-Inter.txt');
// One typeface throughout: Inter (system fallbacks only). Any other family declared in the app's stylesheets fails the check.
for (const sheet of ['folio.css', 'folio-library.css', 'folio-reader.css']) {
    const text = await readFile(resolve(root, 'wwwroot/css', sheet), 'utf8');
    for (const [, family] of text.matchAll(/font-family:\s*([^;}]+)/g))
        if (!/^(?:'Inter'|var\(--folio-font\)|inherit)/.test(family.trim())) fail(`${sheet} declares font-family ${family.trim()}; Folio uses Inter only`);
}
console.log(`Verified ${fonts.length} self-hosted font files, the Inter licence and a single typeface.`);

// 3. No runtime request leaves the device: no remote stylesheets, fonts, scripts, imports or workers.
const remote = /(url\(\s*['"]?https?:|@import\s+['"]?https?:|<(?:script|link)[^>]+(?:src|href)=["']https?:|\bimport\s*\(\s*["']https?:|\bfrom\s*["']https?:|new\s+Worker\(\s*["']https?:)/i;
const scan = async (dir, filter) => {
    for (const entry of await readdir(dir, { withFileTypes: true })) {
        const path = join(dir, entry.name);
        if (entry.isDirectory()) { if (entry.name !== 'lib') await scan(path, filter); continue; }
        if (!filter.test(entry.name)) continue;
        const text = await readFile(path, 'utf8');
        if (remote.test(text)) fail(`${path.slice(repo.length + 1)} references a remote URL`);
    }
};
await scan(resolve(root, 'wwwroot'), /\.(css|js|mjs)$/);
for (const page of ['src/Folio.Desktop/wwwroot/index.html'])
    if (existsSync(resolve(repo, page)) && remote.test(await readFile(resolve(repo, page), 'utf8'))) fail(`${page} references a remote URL`);
console.log('Verified no remote URLs in styles, scripts or host pages.');
if (process.exitCode) throw new Error('Asset verification failed.');
