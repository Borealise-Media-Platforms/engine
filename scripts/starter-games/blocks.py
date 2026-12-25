"""The level and the blocks of templates/Blocks2D, with the pictures and sounds of the platformer.

What the blocks become in C# (Scripts/Blocks/*.cs) is written by the engine: `brls blocks <a project made of it> --compile`.
BlockTests says when the template's copies are old.
"""
import json

import platformer as art
from kit import *

LEVEL = [
    "                                                                  ",
    "                              o o                                 ",
    "                             =====                                ",
    "           o  o         o                o o o         o          ",
    "          ======                        =======                   ",
    "                                                                  ",
    "                                                                  ",
    "  P  t      f    s  t   ^^  f         tf   s     s  f  ^^   t  F  ",
    "################################   ###############################",
    "################################   ###############################",
]


class Blocks:
    """One object's program, as Blockly keeps it."""

    def __init__(self, name):
        self.name, self.count, self.variables, self.stacks, self.y = name, 0, {}, [], 40

    def block(self, type, **parts):
        self.count += 1
        made = {"type": type, "id": f"{self.name}{self.count}"}
        for name, value in parts.items():
            if name == "extra":
                made["extraState"] = value
            elif name == "VAR":
                made.setdefault("fields", {})[name] = {"id": self.variable(*value)}
            elif isinstance(value, list):
                made.setdefault("inputs", {})[name] = {"block": self.chain(value)}
            elif isinstance(value, dict):
                made.setdefault("inputs", {})[name] = {"shadow" if value["type"] in ("math_number", "text", "be_me") else "block": value}
            else:
                made.setdefault("fields", {})[name] = value
        return made

    def variable(self, name, type="Game"):
        self.variables[name] = {"name": name, "id": name, "type": type}
        return name

    def chain(self, blocks):
        for one, following in zip(blocks, blocks[1:]):
            one["next"] = {"block": following}
        return blocks[0]

    def when(self, hat, *blocks, high=60, **parts):
        self.stacks.append({**self.block(hat, **parts), "x": 40, "y": self.y, "next": {"block": self.chain(list(blocks))}})
        self.y += 100 + high * len(blocks)

    n = lambda self, value: self.block("math_number", NUM=value)
    s = lambda self, value: self.block("text", TEXT=value)
    me = property(lambda self: self.block("be_me"))
    other = property(lambda self: self.block("be_other"))
    get = lambda self, name: self.block("be_game_get", VAR=(name,))
    mine = lambda self, name: self.block("variables_get", VAR=(name, ""))
    compare = lambda self, a, op, b: self.block("logic_compare", OP=op, A=a, B=b)
    both = lambda self, a, b, op="AND": self.block("logic_operation", OP=op, A=a, B=b)
    join = lambda self, *parts: self.block("text_join", extra={"itemCount": len(parts)}, **{f"ADD{i}": self.s(p) if isinstance(p, str) else p for i, p in enumerate(parts)})
    change = lambda self, name, by: self.block("be_game_change", VAR=(name,), V=self.n(by))
    put = lambda self, name, value: self.block("be_game_set", VAR=(name,), V=value)

    def save(self, project):
        write(project.assets.parent / "Scripts" / "Blocks" / f"{self.name}.blocks.json", json.dumps({"blocks": {"languageVersion": 0, "blocks": self.stacks}, "variables": list(self.variables.values())}, separators=(",", ":")) + "\n")


def programs(p):
    sound = lambda b, name: b.block("be_sound", A=p.ref(f"Audio/{name}.wav")[6:], N=b.n(70))
    clip = lambda b, name: b.block("be_animate", O=b.me, A=p.ref(f"Animations/{name}.brlsanim")[6:])

    b = Blocks("Hero")
    speed = lambda axis: b.block("be_speed", WHAT=axis, O=b.me)
    ground = lambda: b.block("be_ground", O=b.me)
    steer = lambda: b.block("be_steer", AXIS="Horizontal")
    b.when("be_start", b.put("points", b.n(0)), b.put("lives", b.n(3)), b.block("variables_set", VAR=("start x", ""), VALUE=b.block("be_x", WHAT="X", O=b.me)), b.block("variables_set", VAR=("start y", ""), VALUE=b.block("be_x", WHAT="Y", O=b.me)))
    b.when("be_frame", b.block("be_speed_x", O=b.me, N=b.block("math_arithmetic", OP="MULTIPLY", A=steer(), B=b.n(6))))
    b.when("be_key", b.block("controls_if", IF0=ground(), DO0=[b.block("be_speed_y", O=b.me, N=b.n(13)), sound(b, "jump")]), KEY="Space", high=120)
    b.when("be_when", b.block("be_flip", O=b.me, HOW="true"), COND=b.compare(steer(), "LT", b.n(-0.1)))
    b.when("be_when", b.block("be_flip", O=b.me, HOW="false"), COND=b.compare(steer(), "GT", b.n(0.1)))
    moving = lambda: b.compare(b.block("math_single", OP="ABS", NUM=speed("X")), "GT", b.n(0.5))
    b.when("be_when", clip(b, "HeroRun"), COND=b.both(ground(), moving()))
    b.when("be_when", clip(b, "HeroIdle"), COND=b.both(ground(), b.block("logic_negate", BOOL=moving())))
    b.when("be_when", clip(b, "HeroAir"), COND=b.block("logic_negate", BOOL=ground()))
    b.when("be_touch", b.block("be_remove", O=b.other), b.change("points", 10), sound(b, "coin"), NAME="Coin")
    above = b.compare(b.block("be_x", WHAT="Y", O=b.me), "GT", b.block("math_arithmetic", OP="ADD", A=b.block("be_x", WHAT="Y", O=b.other), B=b.n(0.3)))
    b.when("be_touch", b.block("controls_if", extra={"hasElse": True}, IF0=above, DO0=[b.block("be_remove", O=b.other), b.change("points", 50), b.block("be_speed_y", O=b.me, N=b.n(9)), sound(b, "squash")], ELSE=[b.block("be_effect", O=b.other, KIND="Outline", N=b.n(100)), b.block("be_send", MSG="ouch")]), NAME="Slime", high=320)
    b.when("be_touch", b.block("be_send", MSG="ouch"), NAME="Spikes")
    b.when("be_when", b.block("be_send", MSG="ouch"), COND=b.compare(b.block("be_x", WHAT="Y", O=b.me), "LT", b.n(-8)))
    b.when("be_message", b.change("lives", -1), sound(b, "hurt"), b.block("be_shake", N=b.n(40)), b.block("be_effect", O=b.me, KIND="Tint", N=b.n(100)), b.block("be_effect_to", O=b.me, KIND="Tint", N=b.n(0), S=b.n(1)), b.block("be_place", O=b.me, X=b.mine("start x"), Y=b.mine("start y")), b.block("be_speed_y", O=b.me, N=b.n(0)),
           b.block("controls_if", IF0=b.compare(b.get("lives"), "LT", b.n(1)), DO0=[b.block("be_scene", A=p.ref("Scenes/Level1.brls")[6:])]), MSG="ouch")
    b.save(p)

    b = Blocks("Coin")
    b.when("be_start", b.block("be_effect", O=b.me, KIND="Shine", N=b.n(60)), b.block("be_wait", N=b.block("math_random_int", FROM=b.n(0), TO=b.n(1))), b.block("be_forever", DO=[
        b.block("be_grow", O=b.me, N=b.n(115), S=b.n(0.5)), b.block("be_wait", N=b.n(0.5)), b.block("be_grow", O=b.me, N=b.n(100), S=b.n(0.5)), b.block("be_wait", N=b.n(0.5))]))
    b.save(p)

    b = Blocks("Slime")
    walk = lambda op: b.block("be_glide", O=b.me, X=b.block("math_arithmetic", OP=op, A=b.mine("home"), B=b.n(1.5)), Y=b.block("be_x", WHAT="Y", O=b.me), S=b.n(2))
    b.when("be_start", b.block("variables_set", VAR=("home", ""), VALUE=b.block("be_x", WHAT="X", O=b.me)), b.block("be_forever", DO=[
        b.block("be_flip", O=b.me, HOW="true"), walk("MINUS"), b.block("be_flip", O=b.me, HOW="false"), walk("ADD")]))
    b.save(p)

    b = Blocks("Flag")
    say = lambda text, place, size: b.block("be_write", TEXT=text, PLACE=place, N=b.n(size))
    b.when("be_start", b.block("be_recall", VAR=("best",)), say(b.s("Arrows and Space. Get to the flag!"), "middle", 36), b.block("be_wait", N=b.n(3)), say(b.s(""), "middle", 36))
    b.when("be_frame", say(b.join("Points ", b.get("points"), "    Lives ", b.get("lives")), "top left", 28), say(b.join("Best ", b.get("best")), "top right", 28))
    b.when("be_touch", sound(b, "win"), b.block("be_effect", O=b.other, KIND="Rainbow", N=b.n(100)), b.block("controls_if", IF0=b.compare(b.get("points"), "GT", b.get("best")), DO0=[b.put("best", b.get("points")), b.block("be_keep", VAR=("best",))]),
           say(b.join("You did it! ", b.get("points"), " points"), "middle", 44), b.block("be_wait", N=b.n(3)), b.block("be_scene", A=p.ref("Scenes/Level1.brls")[6:]), NAME="Player")
    b.save(p)


def make(templates):
    p = Project(templates, "Blocks2D")
    for name, picture in (("tiles", art.tiles()), ("hero", art.hero()), ("slime", art.slime()), ("coin", art.coin()), ("flag", art.pole("#ff5c8a")), ("tree", art.tree()), ("hills", art.hills(3, 52, 22, "#8a5a9c"))):
        p.picture(f"Textures/{name}.png", picture)
    p.picture("Textures/sky.png", art.sky(), filter="linear")
    for name, texture, columns, frames, rate in (("HeroIdle", "hero", 7, [0] * 14 + [1], 6), ("HeroRun", "hero", 7, [2, 3, 4, 5], 12), ("HeroAir", "hero", 7, [6], 1), ("Slime", "slime", 2, [0, 1], 4), ("Coin", "coin", 4, [0, 1, 2, 3], 8)):
        p.clip(f"Animations/{name}.brlsanim", f"Textures/{texture}.png", 16, columns, frames, rate)
    art.sounds(p)

    s = SceneFile(p, "Scenes/Level1.brls", p)
    cells = {(x, len(LEVEL) - 3 - i): c for i, row in enumerate(LEVEL) for x, c in enumerate(row) if c != " "}
    width = len(LEVEL[0])
    for y in (-2, -1):
        for x in (*range(-12, 0), *range(width, width + 12)):
            cells[x, y] = "#"
    find = lambda kinds: sorted((x, y, c) for (x, y), c in cells.items() if c in kinds)
    sprite = lambda texture, size, order, frame=16, **more: ("SpriteRenderer", {"texture": p.ref(texture), "color": color(1, 1, 1), "size": vec(*size), "pivot": vec(0.5, 0.5), "sourceRect": {"x": 0, "y": 0, "width": frame, "height": frame}, "sortingOrder": order, **more})
    animated = lambda clip: ("SpriteAnimator", {"clip": p.ref(clip), "speed": 1.0, "playOnStart": True})
    box = lambda size, trigger=False, offset=(0, 0): ("BoxCollider2D", {"isTrigger": trigger, "size": vec(*size), "offset": vec(*offset), "friction": 0.0})
    tilemap = lambda painted, order: ("Tilemap", {"texture": p.ref("Textures/tiles.png"), "tileWidth": 16, "tileHeight": 16, "columns": 6, "cellSize": vec(1, 1), "sortingOrder": order, "cells": [{"x": x, "y": y, "tile": t} for x, y, t in sorted(painted, key=lambda c: (c[1], c[0]))]})
    ground = lambda x, y: cells.get((x, y)) == "#"

    s.add("Main Camera", (10, 3), ("Camera", {"projection": "orthographic", "orthographicSize": 5.0, "backgroundColor": color(0.17, 0.14, 0.35)}),
          ("CameraFollow2D", {"target": s.id("Player"), "sharpness": 6.0, "min": vec(0, -2), "max": vec(width, 100)}))
    s.add("Music", (0, 0), ("AudioSource", {"clip": p.ref("Audio/music.wav"), "volume": 0.3, "loop": True, "playOnStart": True}))
    s.add("Touch", (0, 0), ("TouchControls", {"show": "onTouchScreens", "leftStick": True, "rightStick": False, "buttons": ["a"], "labels": ["Jump"], "size": 1.0, "opacity": 0.45}))
    s.add("Sky", (0, 3), sprite("Textures/sky.png", (60, 14), -100, 0), ("Parallax2D", {"distance": vec(1, 1)}))
    s.add("Hills", (0, 0), ("Parallax2D", {"distance": vec(0.7, 0.7)}))
    for i in range(-1, 4):
        s.add(f"Hills {i + 2}", (i * 16 + 8, 0), sprite("Textures/hills.png", (16.02, 10), -90, 0), parent="Hills")
    s.add("Ground", (0, 0), tilemap([(x, y, art.DIRT if ground(x, y + 1) else art.GRASS) for x, y, _ in find("#")] + [(x, y, art.PLANK) for x, y, _ in find("=")], -5), ("TilemapCollider2D", {"friction": 0.0}))
    s.add("Spikes", (0, 0), tilemap([(x, y, art.SPIKE) for x, y, _ in find("^")], -4), ("TilemapCollider2D", {"isTrigger": True, "offset": vec(0, -0.55)}))
    s.add("Plants", (0, 0), tilemap([(x, y, art.BUSH if c == "t" else art.FLOWER) for x, y, c in find("tf")], -6))
    s.add("Tree", (7, 2.2), sprite("Textures/tree.png", (3.3, 4.4), -20, 0), ("SpriteEffect", {"effects": [{"kind": "sway"}]}))
    x, y, _ = find("P")[0]
    s.add("Player", (x + 0.5, y + 0.5), sprite("Textures/hero.png", (1.15, 1.15), 10, pivot=vec(0.5, 0.435)), animated("Animations/HeroIdle.brlsanim"),
          ("Rigidbody2D", {"bodyType": "dynamic", "gravityScale": 2.5, "fixedRotation": True}), box((0.56, 0.96)), ("=Blocks.Hero", {}))
    for i, (x, y, _) in enumerate(find("o"), 1):
        s.add(f"Coin {i}", (x + 0.5, y + 0.5), sprite("Textures/coin.png", (0.8, 0.8), 5), animated("Animations/Coin.brlsanim"), ("CircleCollider2D", {"isTrigger": True, "radius": 0.4}), ("=Blocks.Coin", {}))
    for i, (x, y, _) in enumerate(find("s"), 1):
        s.add(f"Slime {i}", (x + 0.5, y + 0.5), sprite("Textures/slime.png", (1, 1), 6), animated("Animations/Slime.brlsanim"), ("Rigidbody2D", {"bodyType": "kinematic", "fixedRotation": True}), box((0.75, 0.6), True, (0, -0.2)), ("=Blocks.Slime", {}))
    for name, x in (("Left End", -0.5), ("Right End", width + 0.5)):
        s.add(name, (x, 10), box((1, 40)))
    x, y, _ = find("F")[0]
    s.add("Flag", (x + 0.5, y + 1), sprite("Textures/flag.png", (1, 2), 3, 0), box((0.7, 2), True), ("=Blocks.Flag", {}))
    s.save()
    programs(p)
