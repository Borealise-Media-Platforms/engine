// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.

import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { test } from 'node:test';
import { bundle, BundleError } from '../bundler.mjs';

/** Writes `files` (name -> source) into a fresh folder; returns its path. */
function project(files) {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), 'mnvt-bundler-'));
    for (const [name, source] of Object.entries(files)) {
        fs.mkdirSync(path.dirname(path.join(root, name)), { recursive: true });
        fs.writeFileSync(path.join(root, name), source);
    }

    return root;
}

/** Runs a bundle as a module and returns its exports. */
async function load(code) {
    return import(`data:text/javascript,${encodeURIComponent(code)}`);
}

test('modules come dependencies first, without types, and the entry exports the bundle', async () => {
    const root = project({
        'index.ts': "import { twice } from './math';\nexport const four: number = twice(2);\nexport { twice } from './math';\n",
        'math.ts': "// SPDX-License-Identifier: MIT\n// Part of Borealise.Engine.\n//\n// Doubles.\nexport function twice(n: number): number { return n * 2; }\n",
    });

    const code = bundle(path.join(root, 'index.ts'));

    assert.ok(code.indexOf('function twice') < code.indexOf('const four'));
    assert.doesNotMatch(code, /: number|SPDX/);
    assert.match(code, /\/\/ Doubles\./); // the module's own comment stays
    const module = await load(code);
    assert.equal(module.four, 4);
    assert.equal(module.twice(5), 10);
});

test('a renamed import becomes a const, and a module imported twice comes once', async () => {
    const root = project({
        'index.ts': "import { one as uno } from './a';\nimport { two } from './b';\nexport const sum = uno + two;\n",
        'a.ts': 'export const one = 1;\n',
        'b.ts': "import { one } from './a';\nexport const two = one + 1;\n",
    });

    const code = bundle(path.join(root, 'index.ts'));

    assert.equal(code.match(/const one = 1/g).length, 1);
    assert.match(code, /const uno = one;/);
    assert.equal((await load(code)).sum, 3);
});

test('a ?source import is the module bundled on its own, as a string', async () => {
    const root = project({
        'index.ts': "import worker from './tick.worker?source';\nexport const source = worker;\n",
        'tick.worker.ts': "import { rate } from './rate';\n// a comment the string does not need\npostMessage(rate);\n",
        'rate.ts': 'export const rate = 250;\n',
    });

    const { source } = await load(bundle(path.join(root, 'index.ts')));

    assert.match(source, /const rate = 250;\s+postMessage\(rate\);/);
    assert.doesNotMatch(source, /export|import|comment/);
});

test('external imports stay at the top', () => {
    const root = project({ 'index.ts': "const x = 1;\nimport { dotnet } from './_framework/dotnet.js';\nexport const y = dotnet ?? x;\n" });

    const code = bundle(path.join(root, 'index.ts'), { external: ['./_framework/dotnet.js'] });

    assert.ok(code.startsWith("import { dotnet } from './_framework/dotnet.js';"));
});

test('what one scope cannot hold is refused, naming the files', () => {
    const refused = (files, message) => {
        const root = project(files);
        assert.throws(() => bundle(path.join(root, 'index.ts')), e => e instanceof BundleError && message.test(e.message));
    };

    refused({ 'index.ts': "import { a } from './a';\nexport function init() { return a; }\n", 'a.ts': 'export const a = 1;\nfunction init() {}\n' },
        /'init' is also declared in/);
    refused({ 'index.ts': "import { a } from './a';\nexport const b = a;\n", 'a.ts': "import { b } from './index';\nexport const a = 1;\nexport const c = () => b;\n" }, // used: TypeScript drops unused imports
        /a cycle/);
    refused({ 'index.ts': "import * as a from './a';\nexport const b = a;\n", 'a.ts': 'export const a = 1;\n' }, /not a namespace/);
    refused({ 'index.ts': 'export default 1;\n' }, /export default/);
    refused({ 'index.ts': "import x from 'left-pad';\nexport const y = x;\n" }, /neither relative nor listed as external/);
});

test('a minified bundle is one line without comments, and runs the same', async () => {
    const root = project({
        'index.ts': "import { twice } from './math';\nimport tick from './tick.worker?source';\n// four\nexport const four = twice(2);\nexport const worker = tick;\n",
        'math.ts': '/** Doubles. */\nexport function twice(n: number): number {\n    return n * 2;\n}\n',
        'tick.worker.ts': 'setInterval(() => postMessage(0), 250);\n',
    });

    const code = bundle(path.join(root, 'index.ts'), { minified: true });

    assert.equal(code.trim().split('\n').length, 1);
    assert.doesNotMatch(code, /Doubles|four\n|;;/);
    const module = await load(code);
    assert.equal(module.four, 4);
    assert.equal(module.worker, 'setInterval(()=>postMessage(0),250);');
});
