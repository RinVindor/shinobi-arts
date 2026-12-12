"""Draws the anime-style rock texture for earth jutsu (textures/block/jutsurock1..3.png).

Flat cel-shaded brown rock, like the earth jutsu of the anime: a few big flat facets in two or three
tones of warm brown, dark brown crack lines along the facet edges and a light rim on the upper edges.
Each variant tiles (facets wrap around the edges). Run: python3 tools/gen_jutsu_rock.py
"""
import math
import os
import random

from PIL import Image

SIZE = 32
OUT = os.path.join(os.path.dirname(__file__), "..", "resources", "assets", "shinobiarts", "textures", "block")

BASE = [(138, 111, 85), (124, 99, 75), (151, 123, 95), (112, 89, 67)]
CRACK = (66, 50, 38)
RIM = (176, 149, 118)


def wrap_dist(ax, ay, bx, by):
    dx = abs(ax - bx)
    dy = abs(ay - by)
    dx = min(dx, SIZE - dx)
    dy = min(dy, SIZE - dy)
    return math.hypot(dx, dy)


def make(seed):
    rnd = random.Random(seed)
    # Facets: a tiling Voronoi of a few seeds, each a flat tone.
    seeds = [(rnd.uniform(0, SIZE), rnd.uniform(0, SIZE)) for _ in range(4)]
    tones = [BASE[i % len(BASE)] for i in range(len(seeds))]
    rnd.shuffle(tones)
    owner = [[0] * SIZE for _ in range(SIZE)]
    edge = [[0.0] * SIZE for _ in range(SIZE)]
    for y in range(SIZE):
        for x in range(SIZE):
            px, py = x + 0.5, y + 0.5
            d = sorted((wrap_dist(px, py, sx, sy), i) for i, (sx, sy) in enumerate(seeds))
            owner[y][x] = d[0][1]
            edge[y][x] = d[1][0] - d[0][0]
    img = Image.new("RGBA", (SIZE, SIZE))
    for y in range(SIZE):
        for x in range(SIZE):
            r, g, b = tones[owner[y][x]]
            if edge[y][x] < 0.8:
                r, g, b = CRACK
            else:
                # Light rim just below an edge (light from above), a darker band just above one.
                above = owner[(y - 1) % SIZE][x] != owner[y][x] or owner[(y - 2) % SIZE][x] != owner[y][x]
                below = owner[(y + 1) % SIZE][x] != owner[y][x]
                if above and edge[y][x] < 2.6:
                    r, g, b = RIM
                elif below and edge[y][x] < 2.0:
                    r, g, b = int(r * 0.85), int(g * 0.85), int(b * 0.85)
            # A few specks of grit.
            if rnd.random() < 0.025 and edge[y][x] >= 1.0:
                f = rnd.choice((0.88, 1.08))
                r, g, b = min(255, int(r * f)), min(255, int(g * f)), min(255, int(b * f))
            img.putpixel((x, y), (r, g, b, 255))
    return img


def main():
    os.makedirs(OUT, exist_ok=True)
    for i in range(1, 4):
        make(1000 + i * 17).save(os.path.join(OUT, f"jutsurock{i}.png"))
        print("wrote", f"jutsurock{i}.png")


if __name__ == "__main__":
    main()
