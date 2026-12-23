// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.

import assert from 'node:assert/strict';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { bundle } from '../bundler.mjs';

const load = file => import(`data:text/javascript,${encodeURIComponent(bundle(path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'src', file)))}`);

/** Just enough of a page: listeners by event, on one target. */
function target() {
    const listeners = new Map();
    return {
        addEventListener: (type, f) => listeners.set(type, [...(listeners.get(type) ?? []), f]),
        removeEventListener: (type, f) => listeners.set(type, (listeners.get(type) ?? []).filter(x => x !== f)),
        fire: (type, event = {}) => (listeners.get(type) ?? []).forEach(f => f(event)),
        count: type => (listeners.get(type) ?? []).length,
    };
}

test('sound goes on when the page is back in front, once a gesture has let it', async t => {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    const page = target(), win = target();
    Object.assign(globalThis, { window: win, document: Object.assign(page, { hidden: false }) });
    const { resumeOnGestures } = await load('host/web-audio.ts');
    const calls = [];
    const context = { state: 'suspended', currentTime: 0, resume: async () => { calls.push('resume'); context.state = 'running'; }, suspend: async () => { calls.push('suspend'); } };
    const { stop } = resumeOnGestures(context);
    page.fire('visibilitychange');
    assert.deepEqual(calls, []); // a browser would only refuse
    win.fire('touchend');
    assert.deepEqual(calls, ['resume']);

    context.state = 'interrupted';
    page.fire('visibilitychange');
    assert.deepEqual(calls, ['resume', 'resume']);
    t.mock.timers.tick(700); // running, but its clock stands: Safari after a lock
    await Promise.resolve();
    await Promise.resolve();
    assert.deepEqual(calls, ['resume', 'resume', 'suspend', 'resume']);

    page.fire('visibilitychange');
    context.currentTime = 1;
    t.mock.timers.tick(700);
    assert.equal(calls.length, 4); // it plays: left alone
    stop();
    assert.equal(page.count('visibilitychange') + win.count('touchend') + win.count('pageshow'), 0);
});

test('packages download at once, once each, and deferred ones wait to be asked for', async () => {
    const asked = [];
    const files = {
        'D/package.sig': 'sig', 'D/globals.brlspack': 'globals', 'D/deferred.brlspack': 'music',
        'D/package.json': JSON.stringify({ packages: [{ file: 'globals.brlspack', kind: 'globals' }, { file: 'deferred.brlspack', kind: 'deferred' }] }),
    };
    globalThis.fetch = async address => { asked.push(address); return address in files ? new Response(files[address]) : new Response('', { status: 404 }); };
    const { prefetchContent, contentFetch, contentTake } = await load('host/content.ts');
    let part = 0;
    prefetchContent('D/', p => { part = p; });
    assert.equal(await contentFetch('D/package.json'), files['D/package.json'].length);
    assert.equal(await contentFetch('D/globals.brlspack'), 7);
    assert.deepEqual(asked.sort(), ['D/globals.brlspack', 'D/package.json', 'D/package.sig']);
    assert.equal(part, 1);
    const view = { bytes: null, set(source) { this.bytes = source; } };
    contentTake('D/globals.brlspack', view);
    assert.equal(new TextDecoder().decode(view.bytes), 'globals');
    await assert.rejects(contentFetch('D/nope.brlspack'), /404/); // refused: not tried again
    assert.equal(asked.filter(a => a === 'D/nope.brlspack').length, 1);
});
