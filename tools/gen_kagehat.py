#!/usr/bin/env python3
"""Generates the Kage hat shape (0.62.0) and its default textures.
Run from the source root: python3 tools/gen_kagehat.py
Head-local frame (step parent "Head"): face is -X (west), head box 5.5 x 5 x 5.
Texture art at runtime is drawn by KageHatArt.cs; the PNGs here are only the
fallback for a hat whose colour/symbol textures are not ready yet."""
import json, math, os, random
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'resources', 'assets', 'shinobiarts')
SHAPE = os.path.join(ROOT, 'shapes', 'entity', 'clothing', 'kagehat.json')
TEX = os.path.join(ROOT, 'textures', 'entity', 'clothing')

CX, CZ = 2.75, 2.5       # head centre
A = 6.0                  # half base of the pyramid
YB = 4.2                 # brim height
S = 7.5                  # slant length (apex right above the head centre)
TH = math.degrees(math.atan2(math.sqrt(S*S - A*A), A))   # angle above horizontal (36.87)
TILT = 90 - TH                                           # 53.13 from vertical
FW, FH = 72, 45          # face texture size (px) = uv units
D = 3.4                  # veil distance from head centre
VTOP = YB + 0.6
VLEN = 9.4
VW, VH = 32, 40          # veil texture uv size

def r(x): return round(x, 3)

def face(tex, w, h, extra=None):
    f = {"texture": "#" + tex, "uv": [0, 0, w, h]}
    if extra: f.update(extra)
    return f

def cone_plane(name, side):
    # side: W (front), E, N, S
    if side in ('W', 'E'):
        x = CX - A if side == 'W' else CX + A
        el = {"name": name, "from": [r(x), YB, r(CZ - A)], "to": [r(x), r(YB + S), r(CZ + A)],
              "rotationOrigin": [r(x), YB, CZ], "rotationZ": r(-TILT if side == 'W' else TILT)}
        outer, inner = ('west', 'east') if side == 'W' else ('east', 'west')
    else:
        z = CZ - A if side == 'N' else CZ + A
        el = {"name": name, "from": [r(CX - A), YB, r(z)], "to": [r(CX + A), r(YB + S), r(z)],
              "rotationOrigin": [CX, YB, r(z)], "rotationX": r(TILT if side == 'N' else -TILT)}
        outer, inner = ('north', 'south') if side == 'N' else ('south', 'north')
    # One face only: entity gear renders both sides of a face, so a second face on the same zero-thickness
    # plane z-fights with it (it used to flicker between the outside and the lining).
    el["faces"] = {outer: face('kagepanel' if side == 'W' else 'kagecone', FW, FH)}
    return el

CLIP_L = 1.3    # length of each half of a clip, from the seam
CLIP_W = 0.35   # width
CLIP_T = 0.3    # thickness (how far it stands off the cloth)
CLIP_ANG = -38.7  # turns each half to run square across the seam

def _clip_faces():
    return {k: {"texture": "#kageclip", "uv": [0, 0, 4, 4]} for k in ("north", "east", "south", "west", "up", "down")}

def clip_front(name, y0):
    """Half of a clip lying flat on the front face (plane-local: y along the slant, z across, outside = -x).
    Starts just past the right-hand seam and runs inward, square to the seam."""
    z0 = 2 * A - (A / S) * y0          # the seam at this slant height
    return {"name": name, "from": [-CLIP_T, r(y0 - CLIP_W / 2), r(z0 - CLIP_L)], "to": [0.0, r(y0 + CLIP_W / 2), r(z0 + 0.15)],
            "rotationOrigin": [0.0, r(y0), r(z0)], "rotationX": CLIP_ANG, "faces": _clip_faces()}

def clip_side(name, y0):
    """The other half, folded over the seam onto the right-hand face (plane-local: x along the base, y along the
    slant, outside = +z). Same seam point, runs inward square to the seam."""
    x0 = (A / S) * y0
    return {"name": name, "from": [r(x0 - 0.15), r(y0 - CLIP_W / 2), 0.0], "to": [r(x0 + CLIP_L), r(y0 + CLIP_W / 2), CLIP_T],
            "rotationOrigin": [r(x0), r(y0), 0.0], "rotationZ": CLIP_ANG, "faces": _clip_faces()}

def veil(name, kind):
    y0 = r(VTOP - VLEN)
    if kind == 'back':
        x = CX + D
        el = {"name": name, "from": [r(x), y0, r(CZ - D)], "to": [r(x), VTOP, r(CZ + D)],
              "rotationOrigin": [r(x), VTOP, CZ], "rotationZ": 6.0}
        el["faces"] = {"east": face('kageveil', VW, VH)}
    else:
        z = CZ - D if kind == 'north' else CZ + D
        el = {"name": name, "from": [r(CX - D - 0.6), y0, r(z)], "to": [r(CX + D), VTOP, r(z)],
              "rotationOrigin": [CX, VTOP, r(z)], "rotationX": 6.0 if kind == 'north' else -6.0}
        el["faces"] = {("north" if kind == 'north' else "south"): face('kageveil', VW, VH)}
    return el

def shape():
    front = cone_plane('ConeFront', 'W')
    # clips: flat staples folded over the right-hand seam (viewer's right = +z), like joinery
    front["children"] = [clip_front('Clip1Front', 4.0), clip_front('Clip2Front', 2.9)]
    right = cone_plane('ConeRight', 'S')
    right["children"] = [clip_side('Clip1Side', 4.0), clip_side('Clip2Side', 2.9)]
    root = {"name": "kagehat", "stepParentName": "Head", "from": [0, 0, 0], "to": [5.5, 5.0, 5.0],
            "rotationOrigin": [2.75, 2.5, 2.5], "faces": {},
            "children": [front, cone_plane('ConeBack', 'E'), cone_plane('ConeLeft', 'N'), right,
                         veil('VeilBack', 'back'), veil('VeilLeft', 'north'), veil('VeilRight', 'south')]}
    return {"editor": {"backDropShape": "entity/humanoid/seraph-hairless", "allAngles": False, "entityTextureMode": False},
            "textureWidth": 16, "textureHeight": 16,
            "textureSizes": {"kagecone": [FW, FH], "kagepanel": [FW, FH],
                             "kageveil": [VW, VH], "kageclip": [4, 4]},
            "textures": {"kagecone": "shinobiarts:entity/clothing/kagehat-cone",
                         "kagepanel": "shinobiarts:entity/clothing/kagehat-panel",
                         "kageveil": "shinobiarts:entity/clothing/kagehat-veil",
                         "kageclip": "shinobiarts:entity/clothing/kagehat-clip"},
            "elements": [root]}

def in_face(x, y):
    hw = 36.0 * (y + 0.5) / 45.0
    return abs(x + 0.5 - 36.0) <= hw

def textures():
    rnd = random.Random(7)
    red = (159, 73, 59)
    cone = Image.new('RGBA', (FW, FH), (0, 0, 0, 0))
    lining = Image.new('RGBA', (FW, FH), (0, 0, 0, 0))
    panel = Image.new('RGBA', (FW, FH), (0, 0, 0, 0))
    for y in range(FH):
        for x in range(FW):
            if not in_face(x, y): continue
            n = rnd.randint(-6, 6)
            if y >= 42: c = (226 + n, 226 + n, 222 + n)
            else: c = tuple(max(0, min(255, v + n)) for v in red)
            cone.putpixel((x, y), c + (255,))
            panel.putpixel((x, y), c + (255,))
            lining.putpixel((x, y), (196 + n, 194 + n, 188 + n, 255))
            if 14 <= y < 42 and abs(x + 0.5 - 36) <= 24.0 * (y - 14 + 0.5) / 28.0:
                panel.putpixel((x, y), (236 + n // 2, 236 + n // 2, 233 + n // 2, 255))
    veil = Image.new('RGBA', (VW, VH), (0, 0, 0, 0))
    for x in range(VW):
        bottom = VH - 1 - int(2.2 + 2.0 * math.sin(x * 0.55) + 1.0 * math.sin(x * 1.7))
        fold = 0.5 + 0.5 * math.cos(x * 0.8)
        for y in range(VH):
            if y > bottom: continue
            v = int(232 - 18 * fold * (0.3 + 0.7 * y / VH) + rnd.randint(-3, 3))
            veil.putpixel((x, y), (v, v, v + 2, 255))
    clipimg = Image.new('RGBA', (4, 4), (150, 150, 155, 255))
    for i in range(4): clipimg.putpixel((i, 0), (190, 190, 195, 255)); clipimg.putpixel((i, 3), (110, 110, 115, 255))
    cone.save(os.path.join(TEX, 'kagehat-cone.png'))
    panel.save(os.path.join(TEX, 'kagehat-panel.png'))
    veil.save(os.path.join(TEX, 'kagehat-veil.png'))
    clipimg.save(os.path.join(TEX, 'kagehat-clip.png'))

if __name__ == '__main__':
    os.makedirs(os.path.dirname(SHAPE), exist_ok=True)
    with open(SHAPE, 'w') as f: json.dump(shape(), f, indent=1)
    textures()
    print('ok', SHAPE)
