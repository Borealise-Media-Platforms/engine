// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// ECDSA signature checks of game packages (Web Crypto, which needs https or localhost).

const bytes = (b64: string) => Uint8Array.from(atob(b64), c => c.charCodeAt(0));

/** P-256 / SHA-256, a raw 64-byte signature; all three arguments in base64. */
export async function verify(spki: string, data: string, signature: string): Promise<boolean> {
    const sig = bytes(signature);
    if (sig.length !== 64) return false;
    const key = await crypto.subtle.importKey('spki', bytes(spki), { name: 'ECDSA', namedCurve: 'P-256' }, false, ['verify']);
    return crypto.subtle.verify({ name: 'ECDSA', hash: 'SHA-256' }, key, sig, bytes(data));
}
