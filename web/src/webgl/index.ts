// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The browser side of WebGLGraphicsDevice (C#: [JSImport("webgl.…", "brls-webgl")]): it executes the device's command
// stream on a WebGL2 context, one call per frame. The stream is little-endian Int32 words (floats as their bits);
// opcodes and layouts are in WebGLStream.cs. Ids name the objects C# created; 0 is "none" (the back buffer as a target).

import { openContext } from './context';
import { createProgram } from './programs';
import { readPixels } from './read';
import { flush } from './stream';

export const webgl = { init: openContext, createProgram, readPixels, flush };
