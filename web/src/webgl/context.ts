// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The WebGL2 context and its canvas.

export interface Context {
    gl: WebGL2RenderingContext;
    canvas: HTMLCanvasElement;
}

/** Filled by openContext before any other call. */
export const context = {} as Context;

/** Opens WebGL2 on the canvas named `canvasId`; returns the renderer's name, "" without WebGL2. */
export function openContext(canvasId: string): string {
    const canvas = document.getElementById(canvasId) as HTMLCanvasElement;
    const gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: true, premultipliedAlpha: false, preserveDrawingBuffer: false });
    if (!gl) return '';
    Object.assign(context, { gl, canvas });
    const debug = gl.getExtension('WEBGL_debug_renderer_info');
    return 'WebGL2 ' + (debug ? gl.getParameter(debug.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER));
}
