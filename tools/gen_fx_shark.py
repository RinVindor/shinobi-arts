#!/usr/bin/env python3
"""Builds the water shark model drawn by the jutsu effects renderer for Suikodan / Suikousandan.

Run from the source root:

    python3 tools/gen_fx_shark.py

Writes shapes/item/effect/fx-shark.json and textures/item/effect/fx-shark-*.png. The model is made of water, so
its textures are pale and the renderer tints it the water colour and draws it a little see-through.
It lies along +Z (snout towards +Z), centred on (8, 1, 8) in model units like the shuriken, which is the point
the renderer turns it around.
"""
import json
import os

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SHAPE = os.path.join(ROOT, "resources/assets/shinobiarts/shapes/item/effect/fx-shark.json")
TEX_DIR = os.path.join(ROOT, "resources/assets/shinobiarts/textures/item/effect")

# name: (from, to, texture, rotation origin, rotation (x, y, z))
PARTS = [
    ("body", (5, -2, 1), (11, 4, 13), "body", None, None),
    ("belly", (5.5, -2.6, 2), (10.5, -1.5, 13), "belly", None, None),
    ("head", (5.5, -1.5, 13), (10.5, 3, 17), "body", None, None),
    ("snout", (6.5, -1, 17), (9.5, 2, 19.5), "body", None, None),
    ("mouth", (5.4, -1.6, 14.5), (10.6, -0.9, 17.6), "dark", None, None),
    ("eyeL", (5.25, 1.2, 15.5), (5.6, 2.0, 16.4), "eye", None, None),
    ("eyeR", (10.4, 1.2, 15.5), (10.75, 2.0, 16.4), "eye", None, None),
    ("tailstalk", (6.5, -0.5, -3), (9.5, 2.5, 1), "body", None, None),
    ("tailtop", (7.5, 1.5, -6.5), (8.5, 8, -3.5), "body", (8, 1.5, -3.5), (-35, 0, 0)),
    ("tailbottom", (7.5, -4.5, -5.5), (8.5, 0.5, -3), "body", (8, 0.5, -3), (30, 0, 0)),
    ("dorsal", (7.5, 4, 4), (8.5, 9.5, 8), "body", (8, 4, 6), (-25, 0, 0)),
    ("finL", (1.5, -1.6, 8), (5, -0.8, 11.5), "body", (5, -1.2, 9.5), (0, 20, 25)),
    ("finR", (11, -1.6, 8), (14.5, -0.8, 11.5), "body", (11, -1.2, 9.5), (0, -20, -25)),
]


def texture(name, top, bottom, noise_amp=0.06, seed=1):
    rng = np.random.default_rng(seed)
    t = np.linspace(0, 1, 16)[:, None, None]
    img = np.array(top)[None, None, :] * (1 - t) + np.array(bottom)[None, None, :] * t
    img = np.repeat(img, 16, axis=1)
    img[..., :3] += rng.normal(0, noise_amp, (16, 16, 1))
    Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8), "RGBA").save(os.path.join(TEX_DIR, "fx-shark-" + name + ".png"))


def element(name, frm, to, tex, origin, rot):
    faces = {f: {"texture": "#" + tex, "uv": [0, 0, 16, 16]} for f in ("north", "east", "south", "west", "up", "down")}
    el = {"name": name, "from": list(frm), "to": list(to), "faces": faces}
    if rot:
        el["rotationOrigin"] = list(origin)
        el["rotationX"], el["rotationY"], el["rotationZ"] = rot
    return el


def main():
    os.makedirs(os.path.dirname(SHAPE), exist_ok=True)
    os.makedirs(TEX_DIR, exist_ok=True)
    texture("body", (0.78, 0.9, 0.98, 1), (0.92, 0.97, 1.0, 1), seed=3)
    texture("belly", (0.97, 1.0, 1.0, 1), (1.0, 1.0, 1.0, 1), 0.03, seed=5)
    texture("dark", (0.12, 0.2, 0.3, 1), (0.08, 0.14, 0.22, 1), 0.03, seed=7)
    texture("eye", (1, 1, 1, 1), (0.9, 0.95, 1, 1), 0.02, seed=9)
    shape = {
        "textureWidth": 16,
        "textureHeight": 16,
        "textures": {n: "shinobiarts:item/effect/fx-shark-" + n for n in ("body", "belly", "dark", "eye")},
        "elements": [element(*p) for p in PARTS],
    }
    with open(SHAPE, "w", newline="\n") as fh:
        json.dump(shape, fh, indent=1)
        fh.write("\n")
    print("wrote", SHAPE)


if __name__ == "__main__":
    main()
