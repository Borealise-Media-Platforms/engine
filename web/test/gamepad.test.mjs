// The gamepad is read once a frame and queued only when it changed (src/platform/gamepad.ts).

import assert from 'node:assert/strict';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { bundle } from '../bundler.mjs';

const source = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'src', 'platform', 'gamepad.ts');
const { gamepadWords } = await import(`data:text/javascript,${encodeURIComponent(bundle(source))}`);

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
