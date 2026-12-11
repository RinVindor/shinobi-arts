// node tools/fit-claymasks.js   (from the source root)
//
// Fits the worn clay masks (shapes/entity/gear/claymask/*.json) to the seraph head, in two steps.
// Head-local frame (step parent "Head"): face is -X, head box x 0..5.5, y 0..5, z 0..5 (the head's front face is
// z 0..5 by y 0..5); seraph eyes (face/*.json) y 1.75..2.55, z 0.9..2.1 and 2.9..4.1.
//
// v1 (0.71.0): gen_claymasks.py builds the masks at template scale (6.4 tall x 5.4 wide head units, eye holes 0.6 above
// the seraph's eyes and 2.5 apart instead of 2.0). Every element is scaled about the eye row:
//   z1 = 2.5 + KZ * (z - 2.5)          (eye hole centres, columns ~10.3 / ~21.7, land on the seraph eyes z 1.5 / 3.5)
//   y1 = EYE_Y + KY * (y - Y_ROW)      (canvas row 23.5, the eye row of 10 of the 12 eye templates, lands on y 2.15)
//   x1 = BACK2 + KX * (x - BACK)       (thickness scaled too; back plane just in front of the eyelids at x = -0.1)
// That mask was z 0.33..4.68, y -0.63..3.98: the sides of the head and the forehead showed.
//
// v2 (0.72.0): covers the whole front of the head, same oval, eye holes still on the eyes:
//   z2 = 2.5 + KZ2 * (z1 - 2.5)                       (wider about the face centre: z -0.06..5.07)
//   y2 = EYE_Y + (y1 > EYE_Y ? KU : KD) * (y1 - EYE_Y) (above the eye row taller: top 3.98 -> 4.89; below unchanged,
//                                                      so the chin edge and the offset step (one lower cell) stay)
//   x unchanged (back plane 0.12 in front of the face).
// tools/analyze-claymask-fit.js compares eye coverage of v1 and v2 for every eye template.
//
// Only the geometry changes: UVs and the 32 x 44 canvas are untouched, so paint, eye holes and the raw shapes
// (shapes/item/claymask-raw, used on the ground) still match. The same numbers are in ClayMaskData.cs (Fit*), which
// the eye picker uses to draw the wearer's face behind the mask, and the offset step: change both together.
// Also drops leftover strap elements (removed in 0.69.0; gen_claymasks.py still writes them).
// Idempotent: "saFit" in the editor block records the steps done (v1 / v2). Run it after gen_claymasks.py.
const fs = require('fs');
const path = require('path');

const KZ = 0.8, KY = 0.72, KX = 0.8;
const EYE_Y = 2.15;
const SY = 6.4 / 425.0;
const Y_ROW = 5.3 - ((-15 + 12.5 * 23.5) - 110) * SY;   // gen_claymasks y_of() of canvas row 23.5 (= 2.7588)
const BACK = -0.1, BACK2 = -0.12;
const FIT1 = `v1 kz${KZ} ky${KY} kx${KX}`;
const KZ2 = 1.18, KU = 1.5, KD = 1.0;
const FIT2 = `v2 kz${KZ2} ku${KU} kd${KD}`;

const r4 = v => Math.round(v * 10000) / 10000;
const dir = path.join(__dirname, '..', 'resources', 'assets', 'shinobiarts', 'shapes', 'entity', 'gear', 'claymask');
for (const f of fs.readdirSync(dir).filter(f => f.endsWith('.json'))) {
  const file = path.join(dir, f);
  const s = JSON.parse(fs.readFileSync(file, 'utf8'));
  s.editor = s.editor || {};
  const done = s.editor.saFit || '';
  const v1 = !done.includes('v1'), v2 = !done.includes('v2');
  if (!v1 && !v2) { console.log(f.padEnd(18), 'already fitted (' + done + ')'); continue; }
  let n = 0, dropped = 0;
  for (const root of s.elements) {
    if (!root.stepParentName) continue;
    const before = (root.children || []).length;
    root.children = (root.children || []).filter(c => !/^strap/i.test(c.name || ''));
    dropped += before - root.children.length;
    for (const el of root.children) {
      // children of the root are mask cells: plain boxes in head-local units (no rotation, no grandchildren)
      if (el.children && el.children.length) throw new Error(f + ': ' + el.name + ' has children');
      if (el.rotationX || el.rotationY || el.rotationZ) throw new Error(f + ': ' + el.name + ' is rotated');
      for (const p of [el.from, el.to]) {
        if (v1) {
          p[0] = r4(BACK2 + KX * (p[0] - BACK));
          p[1] = r4(EYE_Y + KY * (p[1] - Y_ROW));
          p[2] = r4(2.5 + KZ * (p[2] - 2.5));
        }
        if (v2) {
          const d = p[1] - EYE_Y;
          p[1] = r4(EYE_Y + (d > 0 ? KU : KD) * d);
          p[2] = r4(2.5 + KZ2 * (p[2] - 2.5));
        }
      }
      n++;
    }
  }
  if (s.textures) delete s.textures.strap;
  if (s.textureSizes) delete s.textureSizes.strap;
  s.editor.saFit = [done || (v1 ? FIT1 : ''), v2 ? FIT2 : ''].filter(Boolean).join('; ');
  fs.writeFileSync(file, JSON.stringify(s, null, '\t') + '\n');
  console.log(f.padEnd(18), 'fitted', n, 'elements (' + s.editor.saFit + ')' + (dropped ? ', dropped ' + dropped + ' strap elements' : ''));
}
