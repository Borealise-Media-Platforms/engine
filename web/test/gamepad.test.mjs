// The gamepad is read once a frame and queued only when it changed (src/platform/gamepad.ts).

import assert from 'node:assert/strict';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { bundle } from '../bundler.mjs';

const source = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'src', 'platform', 'gamepad.ts');
const { gamepadWords, rumble } = await import(`data:text/javascript,${encodeURIComponent(bundle(source))}`);

const show = pads => Object.defineProperty(globalThis, 'navigator', { value: { getGamepads: () => pads }, configurable: true });
const pad = (held, axes) => ({ connected: true, mapping: 'standard', axes, buttons: Array.from({ length: 17 }, (_, i) => ({ pressed: held.includes(i), value: held.includes(i) ? 1 : 0 })) });

test('a gamepad is told in the engine\'s order, up as plus, and once', () => {
    show([]);
    assert.deepEqual(gamepadWords(), []);
    show([null, { ...pad([0], [0, 0, 0, 0]), mapping: '' }, pad([9, 15, 7], [1, 1, 0, -0.5])]); // Start, D-pad right, right trigger
    assert.deepEqual(gamepadWords(), [9, (1 << 7) | (1 << 11), 1 + 2 * 2, 10, 32767, -32767, 11, 0, 16384, 12, 0, 32767]);
    assert.deepEqual(gamepadWords(), []);
    show([pad([0], [0, 0, 0, 0]), null, pad([], [0, 0, 0, 0])]); // both, each at its place
    assert.deepEqual(gamepadWords().filter((_, i, all) => all[i - i % 3] === 9), [9, 1, 1, 9, 0, 5]);
    show([]);
    assert.deepEqual(gamepadWords(), [9, 0, 0]);
});

test('a rumble goes to the gamepad at its place, and one that cannot is left alone', () => {
    const told = [];
    const motors = { playEffect: (...effect) => { told.push(effect); return Promise.reject(new Error('no')); }, reset: () => told.push('still') };
    show([null, { ...pad([], [0, 0, 0, 0]), vibrationActuator: motors }, pad([], [0, 0, 0, 0])]);
    rumble(1, 0.5, 1, 9000);
    rumble(1, 0, 0, 0);
    rumble(0, 1, 1, 100);
    rumble(2, 1, 1, 100);
    assert.deepEqual(told, [['dual-rumble', { duration: 5000, strongMagnitude: 0.5, weakMagnitude: 1 }], 'still']);
});
