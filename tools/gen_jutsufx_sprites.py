#!/usr/bin/env python3
"""Draws the jutsu effects sprite sheet (textures/effect/jutsufx.png) used by src/JutsuFx.

Run from the source root:

    python3 tools/gen_jutsufx_sprites.py

The sheet is 4 x 4 cells of 64 px. The cell order must match JutsuFxSprite in src/JutsuFx/JutsuFxSprite.cs:

    0-3  flame flipbook (coloured, drawn upright: base at the bottom, tip at the top)
    4    soft glow orb (white, tinted in game)
    5    spark (white hot dot with a small halo)
    6    ring (white)
    7    smoke puff (grey)
    8    soft streak (white beam along the cell's vertical axis, ends fade)
    9    hard streak (thin bright core line with a narrow halo, for lightning)
    10   flare (four-point star, white)
    11-15 empty

White sprites are tinted per element in game; the renderer draws glowing sprites with additive blending.
"""
import math
import os

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "resources/assets/shinobiarts/textures/effect/jutsufx.png")
CELL = 64
GRID = 4


def grid():
    """Cell coordinates from -1 to 1 (x right, y up)."""
    c = (np.arange(CELL) + 0.5) / CELL * 2 - 1
    x, y = np.meshgrid(c, -c)
    return x, y


def smoothstep(e0, e1, v):
    t = np.clip((v - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def value_noise(seed, scale):
    """Cheap smooth noise in 0..1 for flame and smoke edges."""
    rng = np.random.default_rng(seed)
    n = scale + 2
    lattice = rng.random((n, n))
    c = np.linspace(0, scale, CELL)
    xi = np.floor(c).astype(int)
    xf = c - xi
    xf = xf * xf * (3 - 2 * xf)
    a = lattice[np.ix_(xi, xi)]
    b = lattice[np.ix_(xi, xi + 1)]
    cc = lattice[np.ix_(xi + 1, xi)]
    d = lattice[np.ix_(xi + 1, xi + 1)]
    top = a + (b - a) * xf[None, :]
    bot = cc + (d - cc) * xf[None, :]
    return top + (bot - top) * xf[:, None]


def rgba(r, g, b, a):
    return np.stack([r, g, b, a], axis=-1)


def white(alpha):
    one = np.ones_like(alpha)
    return rgba(one, one, one, alpha)


def flame(frame):
    x, y = grid()
    # Teardrop: wide round base low in the cell, narrowing to a flickering tip.
    phase = frame * math.pi / 2
    sway = 0.10 * np.sin(phase + (y + 1) * 2.4) * (y + 1) / 2
    xs = x - sway
    height = (y + 0.85) / 1.75                     # 0 at base, 1 at tip
    width = 0.9 * np.clip(1 - height, 0, 1) ** 0.7 * np.clip(height * 2.5 + 0.45, 0, 1)
    noise = value_noise(17 + frame * 31, 5)
    width = width * (0.65 + 0.6 * noise)
    inside = 1 - smoothstep(0.0, 1.0, np.abs(xs) / np.maximum(width, 1e-3))
    inside *= smoothstep(-0.05, 0.08, height) * (1 - smoothstep(0.85, 1.05, height + 0.15 * noise))
    heat = np.clip(inside * (1.1 - height * 0.9), 0, 1)
    r = np.clip(0.95 + heat * 0.05, 0, 1)
    g = np.clip(0.12 + heat * 0.85, 0, 1)
    b = np.clip(heat ** 3 * 0.85, 0, 1)
    a = np.clip(inside * 1.15, 0, 1) ** 1.2
    return rgba(r, g, b, a)


def orb():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    return white(np.clip(np.exp(-d * d * 4.5) - 0.012, 0, 1))


def spark():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    core = 1 - smoothstep(0.08, 0.22, d)
    halo = np.exp(-d * d * 9) * 0.6
    return white(np.clip(core + halo - 0.01, 0, 1))


def ring():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    a = np.exp(-((d - 0.78) / 0.09) ** 2) + 0.25 * np.exp(-((d - 0.7) / 0.2) ** 2)
    return white(np.clip(a * (1 - smoothstep(0.95, 1.0, d)), 0, 1))


def smoke():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    noise = value_noise(91, 4) * 0.6 + value_noise(57, 9) * 0.4
    a = (1 - smoothstep(0.35, 0.95, d + (noise - 0.5) * 0.45)) * 0.85
    shade = 0.32 + noise * 0.22
    return rgba(shade, shade, shade, np.clip(a, 0, 1))


def streak(core_width, halo_width, halo_strength):
    x, y = grid()
    ends = 1 - smoothstep(0.75, 1.0, np.abs(y))
    core = np.exp(-(x / core_width) ** 2)
    halo = np.exp(-(x / halo_width) ** 2) * halo_strength
    return white(np.clip((core + halo) * ends, 0, 1))


def flare():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    rays = np.exp(-(x / 0.05) ** 2) * (1 - np.abs(y)) + np.exp(-(y / 0.05) ** 2) * (1 - np.abs(x))
    core = np.exp(-d * d * 30)
    return white(np.clip(rays * 0.9 + core, 0, 1))


def main():
    cells = [flame(0), flame(1), flame(2), flame(3), orb(), spark(), ring(), smoke(),
             streak(0.22, 0.6, 0.35), streak(0.07, 0.28, 0.45), flare()]
    sheet = np.zeros((CELL * GRID, CELL * GRID, 4))
    for i, cell in enumerate(cells):
        # Give fully transparent pixels the sprite's edge colour (orange for flames, white for the rest)
        # so linear filtering doesn't darken soft edges.
        clear = cell[..., 3] < 0.004
        cell[clear, :3] = (1.0, 0.3, 0.0) if i < 4 else (1.0, 1.0, 1.0)
        cell[clear, 3] = 0
        cx, cy = i % GRID, i // GRID
        sheet[cy * CELL:(cy + 1) * CELL, cx * CELL:(cx + 1) * CELL] = cell
    Image.fromarray((np.clip(sheet, 0, 1) * 255).round().astype(np.uint8), "RGBA").save(OUT, optimize=True)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
