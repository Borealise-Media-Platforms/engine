// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The browser host's one script, brls.js. The page loads it, which starts .NET (main.ts); .NET then imports the same
// module three times, by the names its [JSImport]s use, and calls into one namespace each: host (WebHost), web
// (Platform.Web) and webgl (Graphics.WebGL), as in [JSImport("webgl.flush", "brls-webgl")].

import './main';

export { host } from './host';
export { web } from './platform';
export { webgl } from './webgl';
