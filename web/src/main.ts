// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Starts .NET when the page loads the bundle; Program.Main loads the game and runs it until it ends, then reports its
// exit code. Not awaited at the top level: .NET imports this same module while the game starts, and an import waits
// for the module's evaluation to end.

import { prefetchContent } from './host/content';

const element = (id: string) => document.getElementById(id)!;

/** What the page itself says, before the game has its own words: English, or the browser's language if it is here. */
const words = {
    en: {
        loading: 'Loading…', retry: 'Try again', details: 'The browser console has the details.', stopped: 'The game stopped.',
        content: 'The game files did not download, or arrived damaged. Check the connection and try again.',
        code: 'The game code failed to load.',
        webgl: 'This browser cannot run the game: it needs WebGL 2. Update the browser, turn on hardware acceleration, or open the game in another one.',
        start: 'The game could not start. Check the connection and try again.',
        old: 'This browser is too old for the game. Update it, or open the game in another one.',
    },
    pl: {
        loading: 'Wczytywanie…', retry: 'Spróbuj ponownie', details: 'Szczegóły są w konsoli przeglądarki.', stopped: 'Gra się zatrzymała.',
        content: 'Pliki gry nie pobrały się albo są uszkodzone. Sprawdź połączenie i spróbuj ponownie.',
        code: 'Nie udało się wczytać kodu gry.',
        webgl: 'Ta przeglądarka nie uruchomi gry: potrzebne jest WebGL 2. Zaktualizuj ją, włącz akcelerację sprzętową albo otwórz grę w innej.',
        start: 'Nie udało się uruchomić gry. Sprawdź połączenie i spróbuj ponownie.',
        old: 'Ta przeglądarka jest za stara na tę grę. Zaktualizuj ją albo otwórz grę w innej.',
    },
};
const language = navigator.language.slice(0, 2) === 'pl' ? 'pl' : 'en';
const say = words[language];
const messages: Record<number, string> = { 2: say.content, 3: say.code, 4: say.webgl };

/** Shows `text` over the canvas, or hides the status with ""; the running game hides it itself (platform/window.ts, started). */
const brlsStatus = (text: string) => { element('brls-text').textContent = text; element('brls-status').hidden = !text; };

/** The bar under the status, 0 to 1. It only grows: the runtime and the game's content each report their own part. */
let shown = 0;
const brlsProgress = (part: number) => { shown = Math.max(shown, Math.min(1, part)); element('brls-fill').style.width = `${Math.round(shown * 100)}%`; };

/** The start failed: why, and a way to try again instead of a dead page. */
function fail(text: string): void {
    brlsStatus(text);
    element('brls-bar').hidden = true;
    if (notice) notice.hidden = true;
    const retry = element('brls-retry');
    retry.textContent = say.retry;
    retry.hidden = false;
    retry.onclick = () => location.reload();
}

// The script's own address (brls.<hash>.js?built=<time>): .NET imports exactly this, so it gets this module and not
// a second copy of it, as another address would.
Object.assign(globalThis, { brlsStatus, brlsProgress, brlsScript: import.meta.url });
document.documentElement.lang = language;
brlsStatus(say.loading);
const notice = document.getElementById('brls-notice');
if (notice) notice.textContent = notice.dataset[language] ?? notice.dataset.en ?? '';

const RUNTIME_PART = 0.85; // most of what downloads is the runtime, the rest is the game's content; both at once
let runtimePart = 0, contentPart = 0;
const downloaded = () => brlsProgress(RUNTIME_PART * runtimePart + (1 - RUNTIME_PART) * contentPart);

/** What the build wrote on the page (WebExport.DressPage): the content's folder, and the runtime's hash. */
const { content: contentFolder, build: runtimeHash } = document.documentElement.dataset;
if (contentFolder) prefetchContent(contentFolder, part => { contentPart = part; downloaded(); });

async function runtimeTag(): Promise<string> {
    const head = await fetch('./_framework/dotnet.js', { method: 'HEAD', cache: 'no-store' });
    return head.headers.get('etag') ?? head.headers.get('last-modified') ?? String(Date.now());
}

async function run(): Promise<void> {
    try {
        // dotnet.js names the runtime's files under a fixed name of its own, which a CDN may keep for hours (Cloudflare's
        // browser TTL overrides no-cache on .js): a stale one pairs an old runtime with a new library. Its ETag, asked
        // past every cache, names this build; .NET passes the query on to every file it loads, so a new build is all
        // new addresses and an unchanged one stays cached. An exported page, which is never cached, already names it.
        const build = runtimeHash ?? encodeURIComponent(await runtimeTag());
        // The .NET runtime, published next to this script in _framework/ (external to the bundle).
        const { dotnet } = await import(`./_framework/dotnet.js?build=${build}`);
        const { runMain } = await dotnet
            .withModuleConfig({ onDownloadResourceProgress: (loaded: number, total: number) => { runtimePart = loaded / Math.max(1, total); downloaded(); } })
            .create();
        const exit: number = await runMain();
        if (exit !== 0) fail(messages[exit] ?? `${say.stopped} (${exit})\n${say.details}`);
    } catch (e) {
        fail(typeof WebAssembly === 'undefined' || /SIMD/.test(String(e)) ? say.old : say.start); // SIMD: games with 3D physics
        throw e;
    }
}

void run();
