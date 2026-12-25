"""Art, sounds, conversations and scenes of templates/Rpg2D."""
import math
import random

from kit import *

GRASS, GRASS2, FLOWER, PATH, WATER, CAVE, CAVE2, SHRINE, TREE, BUSH, FENCE, ROOF, WALL, WINDOW, DOOR, ROCK = range(16)
SOLID = {WATER, TREE, BUSH, FENCE, ROOF, WALL, WINDOW, DOOR, ROCK}

DIALOGS = {
    "Elder": """
// Elder Wren gives the quest. How a conversation is written: Scripts/Dialog.cs
[ember] -> back
[met_elder] -> again

Elder Wren: There you are. Did you see it? Last night the lantern went out.
Elder Wren: As long as I live it never did. Its ember is gone, and without it the shadows come out of the forest.
* I will find it. -> yes
* Why me? -> why

== why
Elder Wren: Because Bram is afraid of the dark, Ida has a bad knee, and Pim is six.
Elder Wren: And because you got up and asked.
-> yes

== yes
set met_elder
Elder Wren: Somebody carried the ember into the old cave, north of here. The gate is locked.
Elder Wren: Bram has the key. Be kind to him, he had no supper.
Elder Wren: And see Ida before you go into the forest. She keeps an old sword.

== again
[not key and not gate_open] Elder Wren: Bram the baker has the key to the cave. His house is over there, to the west.
[key] Elder Wren: You have the key? Then go north, to the gate. And be careful.
[gate_open] Elder Wren: The gate is open. The ember must be deep inside.
[not sword] Elder Wren: Do go and see Ida first. South-east, by the woodpile.

== back
Elder Wren: Is that... it is still warm!
Elder Wren: Go on, put it into the lantern. You should do it, not I.
""",
    "Bram": """
[key] -> thanks
[gate_open] -> thanks
[met_bram] -> waiting

Bram: Go away. I am hungry, and nobody bakes for the baker.
[not met_elder] -> end
* I need the key to the cave. -> key

== key
set met_bram
Bram: The key? Hm. I would give it for a good soup.
Bram: Three mushrooms from the forest. The red ones. Then we can talk about keys.
* Three red mushrooms. Fine. -> end
* Can you not go yourself? -> self

== self
Bram: Into the forest? At night? With the lantern out?
Bram: No.

== waiting
[mushroom >= 3] -> give
Bram: Three red mushrooms. The forest is east, just follow the path.
[mushroom >= 1] Bram: You have some already, I can smell it. Three, I said.

== give
Bram: Oh! Oh, these are beautiful.
* Here you are. -> soup
* They are mine. -> mine

== mine
Bram: And the key is mine. See how that works?

== soup
take mushroom 3
give key
Bram: Here is the key. And come back when it is over, there will be soup.

== thanks
Bram: The soup is on. Do not let it get cold.
""",
    "Ida": """
[sword] -> has

Ida: You want to go out there with bare hands?
Ida: My knee does not carry me anymore, but this still cuts.
give sword
Ida: Press the same button you talk with, when nobody is near. Hit them, step back, hit them again.
* Thank you, Ida. -> end
* What are the shadows? -> shadows

== shadows
Ida: What stays when a light goes out. My grandmother said so.
Ida: They do not like to be hit. That is all I know, and it was always enough.

== has
[not ember] Ida: Hit, step back, hit again. And eat something.
[ember] Ida: You did it. I knew it when I saw how you held that sword.
""",
    "Pim": """
[ember] Pim: You are glowing!
[ember] -> end
Pim: I am not afraid of the dark.
* Neither am I. -> brave
* I am, a little. -> honest

== brave
Pim: Then why is your hand shaking?

== honest
Pim: ...Me too.
Pim: I hid something in the forest once. Behind the trees, right at the end. You can have it.
""",
    "Signs": """
== village
Sign: Mossfield. North: the old cave. East: the forest.
Sign: Somebody scratched below it: "do not".

== forest
Sign: Red mushrooms: good. All other mushrooms: once.
""",
    "Gate": """
[key] -> open
Gate: Locked. The lock is old, but it is a good one.
[not met_elder] Gate: Maybe somebody in the village knows more.

== open
Gate: The key turns.
take key
set gate_open
""",
    "Mushroom": """
// One file for all mushrooms: {tag} is the Tag of the one you stand at.
set {tag}
give mushroom
Mushroom: Red, with white dots. You take it.
[mushroom >= 3] Mushroom: That makes three. Bram will be happy.
""",
    "Chest": """
Chest: Under old leaves there is a box. It says PIM, and below it: SECRET.
* Open it. -> open
* Leave it alone. -> end

== open
set {tag}
give more_hearts
Chest: A tin star on a string. You put it on.
Chest: You feel braver. One more heart is yours.
""",
    "Ember": """
[not guard_gone] Ember: It is so near. But something big stands before it, and it has seen you.
[not guard_gone] -> end
Ember: It lies on the stone and hums. It is warm in your hands.
give ember
""",
    "Lantern": """
[lantern_lit] Lantern: It burns.
[lantern_lit] -> end
[ember] -> light
Lantern: Cold and dark. There is an empty place in the middle, as big as a fist.

== light
Lantern: The ember jumps from your hands, as if it knew the way.
take ember
set lantern_lit
""",
}


def tiles():
    p = Picture(16 * 8, 32)
    dice = random.Random(4)
    at = lambda t: ((t % 8) * 16, t // 8 * 16)

    def ground(t, shade, dots, count, seed):
        x, y = at(t)
        d = random.Random(seed)
        p.rect(x, y, x + 16, y + 16, rgb(shade))
        for _ in range(count):
            p.put(x + d.randrange(16), y + d.randrange(16), rgb(d.choice(dots)))

    grass, blades = "#4a8f5a", ("#5aa468", "#3f7f50", "#66b070")
    for t, count, seed in ((GRASS, 12, 1), (GRASS2, 26, 2), (FLOWER, 14, 3), (TREE, 6, 4), (BUSH, 10, 5), (FENCE, 10, 6)):
        ground(t, grass, blades, count, seed)
    ground(PATH, "#b59a6a", ("#a68b5c", "#c4aa7a", "#97804f"), 34, 7)
    ground(WATER, "#3b6fb0", ("#4a80c2", "#3464a2"), 26, 8)
    ground(CAVE, "#4a4560", ("#544f6c", "#403b54"), 26, 9)
    ground(CAVE2, "#4a4560", ("#5e5878", "#393450", "#6a6488"), 40, 10)
    ground(SHRINE, "#6a6488", ("#7a749a", "#5c567a"), 24, 11)
    ground(ROCK, "#262238", ("#2e2a44", "#1f1b30"), 30, 12)
    x, y = at(FLOWER)
    for fx, fy, c in ((3, 4, "#ffd76a"), (11, 9, "#ff9ab0"), (6, 12, "#ffffff")):
        for dx, dy in ((0, -1), (0, 1), (-1, 0), (1, 0)):
            p.put(x + fx + dx, y + fy + dy, rgb(c))
        p.put(x + fx, y + fy, rgb("#c98a2a"))
    x, y = at(WATER)
    for wx, wy, w in ((2, 4, 4), (9, 8, 5), (4, 13, 3)):
        p.rect(x + wx, y + wy, x + wx + w, y + wy + 1, rgb("#7aaee0"))
    x, y = at(TREE)
    p.rect(x + 7, y + 11, x + 9, y + 16, rgb("#5a4030"))
    for cx, cy, r, c in ((8, 7, 7, "#22583c"), (8, 6, 6, "#2f7048"), (6, 4, 3, "#469060")):
        p.circle(x + cx, y + cy, r, rgb(c), hard=True)
    x, y = at(BUSH)
    for cx, cy, r, c in ((8, 10, 6, "#1f5236"), (8, 10, 5, "#2f7048"), (6, 8, 2, "#5aa468"), (10, 11, 1.5, "#469060")):
        p.circle(x + cx, y + cy, r, rgb(c), hard=True)
    x, y = at(FENCE)
    p.rect(x, y + 6, x + 16, y + 8, rgb("#8a6a45"))
    p.rect(x, y + 11, x + 16, y + 13, rgb("#8a6a45"))
    for fx in (2, 10):
        p.rect(x + fx, y + 3, x + fx + 3, y + 15, rgb("#a58358"))
    x, y = at(ROOF)
    for row in range(4):
        p.rect(x, y + row * 4, x + 16, y + row * 4 + 4, rgb("#a8504a" if row % 2 else "#b85c54"))
        for k in range(0, 16, 8):
            p.rect(x + (k + row * 4) % 16, y + row * 4, x + (k + row * 4) % 16 + 1, y + row * 4 + 4, rgb("#8a3e3c"))
    for t in (WALL, WINDOW, DOOR):
        x, y = at(t)
        p.rect(x, y, x + 16, y + 16, rgb("#e0cfa8"))
        p.rect(x, y, x + 16, y + 2, rgb("#7a5a3c"))
        p.rect(x, y + 14, x + 16, y + 16, rgb("#9a8a70"))
    x, y = at(WINDOW)
    p.rect(x + 4, y + 4, x + 12, y + 12, rgb("#7a5a3c"))
    p.rect(x + 5, y + 5, x + 11, y + 11, rgb("#ffd98a"))
    p.rect(x + 7, y + 5, x + 9, y + 11, rgb("#7a5a3c"))
    x, y = at(DOOR)
    p.rect(x + 3, y + 3, x + 13, y + 16, rgb("#7a5a3c"))
    p.rect(x + 4, y + 4, x + 12, y + 16, rgb("#96704a"))
    p.rect(x + 10, y + 10, x + 11, y + 11, rgb("#ffd76a"))
    x, y = at(ROCK)
    for cx, cy, r in ((4, 5, 3), (12, 9, 4), (5, 13, 3)):
        p.circle(x + cx, y + cy, r, rgb("#332f4a"), hard=True)
    return p


def person(hair, shirt, legs="#3a3f5c", skin="#f0c49a", small=False):
    """Nine pictures in a row: down, up, to the right, each standing and two steps."""
    p = Picture(16 * 9, 16)
    dark = lambda c: between(rgb(c), (20, 16, 40, 255), 0.25)
    top = 3 if small else 0
    for way in range(3):
        for step in range(3):
            x = (way * 3 + step) * 16
            up = [0, 0]
            if step:
                up[step - 1] = 1
            for leg, lx in enumerate((5, 9)):
                p.rect(x + lx, 12, x + lx + 2, 15 - up[leg], rgb(legs))
                p.rect(x + lx, 15 - up[leg], x + lx + 2, 16 - up[leg], dark(legs))
            p.rect(x + 4, 8 + top // 2, x + 12, 13, rgb(shirt))
            p.rect(x + 4, 12, x + 12, 13, dark(shirt))
            for side, ax in enumerate((3, 12)):
                p.rect(x + ax, 8 + top // 2 + up[side], x + ax + 1, 11 + up[side], rgb(skin))
            p.rect(x + 4, 1 + top, x + 12, 8 + top // 2, rgb(skin))
            p.rect(x + 4, top, x + 12, 3 + top, rgb(hair))
            p.rect(x + 3, 1 + top, x + 4, 5 + top, rgb(hair))
            p.rect(x + 12, 1 + top, x + 13, 5 + top, rgb(hair))
            eye = rgb("#2a2038")
            if way == 0:
                p.rect(x + 6, 4 + top, x + 7, 6 + top, eye)
                p.rect(x + 9, 4 + top, x + 10, 6 + top, eye)
            elif way == 1:
                p.rect(x + 4, top, x + 12, 6 + top, rgb(hair))
            else:
                p.rect(x + 3, 1 + top, x + 7, 6 + top, rgb(hair))
                p.rect(x + 10, 4 + top, x + 11, 6 + top, eye)
    return p


def shadow():
    p = Picture(32, 16)
    for i, squash in enumerate((0, 1)):
        x = i * 16
        p.ellipse(x + 8, 9 + squash * 0.5, 6.5 + squash * 0.5, 6 - squash * 0.5, rgb("#1c1630"), hard=True)
        p.ellipse(x + 8, 8 + squash, 5, 4, rgb("#322750"), hard=True)
        for k in (3, 8, 12):
            p.rect(x + k, 13, x + k + 2, 15 + (k // 3 + i) % 2, rgb("#1c1630"))
        for ex in (5, 9):
            p.rect(x + ex, 7 + squash, x + ex + 2, 9 + squash, rgb("#ff7a6a"))
    return p


def thing(rows, colors, width=16, height=16):
    p = Picture(width, height)
    p.art((width - max(len(r) for r in rows)) // 2, height - len(rows), rows, {k: rgb(v) for k, v in colors.items()})
    return p


def things(p):
    p.picture("Textures/mushroom.png", thing(["..rrrr..", ".rrwrrr.", "rrrrrwrr", "rwrrrrrr", "..ssss..", "..ssss..", "..ssss.."], {"r": "#d8443e", "w": "#ffffff", "s": "#f0e2c8"}))
    chest = lambda lid: thing(["bbbbbbbbbbbb", "b" + lid * 10 + "b", "b" + lid * 10 + "b", "bbbbbyybbbbb", "bwwwwyywwwwb", "bwwwwwwwwwwb", "bwwwwwwwwwwb", "bbbbbbbbbbbb"], {"b": "#4a3226", "w": "#96704a", "k": "#1c1630", "y": "#ffd76a"})
    p.picture("Textures/chest.png", chest("w"))
    p.picture("Textures/chest_open.png", chest("k"))
    p.picture("Textures/sign.png", thing(["bbbbbbbbbbbb", "bwwwwwwwwwwb", "bwddwdddwdwb", "bwwwwwwwwwwb", "bwdddwddwwwb", "bbbbbbbbbbbb", ".....bb.....", ".....bb.....", ".....bb....."], {"b": "#5a4030", "w": "#b5895a", "d": "#6a4a34"}))
    p.picture("Textures/heart.png", thing([".rr..rr.", "rwrrrrrr", "rrrrrrrr", "rrrrrrrr", ".rrrrrr.", "..rrrr..", "...rr..."], {"r": "#ff5c6e", "w": "#ffd0d6"}))
    ember = Picture(16, 16)
    for r, c in ((6, rgb("#ff8a3a", 90)), (4, rgb("#ff9a3a")), (2.5, rgb("#ffe08a"))):
        ember.circle(8, 9, r, c, hard=True)
    p.picture("Textures/ember.png", ember)
    gate = Picture(32, 16)
    for x in range(1, 32, 5):
        gate.rect(x, 0, x + 2, 16, rgb("#8a90a8"))
    for y in (3, 11):
        gate.rect(0, y, 32, y + 2, rgb("#6a7088"))
    gate.rect(14, 5, 19, 11, rgb("#ffd76a"))
    gate.rect(16, 7, 17, 9, rgb("#4a3226"))
    p.picture("Textures/gate.png", gate)
    for name, glass in (("lantern", "#2a3048"), ("lantern_lit", "#ffd98a")):
        lamp = Picture(16, 32)
        lamp.rect(3, 28, 13, 32, rgb("#6a7088"))
        lamp.rect(5, 25, 11, 28, rgb("#8a90a8"))
        lamp.rect(7, 12, 9, 26, rgb("#565c74"))
        lamp.rect(4, 3, 12, 13, rgb("#3a4058"))
        lamp.rect(5, 4, 11, 12, rgb(glass))
        lamp.rect(3, 1, 13, 3, rgb("#565c74"))
        lamp.rect(6, 0, 10, 1, rgb("#8a90a8"))
        p.picture(f"Textures/{name}.png", lamp)
    swing = Picture(24, 24)
    swing.shape(lambda x, y: 8 <= math.hypot(x - 2, y - 12) <= 19 and abs(math.atan2(y - 12, x - 2)) < 1.0 and math.hypot(x + 3, y - 12) > 17, (255, 255, 255, 235), hard=True)
    p.picture("Textures/swing.png", swing)


def sounds(p):
    p.sound("Audio/talk.wav", join(tone(0.05, lambda t: note("E5"), 0.25, "triangle", 1), tone(0.08, lambda t: note("A5"), 0.25, "triangle", 3)))
    p.sound("Audio/swing.wav", tone(0.16, lambda t: 5200 - 3600 * t, 0.3, "noise", 4))
    p.sound("Audio/hit.wav", together(tone(0.16, lambda t: 320 - 220 * t, 0.4, "square", 4), tone(0.1, lambda t: 2600, 0.25, "noise", 5)))
    p.sound("Audio/hurt.wav", together(tone(0.3, lambda t: 240 - 160 * t, 0.35, "square", 3), tone(0.2, lambda t: 1500, 0.25, "noise", 4)))
    p.sound("Audio/heart.wav", join(*(tone(0.09, lambda t, n=n: note(n), 0.3, "triangle", 1.5) for n in ("G5", "C6", "E6"))))
    p.sound("Audio/win.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "triangle", 1.2) for n, d in (("C5", 0.2), ("G5", 0.2), ("E5", 0.2), ("C6", 0.9)))))
    p.sound("Audio/lose.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "triangle", 1.5) for n, d in (("E4", 0.2), ("D#4", 0.2), ("D4", 0.2), ("C#4", 0.7)))))
    harp = lambda n, s: tone(max(s, 0.9), lambda t: note(n), 0.2, "triangle", 4)
    pad = lambda n, s: tone(s, lambda t: note(n) * (1 + 0.003 * math.sin(t * 40)), 0.13, "sine", 0.4)
    p.sound("Audio/village.wav", song(
        0.24,
        ("A4 C5 E5 C5 A4 C5 E5:2 F4 A4 C5 A4 F4 A4 C5:2 C4 E4 G4 E4 C5 G4 E4:2 G4 B4 D5 B4 G4 B4 D5:2 "
         "A4 C5 E5 A5 G5 E5 C5:2 F4 A4 C5 F5 E5 C5 A4:2 D4 F4 A4 D5 C5 A4 F4:2 E4 G#4 B4 E5 D5 B4 G#4:2", harp),
        ("A2:8 F2:8 C3:8 G2:8 A2:8 F2:8 D3:8 E3:8", pad), ("E4:8 C4:8 E4:8 D4:8 E4:8 C4:8 F4:8 E4:8", pad)))
    p.sound("Audio/dark.wav", song(
        0.3,
        ("E4:3 F4 E4:4 - - B3:2 C4:4 E4:3 G4 F#4:4 - - D#4:2 E4:4", harp),
        ("E2:8 C2:8 E2:8 B1:8", pad), ("B2:8 G2:8 B2:8 F#2:8", pad)))


def village():
    g = {}
    dice = random.Random(3)
    w, h = 30, 18

    def area(x0, y0, x1, y1, t):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                g[x, y] = t

    for x in range(w):
        for y in range(h):
            g[x, y] = dice.choice((GRASS, GRASS, GRASS, GRASS2, GRASS2, FLOWER if dice.random() < 0.5 else GRASS))
    for x in range(w):
        for y in (0, h - 2, h - 1):
            g[x, y] = TREE
    for y in range(h):
        for x in (0, w - 1):
            g[x, y] = TREE
    area(14, 4, 15, h - 1, PATH)
    area(4, 8, w - 1, 9, PATH)
    for x, y in ((3, 11), (20, 11), (20, 3)):  # houses, by their lower left corner
        area(x, y, x + 3, y, WALL)
        area(x, y + 1, x + 3, y + 2, ROOF)
        g[x, y], g[x + 3, y] = WINDOW, WINDOW
        g[x + 1, y] = DOOR
        area(x + 1, y - 1, x + 1, y - 1, PATH)
    area(21, 10, 21, 10, PATH)
    area(4, 10, 4, 10, PATH)
    area(21, 2, 21, 2, PATH)
    area(16, 2, 21, 2, PATH)
    area(14, 2, 15, 4, PATH)
    area(4, 2, 9, 5, WATER)
    for x, y in ((4, 5), (9, 5), (4, 2), (9, 2)):
        g[x, y] = GRASS2
    for x, y in ((11, 13), (18, 14), (26, 5), (27, 13), (2, 7), (11, 4), (25, 3), (2, 14)):
        g[x, y] = BUSH
    area(24, 11, 26, 11, FENCE)
    area(24, 14, 26, 14, FENCE)
    area(24, 12, 26, 13, FLOWER)
    return g, (w, h)


def forest():
    w, h = 34, 20
    g = {(x, y): TREE for x in range(w) for y in range(h)}
    dice = random.Random(6)

    def clear(x0, y0, x1, y1):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                g[x, y] = dice.choice((GRASS, GRASS, GRASS2, GRASS2, FLOWER))

    for box in ((0, 8, 10, 10), (8, 5, 13, 13), (13, 8, 20, 10), (18, 3, 25, 9), (10, 13, 12, 17), (5, 15, 16, 18), (22, 9, 24, 15), (20, 14, 31, 18), (25, 4, 30, 6)):
        clear(*box)
    for x in range(0, 9):
        g[x, 9] = PATH
    for x, y in ((9, 6), (13, 12), (19, 7), (24, 4), (14, 17), (21, 17), (27, 15), (7, 16)):
        g[x, y] = BUSH
    return g, (w, h)


def cave():
    w, h = 26, 18
    g = {(x, y): ROCK for x in range(w) for y in range(h)}
    dice = random.Random(8)

    def clear(x0, y0, x1, y1, t=None):
        for x in range(x0, x1 + 1):
            for y in range(y0, y1 + 1):
                g[x, y] = t or dice.choice((CAVE, CAVE, CAVE2))

    for box in ((12, 0, 13, 4), (6, 4, 19, 7), (3, 7, 7, 13), (18, 7, 22, 13), (7, 11, 18, 16)):
        clear(*box)
    clear(12, 13, 13, 15, SHRINE)
    for x, y in ((9, 5), (16, 6), (5, 10), (20, 9), (9, 15), (16, 15), (9, 12), (16, 12)):
        g[x, y] = ROCK
    return g, (w, h)


def scene(p, name, map_, light, music, fill):
    g, (w, h) = map_
    s = SceneFile(p, f"Scenes/{name}.brls", p)
    ref, at = p.ref, lambda x, y: (x + 0.5, y + 0.5)
    sprite = lambda texture, size=(1, 1), frame=None: ("SpriteRenderer", {"texture": ref(f"Textures/{texture}.png"), "color": color(1, 1, 1), "size": vec(*size), "pivot": vec(0.5, 0.5), "sourceRect": {"x": 0, "y": 0, "width": frame or 0, "height": frame or 0}, "sortingOrder": 10})
    shine = lambda r, g_, b, radius, intensity=1.0: ("Light2D", {"color": color(r, g_, b), "intensity": intensity, "radius": radius})
    box = lambda size=(0.8, 0.6), offset=(0, -0.15), trigger=False: ("BoxCollider2D", {"isTrigger": trigger, "size": vec(*size), "offset": vec(*offset), "friction": 0.0})
    talker = lambda file, part="", tag="", reach=1.5: (".Talker", {"conversation": ref(f"Dialogs/{file}.txt"), "part": part, "tag": tag, "reach": reach})
    shown = lambda condition: (".ShownWhen", {"condition": condition})
    tilemap = lambda cells, order: ("Tilemap", {"texture": ref("Textures/tiles.png"), "tileWidth": 16, "tileHeight": 16, "columns": 8, "cellSize": vec(1, 1), "sortingOrder": order, "cells": [{"x": x, "y": y, "tile": t} for y, x, t in sorted((y, x, t) for (x, y), t in cells.items())]})

    s.add("Game", (0, 0), (".Game", {"firstScene": ref("Scenes/Village.brls"), "wonWhen": "lantern_lit", "talkSound": ref("Audio/talk.wav"), "winSound": ref("Audio/win.wav"), "loseSound": ref("Audio/lose.wav")}),
          (".Screens", {"title": "{{Name}}", "words": "The lantern of Mossfield has gone out.", "wonWords": "The lantern burns again, and Mossfield sleeps without fear.", "carried": ["sword", "mushroom", "key", "ember"], "talkSpeed": 45.0}),
          ("TouchControls", {"show": "onTouchScreens", "leftStick": True, "rightStick": False, "buttons": ["a"], "labels": ["Act"], "size": 1.0, "opacity": 0.45}),
          ("AudioSource", {"clip": None, "volume": 0.7, "group": "Effects"}))
    s.add("Music", (0, 0), ("AudioSource", {"clip": ref(f"Audio/{music}.wav"), "volume": 0.5, "loop": True, "playOnStart": True, "group": "Music"}),
          ("AudioMixer", {"masterVolume": 1.0, "groups": [{"name": "Music", "parent": "", "volume": 0.7}, {"name": "Effects", "parent": "", "volume": 0.9}]}))
    s.add("Main Camera", (w / 2, h / 2), ("Camera", {"projection": "orthographic", "orthographicSize": 5.0, "backgroundColor": color(0.05, 0.06, 0.1)}), ("CameraFollow2D", {"target": s.id("Hero"), "sharpness": 8.0, "min": vec(0, 0), "max": vec(w, h)}))
    s.add("Light of the World", (0, 0), ("GlobalLight2D", {"color": color(*light[:3]), "intensity": light[3]}), (".Dawn", {"when": "lantern_lit", "brightness": 1.0, "color": color(1, 0.97, 0.9)}))
    s.add("Ground", (0, 0), tilemap({c: fill if t in SOLID and t != WATER else t for c, t in g.items()}, -20))
    s.add("Solid", (0, 0), tilemap({c: t for c, t in g.items() if t in SOLID}, -10), ("TilemapCollider2D", {"friction": 0.0}))

    def hero(x, y):
        s.add("Hero", at(x, y), sprite("hero", (1.1, 1.1), 16), ("Rigidbody2D", {"bodyType": "dynamic", "gravityScale": 0.0, "fixedRotation": True}), ("CircleCollider2D", {"radius": 0.3, "offset": vec(0, -0.2), "friction": 0.0}),
              shine(1, 0.85, 0.6, 4.5, 0.75), (".Walker", {"pixels": 16}), (".Depth", {}), (".Hero", {"speed": 4.5, "swordWhen": "sword", "sword": s.id("Swing"), "swingSound": ref("Audio/swing.wav"), "hurtSound": ref("Audio/hurt.wav")}))
        s.add("Swing", (0, 0), ("SpriteRenderer", {"texture": ref("Textures/swing.png"), "color": color(1, 1, 1), "size": vec(1.5, 1.5), "pivot": vec(0.5, 0.5), "sortingOrder": 2000}), parent="Hero")

    def somebody(who, x, y, texture, *more):
        s.add(who, at(x, y), sprite(texture, (1.1, 1.1), 16), box(), (".Walker", {"pixels": 16}), (".Depth", {}), *more)

    def shadow_(i, x, y, health=2, speed=2.2, size=1.0, **more):
        s.add(f"Shadow {i}" if not more else "Guard", at(x, y), sprite("shadow", (1, 1), 16), ("SpriteAnimator", {"clip": ref("Animations/Shadow.brlsanim"), "speed": 1.0, "playOnStart": True}), ("Rigidbody2D", {"bodyType": "dynamic", "gravityScale": 0.0, "fixedRotation": True}),
              ("CircleCollider2D", {"radius": 0.38, "friction": 0.0}), shine(1, 0.3, 0.3, 1.8 * size, 0.5), (".Depth", {}), (".Shadow", {"speed": speed, "sees": 5.0, "health": health, "remember": "", "heart": ref("Prefabs/Heart.brlsprefab"), "hitSound": ref("Audio/hit.wav"), **more}), scale=(size, size, 1))

    def way(name_, x, y, size, to, entrance, back):
        s.add(name_, (x, y), box(size, (0, 0), True), (".Exit", {"to": ref(f"Scenes/{to}.brls"), "entrance": entrance}))
        s.add(f"From {to}", back)

    def simple(what, x, y, texture, *more, size=(1, 1)):
        s.add(what, at(x, y), sprite(texture, size), (".Depth", {}), *more)

    if name == "Village":
        hero(12, 6)
        somebody("Elder Wren", 10, 10, "elder", talker("Elder"))
        somebody("Bram", 6, 10, "bram", talker("Bram"))
        somebody("Ida", 23, 6, "ida", talker("Ida"))
        somebody("Pim", 17, 6, "pim", talker("Pim"))
        simple("Sign", 17, 10, "sign", box(), talker("Signs", "village"))
        s.add("Gate", (15, 15.5), sprite("gate", (2, 1)), box((2, 0.8), (0, 0)), talker("Gate", reach=1.7), (".Depth", {}), shown("not gate_open"))
        s.add("Lantern", (12.5, 8), sprite("lantern", (1, 2)), box((0.8, 0.6), (0, -0.6)), talker("Lantern", reach=1.9), (".Depth", {}))
        s.add("Lantern Light", (12.5, 8.4), sprite("lantern_lit", (1, 2)), shine(1, 0.8, 0.45, 12, 1.3), shown("lantern_lit"))
        s.objects[-1]["transform"]["localPosition"] = vec(12.5, 8, 0)
        s.objects[-1]["components"][0]["data"]["sortingOrder"] = 1001 - 80
        for i, (x, y) in enumerate(((3, 11), (6, 11), (20, 11), (23, 11), (20, 3), (23, 3)), 1):
            s.add(f"Window Light {i}", at(x, y), shine(1, 0.75, 0.4, 2.4, 0.8))
        way("To the Forest", w - 0.3, 9, (0.6, 2), "Forest", "From Village", (w - 2, 9))
        way("To the Cave", 15, h - 0.3, (2, 0.6), "Cave", "From Village", (15, h - 1.6))
    elif name == "Forest":
        hero(2, 9)
        simple("Sign", 5, 10, "sign", box(), talker("Signs", "forest"))
        for i, (x, y) in enumerate(((6, 17), (29, 5), (30, 17)), 1):
            simple(f"Mushroom {i}" if i > 1 else "Mushroom", x, y, "mushroom", talker("Mushroom", tag=f"mushroom_{i}"), shown(f"not mushroom_{i}"), shine(1, 0.4, 0.35, 1.6, 0.7))
        simple("Chest", 22, 15, "chest", box(), talker("Chest", tag="pims_box"), shown("not pims_box"))
        simple("Open Chest", 22, 15, "chest_open", ("BoxCollider2D", {"size": vec(0.8, 0.6), "offset": vec(0, -0.15), "friction": 0.0}), shown("pims_box"))
        for i, (x, y) in enumerate(((11, 9), (21, 6), (23, 12), (26, 16), (12, 16)), 1):
            shadow_(i, x, y)
        way("To the Village", 0.3, 9.5, (0.6, 3), "Village", "From Forest", (2, 9.5))
    else:
        hero(12, 2)
        for i, (x, y) in enumerate(((8, 6), (18, 5), (4, 12), (21, 12)), 1):
            shadow_(i, x, y, speed=2.4)
        shadow_(5, 12, 12, health=9, speed=1.9, size=1.9, remember="guard_gone")
        simple("Ember", 12, 15, "ember", talker("Ember", reach=1.6), shown("not ember and not lantern_lit"), shine(1, 0.6, 0.25, 5, 1.2))
        for i, (x, y) in enumerate(((7, 5), (18, 7), (3, 9), (22, 9)), 1):
            s.add(f"Crystal Light {i}", at(x, y), shine(0.4, 0.6, 1, 4, 0.7))
        way("To the Village", 13, 0.3, (2, 0.6), "Village", "From Cave", (13, 1.8))
    s.save()


def make(templates):
    p = Project(templates, "Rpg2D")
    p.picture("Textures/tiles.png", tiles())
    for name, look in (("hero", person("#7a3b2a", "#3f7fd0")), ("elder", person("#e8e8f0", "#7a5aa8")), ("bram", person("#4a3226", "#f0f0f0", legs="#8a6a45")), ("ida", person("#c8622e", "#5a7a4a")), ("pim", person("#e8c05a", "#e0784a", small=True)), ("shadow", shadow())):
        p.picture(f"Textures/{name}.png", look)
    things(p)
    p.clip("Animations/Shadow.brlsanim", "Textures/shadow.png", 16, 2, [0, 1], 3)
    sounds(p)
    for name, text in DIALOGS.items():
        lines = [line.split("]", 1)[-1].strip() if line.startswith("[") else line.strip() for line in text.splitlines()]
        parts = {line.strip("= ") for line in lines if line.startswith("==")} | {"end"}
        for line in lines:
            assert line.startswith("//") or "->" not in line or line.split("->")[-1].strip() in parts, (name, line)
        write(p.assets / f"Dialogs/{name}.txt", text.strip() + "\n")
        p.meta(f"Dialogs/{name}.txt")
    heart = SceneFile(p, "Prefabs/Heart.brlsprefab", p)
    heart.add("Heart", (0, 0), ("SpriteRenderer", {"texture": p.ref("Textures/heart.png"), "color": color(1, 1, 1), "size": vec(0.9, 0.9), "pivot": vec(0.5, 0.5), "sortingOrder": 900}), ("CircleCollider2D", {"isTrigger": True, "radius": 0.45}),
              ("Light2D", {"color": color(1, 0.4, 0.5), "intensity": 0.8, "radius": 1.8}), (".HeartPickup", {"sound": p.ref("Audio/heart.wav")}))
    heart.save()
    scene(p, "Village", village(), (0.66, 0.7, 1.0, 0.72), "village", GRASS)
    scene(p, "Forest", forest(), (0.55, 0.66, 0.95, 0.6), "dark", GRASS2)
    scene(p, "Cave", cave(), (0.65, 0.6, 0.95, 0.5), "dark", CAVE)
