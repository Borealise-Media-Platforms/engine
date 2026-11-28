// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-28.
//
// Executes the command stream of WebGLGraphicsDevice (C#) on a WebGL2 context: one call per frame. The stream is
// little-endian Int32 words (floats as their bits); opcodes and layouts are in WebGLOps.cs. Ids name the objects C#
// created; 0 is "none" (the back buffer as a target).

let gl, canvas;
const textures = new Map(), targets = new Map(), buffers = new Map(), programs = new Map();
let current = null; // the bound render target, null: the back buffer

const filterOf = (f, mips) => f === 0 ? (mips ? gl.NEAREST_MIPMAP_NEAREST : gl.NEAREST) : (mips ? gl.LINEAR_MIPMAP_LINEAR : gl.LINEAR);
const wrapOf = w => [gl.CLAMP_TO_EDGE, gl.REPEAT, gl.MIRRORED_REPEAT][w];

function texture(w, h, filter, wrap, mips, pixels) {
    const t = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, t);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, filterOf(filter, mips));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, filter === 0 ? gl.NEAREST : gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, wrapOf(wrap));
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, wrapOf(wrap));
    if (mips && pixels) gl.generateMipmap(gl.TEXTURE_2D);
    return { t, w, h, filter, wrap, mips };
}

function bindTarget(id) {
    current = id === 0 ? null : targets.get(id);
    gl.bindFramebuffer(gl.FRAMEBUFFER, current ? current.fbo : null);
    const w = current ? current.w : canvas.width, h = current ? current.h : canvas.height;
    gl.viewport(0, 0, w, h);
}

const blends = [null, [0x0302, 0x0303, 1, 0x0303], [1, 0x0303, 1, 0x0303], [0x0302, 1, 0, 1], [0x0306, 0, 0, 1]];

export function init(canvasId) {
    canvas = document.getElementById(canvasId);
    gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: true, premultipliedAlpha: false, preserveDrawingBuffer: false });
    if (!gl) return '';
    const debug = gl.getExtension('WEBGL_debug_renderer_info');
    return 'WebGL2 ' + (debug ? gl.getParameter(debug.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER));
}

/** "" and the uniforms ("name\ttype\n" each), or "E\tstage\tlog". */
export function createProgram(id, vertex, fragment) {
    const stage = (type, source, name) => {
        const s = gl.createShader(type);
        gl.shaderSource(s, source);
        gl.compileShader(s);
        if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw ['E', name, gl.getShaderInfoLog(s)].join('\t');
        return s;
    };
    try {
        const p = gl.createProgram();
        gl.attachShader(p, stage(gl.VERTEX_SHADER, vertex, 'vertex'));
        gl.attachShader(p, stage(gl.FRAGMENT_SHADER, fragment, 'fragment'));
        gl.linkProgram(p);
        if (!gl.getProgramParameter(p, gl.LINK_STATUS)) return ['E', 'link', gl.getProgramInfoLog(p)].join('\t');
        const locations = [];
        let list = '';
        for (let i = 0; i < gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i++) {
            const u = gl.getActiveUniform(p, i);
            locations.push(gl.getUniformLocation(p, u.name));
            list += u.name + '\t' + u.type + '\t' + u.size + '\n';
        }
        programs.set(id, { p, locations });
        return list;
    } catch (e) {
        return typeof e === 'string' ? e : ['E', 'link', String(e)].join('\t');
    }
}

/** Reads the current target as RGBA8 into dest, row 0 = top of the image. */
export function readPixels(dest, w, h) {
    const bottomUp = new Uint8Array(w * h * 4);
    gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, bottomUp);
    const row = w * 4, top = new Uint8Array(w * h * 4);
    for (let y = 0; y < h; y++) top.set(bottomUp.subarray((h - 1 - y) * row, (h - y) * row), y * row);
    dest.set(top);
}

export function flush(view) {
    const bytes = view.slice(); // a copy: the stream's memory may move while we run
    const i32 = new Int32Array(bytes.buffer, 0, bytes.length >> 2), f32 = new Float32Array(bytes.buffer, 0, bytes.length >> 2);
    let at = 0;
    const next = () => i32[at++], nextF = () => f32[at++];
    const data = n => { const d = bytes.subarray(at * 4, at * 4 + n); at += (n + 3) >> 2; return d; };
    while (at < i32.length) {
        switch (next()) {
            case 1: { const id = next(), w = next(), h = next(), f = next(), r = next(), m = next(); textures.set(id, texture(w, h, f, r, m, data(next()))); break; }
            case 2: { const t = textures.get(next()), x = next(), y = next(), w = next(), h = next(), d = data(next());
                gl.bindTexture(gl.TEXTURE_2D, t.t); gl.texSubImage2D(gl.TEXTURE_2D, 0, x, y, w, h, gl.RGBA, gl.UNSIGNED_BYTE, d); break; }
            case 3: { const id = next(), old = textures.get(id), w = next(), h = next(), d = data(next());
                gl.deleteTexture(old.t); textures.set(id, texture(w, h, old.filter, old.wrap, old.mips, d)); break; }
            case 4: { const id = next(); gl.deleteTexture(textures.get(id).t); textures.delete(id); break; }
            case 5: { const id = next(), w = next(), h = next(), f = next(), r = next(), depth = next();
                const tex = texture(w, h, f, r, 0, null), fbo = gl.createFramebuffer();
                gl.bindFramebuffer(gl.FRAMEBUFFER, fbo);
                gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, tex.t, 0);
                let rb = null;
                if (depth) { rb = gl.createRenderbuffer(); gl.bindRenderbuffer(gl.RENDERBUFFER, rb); gl.renderbufferStorage(gl.RENDERBUFFER, gl.DEPTH_COMPONENT24, w, h); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, rb); }
                gl.bindFramebuffer(gl.FRAMEBUFFER, current ? current.fbo : null);
                textures.set(id, tex); targets.set(id, { fbo, rb, w, h }); break; }
            case 6: { const id = next(), kind = next() ? gl.ELEMENT_ARRAY_BUFFER : gl.ARRAY_BUFFER, dynamic = next(), capacity = next(), d = data(next());
                const b = gl.createBuffer(); gl.bindVertexArray(null); gl.bindBuffer(kind, b);
                gl.bufferData(kind, d.length ? d : capacity, dynamic ? gl.DYNAMIC_DRAW : gl.STATIC_DRAW); buffers.set(id, b); break; }
            case 7: { const b = buffers.get(next()), kind = next() ? gl.ELEMENT_ARRAY_BUFFER : gl.ARRAY_BUFFER, d = data(next());
                gl.bindVertexArray(null); gl.bindBuffer(kind, b); gl.bufferSubData(kind, 0, d); break; }
            case 8: { const id = next(); gl.deleteBuffer(buffers.get(id)); buffers.delete(id); break; }
            case 9: { const id = next(); gl.deleteProgram(programs.get(id).p); programs.delete(id); break; }
            case 10: bindTarget(next()); break;
            case 11: gl.viewport(next(), next(), next(), next()); break;
            case 12: gl.disable(gl.SCISSOR_TEST); gl.clearColor(nextF(), nextF(), nextF(), nextF()); gl.clear(gl.COLOR_BUFFER_BIT); break;
            case 13: gl.disable(gl.SCISSOR_TEST); gl.depthMask(true); gl.clearDepth(nextF()); gl.clear(gl.DEPTH_BUFFER_BIT); break;
            case 14: draw(next, nextF); break;
            case 15: canvas.width = next(); canvas.height = next(); if (!current) gl.viewport(0, 0, canvas.width, canvas.height); break;
            case 16: { const src = next(), dst = targets.get(next()), from = src === -1 ? current : src === 0 ? null : targets.get(src);
                const w = from ? from.w : canvas.width, h = from ? from.h : canvas.height;
                gl.bindFramebuffer(gl.READ_FRAMEBUFFER, from ? from.fbo : null); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, dst.fbo);
                gl.disable(gl.SCISSOR_TEST); gl.blitFramebuffer(0, 0, w, h, 0, 0, dst.w, dst.h, gl.COLOR_BUFFER_BIT, gl.LINEAR);
                gl.bindFramebuffer(gl.FRAMEBUFFER, current ? current.fbo : null); break; }
            case 17: { const id = next(), t = targets.get(id); gl.deleteFramebuffer(t.fbo); if (t.rb) gl.deleteRenderbuffer(t.rb); targets.delete(id);
                gl.deleteTexture(textures.get(id).t); textures.delete(id); break; }
            default: throw new Error('mnvt-webgl: unknown op at word ' + (at - 1));
        }
    }
}

let vao = null;
function draw(next, nextF) {
    const prog = programs.get(next()), blend = next(), flags = next(), cull = next(), topology = next();
    gl.useProgram(prog.p);
    if (blend === 0) gl.disable(gl.BLEND); else { gl.enable(gl.BLEND); const b = blends[blend]; gl.blendFuncSeparate(b[0], b[1], b[2], b[3]); }
    if (flags & 1) { gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); } else gl.disable(gl.DEPTH_TEST);
    gl.depthMask((flags & 2) !== 0);
    if (cull === 0) gl.disable(gl.CULL_FACE); else { gl.enable(gl.CULL_FACE); gl.cullFace(cull === 1 ? gl.BACK : gl.FRONT); }
    vao ??= gl.createVertexArray();
    gl.bindVertexArray(vao);
    gl.bindBuffer(gl.ARRAY_BUFFER, buffers.get(next()));
    const stride = next(), elements = next();
    for (let i = 0; i < 16; i++) gl.disableVertexAttribArray(i);
    for (let i = 0; i < elements; i++) {
        const loc = next(), comps = next(), type = next(), offset = next();
        gl.enableVertexAttribArray(loc);
        gl.vertexAttribPointer(loc, comps, type === 0 ? gl.FLOAT : gl.UNSIGNED_BYTE, type !== 0, stride, offset);
    }
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, buffers.get(next()));
    const wide = next(), offset = next(), count = next();
    if (next()) { gl.enable(gl.SCISSOR_TEST); gl.scissor(next(), next(), next(), next()); } else { gl.disable(gl.SCISSOR_TEST); }
    const samplers = next();
    for (let i = 0; i < samplers; i++) {
        const unit = next(), uniform = next(), tex = textures.get(next());
        gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, tex.t); gl.uniform1i(prog.locations[uniform], unit);
    }
    const uniforms = next();
    for (let i = 0; i < uniforms; i++) {
        const loc = prog.locations[next()], kind = next();
        switch (kind) {
            case 0: gl.uniform1f(loc, nextF()); break;
            case 1: gl.uniform1i(loc, next()); break;
            case 2: gl.uniform2f(loc, nextF(), nextF()); break;
            case 3: gl.uniform4f(loc, nextF(), nextF(), nextF(), nextF()); break;
            case 4: { const m = new Float32Array(16); for (let k = 0; k < 16; k++) m[k] = nextF(); gl.uniformMatrix4fv(loc, false, m); break; }
        }
    }
    gl.drawElements(topology === 0 ? gl.TRIANGLES : gl.LINES, count, wide ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT, offset * (wide ? 4 : 2));
    gl.bindVertexArray(null);
}
