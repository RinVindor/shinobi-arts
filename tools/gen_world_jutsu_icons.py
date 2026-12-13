#!/usr/bin/env python3
"""Draws the icons of the world jutsu (textures/jutsu/tsuufuuka.png and kaikon.png).
Gout of Fire: the Goukakyuu icon's frame and warm background with a thin jet of flame striking a glowing ingot on an anvil.
Land Cultivation: the Doryuheki icon's frame and earth background with rows of tilled furrows and a green sprout.
Run from the source root."""
import numpy as np
from PIL import Image, ImageDraw

DIR = 'resources/assets/shinobiarts/textures/jutsu/'
S = 4  # draw at 4x, then shrink for smooth edges


def cleared(src, inner, corner_samples):
    """Loads an icon and paints over its picture inside the inner box with a smooth gradient made from
    background colours sampled near its corners (top-left, top-right, bottom-left, bottom-right)."""
    im = np.array(Image.open(DIR + src).convert('RGBA')).astype(float)
    x0, y0, x1, y1 = inner
    tl, tr, bl, br = [im[y, x, :3] for (x, y) in corner_samples]
    for y in range(y0, y1):
        v = (y - y0) / max(1, y1 - y0 - 1)
        for x in range(x0, x1):
            u = (x - x0) / max(1, x1 - x0 - 1)
            im[y, x, :3] = (tl * (1 - u) + tr * u) * (1 - v) + (bl * (1 - u) + br * u) * v
            im[y, x, 3] = 255
    return Image.fromarray(im.clip(0, 255).astype(np.uint8), 'RGBA')


def finish(base, draw_fn, out):
    w, h = base.size
    layer = Image.new('RGBA', (w * S, h * S), (0, 0, 0, 0))
    draw_fn(ImageDraw.Draw(layer))
    layer = layer.resize((w, h), Image.LANCZOS)
    Image.alpha_composite(base, layer).save(DIR + out)


def tsuufuuka(d):
    # anvil
    d.polygon([(30*S, 38*S), (54*S, 38*S), (54*S, 42*S), (48*S, 44*S), (46*S, 50*S), (50*S, 54*S), (32*S, 54*S), (36*S, 50*S), (34*S, 44*S), (26*S, 41*S)], fill=(58, 58, 64, 255))
    d.rectangle([30*S, 38*S, 54*S, 39*S], fill=(110, 110, 118, 255))
    # glowing ingot on it
    d.rectangle([36*S, 33*S, 48*S, 38*S], fill=(255, 190, 70, 255))
    d.rectangle([37*S, 33*S, 47*S, 34*S], fill=(255, 240, 170, 255))
    # flame jet from the upper left onto the ingot
    for i, (col, wid) in enumerate([((230, 70, 20, 230), 9), ((255, 150, 40, 240), 6), ((255, 235, 150, 250), 3)]):
        d.line([(8*S, 12*S), (40*S, 33*S)], fill=col, width=wid*S)
    # sparks
    for (x, y) in [(46, 28), (51, 31), (43, 25), (53, 36), (30, 30)]:
        d.ellipse([(x-1)*S, (y-1)*S, (x+1)*S, (y+1)*S], fill=(255, 220, 120, 255))


def kaikon(d):
    # furrows: dark troughs with light ridges, slightly in perspective
    for i, y in enumerate([20, 29, 38, 47]):
        inset = 4 - i
        d.rectangle([(12+inset)*S, y*S, (52-inset)*S, (y+4)*S], fill=(70, 46, 26, 255))
        d.rectangle([(12+inset)*S, (y-2)*S, (52-inset)*S, (y-1)*S], fill=(140, 104, 66, 255))
    # sprout on the middle ridge
    d.line([(32*S, 36*S), (32*S, 27*S)], fill=(90, 170, 60, 255), width=2*S)
    d.ellipse([24*S, 24*S, 32*S, 29*S], fill=(110, 200, 70, 255))
    d.ellipse([32*S, 21*S, 41*S, 27*S], fill=(110, 200, 70, 255))


if __name__ == '__main__':
    finish(cleared('goukakyuu.png', (3, 3, 61, 61), [(6, 6), (58, 6), (6, 58), (58, 58)]), tsuufuuka, 'tsuufuuka.png')
    finish(cleared('doryuheki.png', (11, 11, 53, 53), [(12, 12), (52, 12), (12, 52), (52, 52)]), kaikon, 'kaikon.png')
