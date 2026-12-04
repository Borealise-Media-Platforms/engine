// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine.
//
// Writes the browser host's page and its one script, mnvt.<hash>.js (minified: one line), into web/dist, where
// MNVTEngine.WebHost publishes them from (the site's root). The host's build runs it (MnvtBundleWeb); by hand:
//
//   npm run build                bundle web/src into web/dist
//   npm run build -- --pretty    readable, with the sources' comments, to debug in a browser

import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { bundle, BundleError } from './bundler.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const src = path.join(here, 'src'), dist = path.join(here, 'dist');

/** The site's script: its entry, the name the page source loads it by, and what stays an import (the .NET runtime). */
const script = { entry: 'index.ts', out: 'mnvt.js', external: ['./_framework/dotnet.js'] };

const header = [
    '// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>',
    '// SPDX-License-Identifier: MIT',
    "// Part of MNVTEngine. The browser host's one script: it starts .NET, and the engine's [JSImport]s call it.",
    `// Generated from web/src/${script.entry} by web/bundle.mjs.`,
    '',
].join('\n');

/**
 * The script as mnvt.<hash>.js, and the page loading it as mnvt.<hash>.js?built=<unix time>: a new script is a new
 * address, so browsers and CDNs never serve a stale one. The time is the build that first made this script, kept while
 * the script stays the same.
 */
function outputs(minified) {
    const code = `${header}${bundle(path.join(src, script.entry), { external: script.external, minified }).trimEnd()}\n`;
    const name = `mnvt.${crypto.createHash('sha256').update(code).digest('hex').slice(0, 10)}.js`;
    const page = fs.readFileSync(path.join(src, 'index.html'), 'utf8').replace(/\r\n/g, '\n');
    if (!page.includes(`src="${script.out}"`)) throw new BundleError(`web/src/index.html: no <script src="${script.out}"> to point at the bundle`);
    const previous = path.join(dist, 'index.html');
    const kept = fs.existsSync(previous) ? fs.readFileSync(previous, 'utf8').match(new RegExp(`src="${name.replaceAll('.', '\\.')}\\?built=(\\d+)"`)) : null;
    const built = kept ? kept[1] : Math.floor(Date.now() / 1000);
    return new Map([[name, code], ['index.html', page.replace(`src="${script.out}"`, `src="${name}?built=${built}"`)]]);
}

try {
    const files = outputs(!process.argv.includes('--pretty'));
    fs.mkdirSync(dist, { recursive: true });
    for (const name of fs.readdirSync(dist)) {
        if (!files.has(name)) fs.rmSync(path.join(dist, name)); // the last build's script, under its old hash
    }

    for (const [name, content] of files) fs.writeFileSync(path.join(dist, name), content);
    console.log(`web/dist: ${[...files.keys()].join(', ')}`);
} catch (error) {
    if (!(error instanceof BundleError)) throw error;
    console.error(error.message);
    process.exit(1);
}
