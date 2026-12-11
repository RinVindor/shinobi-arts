"""Draws the Byakugan vein overlay (64x32 pixel art) used by EntityBehaviorDoujutsuFace.

Run from the repository root:  python3 tools/byakugan_veins.py
Writes resources/assets/shinobiarts/textures/doujutsu/byakugan-veins.png.
The texture covers the face band around the eyes (5 model units wide, 2.5 tall).
Raised veins run out from the outer eye corners toward the temples and from the inner
corners up the bridge of the nose. The left half is drawn and mirrored. They are a translucent dark line with a lighter
highlight beside it, so they read on any skin tone.
"""
import math
import os
import random
from PIL import Image

WIDTH, HEIGHT = 64, 32
UNITS_WIDE, UNITS_HIGH = 5.0, 2.5
BAND_BOTTOM = 1.0  # model units above the bottom of the head where the band starts
SHADOW = (60, 30, 30, 150)
HIGHLIGHT = (255, 235, 220, 70)
OUT = os.path.join("resources", "assets", "shinobiarts", "textures", "doujutsu", "byakugan-veins.png")
# Eye boxes in head units (z from, z to, y from, y to), as in the vanilla seraph face.
EYES = [(0.9, 2.1, 1.75, 2.55), (2.9, 4.1, 1.75, 2.55)]


def to_px(z, y):
    return z / UNITS_WIDE * WIDTH, (UNITS_HIGH - (y - BAND_BOTTOM)) / UNITS_HIGH * HEIGHT


def in_eye(x, y):
    for z0, z1, y0, y1 in EYES:
        ax, ay = to_px(z0, y1)
        bx, by = to_px(z1, y0)
        if ax - 0.5 <= x <= bx + 0.5 and ay - 0.5 <= y <= by + 0.5:
            return True
    return False


def vein(points, rng, steps, start_angle, spread, step_len, branch_chance, depth=0):
    """Walks a wobbling line from the last point; sometimes forks."""
    x, y = points[-1]
    angle = start_angle
    for _ in range(steps):
        angle += rng.uniform(-spread, spread)
        x += math.cos(angle) * step_len
        y += math.sin(angle) * step_len
        points.append((x, y))
        if depth < 2 and rng.random() < branch_chance:
            branch = [(x, y)]
            vein(branch, rng, steps // 2, angle + rng.choice((-0.7, 0.7)), spread, step_len, branch_chance * 0.5, depth + 1)
            yield branch
    return


def collect(points, rng, *args):
    branches = list(vein(points, rng, *args))
    return [points] + branches


def draw():
    rng = random.Random(11)
    image = Image.new("RGBA", (WIDTH, HEIGHT), (0, 0, 0, 0))
    px = image.load()
    lines = []
    for side, (z0, z1, y0, y1) in enumerate(EYES[:1]):  # left half; the right is its mirror
        outer = z0 if side == 0 else z1
        inner = z1 if side == 0 else z0
        out_dir = math.pi if side == 0 else 0.0
        mid = (y0 + y1) / 2
        # Temples: three veins fanning out from the outer corner.
        for tilt in (-1.1, -0.2, 0.9):
            sx, sy = to_px(outer, mid + (0.25 if tilt < 0 else -0.25 if tilt > 0.5 else 0.0))
            lines += collect([(sx, sy)], rng, 8, out_dir - tilt * (1 if side == 0 else -1), 0.22, 1.4, 0.3)
        # Nose bridge: two veins climbing from the inner corner.
        for tilt in (0.25, 0.75):
            sx, sy = to_px(inner, mid + 0.2)
            up = -math.pi / 2 + (tilt if side == 0 else -tilt)
            lines += collect([(sx, sy)], rng, 9, up, 0.25, 1.4, 0.25)
        # Under the eye: one short vein toward the cheek.
        sx, sy = to_px((z0 + z1) / 2 + (-0.4 if side == 0 else 0.4), y0)
        lines += collect([(sx, sy)], rng, 5, math.pi / 2 + (0.6 if side == 0 else -0.6), 0.3, 1.2, 0.0)
    marked = set()
    for line in lines:
        for (ax, ay), (bx, by) in zip(line, line[1:]):
            n = max(1, int(math.hypot(bx - ax, by - ay) * 2))
            for i in range(n + 1):
                t = i / n
                marked.add((round(ax + (bx - ax) * t), round(ay + (by - ay) * t)))
    for x, y in marked:
        if 0 <= x < WIDTH and 0 <= y < HEIGHT and not in_eye(x, y):
            px[x, y] = SHADOW
    for x, y in marked:
        hx, hy = x, y - 1
        if 0 <= hx < WIDTH and 0 <= hy < HEIGHT and (hx, hy) not in marked and not in_eye(hx, hy):
            px[hx, hy] = HIGHLIGHT
    # Mirror the left half onto the right so both sides match.
    for y in range(HEIGHT):
        for x in range(WIDTH // 2):
            px[WIDTH - 1 - x, y] = px[x, y]
    return image


if __name__ == "__main__":
    draw().save(OUT)
