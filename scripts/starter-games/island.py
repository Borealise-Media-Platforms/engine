"""Sounds and the scene of templates/Island3D."""
import math
import random

from kit import *
from marble import sky


def make(templates):
    p = Project(templates, "Island3D")
    p.picture("Textures/sky.png", sky(), 100.0, "linear")
    p.sound("Audio/lantern.wav", join(*(tone(d, lambda t, n=n: note(n), 0.28, "triangle", 2) for n, d in (("A4", 0.08), ("E5", 0.08), ("A5", 0.4)))))
    p.sound("Audio/heart.wav", join(*(tone(0.08, lambda t, n=n: note(n), 0.3, "triangle", 1.5) for n in ("E5", "A5", "C#6"))))
    p.sound("Audio/jump.wav", tone(0.14, lambda t: 240 + 260 * t, 0.3, "triangle", 3))
    p.sound("Audio/hurt.wav", together(tone(0.3, lambda t: 220 - 130 * t, 0.45, "square", 3), tone(0.2, lambda t: 1200, 0.3, "noise", 4)))
    p.sound("Audio/seen.wav", join(tone(0.09, lambda t: 420, 0.3, "square", 1), tone(0.22, lambda t: 640, 0.3, "square", 3)))
    p.sound("Audio/win.wav", join(*(tone(d, lambda t, n=n: note(n), 0.32, "triangle", 1.2) for n, d in (("A4", 0.12), ("C#5", 0.12), ("E5", 0.12), ("A5", 0.7)))))
    bell = lambda n, s: tone(max(s, 1.0), lambda t: note(n), 0.14, "sine", 4)
    pad = lambda n, s: tone(s * 1.1, lambda t: note(n) * (1 + 0.003 * math.sin(t * 25)), 0.12, "triangle", 0.8)
    p.sound("Audio/music.wav", song(
        0.28,
        ("A4 - E5 - C5 - - - G4 - D5 - B4 - - - F4 - C5 - A4 - E5 - G4 - B4 - D5 - - -", bell),
        ("A2:8 G2:8 F2:8 G2:8", pad), ("E3:8 D3:8 C3:8 D3:8", pad)))

    for name, shade, more in (("Grass", (0.27, 0.45, 0.3), {}), ("Sand", (0.78, 0.66, 0.48), {}), ("Stone", (0.45, 0.43, 0.55), {}), ("Wood", (0.5, 0.33, 0.22), {}), ("Leaves", (0.2, 0.4, 0.33), {}),
                              ("Water", (0.1, 0.2, 0.42), {"roughness": 0.12, "metallic": 0.1}), ("Hero", (0.95, 0.75, 0.35), {}), ("Skin", (1.0, 0.86, 0.72), {}), ("Dark", (0.08, 0.07, 0.12), {}),
                              ("Guard", (0.75, 0.22, 0.32), {"glow": (0.12, 0.01, 0.03)}), ("Lantern", (0.35, 0.33, 0.4), {}), ("Gate", (0.4, 0.6, 1.0), {"glow": (0.15, 0.3, 0.9)}), ("Heart", (1.0, 0.35, 0.5), {"glow": (0.6, 0.08, 0.18)})):
        p.material(f"Materials/{name}.brlsmat", shade, **{"roughness": 0.85, **more})

    s = SceneFile(p, "Scenes/Island.brls", p)
    mesh = lambda kind, material: ("MeshRenderer", {"primitive": kind, "material": p.ref(f"Materials/{material}.brlsmat")})
    box = ("BoxCollider", {"size": vec(1, 1, 1), "center": vec(0, 0, 0), "friction": 0.8})
    lamp = lambda r, g, b, intensity, reach: ("Light", {"type": "Point", "color": color(r, g, b), "intensity": intensity, "range": reach})
    dice = random.Random(4)

    def block(name, at, size, material="Stone", **more):
        s.add(name, at, mesh("Cube", material), box, scale=size, **more)

    def land(name, x, y, z, w, d, material="Grass"):
        """Its surface is at height y."""
        block(name, (x, y - 1, z), (w, 2, d), material)

    def tree(i, x, z, y=0):
        tall = dice.uniform(1.6, 2.4)
        s.add(f"Tree {i}", (x, y + tall / 2, z), mesh("Cylinder", "Wood"), ("CylinderCollider", {"radius": 0.5, "height": 2.0}), scale=(0.35, tall / 2, 0.35))
        s.add(f"Tree {i} Top", (x, y + tall + 0.9, z), mesh("Cone", "Leaves"), scale=(2.0, 2.6, 2.0))

    def somebody(name, material, tall=1.0):
        """A body, a head and two eyes on the object of that name."""
        s.add(f"{name} Body", (0, 0.62 * tall, 0), mesh("Capsule", material), parent=name, scale=(0.62, 0.62 * tall, 0.62))
        s.add(f"{name} Head", (0, 1.45 * tall, 0), mesh("Sphere", "Skin"), parent=name, scale=(0.5, 0.5, 0.5))
        for side, x in (("Left", -0.1), ("Right", 0.1)):
            s.add(f"{name} {side} Eye", (x, 1.5 * tall, -0.23), mesh("Sphere", "Dark"), parent=name, scale=(0.07, 0.1, 0.07))

    s.add("Game", (0, 0), (".Game", {"island": p.ref("Scenes/Island.brls"), "startHearts": 3, "winSound": p.ref("Audio/win.wav")}),
          (".Screens", {"title": "{{Name}}", "story": "Light every lantern, then go through the gate by the water. The guards do not like light."}),
          ("TouchControls", {"show": "onTouchScreens", "leftStick": True, "rightStick": True, "buttons": ["a"], "labels": ["Jump"], "size": 1.0, "opacity": 0.45}),
          ("AudioSource", {"clip": None, "volume": 0.8, "group": "Effects"}))
    s.add("Music", (0, 0), ("AudioSource", {"clip": p.ref("Audio/music.wav"), "volume": 0.6, "loop": True, "playOnStart": True, "group": "Music"}),
          ("AudioMixer", {"masterVolume": 1.0, "groups": [{"name": "Music", "parent": "", "volume": 0.7}, {"name": "Effects", "parent": "", "volume": 0.9}]}))
    s.add("Main Camera", (0, 4, 20), ("Camera", {"projection": "Perspective", "fieldOfView": 60.0, "nearClip": 0.1, "farClip": 300.0, "backgroundColor": color(0.2, 0.2, 0.45), "toneMapping": "Aces", "exposure": 1.1}),
          ("CameraFollow3D", {"target": s.id("Player"), "distance": 5.5, "minDistance": 2.5, "maxDistance": 9.0, "yaw": 0.0, "pitch": -18.0}))
    s.add("Moon", (0, 20), ("Light", {"type": "Directional", "color": color(1, 0.88, 0.76), "intensity": 1.3, "shadows": True, "shadowStrength": 0.7, "shadowDistance": 45}), rotation=turned(x=-48, y=30))
    s.add("Ambient Light", (0, 0), ("AmbientLight", {"color": color(0.56, 0.54, 0.66), "intensity": 0.8}))
    s.add("Sky", (0, 0), ("SceneEnvironment", {"sky": p.ref("Textures/sky.png"), "intensity": 0.6}))
    s.add("Effects", (0, -50, 0), ("ParticleSystem", {"settings": {
        "main": {"duration": 1.0, "startLifetime": {"mode": "randomBetweenConstants", "min": 0.5, "max": 1.2}, "startSpeed": {"mode": "randomBetweenConstants", "min": 1, "max": 4}, "startSize": {"mode": "randomBetweenConstants", "min": 0.05, "max": 0.14},
                 "startColor": {"mode": "randomBetweenColors", "colorMin": color(1, 0.8, 0.4), "colorMax": color(1, 0.95, 0.75)}, "gravityModifier": {"max": -0.1}, "maxParticles": 400, "simulationSpace": "world"},
        "emission": {"rateOverTime": {"max": 0}}, "shape": {"kind": "sphere", "radius": 0.3}, "renderer": {"blend": "additive"},
        "colorOverLifetime": {"enabled": True, "color": {"mode": "gradient", "gradientMax": {"colorKeys": [{"time": 0, "color": color(1, 1, 1)}, {"time": 1, "color": color(1, 1, 1)}], "alphaKeys": [{"time": 0, "alpha": 1}, {"time": 1, "alpha": 0}]}}}}}))

    s.add("Player", (0, 0, 15), ("CharacterController", {"radius": 0.35, "height": 1.7, "center": vec(0, 0.85, 0), "stepOffset": 0.35}),
          ("Walker3D", {"speed": 4.5, "runSpeed": 7.5, "jumpHeight": 1.3, "gravity": 22.0}),
          (".Player", {"fallsBelow": -1.6, "jumpSound": p.ref("Audio/jump.wav"), "hurtSound": p.ref("Audio/hurt.wav")}))
    somebody("Player", "Hero")

    # The island: a meadow with a beach, a hill with stairs, ruins, and a rock over a bridge.
    s.add("Water", (0, -1.3, 0), mesh("Plane", "Water"), scale=(30, 1, 30))
    land("Meadow", 0, 0, 0, 34, 30)
    land("Beach", 0, 0, 17, 14, 5, "Sand")
    land("Hill", -10, 3, -8, 12, 12)
    for i in range(10):  # 30 cm each, up to the hill from the east
        block(f"Stair {i + 1}", (-3.75 + 0.5 * (9 - i), 0.15 * (i + 1), -8), (0.5, 0.3 * (i + 1), 3))
    land("Rock", 26, 1.5, -6, 9, 9, "Stone")
    block("Ramp", (15, 0.6, -6), (4.4, 0.3, 2.6), "Wood", rotation=turned(z=math.degrees(math.atan2(1.5, 4))))
    block("Bridge", (19.4, 1.35, -6), (5.2, 0.3, 2.6), "Wood")
    for i, (x, z, w, d) in enumerate(((6, 3, 7, 0.6), (9.2, 6, 0.6, 6), (6, 9, 7, 0.6), (4, -9, 0.6, 7), (8, -12, 7, 0.6), (-8, 5, 0.6, 7), (-11, 8.2, 6, 0.6)), 1):
        block(f"Ruin {i}", (x, 1.1, z), (w, 2.2, d))
    for i, (x, z) in enumerate(((-15, 12), (-13, -0.5), (-4, 11), (4.5, 12.5), (13, 12), (15, 2), (0, -13), (12, -13), (3, -2), (-5, 2)), 1):
        tree(i, x, z)
    tree(11, -14, -12, 3)
    tree(12, 28.5, -8.5, 1.5)

    # A raft to a sandbank with a heart on it, for who wants one more.
    s.add("Raft", (-10, -0.15, 17), mesh("Cube", "Wood"), box, ("Rigidbody", {"bodyType": "Kinematic"}), ("MovingPlatform3D", {"travel": vec(-9, 0, 0), "speed": 2.0, "restSeconds": 2.0}), scale=(3, 0.3, 3))
    land("Sandbank", -23.6, 0, 17, 5, 5, "Sand")
    s.add("Heart", (-23.6, 0.7, 17), mesh("Sphere", "Heart"), lamp(1, 0.4, 0.5, 2, 5), ("SphereCollider", {"isTrigger": True, "radius": 1.0}), (".Heart", {"sound": p.ref("Audio/heart.wav")}), scale=(0.6, 0.6, 0.6))

    for i, (x, y, z) in enumerate(((6.5, 0, 6), (7, 0, -10), (-10, 0, 6.5), (-10, 3, -8), (27, 1.5, -5), (-14, 0, 3)), 1):
        s.add(f"Lantern {i}", (x, y, z), ("BoxCollider", {"isTrigger": True, "size": vec(1.6, 2, 1.6), "center": vec(0, 1, 0)}), (".Lantern", {"sound": p.ref("Audio/lantern.wav")}))
        s.add(f"Lantern {i} Post", (0, 0.6, 0), mesh("Cylinder", "Wood"), ("CylinderCollider", {"radius": 0.5, "height": 2.0}), parent=f"Lantern {i}", scale=(0.16, 0.6, 0.16))
        s.add(f"Lantern {i} Glass", (0, 1.4, 0), mesh("Sphere", "Lantern"), lamp(1, 0.75, 0.35, 0, 9), parent=f"Lantern {i}", scale=(0.42, 0.5, 0.42))

    def guard(i, *points):
        places = [f"Guard {i} Place {n}" for n in range(1, len(points) + 1)]
        for name, at in zip(places, points):
            s.add(name, at)
        s.add(f"Guard {i}", points[0], ("CharacterController", {"radius": 0.4, "height": 1.9, "center": vec(0, 0.95, 0), "stepOffset": 0.35}),
              ("Agent3D", {"task": "Guard", "target": s.id("Player"), "points": [s.id(n) for n in places], "speed": 2.4, "sight": 8.0, "needsToSee": True, "restSeconds": 1.2, "stopDistance": 0.5}),
              (".Guard", {"walkSpeed": 2.4, "chaseSpeed": 5.0, "seenSound": p.ref("Audio/seen.wav")}))
        somebody(f"Guard {i}", "Guard", 1.15)

    guard(1, (12, 0, 5), (12, 0, -3), (2, 0, -6), (2, 0, 2))
    guard(2, (-13, 3, -11), (-7, 3, -5), (-2, 0, -11.5), (-6, 0, 0))
    guard(3, (24, 1.5, -3), (28.5, 1.5, -3), (24, 1.5, -8.5))

    s.add("Gate", (0, 0, 18.4), ("BoxCollider", {"isTrigger": True, "size": vec(2.4, 3, 0.8), "center": vec(0, 1.5, 0)}), (".Gate", {}))
    for name, at, size in (("Gate Left", (-1.5, 1.6, 0), (0.5, 3.2, 0.5)), ("Gate Right", (1.5, 1.6, 0), (0.5, 3.2, 0.5)), ("Gate Beam", (0, 3.4, 0), (3.8, 0.45, 0.6))):
        s.add(name, at, mesh("Cube", "Stone"), box, parent="Gate", scale=size)
    s.add("Gate Light", (0, 1.6, 0), mesh("Cube", "Gate"), lamp(0.4, 0.6, 1, 5, 10), parent="Gate", scale=(2.5, 3.1, 0.08), active=False)
    s.save()
