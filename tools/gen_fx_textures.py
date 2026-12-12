"""Draws the soft sprite textures used by the jutsu effects renderer (JutsuFxSystem).

Run from the repository root:  python3 tools/gen_fx_textures.py
Writes resources/assets/shinobiarts/textures/effect/fx-*.png.

Every texture is white with the shape in the alpha channel (and a matching brightness falloff),
so the renderer can tint it to any colour. They are drawn at 64 px with smooth edges, which is
what makes the effects read as fire and light instead of square particles.
  fx-glow   round soft glow (cores, sparks, flashes)
  fx-flame  a flame lick: rounded base, ragged tongues pointing up the texture
  fx-flame2 a second flame lick, so trails don't repeat
  fx-smoke  a lumpy soft puff
  fx-beam   a line seen across its width: bright centre, soft falloff (arcs and streaks)
  fx-ring   a thin soft ring (shock rings)
"""
import math
import os

import numpy as np
from PIL import Image

OUT_DIR = os.path.join("resources", "assets", "shinobiarts", "textures", "effect")
SIZE = 64


def grid(size=SIZE):
    """Pixel centres in -1..1 (x right, y up)."""
    c = (np.arange(size) + 0.5) / size * 2 - 1
    x, y = np.meshgrid(c, -c)
    return x, y


def value_noise(size, cells, seed):
    """Smooth tileable-enough value noise in 0..1."""
    rng = np.random.default_rng(seed)
    lattice = rng.random((cells + 1, cells + 1))
    t = np.linspace(0, cells, size, endpoint=False)
    i = t.astype(int)
    f = t - i
    f = f * f * (3 - 2 * f)
    fx, fy = np.meshgrid(f, f)
    ix, iy = np.meshgrid(i, i)
    a = lattice[iy, ix]
    b = lattice[iy, ix + 1]
    c = lattice[iy + 1, ix]
    d = lattice[iy + 1, ix + 1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def fbm(size, seed, octaves=4):
    total = np.zeros((size, size))
    amp, norm = 1.0, 0.0
    for o in range(octaves):
        total += amp * value_noise(size, 2 ** (o + 2), seed + o * 17)
        norm += amp
        amp *= 0.5
    return total / norm


def save(name, alpha, brightness=None):
    alpha = np.clip(alpha, 0, 1)
    if brightness is None:
        brightness = np.ones_like(alpha)
    brightness = np.clip(brightness, 0, 1)
    rgba = np.zeros(alpha.shape + (4,), dtype=np.uint8)
    lum = (brightness * 255).astype(np.uint8)
    rgba[..., 0] = lum
    rgba[..., 1] = lum
    rgba[..., 2] = lum
    rgba[..., 3] = (alpha * 255).astype(np.uint8)
    Image.fromarray(rgba, "RGBA").save(os.path.join(OUT_DIR, name + ".png"))


def glow():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    core = np.exp(-(r / 0.28) ** 2)
    halo = np.exp(-(r / 0.62) ** 2) * 0.55
    a = (core + halo) * np.clip(1 - r, 0, 1) ** 0.6
    save("fx-glow", a / a.max(), 0.75 + 0.25 * core)


def flame(name, seed):
    x, y = grid()
    noise = fbm(SIZE, seed)
    detail = fbm(SIZE, seed + 5, 3)
    # Soft teardrop: round base low in the texture, licking up into ragged tongues.
    height = (y + 1) / 2                      # 0 at the bottom, 1 at the top
    sway = 0.14 * np.sin(height * 6 + seed) * height
    half_width = 0.5 * np.clip(1.05 - height, 0, 1) ** 0.8 + 0.06
    across = (x - sway) / half_width
    base = np.exp(-(np.clip(-0.45 - y, 0, None) / 0.22) ** 2)
    body = np.exp(-across ** 2 * 1.6) * base
    tongues = np.clip(body * (0.35 + 1.1 * noise) - 0.35 * height * (1 - detail), 0, 1)
    a = np.clip(tongues * 1.5, 0, 1)
    a = a * np.clip((1 - height) * 3, 0, 1)
    save(name, a / a.max(), 0.75 + 0.25 * np.clip(1 - height * 1.3, 0, 1))


def smoke():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    noise = fbm(SIZE, 41, 5)
    a = np.clip(1 - r / (0.62 + 0.38 * noise), 0, 1) ** 1.5 * (0.6 + 0.4 * noise)
    save("fx-smoke", a / a.max(), 0.85 + 0.15 * noise)


def beam():
    # 32 wide (across the line) x 8 long (along it); constant along its length.
    u = (np.arange(32) + 0.5) / 32 * 2 - 1
    profile = np.exp(-(u / 0.18) ** 2) + 0.45 * np.exp(-(u / 0.55) ** 2)
    profile = profile / profile.max() * np.clip(1 - np.abs(u), 0, 1) ** 0.5
    a = np.tile(profile, (8, 1))
    bright = np.tile(0.7 + 0.3 * np.exp(-(u / 0.18) ** 2), (8, 1))
    save("fx-beam", a, bright)


def ring():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    a = np.exp(-((r - 0.78) / 0.09) ** 2) + 0.25 * np.exp(-((r - 0.6) / 0.25) ** 2) * (r < 0.78)
    save("fx-ring", a / a.max())


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    glow()
    flame("fx-flame", 7)
    flame("fx-flame2", 23)
    smoke()
    beam()
    ring()


if __name__ == "__main__":
    main()
