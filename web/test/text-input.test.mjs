// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.

import assert from 'node:assert/strict';
import path from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { bundle } from '../bundler.mjs';

const source = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'src', 'platform', 'text-input.ts');
const { reveal } = await import(`data:text/javascript,${encodeURIComponent(bundle(source))}`);

test('a page moves up only as far as the field needs to clear the keyboard', () => {
    assert.equal(reveal(120, 390, 180), 0); // already above it
    assert.equal(reveal(200, 390, 180), 32); // its end and 12 pixels of air
    assert.equal(reveal(380, 390, 180), 210); // never past the page's own end
});
