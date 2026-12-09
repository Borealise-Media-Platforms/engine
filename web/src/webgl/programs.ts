// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Shader programs: compiled and linked here, their uniforms listed back to C#.

import { context } from './context';
import { programs } from './resources';

/** "" and the uniforms ("name\ttype\tsize\n" each), or "E\tstage\tlog". */
export function createProgram(id: number, vertex: string, fragment: string): string {
    const { gl } = context;
    const stage = (type: number, source: string, name: string) => {
        const s = gl.createShader(type)!;
        gl.shaderSource(s, source);
        gl.compileShader(s);
        if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw ['E', name, gl.getShaderInfoLog(s)].join('\t');
        return s;
    };
    try {
        const p = gl.createProgram()!;
        gl.attachShader(p, stage(gl.VERTEX_SHADER, vertex, 'vertex'));
        gl.attachShader(p, stage(gl.FRAGMENT_SHADER, fragment, 'fragment'));
        gl.linkProgram(p);
        if (!gl.getProgramParameter(p, gl.LINK_STATUS)) return ['E', 'link', gl.getProgramInfoLog(p)].join('\t');
        const locations: (WebGLUniformLocation | null)[] = [];
        let list = '';
        for (let i = 0; i < gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i++) {
            const u = gl.getActiveUniform(p, i)!;
            locations.push(gl.getUniformLocation(p, u.name));
            list += u.name + '\t' + u.type + '\t' + u.size + '\n';
        }

        programs.set(id, { p, locations });
        return list;
    } catch (e) {
        return typeof e === 'string' ? e : ['E', 'link', String(e)].join('\t');
    }
}
