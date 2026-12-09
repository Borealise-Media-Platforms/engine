// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Player settings and saves (WebStorage.cs), in localStorage.

export function storageKeys(prefix: string): string[] {
    const keys: string[] = [];
    for (let i = 0; i < localStorage.length; i++) {
        const key = localStorage.key(i);
        if (key?.startsWith(prefix)) keys.push(key);
    }

    return keys;
}

export function storageGet(key: string): string { return localStorage.getItem(key) ?? ''; }

/** False when the browser refused (storage full, or disabled in private browsing). */
export function storageSet(key: string, value: string): boolean {
    try { localStorage.setItem(key, value); return true; } catch { return false; }
}

export function storageRemove(key: string): void { localStorage.removeItem(key); }
