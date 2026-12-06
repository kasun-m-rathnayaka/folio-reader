// The website (site/) must be self-contained: no remote fonts, scripts, styles or images, local links must exist, and
// outbound links may only go to GitHub, the Microsoft Store and Microsoft short links.
import { readFileSync, readdirSync, existsSync, statSync } from 'node:fs';
import { dirname, join, resolve, extname } from 'node:path';
import { fileURLToPath } from 'node:url';

const site = resolve(dirname(fileURLToPath(import.meta.url)), '../../../site');
const linkHosts = new Set(['github.com', 'docs.github.com', 'apps.microsoft.com', 'www.microsoft.com', 'aka.ms', 'go.microsoft.com', 'developer.microsoft.com']);
const metaHosts = new Set([...linkHosts, 'kasun-m-rathnayaka.github.io']);
const problems = [];
const walk = dir => readdirSync(dir).flatMap(n => { const p = join(dir, n); return statSync(p).isDirectory() ? walk(p) : [p]; });
const files = walk(site);
const rel = p => p.slice(site.length + 1);

for (const required of ['index.html', 'privacy.html', 'terms.html', 'support.html', 'style.css'])
    if (!existsSync(join(site, required))) problems.push(`missing ${required}`);
if (existsSync(join(site, 'CNAME'))) problems.push('site/CNAME exists: add it only when the custom domain is chosen (docs/releasing.md)');

const checkLocal = (file, ref) => {
    const path = ref.split('#')[0].split('?')[0];
    if (!path) return;
    const target = resolve(dirname(file), path);
    if (!target.startsWith(site) || !existsSync(target)) problems.push(`${rel(file)}: broken local reference ${ref}`);
};
const checkRemote = (file, ref, allowed, what) => {
    let host; try { host = new URL(ref).hostname; } catch { problems.push(`${rel(file)}: bad URL ${ref}`); return; }
    if (!allowed.has(host)) problems.push(`${rel(file)}: ${what} ${ref} (host ${host} is not allowed)`);
};
const isRemote = ref => /^(https?:)?\/\//i.test(ref);

for (const file of files.filter(f => ['.html', '.css'].includes(extname(f)))) {
    const text = readFileSync(file, 'utf8');
    if (extname(file) === '.css') {
        for (const m of text.matchAll(/url\(\s*['"]?([^'")]+)['"]?\s*\)/g)) {
            if (m[1].startsWith('data:')) continue;
            isRemote(m[1]) ? problems.push(`${rel(file)}: remote url(${m[1]})`) : checkLocal(file, m[1]);
        }
        if (/@import/.test(text)) problems.push(`${rel(file)}: @import is not allowed`);
        continue;
    }
    if (/<script\b/i.test(text)) problems.push(`${rel(file)}: no scripts expected on the site`);
    for (const m of text.matchAll(/<(a|link|img|source|script|iframe)\b[^>]*>/gi)) {
        const tag = m[1].toLowerCase(), attr = /\b(?:href|src)\s*=\s*"([^"]*)"/i.exec(m[0]);
        if (!attr) { if (tag === 'img') problems.push(`${rel(file)}: <img> without src`); continue; }
        const ref = attr[1];
        if (/^(mailto:|tel:|#)/.test(ref)) continue;
        if (tag === 'a') isRemote(ref) ? checkRemote(file, ref, linkHosts, 'link') : checkLocal(file, ref);
        else isRemote(ref) ? problems.push(`${rel(file)}: remote <${tag}> ${ref}`) : checkLocal(file, ref);
        if (tag === 'img' && !/\balt\s*=/.test(m[0])) problems.push(`${rel(file)}: <img ${ref}> has no alt attribute`);
    }
    for (const m of text.matchAll(/<meta\b[^>]*\bcontent\s*=\s*"(https?:\/\/[^"]+)"/gi)) checkRemote(file, m[1], metaHosts, 'meta URL');
    const ids = new Set([...text.matchAll(/\bid="([^"]+)"/g)].map(m => m[1]));
    for (const m of text.matchAll(/<a\b[^>]*\bhref="#([^"]+)"/gi)) if (!ids.has(m[1])) problems.push(`${rel(file)}: #${m[1]} has no matching id`);
    if (!/<title>[^<]+<\/title>/.test(text)) problems.push(`${rel(file)}: missing <title>`);
    if (!/<html lang="/.test(text)) problems.push(`${rel(file)}: missing lang`);
}
for (const file of files.filter(f => ['.webp', '.png', '.jpg'].includes(extname(f))))
    if (statSync(file).size > 400_000) problems.push(`${rel(file)}: ${Math.round(statSync(file).size / 1024)} KB is too large for a web image`);

if (problems.length) { console.error(problems.join('\n')); process.exit(1); }
console.log(`site OK (${files.length} files)`);
