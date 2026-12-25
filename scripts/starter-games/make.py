#!/usr/bin/env python3
"""Makes the pictures, sounds and scenes of the templates that are finished games (docs/getting-started.md):

    python3 -X utf8 scripts/starter-games/make.py [platformer|arena|marble|rpg]

Everything in their Assets comes from here, drawn and played by this code: nothing in them is somebody else's work.
Their scripts, project files and READMEs are written by hand and stay as they are.
"""
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
GAMES = {"platformer": "Platformer2D", "arena": "Arena2D", "marble": "Marble3D", "rpg": "Rpg2D"}

if __name__ == "__main__":
    for name in sys.argv[1:] or GAMES:
        shutil.rmtree(ROOT / "templates" / GAMES[name] / "Assets", ignore_errors=True)
        __import__(name).make(ROOT / "templates")
        print(GAMES[name])
