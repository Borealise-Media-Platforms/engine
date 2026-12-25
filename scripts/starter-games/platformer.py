"""Art, sounds and levels of templates/Platformer2D."""
import math
import random

from kit import *

# One character is one cell of a level. The rest of the file says what each becomes.
#   # ground   = wooden planks   ^ spikes   o coin   H heart   s slime   S slime with a long walk   m platform, moves right   u platform, moves up
#   C checkpoint   F flag   P player   t bush   f flower   T tree
LEVELS = [
    ("Level1", "Level 1", [
        "                                                                                                    ",
        "                                                                                                    ",
        "                                     o o                                                            ",
        "                                     ===                      ooo                                   ",
        "               o                 o                           =====            H                     ",
        "              ===               ===         o                                ===                    ",
        "         o                                 ===           ==            o  o                         ",
        "        ===             o o                                                       ==                ",
        "                                                                                                    ",
        "  P  t      f   s   t      o     f   t  s     ^^   C   t   s f         m       C  t   s    ^   f  F ",
        "########################   ##########################################         ######################",
        "########################   ##########################################         ######################",
        "########################   ##########################################         ######################",
    ]),
    ("Level2", "Level 2", [
        "                                                                                                              ",
        "                                                                    o o                                       ",
        "                                                                   =====                                      ",
        "                       ooo                                                                 ooo                ",
        "                      =====                    o o          ==                H           =====               ",
        "                                               ===                           ===                              ",
        "              ==               o                      u                                                       ",
        "         o                    ###                                               ##                            ",
        "        ###        o o       #####         o                                   ####     o o                   ",
        "  P  t        S          C  #######   t  ^^   C            t   s  ^^  f   s t  ######         ^^   C  S    f  F ",
        "##################   ############################       #############################   ########################",
        "##################   ############################       #############################   ########################",
        "##################   ############################       #############################   ########################",
    ]),
]

GRASS, DIRT, PLANK, SPIKE, BUSH, FLOWER = range(6)


def tiles():
    p = Picture(16 * 6, 16)
    dice = random.Random(4)
    earth, dark, light = rgb("#6b4a5e"), rgb("#573a50"), rgb("#7d586b")
    for tile in (GRASS, DIRT):
        for y in range(16):
            for x in range(16):
                p.put(tile * 16 + x, y, dice.choice([earth] * 8 + [dark, light]))
    for x in range(16):  # grass with uneven blades
        deep = 4 + [0, 1, 2, 1, 0, 0, 1, 2, 2, 1, 0, 1, 1, 2, 1, 0][x]
        for y in range(deep):
            p.put(x, y, rgb("#8be28b") if y == 0 else rgb("#4fbf7b") if y < deep - 1 else rgb("#2f8f68"))
    for y in range(7):
        for x in range(16):
            edge = y in (0, 6) or x in (0, 15)
            p.put(PLANK * 16 + x, y, rgb("#7a4b3a") if edge else rgb("#c98a5a") if y < 3 else rgb("#b3754a"))
    for x in (2, 13):
        p.put(PLANK * 16 + x, 2, rgb("#5d382c"))
    for i in range(4):
        x = SPIKE * 16 + i * 4
        for y in range(8):
            for dx in range(4):
                if abs(dx - 1.5) <= (y + 1) / 4:
                    p.put(x + dx, 8 + y, rgb("#f2f4ff") if dx < 2 else rgb("#9aa3c7"))
    for cx, cy, r in ((5, 12, 4.5), (11, 12, 4.5), (8, 9, 4.5)):
        p.circle(BUSH * 16 + cx, cy, r, rgb("#2f8f68"), hard=True)
    p.circle(BUSH * 16 + 7, 8, 2.5, rgb("#4fbf7b"), hard=True)
    p.art(FLOWER * 16 + 5, 7, [" pp  ", "pyyp ", "pyyp ", " pp  ", "  g  ", "  g g", " ggg ", "  g  ", "  g  "], {"p": rgb("#ff8fb8"), "y": rgb("#ffe08a"), "g": rgb("#2f8f68")})
    return p


def hero():
    """A small fox: stand, blink, four of a run, up in the air."""
    body = [
        "  o     o ",
        "  oo   oo ",
        "  owo owo ",
        "  ooooooo ",
        " ooookokoo",
        " ooowwwwkw",
        "  oowwwww ",
        "  bbbbbb  ",
        "t obbbbo  ",
        "wtooooooo ",
        " ttoowwoo ",
        "  toowwo  ",
    ]
    colors = {"o": rgb("#ff8a3d"), "w": rgb("#fff3e2"), "k": rgb("#2b1a33"), "b": rgb("#3d6df2"), "t": rgb("#e06a24")}
    legs = [[(4, 6), (8, 10)], [(4, 6), (8, 10)], [(2, 4), (9, 11)], [(5, 7), (7, 9)], [(3, 5), (8, 10)], [(5, 7), (6, 8)], [(3, 5), (9, 11)]]
    lift = [0, 0, 0, 1, 0, 1, 1]
    p = Picture(16 * 7, 16)
    for i in range(7):
        x, y = i * 16 + 2, 2 - lift[i]
        p.art(x, y, body, colors)
        if i == 1:
            p.art(x, y + 4, [" oooooooo"], colors)
        for a, b in legs[i]:
            for lx in range(a, b):
                for ly in range(12 + y, 16 - (lift[i] if i == 6 else 0)):
                    p.put(i * 16 + lx, ly, colors["k"] if ly == 15 else colors["t"])
    return p


def slime():
    p = Picture(16 * 2, 16)
    for i, (rx, ry) in enumerate(((6.5, 6), (7.5, 4.8))):
        cx, cy = i * 16 + 8, 16 - ry
        p.ellipse(cx, cy, rx, ry, rgb("#b04be0"), hard=True)
        p.ellipse(cx - 1, cy - 1, rx - 2, ry - 1.8, rgb("#d07bff"), hard=True)
        for x in range(16):
            if i * 16 + 8 - rx < i * 16 + x + 0.5 < i * 16 + 8 + rx:
                for y in range(int(cy), 16):
                    p.put(i * 16 + x, y, rgb("#b04be0"))
        for ex in (-3, 2):
            p.rect(cx + ex, cy - 2, cx + ex + 2, cy + 1, rgb("#ffffff"))
            p.rect(cx + ex, cy - 1, cx + ex + 1, cy + 1, rgb("#2b1a33"))
    return p


def coin():
    p = Picture(16 * 4, 16)
    for i, wide in enumerate((5.5, 4, 1.2, 4)):
        p.ellipse(i * 16 + 8, 8, wide, 5.5, rgb("#e08a1e"), hard=True)
        if wide > 2:
            p.ellipse(i * 16 + 8, 8, wide - 1.2, 4.3, rgb("#ffd23f"), hard=True)
            p.rect(i * 16 + 8 - wide / 3, 5, i * 16 + 9 - wide / 3, 10, rgb("#fff3b0"))
    return p


def heart():
    p = Picture(16, 16)
    p.art(3, 3, [" rr   rr ", "rrrr rrrr", "rwrrrrrrr", "rrrrrrrrr", " rrrrrrr ", "  rrrrr  ", "   rrr   ", "    r    "], {"r": rgb("#ff5c6b"), "w": rgb("#ffd5da")})
    return p


def pole(cloth):
    p = Picture(16, 32)
    p.rect(3, 1, 5, 32, rgb("#e8e4f5"))
    p.rect(5, 1, 6, 32, rgb("#a79fc7"))
    p.circle(4.5, 1.5, 1.6, rgb("#ffd23f"), hard=True)
    for y in range(9):
        for x in range(10 - abs(y - 4) // 2):
            p.put(6 + x, 3 + y, rgb(cloth) if (y + x // 3) % 5 else between(rgb(cloth), rgb("#ffffff"), 0.35))
    return p


def tree():
    p = Picture(48, 64)
    p.rect(21, 36, 27, 64, rgb("#573a50"))
    p.rect(21, 36, 23, 64, rgb("#6b4a5e"))
    for cx, cy, r, shade in ((24, 22, 17, "#2f8f68"), (13, 30, 11, "#2f8f68"), (35, 31, 11, "#2f8f68"), (21, 18, 12, "#4fbf7b"), (31, 26, 7, "#4fbf7b"), (17, 14, 5, "#8be28b")):
        p.circle(cx, cy, r, rgb(shade), hard=True)
    return p


def platform():
    p = Picture(48, 12)
    p.rect(0, 0, 48, 12, rgb("#4a4d86"))
    p.rect(1, 1, 47, 4, rgb("#8f9bff"))
    p.rect(1, 4, 47, 10, rgb("#6a72c9"))
    for x in (6, 42):
        p.circle(x, 7, 2, rgb("#ffe08a"), hard=True)
    return p


def sky():
    p = Picture(8, 128)
    stops = [rgb("#2b2358"), rgb("#5a3f8c"), rgb("#c46aa0"), rgb("#ffb38a"), rgb("#ffe0a8")]
    for y in range(128):
        at = y / 127 * (len(stops) - 1)
        for x in range(8):
            p.put(x, y, between(stops[int(at)], stops[min(len(stops) - 1, int(at) + 1)], at % 1))
    return p


def hills(seed, base, high, shade):
    """A strip whose ends meet, so copies stand side by side."""
    dice = random.Random(seed)
    waves = [(k, dice.uniform(0.3, 1) / k, dice.uniform(0, math.tau)) for k in (1, 2, 3, 5)]
    p = Picture(256, 160)
    top = [base - high * sum(a * math.sin(k * x / 256 * math.tau + s) for k, a, s in waves) for x in range(256)]
    for x in range(256):
        for y in range(max(0, int(top[x])), 160):
            p.put(x, y, between(rgb(shade), rgb("#ffb38a"), max(0, (y - 40) / 160)))
    return p


def sounds(p):
    p.sound("Audio/jump.wav", tone(0.18, lambda t: 260 + 420 * t, 0.35, "square", 3))
    p.sound("Audio/coin.wav", join(tone(0.06, lambda t: note("B5"), 0.3, "square", 1), tone(0.25, lambda t: note("E6"), 0.3, "square", 4)))
    p.sound("Audio/squash.wav", together(tone(0.2, lambda t: 300 - 220 * t, 0.4, "triangle", 3), tone(0.12, lambda t: 3000, 0.2, "noise", 5)))
    p.sound("Audio/hurt.wav", together(tone(0.3, lambda t: 240 - 160 * t, 0.35, "square", 3), tone(0.2, lambda t: 1500, 0.25, "noise", 4)))
    p.sound("Audio/checkpoint.wav", join(*(tone(0.09, lambda t, n=n: note(n), 0.3, "triangle", 1.5) for n in ("G5", "C6", "E6"))))
    p.sound("Audio/win.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "square", 1.5) for n, d in (("C5", 0.12), ("E5", 0.12), ("G5", 0.12), ("C6", 0.5)))))
    p.sound("Audio/lose.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "triangle", 1.5) for n, d in (("E4", 0.18), ("D#4", 0.18), ("D4", 0.18), ("C#4", 0.6)))))
    lead = lambda n, s: tone(s, lambda t: note(n) * (1 + 0.004 * math.sin(t * 30)), 0.16, "square", 2.2)
    bass = lambda n, s: tone(s, lambda t: note(n), 0.34, "triangle", 1.2)
    drum = lambda n, s: tone(0.05 if n == "hat" else 0.12, (lambda t: 7000) if n == "hat" else (lambda t: 160 - 110 * t), 0.09 if n == "hat" else 0.4, "noise" if n == "hat" else "sine", 5)
    p.sound("Audio/music.wav", song(
        0.15,
        ("C5 - E5 G5:2 E5 C5 - A4 - C5 E5:2 C5 A4 - F4 - A4 C5:2 D5 E5 - D5:2 B4 G4:2 - B4 D5 "
         "C5 - E5 G5:2 A5 G5 - E5 - C5 E5:2 G5 E5 - F5 E5 D5 C5:2 A4 F4 - G4:2 B4 D5:2 - G5 -", lead),
        ("C3:4 G3:4 A2:4 E3:4 F2:4 C3:4 G2:4 D3:4 C3:4 G3:4 A2:4 E3:4 F2:4 C3:4 G2:4 G3:4", bass),
        (" ".join(["kick - hat - kick hat hat -"] * 8), drum)))


def level(p, file, label, rows, following, number):
    s = SceneFile(p, f"Scenes/{file}.brls", p)
    bottom = -3  # the lowest row of the text is this row of cells
    cells = {(x, len(rows) - 1 - i + bottom): c for i, row in enumerate(rows) for x, c in enumerate(row) if c != " "}
    width = max(x for x, _ in cells) + 1
    for y in range(bottom, 0):  # solid ground past both ends, which the camera shows a little of
        for x in (*range(-4, 0), *range(width, width + 4)):
            cells[x, y] = "#"
    for (x, y), c in cells.items():  # nobody stands or comes back over a gap
        assert c not in "PCFsSt" or cells.get((x, y - 1)) == "#", (file, x, y, c)
    find = lambda kinds: sorted((x, y, c) for (x, y), c in cells.items() if c in kinds)
    middle = lambda x, y: (x + 0.5, y + 0.5)
    sprite = lambda texture, size, order, frame=16, **more: ("SpriteRenderer", {"texture": p.ref(texture), "color": color(1, 1, 1), "size": vec(*size), "pivot": vec(0.5, 0.5), "sourceRect": {"x": 0, "y": 0, "width": frame, "height": frame} if frame else {"x": 0, "y": 0, "width": 0, "height": 0}, "sortingOrder": order, **more})
    animated = lambda clip: ("SpriteAnimator", {"clip": p.ref(clip), "speed": 1.0, "playOnStart": True})
    box = lambda size, trigger=False, offset=(0, 0): ("BoxCollider2D", {"isTrigger": trigger, "size": vec(*size), "offset": vec(*offset), "friction": 0.0})
    tilemap = lambda painted, order: ("Tilemap", {"texture": p.ref("Textures/tiles.png"), "tileWidth": 16, "tileHeight": 16, "columns": 6, "cellSize": vec(1, 1), "sortingOrder": order, "cells": [{"x": x, "y": y, "tile": t} for x, y, t in sorted(painted, key=lambda c: (c[1], c[0]))]})

    s.add("Game", (0, 0), (".Game", {"nextLevel": following and p.ref(following), "firstLevel": p.ref("Scenes/Level1.brls"), "startHearts": 3, "winSound": p.ref("Audio/win.wav"), "loseSound": p.ref("Audio/lose.wav")}),
          (".Screens", {"title": "{{Name}}", "story": "Get to the flag. Coins on the way are yours.", "levelName": label}),
          ("TouchControls", {"show": "onTouchScreens", "leftStick": True, "rightStick": False, "buttons": ["a"], "labels": ["Jump"], "size": 1.0, "opacity": 0.45}),
          ("AudioSource", {"clip": None, "volume": 0.7, "group": "Effects"}))
    s.add("Music", (0, 0), ("AudioSource", {"clip": p.ref("Audio/music.wav"), "volume": 0.5, "loop": True, "playOnStart": True, "group": "Music"}),
          ("AudioMixer", {"masterVolume": 1.0, "groups": [{"name": "Music", "parent": "", "volume": 0.7}, {"name": "Effects", "parent": "", "volume": 0.9}]}))
    s.add("Main Camera", (10, 3), ("Camera", {"projection": "orthographic", "orthographicSize": 5.6, "backgroundColor": color(0.17, 0.14, 0.35)}),
          ("CameraFollow2D", {"target": s.id("Player"), "sharpness": 6.0, "min": vec(0, -2.7), "max": vec(width, 100)}))
    s.add("Effects", (0, -20), ("ParticleSystem", {"settings": {
        "main": {"duration": 1.0, "startLifetime": {"mode": "randomBetweenConstants", "min": 0.25, "max": 0.6}, "startSpeed": {"mode": "randomBetweenConstants", "min": 2, "max": 6},
                 "startSize": {"mode": "randomBetweenConstants", "min": 0.08, "max": 0.2}, "startColor": {"mode": "randomBetweenColors", "colorMin": color(1, 0.8, 0.35), "colorMax": color(1, 1, 0.85)},
                 "gravityModifier": {"max": 0.8}, "maxParticles": 200, "simulationSpace": "world"},
        "emission": {"rateOverTime": {"max": 0}}, "shape": {"kind": "circle", "radius": 0.2}, "renderer": {"sortingOrder": 30},
        "colorOverLifetime": {"enabled": True, "color": {"mode": "gradient", "gradientMax": {"colorKeys": [{"time": 0, "color": color(1, 1, 1)}, {"time": 1, "color": color(1, 1, 1)}], "alphaKeys": [{"time": 0, "alpha": 1}, {"time": 0.6, "alpha": 1}, {"time": 1, "alpha": 0}]}}}}}))

    s.add("Sky", (0, 0.5), sprite("Textures/sky.png", (60, 14), -100, 0), ("Parallax2D", {"distance": vec(1, 1)}))
    for name, texture, distance, y, order in (("Far Hills", "Textures/hills_far.png", 0.85, -1.8, -90), ("Near Hills", "Textures/hills_near.png", 0.6, -2.6, -80)):
        s.add(name, (0, 0), ("Parallax2D", {"distance": vec(distance, distance)}))
        for i in range(-1, 2 + int(width * (1 - distance) / 16)):
            s.add(f"{name} {i + 2}", (i * 16 + 8, y), sprite(texture, (16.02, 10), order, 0), parent=name)

    ground = lambda x, y: cells.get((x, y)) == "#"
    s.add("Ground", (0, 0), tilemap([(x, y, DIRT if ground(x, y + 1) else GRASS) for x, y, _ in find("#")] + [(x, y, PLANK) for x, y, _ in find("=")], -5), ("TilemapCollider2D", {"friction": 0.0}))
    if find("^"):
        s.add("Spikes", (0, 0), tilemap([(x, y, SPIKE) for x, y, _ in find("^")], -4), ("TilemapCollider2D", {"isTrigger": True, "offset": vec(0, -0.55)}), (".Spikes", {}))
    s.add("Plants", (0, 0), tilemap([(x, y, BUSH if c == "t" else FLOWER) for x, y, c in find("tf")], -6))

    x, y, _ = find("P")[0]
    s.add("Player", middle(x, y), sprite("Textures/hero.png", (1.15, 1.15), 10, pivot=vec(0.5, 0.435)), animated("Animations/HeroIdle.brlsanim"),
          ("Rigidbody2D", {"bodyType": "dynamic", "gravityScale": 2.5, "fixedRotation": True}), ("BoxCollider2D", {"size": vec(0.54, 0.4), "offset": vec(0, -0.3), "friction": 0.0}), ("CircleCollider2D", {"radius": 0.3, "offset": vec(0, 0.1), "friction": 0.0}),
          (".Player", {"speed": 6.0, "jumpSpeed": 13.0, "fallsBelow": -8.0, "forgiveness": 0.12, "idle": p.ref("Animations/HeroIdle.brlsanim"), "run": p.ref("Animations/HeroRun.brlsanim"), "air": p.ref("Animations/HeroAir.brlsanim"), "jumpSound": p.ref("Audio/jump.wav"), "hurtSound": p.ref("Audio/hurt.wav")}))
    for i, (x, y, _) in enumerate(find("o"), 1):
        s.add(f"Coin {i}", middle(x, y), sprite("Textures/coin.png", (0.8, 0.8), 5), animated("Animations/Coin.brlsanim"), ("CircleCollider2D", {"isTrigger": True, "radius": 0.4}), (".Pickup", {"points": 10, "sound": p.ref("Audio/coin.wav")}))
    for i, (x, y, _) in enumerate(find("H"), 1):
        s.add(f"Heart {i}", middle(x, y), sprite("Textures/heart.png", (1, 1), 5), ("CircleCollider2D", {"isTrigger": True, "radius": 0.45}), (".Pickup", {"points": 0, "givesHeart": True, "sound": p.ref("Audio/checkpoint.wav")}))
    for i, (x, y, c) in enumerate(find("sS"), 1):
        s.add(f"Slime {i}", middle(x, y), sprite("Textures/slime.png", (1, 1), 6), animated("Animations/Slime.brlsanim"), ("Rigidbody2D", {"bodyType": "kinematic", "fixedRotation": True}), box((0.75, 0.6), True, (0, -0.2)),
              (".Slime", {"speed": 1.5 if c == "s" else 2.2, "range": 1.5 if c == "s" else 3.0, "points": 50, "squashSound": p.ref("Audio/squash.wav")}))
    for name, x in (("Left End", -0.5), ("Right End", width + 0.5)):
        s.add(name, (x, 10), box((1, 40)))
    for i, (x, y, c) in enumerate(find("mu"), 1):
        gap = [g for g in range(x - 12, x + 13) if not ground(g, -1)]  # over the gap it stands in: from one side to the other, or up and down in its middle
        at, travel = ((gap[0] + 1.6, 0.1), vec(len(gap) - 3.2, 0)) if c == "m" else ((gap[0] + len(gap) / 2, -0.4), vec(0, 4.5))
        s.add(f"Moving Platform {i}", (at[0], at[1] - 0.45), sprite("Textures/platform.png", (3, 0.75), 4, 0), ("Rigidbody2D", {"bodyType": "kinematic", "fixedRotation": True}), box((3, 0.7)),
              ("MovingPlatform2D", {"travel": travel, "speed": 2.0}))
    for kind, name, texture, script in (("C", "Checkpoint", "Textures/checkpoint.png", (".Checkpoint", {"sound": p.ref("Audio/checkpoint.wav")})), ("F", "Flag", "Textures/flag.png", (".Flag", {}))):
        for i, (x, y, _) in enumerate(find(kind), 1):
            s.add(name if kind == "F" else f"{name} {i}", (x + 0.5, y + 1), sprite(texture, (1, 2), 3, 0), box((0.7, 2), True), script)
    dice = random.Random(number)
    spots = [x for x in range(3, width - 3, 9) if all(ground(x + d, -1) and not ground(x + d, 0) for d in (-1, 0, 1))]
    for i, x in enumerate(spots, 1):
        size = dice.uniform(0.9, 1.3)
        s.add(f"Tree {i}", (x + 0.5, 2 * size), sprite("Textures/tree.png", (3 * size, 4 * size), -20, 0))
    s.save()


def make(templates):
    p = Project(templates, "Platformer2D")
    for name, picture in (("tiles", tiles()), ("hero", hero()), ("slime", slime()), ("coin", coin()), ("heart", heart()), ("checkpoint", pole("#6a72c9")), ("flag", pole("#ff5c8a")), ("tree", tree()), ("platform", platform()),
                          ("hills_far", hills(3, 52, 22, "#8a5a9c")), ("hills_near", hills(8, 60, 18, "#54418a"))):
        p.picture(f"Textures/{name}.png", picture)
    p.picture("Textures/sky.png", sky(), filter="linear")
    p.clip("Animations/HeroIdle.brlsanim", "Textures/hero.png", 16, 7, [0] * 14 + [1], 6)
    p.clip("Animations/HeroRun.brlsanim", "Textures/hero.png", 16, 7, [2, 3, 4, 5], 12)
    p.clip("Animations/HeroAir.brlsanim", "Textures/hero.png", 16, 7, [6], 1)
    p.clip("Animations/Slime.brlsanim", "Textures/slime.png", 16, 2, [0, 1], 4)
    p.clip("Animations/Coin.brlsanim", "Textures/coin.png", 16, 4, [0, 1, 2, 3], 8)
    sounds(p)
    for i, (file, label, rows) in enumerate(LEVELS):
        level(p, file, label, rows, f"Scenes/{LEVELS[i + 1][0]}.brls" if i + 1 < len(LEVELS) else None, i)
