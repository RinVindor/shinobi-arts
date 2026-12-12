#!/usr/bin/env python3
"""Draws the jutsu effects sprite sheet (textures/effect/jutsufx.png) used by src/JutsuFx.

Run from the source root:

    python3 tools/gen_jutsufx_sprites.py

The sheet is 8 x 8 cells of 64 px (cells past the last sprite are empty). The cell order must match JutsuFxSprite in src/JutsuFx/JutsuFxSprite.cs:

    0-3  flame flipbook (coloured, drawn upright: base at the bottom, tip at the top)
    4    soft glow orb (white, tinted in game)
    5    spark (white hot dot with a small halo)
    6    ring (white)
    7    smoke puff (grey)
    8    soft streak (white beam along the cell's vertical axis, ends fade)
    9    hard streak (thin bright core line with a narrow halo, for lightning)
    10   flare (four-point star, white)
    11   water blob (see-through body, brighter rim, highlight; tinted water colour in game)
    12   foam (ragged white froth with holes)
    13   splash crown (drawn upright: spikes of water thrown up from the base)
    14   pool (seen from above: rippled puddle with a foamy edge, drawn flat on the ground)
    15   water sheet (along the cell's vertical axis: streaky water with a foam edge, for waves and jets)
    16   wind crescent (a curved blade of air, convex side up: thick in the middle, tapering to two points, with
         speed lines along the curve; drawn in its own plane, flying towards the top of the cell)
    17   wind ring (broken swirling strokes around the centre, for gusts, tornado rings and blasts)
    18   wind wisp (one curling stroke of air with a tapering tail)
    19   leaf (white with a darker midrib; tinted green or brown in game)
    20   ground cracks (seen from above: jagged cracks running out from a broken centre; tinted dark in game)
    21   clod (a lumpy, solid clump of earth with shading; tinted soil or mud colour in game)
    22   cel fire (coloured: a lumpy anime fireball, hard-edged orange with a yellow heart and dark orange swirl
         curls, like the anime's flames; used for fireballs, bursts and the Katon cone)
    23   fire curl (coloured: a curling scrap of flame, an orange comma with a yellow inner line)
    24   scorch (seen from above: a ragged sooty patch, darkest in the middle; tinted in game)
    25   cel smoke (dark grey billow of round lobes with a lighter rim on top, hard-edged, for the thick black
         smoke a fire blast turns into; drawn lit)

White sprites are tinted per element in game. Water sprites (11-15) are drawn lit like the world, not full bright.
"""
import math
import os

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "resources/assets/shinobiarts/textures/effect/jutsufx.png")
CELL = 64
GRID = 8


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


def water_blob():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    noise = value_noise(203, 5)
    edge = 0.82 + (noise - 0.5) * 0.12
    body = 1 - smoothstep(edge - 0.06, edge, d)
    rim = np.exp(-((d - (edge - 0.1)) / 0.07) ** 2)
    highlight = np.exp(-(((x + 0.32) / 0.16) ** 2 + ((y - 0.36) / 0.11) ** 2))
    a = np.clip(body * 0.42 + rim * 0.5 + highlight * 0.9, 0, 1) * body
    shade = np.clip(0.78 + rim * 0.22 + highlight * 0.3, 0, 1)
    return rgba(shade, shade, shade, a)


def foam():
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    noise = value_noise(311, 7) * 0.6 + value_noise(377, 14) * 0.4
    shape = 1 - smoothstep(0.45, 0.95, d + (noise - 0.5) * 0.5)
    holes = smoothstep(0.32, 0.55, noise)
    return white(np.clip(shape * (0.35 + 0.65 * holes), 0, 1))


def splash():
    x, y = grid()
    # Spikes of water fanning up and out from a point at the bottom centre.
    px, py = x, y + 0.95
    r = np.sqrt(px * px + py * py)
    theta = np.arctan2(px, py)                   # 0 straight up
    spikes = (0.5 + 0.5 * np.cos(theta * 15 + 0.4)) ** 1.4
    noise = value_noise(419, 6)
    reach = (0.5 + 0.9 * spikes) * (1 - smoothstep(0.7, 1.25, np.abs(theta)))
    inside = 1 - smoothstep(reach - 0.15, reach, r + (noise - 0.5) * 0.12)
    base = smoothstep(0.05, 0.25, r)
    a = np.clip(inside * base * (0.6 + 0.4 * spikes), 0, 1)
    shade = np.clip(0.8 + 0.2 * spikes, 0, 1)
    return rgba(shade, shade, shade, a)


def pool():
    # A dense sheet of standing water: nearly opaque so overlapping pools merge into one puddle instead of
    # showing see-through rings, with soft ripples, a ragged edge and only a faint wet rim.
    x, y = grid()
    d = np.sqrt(x * x + y * y)
    noise = value_noise(523, 6)
    fine = value_noise(541, 16)
    edge = 0.84 + (noise - 0.5) * 0.2
    body = 1 - smoothstep(edge - 0.12, edge, d)
    # Choppy surface: crossing wavelets broken up by noise, not tidy rings.
    ripples = 0.5 + 0.25 * np.cos(x * 19 + fine * 5) * np.cos(y * 23 - noise * 6) + 0.25 * (value_noise(569, 10) - 0.5) * 2
    rim = np.exp(-((d - (edge - 0.07)) / 0.04) ** 2)
    a = np.clip(0.9 + 0.05 * (ripples - 0.5), 0, 1) * body
    shade = np.clip(0.84 + 0.1 * (ripples - 0.5) + rim * 0.1, 0, 1)
    return rgba(shade, shade, shade, a)


def water_sheet():
    x, y = grid()
    ends = 1 - smoothstep(0.7, 1.0, np.abs(y))
    across = 1 - smoothstep(0.55, 0.9, np.abs(x))
    rng = np.random.default_rng(631)
    streaks = np.zeros(CELL)
    for _ in range(14):
        c = rng.uniform(-0.8, 0.8)
        w = rng.uniform(0.03, 0.1)
        streaks = streaks + rng.uniform(0.3, 1.0) * np.exp(-((np.linspace(-1, 1, CELL) - c) / w) ** 2)
    streaks = np.clip(streaks, 0, 1)[None, :]
    foam_edge = np.exp(-((x - 0.62) / 0.12) ** 2)
    a = np.clip((0.3 + 0.45 * streaks) * across + foam_edge * 0.7 * across, 0, 1) * ends
    shade = np.clip(0.75 + 0.25 * streaks + foam_edge * 0.25, 0, 1)
    return rgba(shade, shade, shade, a)


def wind_crescent():
    x, y = grid()
    # Arc of a circle centred below the cell; the band is thickest at the top and tapers to points at the sides.
    cy = -1.15
    r = np.sqrt(x * x + (y - cy) ** 2)
    theta = np.arctan2(x, y - cy)                      # 0 at the top of the arc
    span = 0.72
    along = np.clip(1 - (theta / span) ** 2, 0, 1)     # 1 in the middle, 0 at the tips
    half = 0.03 + 0.24 * along ** 0.8
    mid = 1.4
    d = np.abs(r - mid)
    band = 1 - smoothstep(half * 0.6, half, d)
    band *= smoothstep(0.0, 0.08, along)
    # Speed lines along the curve and a bright leading (outer) edge.
    lines = 0.55 + 0.45 * np.cos((r - mid) / np.maximum(half, 1e-3) * 7.5 + theta * 3) ** 2
    lead = np.exp(-((r - (mid + half * 0.55)) / 0.035) ** 2) * along
    a = np.clip(band * (0.35 + 0.35 * lines) + lead * 0.9, 0, 1) * smoothstep(0.0, 0.05, along)
    return white(a)


def wind_ring():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    theta = np.arctan2(y, x)
    a = np.zeros_like(r)
    # Three strokes spiralling outward, each tapering from head to tail, plus a faint inner swirl.
    for k in range(3):
        t = ((theta - k * 2 * math.pi / 3) % (2 * math.pi)) / (2 * math.pi)   # 0..1 along the stroke
        radius = 0.5 + 0.32 * t
        width = 0.02 + 0.07 * (1 - t) ** 0.7
        stroke = 1 - smoothstep(width * 0.5, width, np.abs(r - radius))
        a = np.maximum(a, stroke * (1 - t) ** 0.6 * smoothstep(0.0, 0.04, t))
    inner = np.exp(-((r - 0.32) / 0.05) ** 2) * (0.35 + 0.25 * np.cos(theta * 5))
    a = np.clip(np.maximum(a, inner * 0.6), 0, 1) * (1 - smoothstep(0.88, 0.97, r))
    return white(a)


def wind_wisp():
    x, y = grid()
    # A hook-shaped curl: arc of radius 0.45 around (0.15, 0.05) sweeping 270 degrees, tail running off to the left.
    cx, cy = 0.15, 0.05
    r = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
    theta = np.arctan2(y - cy, x - cx)
    t = ((theta - 0.6) % (2 * math.pi)) / (1.5 * math.pi)  # 0 at the head, 1 at the tail
    on_arc = (t <= 1)
    radius = 0.28 + 0.3 * t
    width = 0.025 + 0.08 * (1 - np.clip(t, 0, 1)) ** 0.8
    curl = (1 - smoothstep(width * 0.5, width, np.abs(r - radius))) * on_arc * (1 - np.clip(t, 0, 1)) ** 0.4
    tail_y = cy - 0.58
    tail = (1 - smoothstep(0.012, 0.03, np.abs(y - tail_y - 0.04 * (x - cx)))) * smoothstep(-0.95, -0.2, x) * (x < cx) * 0.6
    return white(np.clip(np.maximum(curl, tail * smoothstep(-0.95, cx, x)), 0, 1))


def leaf():
    x, y = grid()
    # Pointed oval leaf along the vertical axis with a short stem.
    w = 0.42 * np.sqrt(np.clip(1 - (y / 0.82) ** 2, 0, 1)) * (1 - 0.25 * y)
    body = 1 - smoothstep(w - 0.06, w, np.abs(x))
    body *= (np.abs(y) < 0.82)
    stem = (1 - smoothstep(0.02, 0.04, np.abs(x))) * (y < -0.7) * (y > -0.98)
    vein = 1 - 0.35 * np.exp(-(x / 0.03) ** 2) - 0.15 * np.exp(-((np.abs(x) - (y + 0.8) * 0.3) % 0.25 / 0.03) ** 2) * (np.abs(x) < w)
    shade = np.clip(0.78 + 0.22 * (1 - np.abs(x) / 0.45) * vein, 0, 1) * vein
    a = np.clip(body + stem, 0, 1)
    return rgba(shade, shade, shade, a)


def crack():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    theta = np.arctan2(y, x)
    rng = np.random.default_rng(907)
    a = np.zeros_like(r)
    # Main cracks: jagged lines out from the centre, forking once.
    for k in range(7):
        base = k * 2 * math.pi / 7 + rng.uniform(-0.3, 0.3)
        length = rng.uniform(0.6, 0.95)
        jag = value_noise(911 + k, 6) - 0.5
        ang = base + jag * 0.5 * r
        d = np.abs(((theta - ang + math.pi) % (2 * math.pi)) - math.pi) * r
        width = 0.035 * (1 - r / length) + 0.006
        a = np.maximum(a, (1 - smoothstep(width * 0.5, width, d)) * (r < length))
        fork = base + rng.choice([-1, 1]) * 0.45
        start = length * 0.45
        dfork = np.abs(((theta - fork - jag * 0.3 + math.pi) % (2 * math.pi)) - math.pi) * r
        wf = 0.02 * (1 - (r - start) / (length * 0.6 + 1e-3)) + 0.005
        a = np.maximum(a, (1 - smoothstep(wf * 0.5, wf, dfork)) * (r > start) * (r < start + length * 0.5))
    # Broken centre: a darker crater with a rough edge.
    crater = 1 - smoothstep(0.12, 0.2 + (value_noise(977, 5) - 0.5) * 0.08, r)
    a = np.clip(np.maximum(a, crater * 0.9), 0, 1)
    return white(a)


def clod():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    noise = value_noise(1013, 5)
    edge = 0.62 + (noise - 0.5) * 0.35
    body = 1 - smoothstep(edge - 0.06, edge, r)
    # Lit from the top left, with grainy bumps.
    light = np.clip(0.65 + 0.35 * (-x * 0.5 + y * 0.6) / 0.8, 0.35, 1)
    grain = 0.85 + 0.15 * value_noise(1031, 14)
    shade = np.clip(light * grain, 0, 1)
    return rgba(shade, shade, shade, body)


def cel_fire(seed=1201):
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    theta = np.arctan2(y, x)
    noise = value_noise(seed, 4)
    # Lumpy outline: a few big bulges, like a ball of flame.
    edge = 0.8 + 0.05 * np.cos(theta * 3 + 0.7) + 0.035 * np.cos(theta * 7 + 2.1) + (noise - 0.5) * 0.18
    body = 1 - smoothstep(edge - 0.03, edge, r)
    k = r / np.maximum(edge, 1e-3)                   # 0 centre .. 1 edge
    # Flat cel bands: pale heart, yellow, orange, dark orange rim.
    col = np.zeros(x.shape + (3,))
    col[...] = (0.93, 0.33, 0.04)
    col[k < 0.86] = (1.0, 0.52, 0.07)
    col[k < 0.6] = (1.0, 0.78, 0.18)
    col[k < 0.3] = (1.0, 0.95, 0.62)
    # Swirl curls: spiral strokes of dark orange through the orange band.
    spiral = np.sin(theta * 3 + r * 11 + noise * 4)
    curl = (np.abs(spiral) < 0.24) & (k > 0.45) & (k < 0.9)
    col[curl] = (0.88, 0.3, 0.03)
    return rgba(col[..., 0], col[..., 1], col[..., 2], body)


def fire_curl():
    x, y = grid()
    # A comma: an arc that winds inward, thick at the head, tapering to a point.
    r = np.sqrt(x * x + y * y)
    theta = np.arctan2(y, x)
    t = (theta + math.pi) / (2 * math.pi)            # 0..1 round the arc
    target = 0.25 + 0.55 * t                          # radius grows along the arc: a spiral
    width = 0.04 + 0.16 * t ** 1.5
    d = np.abs(r - target)
    body = 1 - smoothstep(width - 0.03, width, d)
    inner = 1 - smoothstep(width * 0.35 - 0.02, width * 0.35, d)
    col = np.zeros(x.shape + (3,))
    col[...] = (0.98, 0.42, 0.06)
    col[inner > 0.5] = (1.0, 0.85, 0.3)
    return rgba(col[..., 0], col[..., 1], col[..., 2], body)


def scorch():
    x, y = grid()
    r = np.sqrt(x * x + y * y)
    noise = value_noise(1307, 6)
    fine = value_noise(1319, 16)
    edge = 0.8 + (noise - 0.5) * 0.35
    a = (1 - smoothstep(edge - 0.25, edge, r)) * (0.75 + 0.25 * fine)
    shade = np.clip(0.35 + 0.4 * r + 0.15 * fine, 0, 1)
    return rgba(shade, shade, shade, np.clip(a, 0, 1))


def cel_smoke():
    x, y = grid()
    # A cluster of round lobes, hard-edged, lit from above.
    lobes = [(-0.32, -0.12, 0.42), (0.3, -0.18, 0.4), (0.0, 0.22, 0.48), (-0.45, 0.25, 0.3), (0.45, 0.2, 0.32), (0.05, -0.38, 0.35)]
    inside = np.zeros_like(x)
    rim = np.zeros_like(x)
    for cx, cy, rad in lobes:
        d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2)
        inside = np.maximum(inside, 1 - smoothstep(rad - 0.03, rad, d))
        # Lighter crescent on the top of each lobe.
        top = np.sqrt((x - cx - 0.04) ** 2 + (y - cy + 0.12) ** 2)
        rim = np.maximum(rim, (d < rad) & (top > rad * 0.95))
    # Only the outer top edge: not where another lobe covers it from above.
    above = np.zeros_like(x)
    for cx, cy, rad in lobes:
        above = np.maximum(above, np.sqrt((x - cx) ** 2 + (y + 0.08 - cy) ** 2) < rad)
    rim = rim * (1 - above)
    shade = np.where(rim > 0, 0.45, 0.24)
    shade = shade + (value_noise(1409, 8) - 0.5) * 0.04
    return rgba(shade, shade, shade, inside)


def main():
    cells = [flame(0), flame(1), flame(2), flame(3), orb(), spark(), ring(), smoke(),
             streak(0.22, 0.6, 0.35), streak(0.07, 0.28, 0.45), flare(),
             water_blob(), foam(), splash(), pool(), water_sheet(),
             wind_crescent(), wind_ring(), wind_wisp(), leaf(), crack(), clod(),
             cel_fire(), fire_curl(), scorch(), cel_smoke()]
    sheet = np.zeros((CELL * GRID, CELL * GRID, 4))
    for i, cell in enumerate(cells):
        # Give fully transparent pixels the sprite's edge colour (orange for flames, white for the rest)
        # so linear filtering doesn't darken soft edges.
        clear = cell[..., 3] < 0.004
        cell[clear, :3] = (1.0, 0.3, 0.0) if i < 4 or i in (22, 23) else ((0.24, 0.24, 0.24) if i == 25 else (1.0, 1.0, 1.0))
        cell[clear, 3] = 0
        cx, cy = i % GRID, i // GRID
        sheet[cy * CELL:(cy + 1) * CELL, cx * CELL:(cx + 1) * CELL] = cell
    Image.fromarray((np.clip(sheet, 0, 1) * 255).round().astype(np.uint8), "RGBA").save(OUT, optimize=True)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
