"""Art, sounds and the scene of templates/Arena2D."""
import math
import random

from kit import *

ROOM = (13, 8)  # half the room, in cells


def glowing(size, shade, inside, line=0.09, body=0.28):
    """A shape drawn as a bright outline over a dim fill, with light around it. inside(x, y) is how far in it a point is, -1 to 1 across the picture."""
    p = Picture(size, size)
    bright = between(rgb(shade), (255, 255, 255, 255), 0.45)
    for y in range(size):
        for x in range(size):
            deep = inside((x + 0.5) / size * 2 - 1, 1 - (y + 0.5) / size * 2)
            soft = 1.6 / size
            if deep > -soft:
                p.put(x, y, between(rgb(shade), (12, 10, 30, 255), 1 - body), min(1, (deep + soft) / soft))
                p.put(x, y, bright, max(0, 1 - max(0, abs(deep - line / 2) - line / 2) / soft))
            else:
                edge = min(x + 0.5, y + 0.5, size - x - 0.5, size - y - 0.5) / size  # nothing at the picture's own edge, or it would show
                p.put(x, y, rgb(shade), 0.45 * max(0, 1 + deep / 0.28) ** 2 * min(1, edge * 8))
    return p


def disc(r, x0=0.0, y0=0.0):
    return lambda x, y: r - math.hypot(x - x0, y - y0)


def star(corners, r, waist, turn=0.0):
    def deep(x, y):
        angle = (math.atan2(x, y) + turn) % (math.tau / corners)
        half = math.pi / corners
        t = abs(angle - half) / half  # 1 at a corner, 0 between two
        ax, ay, bx, by = r, 0.0, waist * math.cos(half), waist * math.sin(half)
        a = half - abs(angle - half)
        px, py = math.hypot(x, y) * math.cos(a), math.hypot(x, y) * math.sin(a)
        nx, ny = by - ay, ax - bx
        size = math.hypot(nx, ny)
        return ((ax - px) * nx + (ay - py) * ny) / size
    return deep


def most(*shapes):
    return lambda x, y: max(s(x, y) for s in shapes)


def eyes(p, places, r):
    size = p.w
    for x, y in places:
        cx, cy = (x + 1) / 2 * size, (1 - y) / 2 * size
        p.circle(cx, cy, r * size / 2, (255, 255, 255, 255))
        p.circle(cx, cy - r * size / 7, r * size / 4.5, rgb("#1a1030"))
    return p


def tiles():
    p = Picture(32 * 4, 32)
    dice = random.Random(2)
    for t in range(3):  # three floors that differ a little
        for y in range(32):
            for x in range(32):
                edge = x == 0 or y == 0
                p.put(t * 32 + x, y, rgb("#3a3a78") if edge else between(rgb("#22224a"), rgb("#28285a"), dice.random()))
        for _ in range(t * 2):
            x, y = dice.randrange(5, 25), dice.randrange(5, 25)
            p.rect(t * 32 + x, y, t * 32 + x + 3, y + 1, rgb("#4b4b9a"))
    p.rect(96, 0, 128, 32, rgb("#2f6fb8"))
    p.rect(98, 2, 126, 30, rgb("#18335e"))
    p.rect(98, 2, 126, 4, rgb("#7fd0ff"))
    p.rect(104, 12, 120, 20, rgb("#214a86"))
    return p


def light():
    p = Picture(32, 32)
    for y in range(32):
        for x in range(32):
            p.put(x, y, (255, 255, 255, 255), max(0, 1 - math.hypot(x - 15.5, y - 15.5) / 15.5) ** 2)
    return p


def heart():
    def deep(x, y):
        y = y * 1.15 + 0.12
        x = abs(x)
        return 0.62 * (1 - math.sqrt(x * x + (y - 0.62 * math.sqrt(x)) ** 2) / 0.78)
    return glowing(64, "#ff5c7a", deep, 0.09, 0.8)


def sounds(p):
    p.sound("Audio/shot.wav", tone(0.09, lambda t: 1300 - 900 * t, 0.3, "square", 4))
    p.sound("Audio/enemy_pop.wav", together(tone(0.22, lambda t: 420 - 330 * t, 0.4, "square", 4), tone(0.2, lambda t: 2600 - 1800 * t, 0.35, "noise", 5)))
    p.sound("Audio/boss_pop.wav", together(tone(1.1, lambda t: 160 - 120 * t, 0.6, "square", 3), tone(1.2, lambda t: 1800 - 1500 * t, 0.6, "noise", 4)))
    p.sound("Audio/hurt.wav", together(tone(0.35, lambda t: 200 - 130 * t, 0.45, "square", 3), tone(0.25, lambda t: 1200, 0.35, "noise", 4)))
    p.sound("Audio/dash.wav", tone(0.16, lambda t: 1500 + 3500 * t, 0.25, "noise", 3))
    p.sound("Audio/heart.wav", join(*(tone(0.08, lambda t, n=n: note(n), 0.3, "triangle", 1.5) for n in ("E5", "A5", "C#6"))))
    p.sound("Audio/wave.wav", join(*(tone(0.14, lambda t, n=n: note(n), 0.28, "square", 1.5) for n in ("A3", "A3", "E4"))))
    p.sound("Audio/win.wav", join(*(tone(d, lambda t, n=n: note(n), 0.3, "square", 1.4) for n, d in (("A4", 0.12), ("C#5", 0.12), ("E5", 0.12), ("A5", 0.6)))))
    p.sound("Audio/lose.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "square", 1.4) for n, d in (("A3", 0.2), ("G3", 0.2), ("F3", 0.2), ("E3", 0.7)))))
    arp = lambda n, s: tone(s, lambda t: note(n), 0.13, "square", 3.5)
    bass = lambda n, s: tone(s, lambda t: note(n), 0.3, "square", 2.5)
    drum = lambda n, s: {"k": lambda: tone(0.14, lambda t: 170 - 130 * t, 0.5, "sine", 4), "s": lambda: tone(0.12, lambda t: 3800, 0.22, "noise", 5), "h": lambda: tone(0.04, lambda t: 8000, 0.1, "noise", 4)}[n]()
    chords = (("A2", "A4 C5 E5 A5 E5 C5 E5 C5"), ("F2", "A4 C5 F5 A5 F5 C5 F5 C5"), ("C2", "G4 C5 E5 G5 E5 C5 E5 C5"), ("G2", "G4 B4 D5 G5 D5 B4 D5 B4"))
    p.sound("Audio/music.wav", song(
        0.125,
        (" ".join(f"{notes} {notes}" for _, notes in chords), arp),
        (" ".join(f"{low} - {low} {low} - {low} - {low[0]}{int(low[1]) + 1} {low} - {low} {low} - {low} {low} -" for low, _ in chords), bass),
        (" ".join(["k h s h k k s h"] * 8), drum)))


def make(templates):
    p = Project(templates, "Arena2D")
    turret = most(disc(0.5), lambda x, y: min(0.13 - abs(x), 0.86 - y, y))
    pictures = {
        "player": glowing(64, "#39e6c8", turret, body=0.45),
        "chaser": eyes(glowing(64, "#ff4f6d", star(8, 0.72, 0.52)), [(-0.2, 0.18), (0.2, 0.18)], 0.15),
        "dasher": eyes(glowing(64, "#ffa53d", star(3, 0.86, 0.3)), [(0, 0.12)], 0.2),
        "shooter": eyes(glowing(64, "#b06bff", most(star(6, 0.6, 0.55), lambda x, y: min(0.11 - abs(x), 0.84 - y, y))), [(0, 0)], 0.22),
        "boss": eyes(glowing(128, "#ff3fa4", star(12, 0.82, 0.62), 0.05), [(-0.24, 0.12), (0.24, 0.12), (0, -0.24)], 0.13),
        "shot": glowing(32, "#8dfcff", disc(0.34), 0.3, 1),
        "enemy_shot": glowing(32, "#ff7ad0", disc(0.36), 0.12, 0.7),
        "mark": glowing(64, "#ff4f6d", lambda x, y: min(0.66 - math.hypot(x, y), math.hypot(x, y) - 0.5) if math.sin(math.atan2(y, x) * 4) > -0.4 else -1, 0.05, 0.8),
        "heart": heart(), "light": light(),
    }
    for name, picture in pictures.items():
        p.picture(f"Textures/{name}.png", picture, 64.0, "linear")
    p.picture("Textures/tiles.png", tiles(), 32.0)
    sounds(p)

    sprite = lambda texture, size, order, **more: ("SpriteRenderer", {"texture": p.ref(f"Textures/{texture}.png"), "color": color(1, 1, 1), "size": vec(size, size), "pivot": vec(0.5, 0.5), "sortingOrder": order, **more})
    body = ("Rigidbody2D", {"bodyType": "dynamic", "gravityScale": 0.0, "fixedRotation": True})
    round_ = lambda r, trigger=False: ("CircleCollider2D", {"isTrigger": trigger, "radius": r, "friction": 0.0})
    shine = lambda r, g, b, radius, intensity=1.0: ("Light2D", {"color": color(r, g, b), "intensity": intensity, "radius": radius})

    def prefab(name, *components):
        s = SceneFile(p, f"Prefabs/{name}.brlsprefab", p)
        s.add(name, (0, 0), *components)
        s.save()

    pop = p.ref("Audio/enemy_pop.wav")
    prefab("Chaser", sprite("chaser", 1.6, 5), body, round_(0.5), (".Chaser", {"health": 2, "points": 10, "speed": 3.4, "reach": 1.0, "popSound": pop}))
    prefab("Dasher", sprite("dasher", 1.7, 5), body, round_(0.5), (".Dasher", {"health": 3, "points": 25, "speed": 3.0, "reach": 1.0, "popSound": pop, "waitSeconds": 0.9, "rushSeconds": 0.5, "rushSpeed": 14.0}))
    prefab("Shooter", sprite("shooter", 1.7, 5), body, round_(0.5), (".Shooter", {"health": 3, "points": 30, "speed": 2.6, "reach": 1.0, "popSound": pop, "keepsAway": 6.0, "shootsEvery": 1.7, "shot": p.ref("Prefabs/EnemyShot.brlsprefab")}))
    prefab("Boss", sprite("boss", 4.2, 6), body, round_(1.5), shine(1, 0.25, 0.65, 6), (".Boss", {"health": 60, "points": 500, "speed": 1.6, "reach": 2.0, "popSound": p.ref("Audio/boss_pop.wav"), "shotsInARing": 14, "ringEvery": 1.8, "shot": p.ref("Prefabs/EnemyShot.brlsprefab")}))
    prefab("Shot", sprite("shot", 0.55, 8), shine(0.4, 0.95, 1, 1.6, 0.7), (".Shot", {"speed": 18.0, "damage": 1, "fromPlayer": True}))
    prefab("EnemyShot", sprite("enemy_shot", 0.6, 8), (".Shot", {"speed": 6.5, "damage": 1, "fromPlayer": False}))
    prefab("SpawnMark", sprite("mark", 1.0, 2), (".SpawnMark", {"seconds": 0.8}))
    prefab("Heart", sprite("heart", 0.9, 4), round_(0.5, True), shine(1, 0.3, 0.45, 2.5), (".HeartPickup", {"sound": p.ref("Audio/heart.wav")}))

    s = SceneFile(p, "Scenes/Arena.brls", p)
    s.add("Game", (0, 0), (".Game", {"arena": p.ref("Scenes/Arena.brls"), "startHearts": 5, "comboSeconds": 2.0, "winSound": p.ref("Audio/win.wav"), "loseSound": p.ref("Audio/lose.wav")}),
          (".Screens", {"title": "{{Name}}", "story": "Five waves. The last one is big."}),
          ("TouchControls", {"show": "onTouchScreens", "leftStick": True, "rightStick": True, "buttons": ["b"], "labels": ["Dash"], "size": 1.0, "opacity": 0.45}),
          (".Waves", {"secondsBetweenEnemies": 0.4, "secondsBetweenWaves": 2.5, **{k: p.ref(f"Prefabs/{k.title()}.brlsprefab") for k in ("chaser", "dasher", "shooter", "boss", "heart")}, "mark": p.ref("Prefabs/SpawnMark.brlsprefab"), "waveSound": p.ref("Audio/wave.wav")}),
          ("AudioSource", {"clip": None, "volume": 0.7, "group": "Effects"}))
    s.add("Music", (0, 0), ("AudioSource", {"clip": p.ref("Audio/music.wav"), "volume": 0.5, "loop": True, "playOnStart": True, "group": "Music"}),
          ("AudioMixer", {"masterVolume": 1.0, "groups": [{"name": "Music", "parent": "", "volume": 0.6}, {"name": "Effects", "parent": "", "volume": 0.9}]}))
    s.add("Main Camera", (0, 0), ("Camera", {"projection": "orthographic", "orthographicSize": 8.4, "backgroundColor": color(0.04, 0.04, 0.1)}), ("CameraFollow2D", {"target": s.id("Player"), "follow": 0.12, "sharpness": 4.0}))
    s.add("Dim Light", (0, 0), ("GlobalLight2D", {"color": color(0.9, 0.9, 1), "intensity": 0.78}))
    s.add("Effects", (0, -30), ("ParticleSystem", {"settings": {
        "main": {"duration": 1.0, "startLifetime": {"mode": "randomBetweenConstants", "min": 0.2, "max": 0.55}, "startSpeed": {"mode": "randomBetweenConstants", "min": 3, "max": 10},
                 "startSize": {"mode": "randomBetweenConstants", "min": 0.15, "max": 0.4}, "startColor": {"mode": "randomBetweenColors", "colorMin": color(1, 0.35, 0.7), "colorMax": color(0.5, 0.95, 1)}, "maxParticles": 400, "simulationSpace": "world"},
        "emission": {"rateOverTime": {"max": 0}}, "shape": {"kind": "circle", "radius": 0.2}, "renderer": {"texture": p.ref("Textures/light.png"), "blend": "additive", "sortingOrder": 30},
        "colorOverLifetime": {"enabled": True, "color": {"mode": "gradient", "gradientMax": {"colorKeys": [{"time": 0, "color": color(1, 1, 1)}, {"time": 1, "color": color(1, 1, 1)}], "alphaKeys": [{"time": 0, "alpha": 1}, {"time": 1, "alpha": 0}]}}}}}))

    w, h = ROOM
    dice = random.Random(5)
    tilemap = lambda cells, order: ("Tilemap", {"texture": p.ref("Textures/tiles.png"), "tileWidth": 32, "tileHeight": 32, "columns": 4, "cellSize": vec(1, 1), "sortingOrder": order, "cells": [{"x": x, "y": y, "tile": t} for y, x, t in sorted((y, x, t) for x, y, t in cells)]})
    pillars = {(sx * px - (sx < 0), sy * py - (sy < 0)) for sx in (-1, 1) for sy in (-1, 1) for px, py in ((6, 3), (7, 3), (6, 4), (7, 4))}
    walls = {(x, y) for x in range(-w - 5, w + 5) for y in range(-h - 3, h + 3) if not (-w <= x < w and -h <= y < h)} | pillars
    s.add("Floor", (0, 0), tilemap([(x, y, dice.choice((0, 0, 0, 1, 2))) for x in range(-w, w) for y in range(-h, h)], -20))
    s.add("Walls", (0, 0), tilemap([(x, y, 3) for x, y in walls], -10), ("TilemapCollider2D", {"friction": 0.0}))
    for i, (x, y, r, g, b) in enumerate(((-w + 1, h - 1, 0.3, 0.5, 1), (w - 1, h - 1, 1, 0.3, 0.7), (-w + 1, -h + 1, 1, 0.3, 0.7), (w - 1, -h + 1, 0.3, 0.5, 1)), 1):
        s.add(f"Corner Light {i}", (x, y), shine(r, g, b, 8, 0.9))
    s.add("Player", (0, 0), sprite("player", 1.6, 10), body, round_(0.48), shine(0.35, 1, 0.9, 6.5, 0.8),
          (".Player", {"speed": 6.5, "shotsPerSecond": 7.0, "dashSpeed": 20.0, "dashSeconds": 0.16, "dashEvery": 0.9, "shot": p.ref("Prefabs/Shot.brlsprefab"), "shotSound": p.ref("Audio/shot.wav"), "hurtSound": p.ref("Audio/hurt.wav"), "dashSound": p.ref("Audio/dash.wav")}))
    s.save()
