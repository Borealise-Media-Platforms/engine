// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The game's packages (WebContent.cs). The page starts downloading them as it opens, beside the .NET runtime, which
// takes them when it runs: asked for from .NET instead, they came one after the other and only once it was up, and a
// weak phone spent longer handing it each few KB of a file than downloading it.

const RETRIES = 3;

/** A download that brings nothing for this long is given up and asked for again: a phone that changed networks can hold a dead connection for minutes, and nothing else would end it. */
const STALLED_MS = 20_000;

const downloads = new Map<string, Promise<Uint8Array>>();
const fetched = new Map<string, Uint8Array>();
const sizes = new Map<string, { loaded: number; total: number }>();
let onProgress: (part: number) => void = () => {};

function report(address: string, loaded: number, total: number): void {
    sizes.set(address, { loaded, total: Math.max(loaded, total) });
    let all = 0, here = 0;
    for (const s of sizes.values()) { all += s.total; here += s.loaded; }
    onProgress(all > 0 ? here / all : 0);
}

async function once(address: string): Promise<Uint8Array> {
    const stop = new AbortController();
    let watch: ReturnType<typeof setTimeout> | undefined;
    const alive = () => { clearTimeout(watch); watch = setTimeout(() => stop.abort(new Error(`${address}: nothing came for ${STALLED_MS / 1000} s`)), STALLED_MS); };
    alive();
    try {
        return await read(address, stop.signal, alive);
    } finally {
        clearTimeout(watch);
    }
}

async function read(address: string, signal: AbortSignal, alive: () => void): Promise<Uint8Array> {
    const response = await fetch(address, { signal });
    alive();
    if (!response.ok) throw Object.assign(new Error(`${address}: ${response.status}`), { refused: response.status < 500 });
    const total = Number(response.headers.get('content-length') ?? 0);
    if (!response.body) return new Uint8Array(await response.arrayBuffer());
    const reader = response.body.getReader();
    const parts: Uint8Array[] = [];
    let loaded = 0;
    for (;;) {
        const { done, value } = await reader.read();
        if (done) break;
        alive();
        parts.push(value);
        report(address, loaded += value.length, total);
    }

    report(address, loaded, loaded); // compressed on the way, the length was the packed one
    const bytes = new Uint8Array(loaded);
    let at = 0;
    for (const part of parts) { bytes.set(part, at); at += part.length; }
    return bytes;
}

/** A phone's network drops out for a moment more often than a server refuses: a few tries, a little apart. */
async function download(address: string): Promise<Uint8Array> {
    for (let i = 1; ; i++) {
        try {
            return await once(address);
        } catch (error) {
            if (i > RETRIES || (error as { refused?: boolean }).refused) throw error;
            await new Promise(resolve => setTimeout(resolve, 700 * i));
        }
    }
}

function start(address: string): Promise<Uint8Array> {
    let started = downloads.get(address);
    if (!started) {
        started = download(address);
        started.catch(() => downloads.delete(address)); // whoever asks next tries again; an early download nobody awaits yet is no error of the page's
        downloads.set(address, started);
    }

    return started;
}

/** Starts the packages the manifest in `folder` lists; what is left for later (kind "deferred") is not. */
export function prefetchContent(folder: string, progress: (part: number) => void): void {
    onProgress = progress;
    void start(`${folder}package.sig`).catch(() => {});
    void start(`${folder}package.json`).then(bytes => {
        const manifest = JSON.parse(new TextDecoder().decode(bytes)) as { packages?: { file: string; kind: string }[] };
        for (const { file, kind } of manifest.packages ?? []) if (kind !== 'deferred') void start(folder + file).catch(() => {});
    }).catch(() => {}); // the game asks for the same files, checks them and says what is wrong
}

/** Resolves to the file's length once it is here; contentTake then hands it over. */
export async function contentFetch(address: string): Promise<number> {
    const bytes = await start(address);
    fetched.set(address, bytes);
    return bytes.length;
}

/** Copies a fetched file into `view` and forgets it. */
export function contentTake(address: string, view: MemoryView): void {
    view.set(fetched.get(address) ?? new Uint8Array());
    fetched.delete(address);
    downloads.delete(address);
}
