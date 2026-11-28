// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-28.
//
// Starts .NET; Program.Main loads the game and runs it until it ends, then reports its exit code here.

import { dotnet } from './_framework/dotnet.js';

const status = document.getElementById('mnvt-status');
const messages = {
    2: 'The game content is missing or damaged.',
    3: 'The game code failed to load.',
    4: 'This browser cannot run the game: it needs WebGL 2.',
};

globalThis.mnvtStatus = text => { status.textContent = text; status.style.display = text ? 'flex' : 'none'; };

try {
    const { runMain } = await dotnet.create();
    const exit = await runMain();
    if (exit !== 0) mnvtStatus((messages[exit] ?? 'The game stopped (code ' + exit + ').') + '\nThe browser console has the details.');
} catch (e) {
    mnvtStatus('The game could not start.\n' + e);
    throw e;
}
