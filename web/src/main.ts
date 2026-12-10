// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Starts .NET when the page loads the bundle; Program.Main loads the game and runs it until it ends, then reports its
// exit code. Not awaited at the top level: .NET imports this same module while the game starts, and an import waits
// for the module's evaluation to end.

const status = document.getElementById('brls-status')!;
const messages: Record<number, string> = {
    2: 'The game content is missing or damaged.',
    3: 'The game code failed to load.',
    4: 'This browser cannot run the game: it needs WebGL 2.',
};

/** Shows `text` over the canvas, or hides the status with "" (the game calls it while loading). */
const brlsStatus = (text: string) => { status.textContent = text; status.style.display = text ? 'flex' : 'none'; };
// The script's own address (brls.<hash>.js?built=<time>): .NET imports exactly this, so it gets this module and not
// a second copy of it, as another address would.
Object.assign(globalThis, { brlsStatus, brlsScript: import.meta.url });

async function run(): Promise<void> {
    try {
        // dotnet.js names the runtime's files under a fixed name of its own, which a CDN may keep for hours (Cloudflare's
        // browser TTL overrides no-cache on .js): a stale one pairs an old runtime with a new library. Its ETag, asked
        // past every cache, names this build; .NET passes the query on to every file it loads, so a new build is all
        // new addresses and an unchanged one stays cached.
        const head = await fetch('./_framework/dotnet.js', { method: 'HEAD', cache: 'no-store' });
        const build = encodeURIComponent(head.headers.get('etag') ?? head.headers.get('last-modified') ?? String(Date.now()));
        // @ts-expect-error: the .NET runtime, published next to this script in _framework/ (external to the bundle)
        const { dotnet } = await import(`./_framework/dotnet.js?build=${build}`);
        const { runMain } = await dotnet.create();
        const exit: number = await runMain();
        if (exit !== 0) brlsStatus((messages[exit] ?? 'The game stopped (code ' + exit + ').') + '\nThe browser console has the details.');
    } catch (e) {
        brlsStatus('The game could not start.\n' + e);
        throw e;
    }
}

void run();
