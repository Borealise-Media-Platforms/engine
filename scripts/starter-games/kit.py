"""What make.py draws, plays and builds scenes with. Only Python's own library, and the same bytes every time."""
import json
import math
import random
import struct
import uuid
import wave
import zlib
from pathlib import Path

SPACE = uuid.UUID("5a7a2b1e-0000-4000-8000-000000000000")


def guid(*parts):
    return str(uuid.uuid5(SPACE, "/".join(parts)))


# ---- pictures

class Picture:
    """RGBA pixels, y down. Shapes are given in pixels and drawn with smooth edges, or whole pixels with hard=True."""

    def __init__(self, width, height, fill=(0, 0, 0, 0)):
        self.w, self.h = width, height
        self.p = [tuple(fill)] * (width * height)

    def put(self, x, y, color, cover=1.0):
        if not (0 <= x < self.w and 0 <= y < self.h) or cover <= 0:
            return
        r, g, b, a = color
        a = a / 255 * min(1, cover)
        br, bg, bb, ba = self.p[y * self.w + x]
        ba /= 255
        out = a + ba * (1 - a)
        mix = lambda new, old: round((new * a + old * ba * (1 - a)) / out) if out > 0 else 0
        self.p[y * self.w + x] = (mix(r, br), mix(g, bg), mix(b, bb), round(out * 255))

    def shape(self, inside, color, box=None, hard=False):
        """Fills where inside(x, y) is true, 3 x 3 samples a pixel."""
        x0, y0, x1, y1 = box or (0, 0, self.w, self.h)
        spots = [0.5] if hard else [1 / 6, 0.5, 5 / 6]
        for y in range(max(0, math.floor(y0)), min(self.h, math.ceil(y1))):
            for x in range(max(0, math.floor(x0)), min(self.w, math.ceil(x1))):
                hits = sum(inside(x + sx, y + sy) for sx in spots for sy in spots)
                if hits:
                    self.put(x, y, color, hits / len(spots) ** 2)

    def circle(self, cx, cy, r, color, hard=False):
        self.shape(lambda x, y: (x - cx) ** 2 + (y - cy) ** 2 <= r * r, color, (cx - r, cy - r, cx + r, cy + r), hard)

    def ellipse(self, cx, cy, rx, ry, color, hard=False):
        self.shape(lambda x, y: ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1, color, (cx - rx, cy - ry, cx + rx, cy + ry), hard)

    def rect(self, x0, y0, x1, y1, color):
        self.shape(lambda x, y: x0 <= x <= x1 and y0 <= y <= y1, color, (x0, y0, x1, y1))

    def polygon(self, points, color):
        def inside(x, y):
            odd = False
            for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1]):
                if (ay > y) != (by > y) and x < (bx - ax) * (y - ay) / (by - ay) + ax:
                    odd = not odd
            return odd
        xs, ys = [p[0] for p in points], [p[1] for p in points]
        self.shape(inside, color, (min(xs), min(ys), max(xs), max(ys)))

    def art(self, x0, y0, rows, colors):
        """Pixel art written as text: a color per character, anything else stays as it is."""
        for y, row in enumerate(rows):
            for x, key in enumerate(row):
                if key in colors:
                    self.put(x0 + x, y0 + y, colors[key])

    def save(self, path):
        raw = b"".join(b"\0" + b"".join(bytes(c) for c in self.p[y * self.w:(y + 1) * self.w]) for y in range(self.h))
        chunk = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
        write(path, b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", self.w, self.h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def rgb(text, alpha=255):
    return int(text[1:3], 16), int(text[3:5], 16), int(text[5:7], 16), alpha


def between(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


# ---- sounds

RATE = 22050


def tone(seconds, pitch, volume=0.5, kind="square", fall=4.0, seed=1):
    """One sound: pitch(t from 0 to 1) in Hz, getting quieter by fall."""
    noise = random.Random(seed)
    out, phase = [], 0.0
    held = 0.0
    for i in range(int(seconds * RATE)):
        t = i / (seconds * RATE)
        before = phase
        phase += pitch(t) / RATE
        spot = phase % 1
        if kind == "noise":
            if int(phase) != int(before) or i == 0:
                held = noise.uniform(-1, 1)
            wave_ = held
        elif kind == "sine":
            wave_ = math.sin(spot * math.tau)
        elif kind == "triangle":
            wave_ = 4 * abs(spot - 0.5) - 1
        else:
            wave_ = 1.0 if spot < 0.5 else -1.0
        start = min(1, i / 60)
        out.append(wave_ * volume * start * math.exp(-fall * t) * min(1, (1 - t) * 20))
    return out


def join(*sounds):
    return [s for sound in sounds for s in sound]


def together(*sounds):
    out = [0.0] * max(len(s) for s in sounds)
    for sound in sounds:
        for i, s in enumerate(sound):
            out[i] += s
    return out


def note(name):
    """C4, F#3 ... in Hz."""
    steps = {"C": -9, "D": -7, "E": -5, "F": -4, "G": -2, "A": 0, "B": 2}
    return 440 * 2 ** ((steps[name[0]] + name.count("#") + 12 * (int(name[-1]) - 4)) / 12)


def song(step, *tracks):
    """A loop: each track is (notes a step, instrument); '-' rests, a number of steps after ':' holds the note."""
    length = max(sum(int(n.partition(":")[2] or 1) for n in notes.split()) for notes, _ in tracks)
    size = int(length * step * RATE)
    out = [0.0] * size
    for notes, play in tracks:
        at = 0
        for item in notes.split():
            name, _, steps = item.partition(":")
            steps = int(steps or 1)
            if name != "-":
                start = int(at * step * RATE)
                for i, s in enumerate(play(name, steps * step)):
                    out[(start + i) % size] += s  # what rings on past the end is heard at the start: the loop has no seam
            at += steps
    return out


def save_sound(path, samples):
    peak = max(1.0, max(abs(s) for s in samples))
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as file:
        file.setparams((1, 2, RATE, 0, "NONE", ""))
        file.writeframes(b"".join(struct.pack("<h", round(s / peak * 32000)) for s in samples))


# ---- project files

def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data if isinstance(data, bytes) else data.encode("utf-8"))


class Project:
    """A template's Assets: files with their .meta, and references to them."""

    def __init__(self, templates, name):
        self.name, self.assets = name, Path(templates) / name / "Assets"

    def ref(self, path):
        return "asset:" + guid(self.name, path)

    def meta(self, path, **settings):
        write(self.assets / (path + ".meta"), json.dumps({"schemaVersion": 1, "guid": guid(self.name, path), "settings": settings}, indent=2) + "\n")

    def picture(self, path, picture, pixels=16.0, filter="point", wrap="clamp"):
        picture.save(self.assets / path)
        self.meta(path, filter=filter, wrap=wrap, generateMipmaps=filter != "point", pixelsPerUnit=pixels, svgScale=1.0)

    def sound(self, path, samples):
        save_sound(self.assets / path, samples)
        self.meta(path)

    def clip(self, path, texture, size, columns, frames, rate, loop=True):
        write(self.assets / path, json.dumps({"schemaVersion": 1, "texture": self.ref(texture), "frameWidth": size, "frameHeight": size, "columns": columns, "frames": frames, "frameRate": rate, "loop": loop}, indent=2) + "\n")
        self.meta(path)

    def material(self, path, color, metallic=0.0, roughness=0.7, glow=None, texture=None):
        values = {"_BaseColor": list(color) + [1.0] * (4 - len(color)), "_Metallic": metallic, "_Roughness": roughness}
        if glow:
            values["_EmissiveColor"] = list(glow) + [1.0]
        if texture:
            values["_BaseColorMap"] = self.ref(texture)
        write(self.assets / path, json.dumps({"schemaVersion": 2, "shader": "builtin:standard", "blend": "Opaque", "properties": values}, indent=2) + "\n")
        self.meta(path)


def vec(*v):
    return dict(zip("xyzw", v))


def color(r, g, b, a=1.0):
    return {"r": r, "g": g, "b": b, "a": a}


def turned(x=0.0, y=0.0, z=0.0):
    """Euler degrees to the quaternion the scene file holds, applied Z, then X, then Y."""
    (sx, cx), (sy, cy), (sz, cz) = ((math.sin(math.radians(a) / 2), math.cos(math.radians(a) / 2)) for a in (x, y, z))
    return vec(*(round(v, 6) for v in (cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz)))


class SceneFile:
    def __init__(self, project, path, scripts):
        self.project, self.path, self.scripts, self.objects = project, path, scripts, []

    def id(self, name):
        return guid(self.project.name, self.path, name)

    def add(self, name, at=(0, 0), *components, parent=None, scale=(1, 1, 1), rotation=None, active=True):
        """components: (type, data). A type without a dot is one of the engine's, one starting with '.' is the game's own script, one starting with '=' a full name."""
        assert all(o["name"] != name for o in self.objects), name
        x, y, z = (*at, 0)[:3]
        self.objects.append({
            "id": self.id(name), "name": name, "active": active, "parent": self.id(parent) if parent else None,
            "transform": {"localPosition": vec(x, y, z), "localRotation": rotation or vec(0, 0, 0, 1), "localScale": vec(*scale)},
            "components": [{"type": "{{Identifier}}" + kind if kind[0] == "." else kind[1:] if kind[0] == "=" else "Borealise.Engine." + kind, "id": self.id(f"{name}/{i}"), "enabled": True, "data": data}
                           for i, (kind, data) in enumerate(components)],
        })

    def save(self):
        write(self.project.assets / self.path, json.dumps({"schemaVersion": 3, "name": Path(self.path).stem, "gameObjects": self.objects}, indent=1) + "\n")
        self.project.meta(self.path)
