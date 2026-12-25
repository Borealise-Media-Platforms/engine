// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Borealise.Engine.WebHost's calls (C#: [JSImport("host.…", "brls-host")]): what .NET in the browser cannot do itself.

import { audioClose, audioOpen, audioPush, audioRunning } from './audio-output';
import { captureAvailable, captureClose, captureOpen, captureRead, captureRecord } from './capture';
import { contentFetch, contentTake } from './content';
import { storageGet, storageKeys, storageOnLeave, storageRemove, storageSet } from './storage';
import { verify } from './verify';

/** Another address for the same page; it only ever names this site. */
const showAddress = (address: string): void => history.replaceState(history.state, '', address);

export const host = {
    verify, contentFetch, contentTake, audioOpen, audioPush, audioRunning, audioClose,
    captureOpen, captureRecord, captureAvailable, captureRead, captureClose,
    storageKeys, storageGet, storageSet, storageRemove, storageOnLeave, showAddress,
};
