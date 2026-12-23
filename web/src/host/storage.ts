// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Player settings and saves (WebStorage.cs), in localStorage. A browser may refuse it altogether (cookies blocked, some
// apps' own browsers): reading the property throws then, and the game plays on with nothing saved.

function store(): Storage | null {
    try { return window.localStorage; } catch { return null; }
}

export function storageKeys(prefix: string): string[] {
    const storage = store();
    const keys: string[] = [];
    for (let i = 0; storage && i < storage.length; i++) {
        const key = storage.key(i);
        if (key?.startsWith(prefix)) keys.push(key);
    }

    return keys;
}

export function storageGet(key: string): string { return store()?.getItem(key) ?? ''; }

/** False when the browser refused (storage full, or disabled in private browsing). */
export function storageSet(key: string, value: string): boolean {
    const storage = store();
    try { storage?.setItem(key, value); return storage !== null; } catch { return false; }
}

export function storageRemove(key: string): void { store()?.removeItem(key); }

/** Calls `save` when the page may not come back: a phone kills a page in the background without another word. */
export function storageOnLeave(save: () => void): void {
    document.addEventListener('visibilitychange', () => { if (document.hidden) save(); });
    window.addEventListener('pagehide', save);
}
