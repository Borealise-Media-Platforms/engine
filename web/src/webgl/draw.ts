// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// One draw call: program, blend, depth, cull, vertex layout, scissor, textures and uniforms, then the indexed draw.

import { context } from './context';
import { buffers, programs, textures } from './resources';
import type { StreamReader } from './stream-reader';

/** Blend modes by number: none, alpha, premultiplied, additive, multiply (src rgb, dst rgb, src a, dst a). */
const blends: (number[] | null)[] = [null, [0x0302, 0x0303, 1, 0x0303], [1, 0x0303, 1, 0x0303], [0x0302, 1, 0, 1], [0x0306, 0, 0, 1]];

let vao: WebGLVertexArrayObject | null = null;

export function draw(s: StreamReader): void {
    const { gl } = context;
    const prog = programs.get(s.next())!, blend = s.next(), flags = s.next(), cull = s.next(), topology = s.next();
    gl.useProgram(prog.p);
    if (blend === 0) gl.disable(gl.BLEND);
    else { const b = blends[blend]!; gl.enable(gl.BLEND); gl.blendFuncSeparate(b[0], b[1], b[2], b[3]); }
    if (flags & 1) { gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); } else gl.disable(gl.DEPTH_TEST);
    gl.depthMask((flags & 2) !== 0);
    if (cull === 0) gl.disable(gl.CULL_FACE); else { gl.enable(gl.CULL_FACE); gl.cullFace(cull === 1 ? gl.BACK : gl.FRONT); }
    vao ??= gl.createVertexArray();
    gl.bindVertexArray(vao);
    gl.bindBuffer(gl.ARRAY_BUFFER, buffers.get(s.next()) ?? null);
    const stride = s.next(), elements = s.next();
    for (let i = 0; i < 16; i++) gl.disableVertexAttribArray(i);
    for (let i = 0; i < elements; i++) {
        const loc = s.next(), comps = s.next(), type = s.next(), offset = s.next();
        gl.enableVertexAttribArray(loc);
        gl.vertexAttribPointer(loc, comps, type === 0 ? gl.FLOAT : gl.UNSIGNED_BYTE, type !== 0, stride, offset);
    }

    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, buffers.get(s.next()) ?? null);
    const wide = s.next(), offset = s.next(), count = s.next();
    if (s.next()) { gl.enable(gl.SCISSOR_TEST); gl.scissor(s.next(), s.next(), s.next(), s.next()); } else gl.disable(gl.SCISSOR_TEST);
    const samplers = s.next();
    for (let i = 0; i < samplers; i++) {
        const unit = s.next(), uniform = s.next(), tex = textures.get(s.next())!;
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(gl.TEXTURE_2D, tex.t);
        gl.uniform1i(prog.locations[uniform], unit);
    }

    const uniforms = s.next();
    for (let i = 0; i < uniforms; i++) {
        const loc = prog.locations[s.next()];
        switch (s.next()) {
            case 0: gl.uniform1f(loc, s.nextF()); break;
            case 1: gl.uniform1i(loc, s.next()); break;
            case 2: gl.uniform2f(loc, s.nextF(), s.nextF()); break;
            case 3: gl.uniform4f(loc, s.nextF(), s.nextF(), s.nextF(), s.nextF()); break;
            case 4: { const m = new Float32Array(16); for (let k = 0; k < 16; k++) m[k] = s.nextF(); gl.uniformMatrix4fv(loc, false, m); break; }
        }
    }

    gl.drawElements(topology === 0 ? gl.TRIANGLES : gl.LINES, count, wide ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT, offset * (wide ? 4 : 2));
    gl.bindVertexArray(null);
}
