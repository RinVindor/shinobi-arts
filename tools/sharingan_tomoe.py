"""Draws the Sharingan tomoe textures (16x16 pixel art) used by EntityBehaviorTomoeEyes.

Run from the repository root:  python3 tools/sharingan_tomoe.py
Writes resources/assets/shinobiarts/textures/doujutsu/sharingan-tomoe-{1,2,3}.png.
Each texture is a red iris with a dark rim, a thin ring, a pupil and 1 to 3 tomoe
on the ring, each tomoe a round head with a tail that trails clockwise.
"""
import math
import os
from PIL import Image

SIZE = 16
RIM = (70, 0, 6, 255)
RED = (196, 20, 26, 255)
HIGHLIGHT = (232, 60, 52, 255)
DARK = (20, 4, 6, 255)
RING = (110, 4, 10, 255)
OUT_DIR = os.path.join("resources", "assets", "shinobiarts", "textures", "doujutsu")


def draw(size, tomoe):
    image = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    pixels = image.load()
    centre = (size - 1) / 2
    radius = size / 2
    ring_radius = size * 0.31
    head_radius = size * 0.085
    pupil_radius = size * 0.10
    tail_sweep = 1.1  # radians the tail trails behind its head
    # Two tomoe sit left and right; one and three start at the top.
    heads = [-math.pi / 2 + k * 2 * math.pi / tomoe + (math.pi / 2 if tomoe == 2 else 0) for k in range(tomoe)]
    for y in range(size):
        for x in range(size):
            dx, dy = x - centre, y - centre
            dist = math.hypot(dx, dy)
            if dist > radius - 0.15:
                continue
            colour = RED
            if dist > radius - 1.15:
                colour = RIM
            elif dx < -0.2 and dy < -0.2 and abs(dist - (radius - 2.0)) < 0.6:
                colour = HIGHLIGHT
            if abs(dist - ring_radius) < 0.5:
                colour = RING
            if dist <= pupil_radius + 0.35:
                colour = DARK
            angle = math.atan2(dy, dx)
            for head in heads:
                hx = centre + ring_radius * math.cos(head)
                hy = centre + ring_radius * math.sin(head)
                if math.hypot(x - hx, y - hy) <= head_radius + 0.3:
                    colour = DARK
                behind = (angle - head) % (2 * math.pi)
                if 0 < behind < tail_sweep:
                    t = behind / tail_sweep
                    if abs(dist - (ring_radius + head_radius * 0.6 * t)) <= head_radius * 0.85 * (1 - t) + 0.15:
                        colour = DARK
            pixels[x, y] = colour
    return image


if __name__ == "__main__":
    for count in (1, 2, 3):
        draw(SIZE, count).save(os.path.join(OUT_DIR, f"sharingan-tomoe-{count}.png"))
