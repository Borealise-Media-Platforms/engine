// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// A small bundler for the engine's browser scripts. Babel strips the TypeScript; the modules of a bundle are then put
// one after another, dependencies first, in one ES module: their imports and exports are dropped, so each module's
// top-level names are the bundle's (two modules declaring the same name are an error, not a silent rename), and the
// entry's exports become the bundle's, which .NET's [JSImport] binds by name. That keeps the output readable, close to
// the hand-written scripts it replaces, without a module runtime.
//
// - `import { a, b as c } from './m'`: m comes first; `c` becomes `const c = b;`. Namespace and default imports of
//   modules are refused: a bundle has one scope.
// - `import source from './x.worklet?source'`: x is bundled on its own as a script (an AudioWorklet or a worker, which
//   load from a Blob) and `source` is its code as a string.
// - Specifiers listed as external (the .NET runtime) stay ES imports at the top of the bundle.

import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { transformSync, transformFromAstSync, types as t } from '@babel/core';

const require = createRequire(import.meta.url);
const typescript = require.resolve('@babel/preset-typescript');

/** Thrown for a module a bundle cannot take; the message names the file. */
export class BundleError extends Error {}

/**
 * Bundles `entry` (a .ts file) into the code of one ES module.
 * @param {string} entry
 * @param {{ external?: string[], script?: boolean, minified?: boolean }} [options] script: no imports from outside and no
 *   exports (worklets, workers); minified: one line, without comments or spaces (names are kept)
 * @returns {string}
 */
export function bundle(entry, options = {}) {
    const external = new Set(options.external ?? []);
    const modules = [];
    const visiting = new Set(), done = new Set();
    const owners = new Map(); // top-level name -> file declaring it
    const imports = new Set();
    const exports = [];
    const root = path.dirname(path.resolve(entry));

    const visit = (file, importer) => {
        if (done.has(file)) return;
        if (visiting.has(file)) throw new BundleError(`${rel(importer)}: imports ${rel(file)}, which imports it back (a cycle)`);
        visiting.add(file);
        const isEntry = importer === null;
        const ast = parse(file);
        const body = [];
        let pending = []; // comments of dropped imports and exports, moved to the next statement kept
        for (const node of ast.program.body) {
            let produced;
            if (t.isImportDeclaration(node) && external.has(node.source.value)) {
                importOf(node, file); // kept at the top, without its comments (they are about TypeScript's view of it)
                continue;
            } else if (t.isImportDeclaration(node)) {
                produced = importOf(node, file);
            } else if (t.isExportNamedDeclaration(node)) {
                produced = exportOf(node, file, isEntry);
            } else if (t.isExportDefaultDeclaration(node) || t.isExportAllDeclaration(node)) {
                throw new BundleError(`${rel(file)}: export default and export * are not supported; export by name`);
            } else {
                produced = [node];
            }

            const own = produced[0] === node ? [] : node.leadingComments ?? [];
            if (produced.length) {
                produced[0].leadingComments = [...pending, ...own, ...(produced[0].leadingComments ?? [])];
                pending = [];
            } else {
                pending.push(...own);
            }

            body.push(...produced);
        }

        for (const node of body) declare(node, file);
        ast.program.body = body;
        visiting.delete(file);
        done.add(file);
        modules.push({ file, ast, loose: pending });
    };

    const importOf = (node, file) => {
        const specifier = node.source.value;
        if (external.has(specifier)) {
            if (options.script) throw new BundleError(`${rel(file)}: a script cannot import ${specifier}`);
            imports.add(node);
            return [];
        }

        if (specifier.endsWith('?source')) {
            const [only] = node.specifiers;
            if (node.specifiers.length !== 1 || !t.isImportDefaultSpecifier(only)) {
                throw new BundleError(`${rel(file)}: import a ?source module as one default name`);
            }

            const code = bundle(resolve(file, specifier.slice(0, -'?source'.length)), { script: true, minified: options.minified });
            return [t.variableDeclaration('const', [t.variableDeclarator(t.identifier(only.local.name), template(code))])];
        }

        visit(resolve(file, specifier), file);
        return node.specifiers.map(s => {
            if (!t.isImportSpecifier(s)) throw new BundleError(`${rel(file)}: import names from ${specifier} ({ a, b }), not a namespace or a default`);
            const imported = nameOf(s.imported);
            return imported === s.local.name
                ? null
                : t.variableDeclaration('const', [t.variableDeclarator(t.identifier(s.local.name), t.identifier(imported))]);
        }).filter(Boolean);
    };

    const exportOf = (node, file, isEntry) => {
        if (options.script && isEntry) throw new BundleError(`${rel(file)}: a script exports nothing`);
        if (node.source) {
            if (!isEntry) throw new BundleError(`${rel(file)}: only the entry re-exports (export { a } from './m')`);
            visit(resolve(file, node.source.value), file);
            for (const s of node.specifiers) exports.push([nameOf(s.local), nameOf(s.exported)]);
            return [];
        }

        if (isEntry) {
            for (const s of node.specifiers) exports.push([nameOf(s.local), nameOf(s.exported)]);
            if (node.declaration) for (const name of namesOf(node.declaration)) exports.push([name, name]);
        }

        return node.declaration ? [node.declaration] : [];
    };

    const declare = (node, file) => {
        for (const name of namesOf(node)) {
            const owner = owners.get(name);
            if (owner) throw new BundleError(`${rel(file)}: '${name}' is also declared in ${rel(owner)}; one bundle has one scope, rename one`);
            owners.set(name, file);
        }
    };

    const rel = file => file === null ? 'the entry' : path.relative(root, file).replaceAll('\\', '/');

    visit(path.resolve(entry), null);
    for (const [local] of exports) {
        if (!owners.has(local)) throw new BundleError(`${rel(path.resolve(entry))}: exports '${local}', which no module declares`);
    }

    // Scripts (in a string) and minified bundles go without comments; minified ones on one line.
    const style = { comments: !options.script && !options.minified, minified: !!options.minified };
    const parts = [];
    const externalCode = [...imports].map(node => generate(t.file(t.program([{ ...node, leadingComments: null, trailingComments: null }])), style));
    if (externalCode.length) parts.push(externalCode.join(style.minified ? '' : '\n'));
    for (const { file, ast, loose } of modules) {
        const comments = style.comments ? loose.map(c => c.type === 'CommentLine' ? `//${c.value}` : `/*${c.value}*/`) : [];
        const code = [generate(ast, style), ...comments].filter(Boolean).join('\n');
        if (code) parts.push(modules.length > 1 && style.comments ? `// ${rel(file)}\n${code}` : code);
    }

    if (exports.length) {
        const list = exports.map(([local, exported]) => local === exported ? local : `${local} as ${exported}`);
        parts.push(style.minified ? `export{${list.join(',')}};` : `export { ${list.join(', ')} };`);
    }

    // Minified modules meet with a ';': a module's last statement may end without one.
    return style.minified ? parts.map(p => p.endsWith(';') ? p : `${p};`).join('') : parts.join('\n\n') + '\n';
}

/** The JavaScript of a .ts file without its licence header (the bundle has one), as a Babel AST. */
function parse(file) {
    const source = fs.readFileSync(file, 'utf8').replace(/\r\n/g, '\n').replace(/^(\/\/ (SPDX-|Part of Borealise.Engine)[^\n]*\n)+(\/\/\n)?/, '');
    try {
        return transformSync(source, {
            filename: file,
            configFile: false,
            babelrc: false,
            presets: [[typescript, { onlyRemoveTypeImports: false }]],
            ast: true,
            code: false,
        }).ast;
    } catch (error) {
        throw new BundleError(`${file}: ${error.message}`);
    }
}

/** Code from an AST, with or without its comments, readable or on one line. */
function generate(ast, { comments, minified }) {
    return transformFromAstSync(ast, null, { configFile: false, babelrc: false, comments, minified, compact: minified }).code.trim();
}

/** Resolves an import to a .ts file: './m' is ./m.ts or ./m/index.ts. */
function resolve(importer, specifier) {
    if (!specifier.startsWith('.')) throw new BundleError(`${importer}: '${specifier}' is neither relative nor listed as external`);
    const base = path.resolve(path.dirname(importer), specifier);
    for (const candidate of [base, `${base}.ts`, path.join(base, 'index.ts')]) {
        if (candidate.endsWith('.ts') && fs.existsSync(candidate)) return candidate;
    }

    throw new BundleError(`${importer}: cannot find ${specifier} (.ts)`);
}

function namesOf(node) {
    if (t.isFunctionDeclaration(node) || t.isClassDeclaration(node)) return node.id ? [node.id.name] : [];
    if (t.isVariableDeclaration(node)) return Object.keys(t.getBindingIdentifiers(node));
    return [];
}

const nameOf = id => t.isStringLiteral(id) ? id.value : id.name;

/** A script's code as a template literal: multi-line and readable in the bundle. */
function template(code) {
    const raw = code.replace(/\\/g, '\\\\').replace(/`/g, '\\`').replace(/\$\{/g, '\\${');
    return t.templateLiteral([t.templateElement({ raw, cooked: code }, true)], []);
}
