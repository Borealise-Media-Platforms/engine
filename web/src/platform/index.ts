// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The browser side of WebWindow (C#: [JSImport("web.…", "brls-web")]): DOM events queue here and WebWindow drains them
// once per frame (WebEvents.cs lists the layout); requestAnimationFrame drives the frame loop, and a worker timer while
// the tab is hidden.

import { drain } from './events';
import { startFrames, stopFrames } from './frames';
import { rumble } from './gamepad';
import { holdMouse } from './mouse';
import { hookPage } from './setup';
import { setTextEntry } from './text-input';
import { clipboard, openUrl, setClipboard, setFullscreen, setSize, setTitle, started, touchScreen } from './window';

export const web = {
    init: hookPage, drain, start: startFrames, stop: stopFrames, setTextEntry,
    holdMouse, rumble, setTitle, setFullscreen, setSize, started, touchScreen, clipboard, setClipboard, openUrl,
};
