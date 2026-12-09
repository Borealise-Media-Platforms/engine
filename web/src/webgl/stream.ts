// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Runs a frame's commands (WebGLStream.cs has the opcodes and the words each takes).

import { context } from './context';
import { draw } from './draw';
import { bindTarget, bound, buffers, programs, rebindTarget, targets, texture, textures } from './resources';
import { StreamReader } from './stream-reader';

export function flush(view: MemoryView): void {
    const { gl, canvas } = context;
    const s = new StreamReader(view.slice()); // a copy: the stream's memory may move while we run
    while (!s.done) {
        switch (s.next()) {
            case 1: { // create texture
                const id = s.next(), w = s.next(), h = s.next(), f = s.next(), r = s.next(), m = s.next();
                textures.set(id, texture(w, h, f, r, m, s.data(s.next())));
                break;
            }
            case 2: { // update a region
                const t = textures.get(s.next())!, x = s.next(), y = s.next(), w = s.next(), h = s.next(), d = s.data(s.next());
                gl.bindTexture(gl.TEXTURE_2D, t.t);
                gl.texSubImage2D(gl.TEXTURE_2D, 0, x, y, w, h, gl.RGBA, gl.UNSIGNED_BYTE, d);
                break;
            }
            case 3: { // resize, keeping the sampling
                const id = s.next(), old = textures.get(id)!, w = s.next(), h = s.next(), d = s.data(s.next());
                gl.deleteTexture(old.t);
                textures.set(id, texture(w, h, old.filter, old.wrap, old.mips, d));
                break;
            }
            case 4: { const id = s.next(); gl.deleteTexture(textures.get(id)!.t); textures.delete(id); break; }
            case 5: createTarget(s); break;
            case 6: { // create buffer
                const id = s.next(), kind = s.next() ? gl.ELEMENT_ARRAY_BUFFER : gl.ARRAY_BUFFER, dynamic = s.next(), capacity = s.next(), d = s.data(s.next());
                const b = gl.createBuffer()!;
                gl.bindVertexArray(null);
                gl.bindBuffer(kind, b);
                if (d.length) gl.bufferData(kind, d, dynamic ? gl.DYNAMIC_DRAW : gl.STATIC_DRAW);
                else gl.bufferData(kind, capacity, dynamic ? gl.DYNAMIC_DRAW : gl.STATIC_DRAW);
                buffers.set(id, b);
                break;
            }
            case 7: { // update buffer
                const b = buffers.get(s.next())!, kind = s.next() ? gl.ELEMENT_ARRAY_BUFFER : gl.ARRAY_BUFFER, d = s.data(s.next());
                gl.bindVertexArray(null);
                gl.bindBuffer(kind, b);
                gl.bufferSubData(kind, 0, d);
                break;
            }
            case 8: { const id = s.next(); gl.deleteBuffer(buffers.get(id)!); buffers.delete(id); break; }
            case 9: { const id = s.next(); gl.deleteProgram(programs.get(id)!.p); programs.delete(id); break; }
            case 10: bindTarget(s.next()); break;
            case 11: gl.viewport(s.next(), s.next(), s.next(), s.next()); break;
            case 12: gl.disable(gl.SCISSOR_TEST); gl.clearColor(s.nextF(), s.nextF(), s.nextF(), s.nextF()); gl.clear(gl.COLOR_BUFFER_BIT); break;
            case 13: gl.disable(gl.SCISSOR_TEST); gl.depthMask(true); gl.clearDepth(s.nextF()); gl.clear(gl.DEPTH_BUFFER_BIT); break;
            case 14: draw(s); break;
            case 15: canvas.width = s.next(); canvas.height = s.next(); if (!bound.target) gl.viewport(0, 0, canvas.width, canvas.height); break;
            case 16: copyTarget(s); break;
            case 17: { // delete target
                const id = s.next(), t = targets.get(id)!;
                gl.deleteFramebuffer(t.fbo);
                if (t.rb) gl.deleteRenderbuffer(t.rb);
                targets.delete(id);
                gl.deleteTexture(textures.get(id)!.t);
                textures.delete(id);
                break;
            }
            default: throw new Error('mnvt-webgl: unknown op at word ' + (s.at - 1));
        }
    }
}

/** A render target: a texture (sampled like any other, by the same id) and, if asked, a depth buffer. */
function createTarget(s: StreamReader): void {
    const { gl } = context;
    const id = s.next(), w = s.next(), h = s.next(), f = s.next(), r = s.next(), depth = s.next();
    const tex = texture(w, h, f, r, 0, null), fbo = gl.createFramebuffer()!;
    gl.bindFramebuffer(gl.FRAMEBUFFER, fbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex.t, 0);
    let rb: WebGLRenderbuffer | null = null;
    if (depth) {
        rb = gl.createRenderbuffer()!;
        gl.bindRenderbuffer(gl.RENDERBUFFER, rb);
        gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH_COMPONENT24, w, h);
        gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, rb);
    }

    rebindTarget();
    textures.set(id, tex);
    targets.set(id, { fbo, rb, w, h });
}

/** Copies a target (-1: the bound one, 0: the back buffer) into another, scaled to fit. */
function copyTarget(s: StreamReader): void {
    const { gl, canvas } = context;
    const src = s.next(), dst = targets.get(s.next())!, from = src === -1 ? bound.target : src === 0 ? null : targets.get(src)!;
    const w = from ? from.w : canvas.width, h = from ? from.h : canvas.height;
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, from ? from.fbo : null);
    gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, dst.fbo);
    gl.disable(gl.SCISSOR_TEST);
    gl.blitFramebuffer(0, 0, w, h, 0, 0, dst.w, dst.h, gl.COLOR_BUFFER_BIT, gl.LINEAR);
    rebindTarget();
}
