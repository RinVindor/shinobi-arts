// node tools/analyze-claymask-fit.js [KZ2 KU KD]
// 0.72.0 helper: compares eye-hole placement of the 0.71.0 fit (v1) with a candidate v2 refit (see fit-claymasks.js).
// For every eye template it prints the auto offset and how much of the seraph's two eyes shows through the holes.
const fs = require('fs');
const path = require('path');
const cfg = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'resources', 'assets', 'shinobiarts', 'config', 'claymasks.json'), 'utf8'));
const W = cfg.canvasW, H = cfg.canvasH;
const [KZ2, KU, KD] = process.argv.slice(2).map(Number).concat([1.18, 1.5, 1.0]).slice(0, 3);

const TplSZ = 5.4 / 323, TplSY = 6.4 / 425;
const TplZ = c => 2.5 + (32 + 12.5 * c - 231.5) * TplSZ;
const TplY = r => 5.3 - (-15 + 12.5 * r - 110) * TplSY;
const RowY = TplY(23.5);
const z1 = c => 2.5 + 0.8 * (TplZ(c) - 2.5);
const y1 = r => 2.15 + 0.72 * (TplY(r) - RowY);
const z2 = c => 2.5 + KZ2 * (z1(c) - 2.5);
const y2 = r => { const d = y1(r) - 2.15; return 2.15 + (d > 0 ? KU : KD) * d; };
const eyes = [[0.9, 2.1, 1.75, 2.55], [2.9, 4.1, 1.75, 2.55]];
const eyeArea = 2 * 1.2 * 0.8;

function cover(holes, Z, Y, step, dy) {
  let c = 0;
  for (let r = 0; r < H; r++) for (let x = 0; x < W; x++) {
    if (!holes[r * W + x]) continue;
    const za = Z(x), zb = Z(x + 1), yt = Y(r) + dy * step, yb = Y(r + 1) + dy * step;
    for (const e of eyes) {
      const oz = Math.min(zb, e[1]) - Math.max(za, e[0]), oy = Math.min(yt, e[3]) - Math.max(yb, e[2]);
      if (oz > 0 && oy > 0) c += oz * oy;
    }
  }
  return c / eyeArea;
}
function auto(holes, Z, Y, step) {
  let best = 0, bc = -1;
  for (let k = 0; k <= 12; k++) {
    const dy = Math.floor((k + 1) / 2) * (k % 2 ? 1 : -1);
    const c = cover(holes, Z, Y, step, dy);
    if (c > bc + 1e-6) { bc = c; best = dy; }
  }
  return [best, bc];
}
const step1 = y1(0) - y1(1), step2 = y1(23) - y1(24);   // v2 keeps the 0.71.0 step (lower half is unscaled)
console.log(`v2: KZ2 ${KZ2} KU ${KU} KD ${KD}; step v1 ${step1.toFixed(4)} v2 ${(KD * step2).toFixed(4)}`);
console.log('template'.padEnd(14), 'v1 auto/cover', ' v2 auto/cover', ' v2 with v1 offset');
for (const e of cfg.eyes) {
  const holes = [];
  for (let r = 0; r < H; r++) for (let x = 0; x < W; x++) holes.push(/[LR]/.test((e.cells[r] || '')[x] || '.'));
  const [a1, c1] = auto(holes, z1, y1, step1);
  const [a2, c2] = auto(holes, z2, y2, KD * step2);
  const c21 = cover(holes, z2, y2, KD * step2, a1);
  console.log(e.code.padEnd(14), String(a1).padStart(3), (c1 * 100).toFixed(0).padStart(4) + '%', '   ', String(a2).padStart(3), (c2 * 100).toFixed(0).padStart(4) + '%', '   ', (c21 * 100).toFixed(0).padStart(4) + '%');
}
for (const s of cfg.styles) {
  let top = 99, bot = -1, l = 99, rr = -1;
  s.cells.forEach((row, r) => [...row].forEach((ch, x) => { if (ch === '#') { top = Math.min(top, r); bot = Math.max(bot, r); l = Math.min(l, x); rr = Math.max(rr, x); } }));
  console.log(s.code.padEnd(14), `rows ${top}..${bot} cols ${l}..${rr}`,
    `v1 z ${z1(l).toFixed(2)}..${z1(rr + 1).toFixed(2)} y ${y1(bot + 1).toFixed(2)}..${y1(top).toFixed(2)}`,
    `| v2 z ${z2(l).toFixed(2)}..${z2(rr + 1).toFixed(2)} y ${y2(bot + 1).toFixed(2)}..${y2(top).toFixed(2)}`);
}
