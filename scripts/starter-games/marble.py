"""Art, sounds and the course of templates/Marble3D."""
import math
import random

from kit import *


def sky():
    """An evening all around: the picture is wrapped around the world, left to right and top to bottom."""
    w, h = 512, 256
    p = Picture(w, h)
    dice = random.Random(9)
    stops = [(0.0, "#161b4d"), (0.3, "#3a3f94"), (0.44, "#a569b8"), (0.5, "#ff9e8a"), (0.54, "#ffd0a0"), (0.62, "#8d7ab8"), (1.0, "#2a2c66")]
    for y in range(h):
        t = y / (h - 1)
        i = next(i for i in range(len(stops) - 1) if t <= stops[i + 1][0])
        (a, ca), (b, cb) = stops[i], stops[i + 1]
        line = between(rgb(ca), rgb(cb), (t - a) / (b - a))
        for x in range(w):
            p.p[y * w + x] = line
    for _ in range(260):
        x, y = dice.randrange(w), int(dice.random() ** 1.6 * h * 0.4)
        p.put(x, y, (255, 255, 255, dice.randrange(60, 220)))
    p.circle(150, 118, 13, rgb("#fff2d0"))
    return p


def checker(columns, rows):
    p = Picture(columns * 16, rows * 16)
    for y in range(p.h):
        for x in range(p.w):
            edge = min(x, y, p.w - 1 - x, p.h - 1 - y)
            p.p[y * p.w + x] = rgb("#fff1c9") if edge < 2 else rgb("#8ea6ff") if (x // 16 + y // 16) % 2 else rgb("#dfe6ff")
    return p


def marble():
    p = Picture(128, 64)
    for y in range(64):
        for x in range(128):
            band = math.sin((x / 128 * 4 + math.sin(y / 64 * math.pi * 2) * 0.35) * math.tau / 2)
            p.p[y * 128 + x] = between(rgb("#ff5a6e"), rgb("#fff4e6"), min(1, max(0, band * 4 + 0.5)))
    return p


def sounds(p):
    p.sound("Audio/crystal.wav", join(*(tone(d, lambda t, n=n: note(n), 0.28, "triangle", 2) for n, d in (("E6", 0.07), ("G#6", 0.07), ("B6", 0.3)))))
    p.sound("Audio/hop.wav", tone(0.16, lambda t: 220 + 300 * t, 0.4, "triangle", 3))
    p.sound("Audio/knock.wav", together(tone(0.09, lambda t: 190 - 60 * t, 0.7, "sine", 5), tone(0.04, lambda t: 2200, 0.25, "noise", 5)))
    p.sound("Audio/fall.wav", tone(0.5, lambda t: 620 - 480 * t, 0.35, "triangle", 2))
    p.sound("Audio/pad.wav", tone(0.35, lambda t: 200 + 900 * t * t, 0.35, "square", 2.5))
    p.sound("Audio/checkpoint.wav", join(*(tone(0.1, lambda t, n=n: note(n), 0.3, "triangle", 1.5) for n in ("C5", "G5", "C6"))))
    p.sound("Audio/win.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "triangle", 1.2) for n, d in (("G4", 0.12), ("C5", 0.12), ("E5", 0.12), ("G5", 0.12), ("C6", 0.7)))))
    bell = lambda n, s: tone(max(s, 0.9), lambda t: note(n), 0.17, "sine", 4)
    pad = lambda n, s: tone(s * 1.1, lambda t: note(n) * (1 + 0.003 * math.sin(t * 25)), 0.13, "triangle", 0.8)
    p.sound("Audio/music.wav", song(
        0.2,
        ("E5 - B4 - G5 - B4 - D5 - A4 - F#5 - A4 - C5 - G4 - E5 - G4 - D5 - A4 - F#5:2 G5 - ", bell),
        ("E3:8 D3:8 C3:8 D3:8", pad), ("B3:8 A3:8 G3:8 A3:8", pad), ("G3:8 F#3:8 E3:8 F#3:8", pad)))


def make(templates):
    p = Project(templates, "Marble3D")
    p.picture("Textures/sky.png", sky(), 100.0, "linear")
    p.picture("Textures/marble.png", marble(), 100.0, "linear")
    sounds(p)
    p.material("Materials/Marble.brlsmat", (1, 1, 1), roughness=0.15, texture="Textures/marble.png")
    p.material("Materials/Rock.brlsmat", (0.36, 0.3, 0.52), roughness=0.9)
    p.material("Materials/Block.brlsmat", (1.0, 0.62, 0.36), roughness=0.5)
    p.material("Materials/Moving.brlsmat", (0.3, 0.85, 0.75), roughness=0.4, glow=(0.02, 0.16, 0.13))
    p.material("Materials/Sweeper.brlsmat", (1.0, 0.3, 0.42), roughness=0.35, glow=(0.3, 0.03, 0.06))
    p.material("Materials/Crystal.brlsmat", (0.35, 0.9, 1.0), metallic=0.1, roughness=0.1, glow=(0.15, 0.75, 0.95))
    p.material("Materials/Checkpoint.brlsmat", (0.5, 0.5, 0.6), roughness=0.4, glow=(0.12, 0.12, 0.3))
    p.material("Materials/Pad.brlsmat", (1.0, 0.8, 0.2), roughness=0.4, glow=(0.9, 0.55, 0.05))
    p.material("Materials/Goal.brlsmat", (1.0, 0.95, 0.75), roughness=0.3, glow=(1.8, 1.4, 0.6))

    s = SceneFile(p, "Scenes/Course.brls", p)
    mesh = lambda kind, material: ("MeshRenderer", {"primitive": kind, "material": p.ref(f"Materials/{material}.brlsmat")})
    box = lambda trigger=False, size=(1, 1, 1), center=(0, 0, 0): ("BoxCollider", {"isTrigger": trigger, "size": vec(*size), "center": vec(*center), "friction": 0.9})
    still = ("Rigidbody", {"bodyType": "Kinematic"})
    sizes = set()

    def top(name, w, d, at, parent=None, rotation=None):
        """The checkered surface of a slab; its picture has a square for each meter and a half."""
        columns, rows = max(1, round(w / 1.5)), max(1, round(d / 1.5))
        if (columns, rows) not in sizes:
            sizes.add((columns, rows))
            p.picture(f"Textures/floor_{columns}x{rows}.png", checker(columns, rows), 100.0, "point")
            p.material(f"Materials/Floor{columns}x{rows}.brlsmat", (1, 1, 1), roughness=0.55, texture=f"Textures/floor_{columns}x{rows}.png")
        s.add(f"{name} Top", at, mesh("Plane", f"Floor{columns}x{rows}"), parent=parent, scale=(w / 10, 1, d / 10), rotation=rotation)

    def slab(name, x, y, z, w, d, rock=True):
        """Its surface is at height y."""
        s.add(name, (x, y - 0.4, z), mesh("Cube", "Rock"), box(), scale=(w, 0.8, d))
        top(name, w, d, (x, y + 0.005, z))
        if rock:  # the island it stands on
            deep = min(w, d) * 0.9
            s.add(f"{name} Rock", (x, y - 0.8 - deep / 2, z), mesh("Cone", "Rock"), scale=(w * 0.95, deep, d * 0.95), rotation=turned(x=180))

    def crystal(i, x, y, z):
        s.add(f"Crystal {i}", (x, y + 0.9, z), mesh("Sphere", "Crystal"), ("SphereCollider", {"isTrigger": True, "radius": 0.9}), (".Crystal", {"sound": p.ref("Audio/crystal.wav")}), scale=(0.5, 0.85, 0.5), rotation=turned(z=12))

    def checkpoint(i, x, y, z, w):
        s.add(f"Checkpoint {i}", (x, y, z), box(True, (w, 3, 0.6), (0, 1.5, 0)), (".Checkpoint", {"sound": p.ref("Audio/checkpoint.wav")}))
        for side in (-1, 1):
            s.add(f"Checkpoint {i} {'Left' if side < 0 else 'Right'}", (side * w / 2, 1.1, 0), mesh("Cylinder", "Checkpoint"), parent=f"Checkpoint {i}", scale=(0.3, 1.1, 0.3))

    s.add("Game", (0, 0), (".Game", {"course": p.ref("Scenes/Course.brls"), "parSeconds": 60.0, "winSound": p.ref("Audio/win.wav")}),
          (".Screens", {"title": "{{Name}}", "story": "Roll to the light at the end. Mind the edges."}), ("AudioSource", {"clip": None, "volume": 0.8, "group": "Effects"}))
    s.add("Music", (0, 0), ("AudioSource", {"clip": p.ref("Audio/music.wav"), "volume": 0.6, "loop": True, "playOnStart": True, "group": "Music"}),
          ("AudioMixer", {"masterVolume": 1.0, "groups": [{"name": "Music", "parent": "", "volume": 0.7}, {"name": "Effects", "parent": "", "volume": 0.9}]}))
    s.add("Main Camera", (0, 5, 11), ("Camera", {"projection": "Perspective", "fieldOfView": 60.0, "nearClip": 0.1, "farClip": 300.0, "backgroundColor": color(0.2, 0.2, 0.45), "toneMapping": "Aces", "exposure": 1.15}),
          (".OrbitCamera", {"target": s.id("Marble"), "distance": 9.0, "height": 5.0, "turnSpeed": 130.0}))
    s.add("Sun", (0, 20), ("Light", {"type": "Directional", "color": color(1, 0.9, 0.78), "intensity": 1.5, "shadows": True, "shadowStrength": 0.75, "shadowDistance": 45}), rotation=turned(x=-52, y=35))
    s.add("Ambient Light", (0, 0), ("AmbientLight", {"color": color(0.5, 0.48, 0.72), "intensity": 0.9}))
    s.add("Sky", (0, 0), ("SceneEnvironment", {"sky": p.ref("Textures/sky.png"), "intensity": 0.7}))
    s.add("Effects", (0, -50, 0), ("ParticleSystem", {"settings": {
        "main": {"duration": 1.0, "startLifetime": {"mode": "randomBetweenConstants", "min": 0.4, "max": 1.0}, "startSpeed": {"mode": "randomBetweenConstants", "min": 2, "max": 6}, "startSize": {"mode": "randomBetweenConstants", "min": 0.06, "max": 0.16},
                 "startColor": {"mode": "randomBetweenColors", "colorMin": color(0.4, 0.95, 1), "colorMax": color(1, 0.9, 0.55)}, "gravityModifier": {"max": 0.7}, "maxParticles": 400, "simulationSpace": "world"},
        "emission": {"rateOverTime": {"max": 0}}, "shape": {"kind": "sphere", "radius": 0.3}, "renderer": {"blend": "additive"},
        "colorOverLifetime": {"enabled": True, "color": {"mode": "gradient", "gradientMax": {"colorKeys": [{"time": 0, "color": color(1, 1, 1)}, {"time": 1, "color": color(1, 1, 1)}], "alphaKeys": [{"time": 0, "alpha": 1}, {"time": 1, "alpha": 0}]}}}}}))
    s.add("Marble", (0, 0.55, 2), mesh("Sphere", "Marble"), ("SphereCollider", {"radius": 0.5, "friction": 0.9, "bounciness": 0.2}), ("Rigidbody", {"mass": 1.0, "angularDamping": 0.4, "linearDamping": 0.05, "continuous": True}),
          (".Marble", {"push": 14.0, "topSpeed": 9.0, "jumpSpeed": 6.5, "fallsBelow": -8.0, "jumpSound": p.ref("Audio/hop.wav"), "knockSound": p.ref("Audio/knock.wav"), "fallSound": p.ref("Audio/fall.wav")}))

    # The course runs away from the camera, along -Z.
    slab("Start", 0, 0, 0, 9, 9)
    slab("Islet", -8, 0, -2, 3, 3)  # off the way, for whoever hops
    slab("Bridge", 0, 0, -9.5, 3, 10, rock=False)
    slab("Slalom", 0, 0, -19, 9, 9)
    for i, (x, z) in enumerate(((-1.5, -16.3), (1.8, -19), (-1.5, -21.7)), 1):
        s.add(f"Block {i}", (x, 0.6, z), mesh("Cube", "Block"), box(), scale=(3.6, 1.2, 0.8))
    tilt = math.degrees(math.atan2(2, 8))
    long = math.hypot(2, 8) + 0.1
    s.add("Ramp", (0, 1 - 0.4 * math.cos(math.radians(tilt)), -27.5 - 0.4 * math.sin(math.radians(tilt)) * -1), mesh("Cube", "Rock"), box(), scale=(4.5, 0.8, long), rotation=turned(x=tilt))
    top("Ramp", 4.5, long, (0, 1.006, -27.5), rotation=turned(x=tilt))
    slab("Lookout", 0, 2, -34.5, 6, 6)
    checkpoint(1, 0, 2, -34.5, 4)
    s.add("Ferry", (0, 1.6, -39.8), mesh("Cube", "Moving"), box(), still, (".Mover", {"travel": vec(0, 0, -5.4), "seconds": 7.0}), scale=(4, 0.8, 4))
    slab("Mill", 0, 2, -52.5, 10.5, 10.5)
    s.add("Sweeper", (0, 2.45, -52.5), mesh("Cube", "Sweeper"), box(), still, (".Turner", {"degreesPerSecond": 75.0}), scale=(8.6, 0.6, 0.6))
    s.add("Sweeper Post", (0, 2.5, -52.5), mesh("Cylinder", "Block"), ("CylinderCollider", {"radius": 0.5, "height": 2.0}), scale=(1.2, 0.5, 1.2))
    slab("Plank", 10, 2, -55.5, 10, 2.6, rock=False)
    slab("Launch", 18, 2, -55.5, 6, 6)
    checkpoint(2, 16.3, 2, -55.5, 4)
    s.objects[[o["name"] for o in s.objects].index("Checkpoint 2")]["transform"]["localRotation"] = turned(y=90)
    s.add("Jump Pad", (19.3, 2, -55.5), mesh("Cylinder", "Pad"), ("CylinderCollider", {"isTrigger": True, "radius": 0.5, "height": 14.0}), (".JumpPad", {"throw": vec(4.4, 12, 0), "sound": p.ref("Audio/pad.wav")}), scale=(2.2, 0.06, 2.2))
    slab("Upper", 28.5, 5, -55.5, 9, 9)
    for i in range(3):
        s.add(f"Stone {i + 1}", (28.5, 4.6, -62.4 - 3.7 * i), mesh("Cylinder", "Moving"), ("CylinderCollider", {"radius": 0.5, "height": 2.0, "friction": 0.9}), scale=(2.6, 0.4, 2.6))
    slab("Finish", 28.5, 5, -77, 9, 9)
    s.add("Goal", (28.5, 5, -78.5), box(True, (3, 3, 1), (0, 1.5, 0)), (".Goal", {}), ("Light", {"type": "Point", "color": color(1, 0.85, 0.5), "intensity": 6, "range": 12}))
    for name, at, scale in (("Goal Left", (-1.7, 1.6, 0), (0.4, 1.6, 0.4)), ("Goal Right", (1.7, 1.6, 0), (0.4, 1.6, 0.4))):
        s.add(name, at, mesh("Cylinder", "Goal"), parent="Goal", scale=scale)
    s.add("Goal Beam", (0, 3.3, 0), mesh("Cube", "Goal"), parent="Goal", scale=(4.2, 0.4, 0.4))
    for i, spot in enumerate(((-8, 0, -2), (0, 0, -9.5), (3.2, 0, -21.7), (0, 2.1, -42.5), (-3.8, 2, -56.2), (28.5, 5, -66.1)), 1):
        crystal(i, *spot)

    dice = random.Random(12)  # islands far away, only to look at
    for i in range(14):
        angle, far = i / 14 * math.tau + dice.uniform(-0.2, 0.2), dice.uniform(45, 80)
        size, y = dice.uniform(5, 14), dice.uniform(-14, 6)
        s.add(f"Far Island {i + 1}", (12 + far * math.cos(angle), y, -38 + far * math.sin(angle)), mesh("Cone", "Rock"), scale=(size, size * 1.1, size), rotation=turned(x=180, y=dice.uniform(0, 90)))
    s.save()
