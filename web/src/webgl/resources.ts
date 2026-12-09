// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The objects C# created, by id, and the render target bound.

import { context } from './context';

export interface Texture {
    t: WebGLTexture;
    w: number;
    h: number;
    filter: number;
    wrap: number;
    mips: number;
}

export interface Target {
    fbo: WebGLFramebuffer;
    rb: WebGLRenderbuffer | null;
    w: number;
    h: number;
}

export interface Program {
    p: WebGLProgram;
    /** By the uniform's index in the list createProgram returned. */
    locations: (WebGLUniformLocation | null)[];
}

export const textures = new Map<number, Texture>();
export const targets = new Map<number, Target>();
export const buffers = new Map<number, WebGLBuffer>();
export const programs = new Map<number, Program>();

/** The bound render target; null: the back buffer. */
export const bound: { target: Target | null } = { target: null };

const filterOf = (f: number, mips: number) => {
    const { gl } = context;
    return f === 0 ? (mips ? gl.NEAREST_MIPMAP_NEAREST : gl.NEAREST) : (mips ? gl.LINEAR_MIPMAP_LINEAR : gl.LINEAR);
};

const wrapOf = (w: number) => [context.gl.CLAMP_TO_EDGE, context.gl.REPEAT, context.gl.MIRRORED_REPEAT][w];

/** An RGBA8 texture; filter 0 nearest, 1 linear; wrap 0 clamp, 1 repeat, 2 mirror; pixels null leaves it undefined. */
export function texture(w: number, h: number, filter: number, wrap: number, mips: number, pixels: Uint8Array | null): Texture {
    const { gl } = context;
    const t = gl.createTexture()!;
    gl.bindTexture(gl.TEXTURE_2D, t);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, filterOf(filter, mips));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, filter === 0 ? gl.NEAREST : gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, wrapOf(wrap));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, wrapOf(wrap));
    if (mips && pixels) gl.generateMipmap(gl.TEXTURE_2D);
    return { t, w, h, filter, wrap, mips };
}

/** Binds target `id` (0: the back buffer) and sets the viewport to all of it. */
export function bindTarget(id: number): void {
    const { gl, canvas } = context;
    const target = id === 0 ? null : targets.get(id)!;
    bound.target = target;
    gl.bindFramebuffer(gl.FRAMEBUFFER, target ? target.fbo : null);
    gl.viewport(0, 0, target ? target.w : canvas.width, target ? target.h : canvas.height);
}

/** Rebinds the bound target after another framebuffer was bound to build or copy one. */
export function rebindTarget(): void {
    context.gl.bindFramebuffer(context.gl.FRAMEBUFFER, bound.target ? bound.target.fbo : null);
}
