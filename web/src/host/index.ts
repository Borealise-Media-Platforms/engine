// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Borealise.Engine.WebHost's calls (C#: [JSImport("host.…", "brls-host")]): what .NET in the browser cannot do itself.

import { audioClose, audioOpen, audioPush } from './audio-output';
import { captureAvailable, captureClose, captureOpen, captureRead, captureRecord } from './capture';
import { storageGet, storageKeys, storageRemove, storageSet } from './storage';
import { verify } from './verify';

export const host = {
    verify, audioOpen, audioPush, audioClose,
    captureOpen, captureRecord, captureAvailable, captureRead, captureClose,
    storageKeys, storageGet, storageSet, storageRemove,
};
