#!/usr/bin/env python3
"""Generates the clay mask assets from the front/side templates in tools/claymask-templates/.
Run from the source root: python3 tools/gen_claymasks.py   (needs Pillow, numpy, scipy)

Outputs (never hand-edit them, edit this script and rerun):
  shapes/entity/gear/claymask/<style>.json   worn/held model, one per style
  shapes/item/painting/{paintpalette,fudebrush}.json   the shared painting tools
  recipes/clayforming/claymask-<style>.json   one clay forming recipe per style
  recipes/clayforming/paintpalette.json
  recipes/grid/paintpalette-fill.json        palette + dye container -> pigment charges
  config/claymasks.json                      canvas size, paintable cells per style, legacy ANBU paint
  textures/entity/gear/claymask-{blank,raw}.png, textures/item/painting/*.png
  tools/claymask-preview.png                 contact sheet to eyeball the models

Model frame: step parent "Head", face is -X (west), head box x 0..5.5, y 0..5, z 0..5 (see gen_kagehat.py).
The paint canvas is the FRONT VIEW of the mask: 32 x 44 cells, 12.5 template px per cell. Column -> +z
(viewer's right when facing the wearer), row 0 at the top. Each model cell's west face shows its canvas cell,
so what is painted in the window is exactly what the front of the mask shows.
"""
import base64, json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, '..', 'resources', 'assets', 'shinobiarts')
TPL = os.path.join(HERE, 'claymask-templates')
LEGACY = os.path.join(HERE, 'claymask-legacy')
EYES_DIR = os.path.join(HERE, 'claymask-eyes')   # eye hole templates, NN-<code>.png

# Order is the save format for nothing (styles are item variants), but it is the order of the picker.
STYLES = ['faceless', 'boar', 'dog', 'hunterweasel', 'kirakitsune', 'owl', 'root', 'sparrow', 'weasel', 'wolf']
# snout half-width as a fraction of the face half-width at that row (how wide the muzzle/beak bulge is)
SNOUT_W = {'faceless': 0.0, 'boar': 0.62, 'dog': 0.45, 'hunterweasel': 0.55, 'kirakitsune': 0.5, 'owl': 0.4,
           'root': 0.6, 'sparrow': 0.34, 'weasel': 0.45, 'wolf': 0.45}

CW, CH = 32, 44            # canvas cells
CELL = 12.5                # template px per cell
IX0, IY0 = 32.0, -15.0     # template px of canvas cell (0,0) top-left
# template px -> model units
ECX = 231.5                # ellipse centre x in the front view
SZ = 5.4 / 323.0           # z units per px (ellipse 323 px wide -> 5.4)
SY = 6.4 / 425.0           # y units per px (ellipse 425 px tall -> 6.4)
SD = SZ * 0.8              # depth units per side-view px (a bit slimmer than drawn)
ZC = 2.5                   # head centre z
YTOP = 5.3                 # model y of the ellipse top (template y 110)
BACK = -0.1                # back plane of the mask (head surface is x = 0)
MIN_T = 0.25               # thinnest part of the mask
EAR_T = 0.35               # ear thickness
QT = 0.2                  # thickness quantum (lets neighbouring cells merge)


def z_of(ix): return ZC + (ix - ECX) * SZ
def y_of(iy): return YTOP - (iy - 110.0) * SY


def silhouettes(path):
    im = Image.open(path).convert('RGBA')
    bg = Image.new('RGBA', im.size, (255, 255, 255, 255)); bg.alpha_composite(im)
    g = np.asarray(bg.convert('L')).astype(int)
    wall = ndimage.binary_dilation(g < 225, iterations=1)
    lab, n = ndimage.label(~wall)
    border = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    inside = ~np.isin(lab, list(border))

    def big(m):
        l, k = ndimage.label(m)
        if k <= 1: return m
        sz = ndimage.sum(m, l, range(1, k + 1))
        return l == (1 + int(np.argmax(sz)))
    front = inside.copy(); front[:, 460:] = False
    side = inside.copy(); side[:, :460] = False
    return big(front), side   # side keeps separate ear pieces


def eye_templates():
    """[(code, bool[CH][CW])] eye hole cells per template, mirrored so both eyes match.
    A cell is cut when at least EYE_COV of it is black inside the face outline (thin streaks still cut)."""
    out = []
    for f in sorted(os.listdir(EYES_DIR)):
        if not f.endswith('.png'): continue
        code = f[:-4].split('-', 1)[1]
        im = Image.open(os.path.join(EYES_DIR, f)).convert('RGBA')
        bg = Image.new('RGBA', im.size, (255, 255, 255, 255)); bg.alpha_composite(im)
        g = np.asarray(bg.convert('L')).astype(int)
        wall = ndimage.binary_dilation(g < 225, iterations=1)
        lab, n = ndimage.label(~wall)
        border = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
        inside = ~np.isin(lab, list(border)); inside[:, 460:] = False
        core = ndimage.binary_erosion(ndimage.binary_fill_holes(inside), iterations=8)
        dark = (g < 128) & core
        cov = np.zeros((CH, CW))
        for r in range(CH):
            for c in range(CW):
                ya, yb = max(0, int(round(IY0 + r * CELL))), int(round(IY0 + (r + 1) * CELL))
                xa, xb = int(round(IX0 + c * CELL)), int(round(IX0 + (c + 1) * CELL))
                if yb > ya: cov[r, c] = dark[ya:yb, xa:xb].mean()
        cov = np.maximum(cov, cov[:, ::-1])
        m = cov >= EYE_COV
        # thin diagonal strokes: join cells that only touch at a corner (one open slit, not a chain of squares)
        for r in range(CH - 1):
            for c in range(CW - 1):
                for (a, b), (p, q) in ((((r, c), (r + 1, c + 1)), ((r, c + 1), (r + 1, c))),
                                       (((r, c + 1), (r + 1, c)), ((r, c), (r + 1, c + 1)))):
                    if m[a] and m[b] and not m[p] and not m[q]:
                        m[p if cov[p] >= cov[q] else q] = True
        m |= m[:, ::-1]
        out.append((code, m))
    return out


EYE_COV = 0.25


def eye_signature(cells, eyes):
    """int per cell: bit 2*e (+1 for the wearer's left half, columns >= CW/2) for every eye template that cuts it.
    Cuboids only merge cells with the same signature, so any eye choice removes whole faces (see build_shape)."""
    sig = np.zeros((CH, CW), np.int64)
    for e, (_, m) in enumerate(eyes):
        for r in range(CH):
            for c in range(CW):
                if cells[r, c] and m[r, c]: sig[r, c] |= 1 << (2 * e + (1 if c >= CW // 2 else 0))
    return sig


def side_depth(side, iy0, iy1):
    """Mean front-to-back thickness (px) of the side view over template rows iy0..iy1 (only the main body)."""
    rows = []
    for iy in range(max(0, int(iy0)), min(side.shape[0], int(math.ceil(iy1)))):
        xs = np.nonzero(side[iy])[0]
        if len(xs): rows.append(xs.max() - xs.min())
    return float(np.mean(rows)) if rows else 0.0


def canvas_cells(front):
    """bool [CH][CW]: canvas cells at least half covered by the front silhouette."""
    m = np.zeros((CH, CW), bool)
    for r in range(CH):
        for c in range(CW):
            x0, y0 = IX0 + c * CELL, IY0 + r * CELL
            xa, xb = int(round(x0)), int(round(x0 + CELL)); ya, yb = int(round(y0)), int(round(y0 + CELL))
            ya2, yb2 = max(0, ya), max(0, yb)
            if yb2 <= ya2: continue
            cov = front[ya2:yb2, xa:xb].mean() * (yb2 - ya2) / (yb - ya)
            m[r, c] = cov >= 0.5
    return m


def thickness_grid(style, cells, ellipse, side, base_side):
    """Thickness (model units) per canvas cell."""
    T = np.zeros((CH, CW))
    ws = SNOUT_W[style]
    for r in range(CH):
        iy0, iy1 = IY0 + r * CELL, IY0 + (r + 1) * CELL
        d = side_depth(side, iy0, iy1) * SD
        b = side_depth(base_side, iy0, iy1) * SD
        extra = max(0.0, d - b)
        er = np.nonzero(ellipse[r])[0]
        if len(er):
            cmid = (er.min() + er.max() + 1) / 2.0
            half = max(1.0, (er.max() + 1 - er.min()) / 2.0)
        for c in range(CW):
            if not cells[r, c]: continue
            if not ellipse[r, c] or not len(er):
                T[r, c] = EAR_T
                continue
            u = (c + 0.5 - cmid) / half
            t = b * math.sqrt(max(0.0, 1 - u * u))
            if ws > 0 and abs(u) < ws:
                t += extra * math.cos(math.pi / 2 * u / ws) ** 2
            T[r, c] = max(MIN_T, round(t / QT) * QT)
    return T


def merge_rects(T, cells, sig):
    """Greedy rectangles of equal thickness and eye signature: list of (r0, c0, r1, c1, t) (exclusive ends)."""
    used = np.zeros_like(cells)
    rects = []
    for r in range(CH):
        c = 0
        while c < CW:
            if not cells[r, c] or used[r, c]: c += 1; continue
            t, g = T[r, c], sig[r, c]
            c1 = c
            while c1 < CW and cells[r, c1] and not used[r, c1] and T[r, c1] == t and sig[r, c1] == g: c1 += 1
            r1 = r + 1
            while r1 < CH and all(cells[r1, k] and not used[r1, k] and T[r1, k] == t and sig[r1, k] == g for k in range(c, c1)): r1 += 1
            used[r:r1, c:c1] = True
            rects.append((r, c, r1, c1, t))
            c = c1
    return rects


def rnd(v): return round(v, 4)


def build_shape(style, cells, T, sig):
    """Eye holes are cut at run time by making their cells transparent in the mask texture. Faces between
    cells of different eye signature are kept, so a cut hole shows a clay rim wall instead of an open edge."""
    kids = []
    rects = merge_rects(T, cells, sig)

    def tat(r, c, g):
        if not (0 <= r < CH and 0 <= c < CW and cells[r, c]): return 0.0
        return T[r, c] if sig[r, c] == g else -1.0   # -1: always draw the face (hole rim)
    for i, (r0, c0, r1, c1, t) in enumerate(rects):
        za, zb = z_of(IX0 + c0 * CELL), z_of(IX0 + c1 * CELL)
        ya, yb = y_of(IY0 + r1 * CELL), y_of(IY0 + r0 * CELL)
        x0, x1 = BACK - t, BACK
        tex = "#mask"
        faces = {"west": {"texture": tex, "uv": [c0, r0, c1, r1]}}
        # side faces only where a neighbour is thinner (otherwise they are buried)
        g = sig[r0, c0]
        if any(tat(r, c0 - 1, g) < t for r in range(r0, r1)): faces["north"] = {"texture": tex, "uv": [c0, r0, c0 + 1, r1]}
        if any(tat(r, c1, g) < t for r in range(r0, r1)): faces["south"] = {"texture": tex, "uv": [c1 - 1, r0, c1, r1]}
        if any(tat(r0 - 1, c, g) < t for c in range(c0, c1)): faces["up"] = {"texture": tex, "uv": [c0, r0, c1, r0 + 1]}
        if any(tat(r1, c, g) < t for c in range(c0, c1)): faces["down"] = {"texture": tex, "uv": [c0, r1 - 1, c1, r1]}
        # the back shows wherever the mask reaches past the head (ears, chin, rim)
        if yb > 5.0 or ya < 0.0 or za < 0.0 or zb > 5.0:
            faces["east"] = {"texture": "#back", "uv": [0, 0, 2, 2]}
        kids.append({"name": "m%d" % i, "from": [rnd(x0), rnd(ya), rnd(za)], "to": [rnd(x1), rnd(yb), rnd(zb)], "faces": faces})
    strap = lambda n, f, t: {"name": n, "from": f, "to": t,
                             "faces": {k: {"texture": "#strap", "uv": [0, 0, 4, 1]} for k in ("north", "east", "south", "west", "up", "down")}}
    kids += [strap("strapN", [-0.15, 2.9, -0.3], [5.7, 3.3, -0.1]),
             strap("strapS", [-0.15, 2.9, 5.1], [5.7, 3.3, 5.3]),
             strap("strapE", [5.5, 2.9, -0.3], [5.7, 3.3, 5.3])]
    root = {"name": "claymask", "stepParentName": "Head", "from": [0, 0, 0], "to": [0, 0, 0], "faces": {}, "children": kids}
    return {"editor": {"backDropShape": "entity/humanoid/seraph", "allAngles": True, "entityTextureMode": False},
            "textureWidth": 16, "textureHeight": 16,
            "textureSizes": {"mask": [CW, CH], "back": [2, 2], "strap": [16, 16]},
            "textures": {"mask": "shinobiarts:entity/gear/claymask-blank", "back": "shinobiarts:entity/gear/claymask-back",
                         "strap": "shinobiarts:entity/gear/strap"},
            "elements": [root]}, len(rects)


def build_raw_shape(style, cells, T, sig):
    """The raw (unfired) mask as a plain item lying face up, centred in the block (x, z = 8), back on the ground,
    width along x and forehead towards -z (top of the GUI icon); groundStorageTransform turns it 90 deg so the
    forehead points to -x like the clay forming pattern.
    The top face maps the canvas cell for cell (u = +x = column, v = +z = row) so eye holes cut at run time
    (transparent cells) show here too. Used for ground storage, the pit kiln and the GUI."""
    rects = merge_rects(T, cells, sig)
    ys = [y_of(IY0 + r * CELL) for r in range(CH + 1)]
    rows = np.nonzero(cells.any(axis=1))[0]
    ytop, ybot = y_of(IY0 + rows.min() * CELL), y_of(IY0 + (rows.max() + 1) * CELL)
    ymid = (ytop + ybot) / 2
    els = []
    remap = {"west": "up", "east": "down", "up": "east", "down": "west", "north": "north", "south": "south"}
    for i, (r0, c0, r1, c1, t) in enumerate(rects):
        za, zb = z_of(IX0 + c0 * CELL), z_of(IX0 + c1 * CELL)
        ya, yb = y_of(IY0 + r1 * CELL), y_of(IY0 + r0 * CELL)
        f = {"up": {"texture": "#mask", "uv": [c0, r0, c1, r1]}, "down": {"texture": "#mask", "uv": [c0, r0, c1, r1]},
             "north": {"texture": "#mask", "uv": [c0, r0, c1, r0 + 1]}, "south": {"texture": "#mask", "uv": [c0, r1 - 1, c1, r1]},
             "west": {"texture": "#mask", "uv": [c0, r0, c0 + 1, r1]}, "east": {"texture": "#mask", "uv": [c1 - 1, r0, c1, r1]}}
        els.append({"name": "m%d" % i, "from": [rnd(8 + za - ZC), 0, rnd(8 - (yb - ymid))], "to": [rnd(8 + zb - ZC), rnd(t), rnd(8 - (ya - ymid))], "faces": f})
    return {"textureWidth": 16, "textureHeight": 16, "textureSizes": {"mask": [CW, CH]},
            "textures": {"mask": "shinobiarts:entity/gear/claymask-raw"}, "elements": els}


def clay_pattern(cells, T):
    """Clay forming layers (mask lying face up): layer 0 = outline, then thicker parts.
    Pattern row -> block x, column -> z; centred like vanilla (see clay molds memory note)."""
    rows = np.nonzero(cells.any(axis=1))[0]; cols = np.nonzero(cells.any(axis=0))[0]
    r0, r1, c0, c1 = rows.min(), rows.max() + 1, cols.min(), cols.max() + 1
    h, w = r1 - r0, c1 - c0
    k = max(h / 15.0, w / 13.0)
    n_r, n_c = int(math.ceil(h / k)), int(math.ceil(w / k))

    def sample(thr):
        g = []
        for i in range(n_r):
            line = ''
            for j in range(n_c):
                ra, rb = r0 + int(i * k), min(r1, r0 + int(math.ceil((i + 1) * k)))
                ca, cb = c0 + int(j * k), min(c1, c0 + int(math.ceil((j + 1) * k)))
                blk = cells[ra:rb, ca:cb]
                ok = blk.mean() >= 0.5 and (T[ra:rb, ca:cb][blk].mean() >= thr if blk.any() else False)
                line += '#' if ok else '_'
            # masks are symmetric: a cell counts if it or its mirror was sampled
            line = ''.join('#' if a == '#' or b == '#' else '_' for a, b in zip(line, line[::-1]))
            g.append(line)
        return g
    layers = [sample(0.0)]
    for thr in (0.7, 1.5, 2.4):
        lay = sample(thr)
        if sum(l.count('#') for l in lay) >= 4: layers.append(lay)
    # each layer must sit on the one below
    for li in range(1, len(layers)):
        layers[li] = [''.join('#' if a == '#' and b == '#' else '_' for a, b in zip(la, lb)) for la, lb in zip(layers[li], layers[li - 1])]
    vox = sum(l.count('#') for lay in layers for l in lay)
    return layers, vox


def clay_texture(rgb, seed, size=(CW, CH)):
    rng = np.random.default_rng(seed)
    im = Image.new('RGBA', size)
    for y in range(size[1]):
        for x in range(size[0]):
            n = int(rng.integers(-5, 6))
            im.putpixel((x, y), tuple(max(0, min(255, v + n)) for v in rgb) + (255,))
    return im


def legacy_paint(name, cells):
    """Projects an old ANBU mask texture (flat 32x32 on z -0.25..5.25, y -0.1..4.8) onto the canvas."""
    im = Image.open(os.path.join(LEGACY, name + '.png')).convert('RGBA')
    out = bytearray(CW * CH)
    for r in range(CH):
        for c in range(CW):
            if not cells[r, c]: continue
            z = z_of(IX0 + (c + 0.5) * CELL); y = y_of(IY0 + (r + 0.5) * CELL)
            u = (z + 0.25) / 5.5 * 32; v = (4.8 - y) / 4.9 * 32
            if not (0 <= u < 32 and 0 <= v < 32): continue
            p = im.getpixel((int(u), int(v)))
            if p[3] == 0 or min(p[:3]) > 170: continue
            out[r * CW + c] = PIGMENT_IDS['red'] if p[0] > 110 else PIGMENT_IDS['black']
    return base64.b64encode(bytes(out)).decode()


# Must match Pigments.cs (ids are saved in painted items: never reorder, only append).
PIGMENTS = ['blue', 'red', 'yellow', 'purple', 'woad', 'green', 'orange', 'black', 'gray', 'pink', 'white']
PIGMENT_IDS = {p: i + 1 for i, p in enumerate(PIGMENTS)}
LEGACY_MAP = {'anbumask': 'faceless', 'anbumask-cat': 'kirakitsune', 'anbumask-dog': 'dog',
              'anbumask-bird': 'sparrow', 'anbumask-bear': 'boar', 'anbumask-weasel': 'weasel'}


def palette_shape():
    """A flat clay palette with six round-ish wells, lying on the ground (item/ground model)."""
    els = [{"name": "plate", "from": [3, 0, 2], "to": [13, 1, 14],
            "faces": {k: {"texture": "#clay", "uv": [0, 0, 10, 12] if k in ("up", "down") else [0, 0, 10, 1]} for k in ("north", "east", "south", "west", "up", "down")}}]
    wells = [(4.5, 3.5), (8.5, 3.5), (4.5, 7.5), (8.5, 7.5), (4.5, 11.5), (8.5, 11.5)]
    for i, (x, z) in enumerate(wells):
        els.append({"name": "rim%d" % i, "from": [x - 1, 1, z - 1], "to": [x + 3, 1.6, z + 2],
                    "faces": {k: {"texture": "#clay", "uv": [0, 0, 4, 1] if k not in ("up", "down") else [0, 0, 4, 3]} for k in ("north", "east", "south", "west", "up")}})
        els.append({"name": "paint%d" % i, "from": [x - 0.4, 1.61, z - 0.4], "to": [x + 2.4, 1.62, z + 1.4],
                    "faces": {"up": {"texture": "#paint%d" % i, "uv": [0, 0, 2, 2]}}})
    tex = {"clay": "game:block/clay/shingles/fire"}
    for i, c in enumerate(['red', 'blue', 'yellow', 'black', 'green', 'white']):
        tex["paint%d" % i] = "game:block/liquid/dye/" + c
    return {"textureWidth": 16, "textureHeight": 16, "textures": tex, "elements": els}


def brush_shape():
    """Fude brush: bamboo handle, dark ferrule, hair tip (item model, 16 units = 1 block)."""
    def box(n, f, t, tex, uv=(0, 0, 2, 2)):
        return {"name": n, "from": f, "to": t, "faces": {k: {"texture": "#" + tex, "uv": list(uv)} for k in ("north", "east", "south", "west", "up", "down")}}
    return {"textureWidth": 16, "textureHeight": 16,
            "textures": {"handle": "shinobiarts:item/painting/brush-handle", "tip": "shinobiarts:item/painting/brush-tip"},
            "elements": [box("handle", [7.5, 0, 7.5], [8.5, 11, 8.5], "handle", (0, 0, 1, 11)),
                         box("ferrule", [7.3, 11, 7.3], [8.7, 12, 8.7], "tip", (0, 0, 2, 1)),
                         box("tip", [7.4, 12, 7.4], [8.6, 14.5, 8.6], "tip", (0, 1, 2, 4)),
                         box("point", [7.7, 14.5, 7.7], [8.3, 15.5, 8.3], "tip", (0, 4, 1, 5))]}


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', newline='\n') as f: json.dump(obj, f, indent='\t'); f.write('\n')


def render_preview(style, cells, T, scale=6):
    """Front view + side view sketch, shaded by thickness, for the contact sheet."""
    W, H = CW * scale, CH * scale
    im = Image.new('RGB', (W * 2 + 20, H + 18), (40, 40, 44))
    d = ImageDraw.Draw(im)
    tmax = max(T.max(), 0.01)
    for r in range(CH):
        for c in range(CW):
            if not cells[r, c]: continue
            v = int(150 + 100 * T[r, c] / tmax)
            d.rectangle([c * scale, r * scale + 18, c * scale + scale - 1, r * scale + 18 + scale - 1], fill=(v, v, v - 6))
    # side view: x = depth
    for r in range(CH):
        t = T[r].max()
        if t <= 0: continue
        x0 = W + 20 + 20; d.rectangle([x0, r * scale + 18, x0 + int(t / SZ / 12.5 * scale), r * scale + 18 + scale - 1], fill=(200, 200, 194))
    d.text((4, 2), style, fill=(255, 220, 160))
    return im


def main():
    fronts, sides = {}, {}
    for s in STYLES:
        fronts[s], sides[s] = silhouettes(os.path.join(TPL, s + '.png'))
    base_cells = canvas_cells(fronts['faceless'])
    eyes = eye_templates()
    cfg = {"canvasW": CW, "canvasH": CH, "pigments": PIGMENTS, "styles": [], "legacy": {},
           # eye hole templates: 'L' = cut on the wearer's left (canvas right half), 'R' = wearer's right
           "eyes": [{"code": code, "cells": [''.join(('L' if c >= CW // 2 else 'R') if m[r, c] else '.' for c in range(CW)) for r in range(CH)]}
                    for code, m in eyes]}
    previews = []
    report = []
    shapes_for_hb = []
    for s in STYLES:
        cells = canvas_cells(fronts[s])
        T = thickness_grid(s, cells, base_cells, sides[s], sides['faceless'])
        sig = eye_signature(cells, eyes)
        for code, m in eyes:
            if (m & ~cells).any(): print(f"warning: eye template {code} cuts outside the {s} mask")
        shape, nel = build_shape(s, cells, T, sig)
        write_json(os.path.join(ROOT, 'shapes', 'entity', 'gear', 'claymask', s + '.json'), shape)
        write_json(os.path.join(ROOT, 'shapes', 'item', 'claymask-raw', s + '.json'), build_raw_shape(s, cells, T, sig))
        layers, vox = clay_pattern(cells, T)
        clay = int(math.ceil(max(1.0, (vox - 64) / 25.0)))
        write_json(os.path.join(ROOT, 'recipes', 'clayforming', 'claymask-' + s + '.json'), {
            "ingredient": {"type": "item", "code": "game:clay-*", "name": "type"},
            "pattern": layers,
            "name": "Clay mask (" + s + ")",
            "output": {"type": "item", "code": "shinobiarts:claymask-raw-" + s, "stacksize": 1}})
        cfg["styles"].append({"code": s, "cells": [''.join('#' if v else '.' for v in row) for row in cells],
                              "clay": clay})
        previews.append(render_preview(s, cells, T))
        shapes_for_hb.append((cells, T))
        report.append(f"{s:13s} cells {int(cells.sum()):4d}  elements {nel:4d}  max thickness {T.max():.2f}  clay voxels {vox} (~{clay} clay)")
    for old, s in LEGACY_MAP.items():
        idx = STYLES.index(s)
        cells = np.array([[ch == '#' for ch in row] for row in cfg["styles"][idx]["cells"]])
        cfg["legacy"][old] = {"style": s, "paint": legacy_paint(old, cells)}
    write_json(os.path.join(ROOT, 'config', 'claymasks.json'), cfg)

    # palette: clay forming + shape + fill recipes
    write_json(os.path.join(ROOT, 'shapes', 'item', 'painting', 'paintpalette.json'), palette_shape())
    plate = ["##########"] * 12
    rims = ["##########",
            "#__##__###", "#__##__###",
            "##########",
            "#__##__###", "#__##__###",
            "##########",
            "#__##__###", "#__##__###",
            "##########", "##########", "##########"]
    write_json(os.path.join(ROOT, 'recipes', 'clayforming', 'paintpalette.json'), {
        "ingredient": {"type": "item", "code": "game:clay-*", "name": "type"},
        "pattern": [plate, rims],
        "name": "Pigment palette",
        "output": {"type": "item", "code": "shinobiarts:paintpalette-raw", "stacksize": 1}})
    fills = []
    for p in PIGMENTS:
        for cont, ctype in (("game:bowl-*-fired", "block"), ("game:woodbucket", "block")):
            fills.append({
                "ingredientPattern": "P,D", "width": 1, "height": 2, "shapeless": True,
                "ingredients": {"P": {"type": "item", "code": "shinobiarts:paintpalette-fired"},
                                "D": {"type": ctype, "code": cont}},
                "attributes": {"liquidContainerProps": {"requiresContent": {"type": "item", "code": "game:dye-" + p},
                                                        "requiresLitres": 1}, "saPigment": p},
                "output": {"type": "item", "code": "shinobiarts:paintpalette-fired"}})
    write_json(os.path.join(ROOT, 'recipes', 'grid', 'paintpalette-fill.json'), fills)

    write_json(os.path.join(ROOT, 'shapes', 'item', 'painting', 'fudebrush.json'), brush_shape())
    itex = os.path.join(ROOT, 'textures', 'item', 'painting'); os.makedirs(itex, exist_ok=True)
    h = clay_texture((196, 178, 120), 4, (2, 16))
    for y in (3, 9, 14):
        for x in range(2): h.putpixel((x, y), (150, 132, 80, 255))
    h.save(os.path.join(itex, 'brush-handle.png'))
    t = clay_texture((30, 28, 30), 5, (2, 6))
    for x in range(2): t.putpixel((x, 0), (120, 100, 60, 255))
    t.save(os.path.join(itex, 'brush-tip.png'))
    tex = os.path.join(ROOT, 'textures', 'entity', 'gear')
    clay_texture((236, 232, 222), 1).save(os.path.join(tex, 'claymask-blank.png'))
    clay_texture((150, 112, 96), 2).save(os.path.join(tex, 'claymask-raw.png'))
    clay_texture((200, 196, 186), 3, (2, 2)).save(os.path.join(tex, 'claymask-back.png'))

    # handbook picture: the ten shapes side by side, shaded by thickness
    tiles = []
    for s_, (cells, T) in zip(STYLES, shapes_for_hb):
        sc = 3
        im = Image.new('RGBA', (CW * sc, CH * sc), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        tmax = max(T.max(), 0.01)
        for r in range(CH):
            for c in range(CW):
                if cells[r, c]:
                    v = int(196 + 50 * T[r, c] / tmax)
                    d.rectangle([c * sc, r * sc, c * sc + sc - 1, r * sc + sc - 1], fill=(v, v - 3, v - 10, 255))
        tiles.append(im)
    hb = Image.new('RGBA', (len(tiles) * (CW * 3 + 8), CH * 3), (0, 0, 0, 0))
    for i, t in enumerate(tiles): hb.paste(t, (i * (CW * 3 + 8), 0))
    hb.save(os.path.join(ROOT, 'textures', 'handbook', 'claymask-shapes.png'))

    # handbook picture: the twelve eye hole templates on a faceless mask, in two rows
    fcells = np.array([[ch == '#' for ch in row] for row in cfg["styles"][0]["cells"]])
    sc, per = 3, 6
    ew = Image.new('RGBA', (per * (CW * sc + 8), 2 * (CH * sc + 8)), (0, 0, 0, 0))
    for i, (code, m) in enumerate(eyes):
        im = Image.new('RGBA', (CW * sc, CH * sc), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
        for r in range(CH):
            for c in range(CW):
                if fcells[r, c]:
                    col = (40, 34, 30, 255) if m[r, c] else (236, 232, 222, 255)
                    d.rectangle([c * sc, r * sc, c * sc + sc - 1, r * sc + sc - 1], fill=col)
        ew.paste(im, ((i % per) * (CW * sc + 8), (i // per) * (CH * sc + 8)))
    ew.save(os.path.join(ROOT, 'textures', 'handbook', 'claymask-eyes.png'))

    sheet = Image.new('RGB', (previews[0].width * 5, previews[0].height * 2), (30, 30, 34))
    for i, p in enumerate(previews): sheet.paste(p, ((i % 5) * p.width, (i // 5) * p.height))
    sheet.save(os.path.join(HERE, 'claymask-preview.png'))
    print('\n'.join(report))


if __name__ == '__main__':
    main()
