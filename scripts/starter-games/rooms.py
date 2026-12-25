"""Art, sounds and the scene of templates/Together2D."""
import random

from arena import disc, eyes, glowing, light, tiles
from kit import *

HALF = (12, 7)  # half the yard, in cells


def make(templates):
    p = Project(templates, "Together2D")
    p.picture("Textures/racer.png", eyes(glowing(64, "#ffffff", disc(0.66), body=0.5), [(-0.22, 0.24), (0.22, 0.24)], 0.17), 64.0, "linear")
    p.picture("Textures/coin.png", glowing(32, "#ffd24a", disc(0.5), 0.16, 0.8), 32.0, "linear")
    p.picture("Textures/light.png", light(), 64.0, "linear")
    p.picture("Textures/tiles.png", tiles(), 32.0)
    p.sound("Audio/coin.wav", join(tone(0.06, lambda t: note("B5"), 0.3, "triangle", 1), tone(0.2, lambda t: note("E6"), 0.3, "triangle", 4)))
    p.sound("Audio/ram.wav", tone(0.16, lambda t: 1500 + 3500 * t, 0.25, "noise", 3))
    p.sound("Audio/hit.wav", together(tone(0.3, lambda t: 220 - 140 * t, 0.45, "square", 3), tone(0.2, lambda t: 1200, 0.3, "noise", 4)))
    p.sound("Audio/round.wav", join(*(tone(d, lambda t, n=n: note(n), 0.3, "square", 1.4) for n, d in (("A4", 0.1), ("E5", 0.1), ("A5", 0.4)))))

    sprite = lambda texture, size, order: ("SpriteRenderer", {"texture": p.ref(f"Textures/{texture}.png"), "color": color(1, 1, 1), "size": vec(size, size), "pivot": vec(0.5, 0.5), "sortingOrder": order})
    shine = lambda r, g, b, radius, intensity: ("Light2D", {"color": color(r, g, b), "intensity": intensity, "radius": radius})

    racer = SceneFile(p, "Prefabs/Racer.brlsprefab", p)
    racer.add("Racer", (0, 0), sprite("racer", 1.5, 10), ("Rigidbody2D", {"bodyType": "dynamic", "gravityScale": 0.0, "fixedRotation": True}),
              ("CircleCollider2D", {"isTrigger": False, "radius": 0.48, "friction": 0.0, "bounciness": 0.4}), shine(1, 1, 1, 4, 0.6),
              ("SharedObject", {"sharePosition": True, "shareRotation": True, "shareScale": False, "smoothing": 0.1, "scriptsOnlyForOwner": True, "staysWhenOwnerLeaves": False, "canBeTaken": False}),
              (".Racer", {"speed": 6.5, "ramSpeed": 18.0, "ramSeconds": 0.18, "ramEvery": 1.0, "coinsLost": 3, "ramSound": p.ref("Audio/ram.wav"), "hitSound": p.ref("Audio/hit.wav"), "coinSound": p.ref("Audio/coin.wav")}))
    racer.add("Look", (0, 0), (".Look", {}), parent="Racer")
    racer.save()
    coin = SceneFile(p, "Prefabs/Coin.brlsprefab", p)
    coin.add("Coin", (0, 0), sprite("coin", 0.8, 4), ("CircleCollider2D", {"isTrigger": True, "radius": 0.45, "friction": 0.0}), shine(1, 0.8, 0.3, 2, 0.7),
             ("SharedObject", {"sharePosition": True, "shareRotation": False, "shareScale": False, "smoothing": 0.0, "scriptsOnlyForOwner": True, "staysWhenOwnerLeaves": True, "canBeTaken": True}), (".Coin", {}))
    coin.save()

    s = SceneFile(p, "Scenes/Yard.brls", p)
    w, h = HALF
    corners = [(-w + 2, h - 2), (w - 2, -h + 2), (w - 2, h - 2), (-w + 2, -h + 2), (0, h - 2), (0, -h + 2), (-w + 2, 0), (w - 2, 0)]
    s.add("Game", (0, 0), (".Game", {"roundSeconds": 60, "pauseSeconds": 6, "coins": 14, "halfWidth": w - 1.0, "halfHeight": h - 1.0, "coin": p.ref("Prefabs/Coin.brlsprefab"), "roundSound": p.ref("Audio/round.wav")}), (".Screens", {}),
          ("RoomPlayers", {"server": "", "roomName": "", "joinOnStart": True, "player": p.ref("Prefabs/Racer.brlsprefab"), "places": [s.id(f"Place {i}") for i in range(1, len(corners) + 1)]}),
          ("TouchControls", {"show": "onTouchScreens", "leftStick": True, "rightStick": False, "buttons": ["b"], "labels": ["Ram"], "size": 1.0, "opacity": 0.45}),
          ("AudioSource", {"clip": None, "volume": 0.7}))
    for i, at in enumerate(corners, 1):
        s.add(f"Place {i}", at)
    s.add("Main Camera", (0, 0), ("Camera", {"projection": "orthographic", "orthographicSize": 8.4, "backgroundColor": color(0.04, 0.04, 0.1)}))
    s.add("Dim Light", (0, 0), ("GlobalLight2D", {"color": color(0.9, 0.9, 1), "intensity": 0.85}))
    dice = random.Random(9)
    tilemap = lambda cells, order: ("Tilemap", {"texture": p.ref("Textures/tiles.png"), "tileWidth": 32, "tileHeight": 32, "columns": 4, "cellSize": vec(1, 1), "sortingOrder": order, "cells": [{"x": x, "y": y, "tile": t} for y, x, t in sorted((y, x, t) for x, y, t in cells)]})
    posts = {(x, y) for x in (-5, 4) for y in (-3, 2)}
    s.add("Floor", (0, 0), tilemap([(x, y, dice.choice((0, 0, 0, 1, 2))) for x in range(-w, w) for y in range(-h, h)], -20))
    s.add("Walls", (0, 0), tilemap([(x, y, 3) for x in range(-w - 6, w + 6) for y in range(-h - 3, h + 3) if not (-w <= x < w and -h <= y < h) or (x, y) in posts], -10), ("TilemapCollider2D", {"friction": 0.0}))
    s.save()
