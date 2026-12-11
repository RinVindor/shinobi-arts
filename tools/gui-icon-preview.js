// Inventory icon preview: renders an item's GUI mesh into a 48x48 slot the way the game's
// InventoryItemRenderer.RenderItemstackToGui places it (item: -3,-1 px; size 25.6 = unscaledItemSize),
// and prints the projected bounds, so guiTransforms can be computed instead of guessed.
//
//   node tools/gui-icon-preview.js <spec.json> [outDir]
//
// spec.json: { "seraph": "<path to game shapes/entity/humanoid/seraph.json>",
//              "items": [ { "name": "x", "shape": "<shape.json>", "wearable": true|false,
//                           "gui": { "origin":[x,y,z], "rotation":[x,y,z], "scale": s, "translation":[0,0,0] },
//                           "fit": { "rotation":[x,y,z], "fill": 0.86 } } ] }
// wearable = the mesh is the shape step-parented onto the player (seraph) shape, as
// CollectibleBehaviorWearableAttachment.genFullBodyMesh does for held/inventory/ground meshes.
// With "fit", the script also computes origin (centre of the projected bounds) and scale (largest side = fill * 48 px)
// for that rotation, renders that too and prints a guiTransform block.
const fs = require('fs'), path = require('path'), zlib = require('zlib');
function parse(t){ return Function('"use strict";return (' + t + ')')(); }
function mul(a,b){const r=new Array(16).fill(0);for(let i=0;i<4;i++)for(let j=0;j<4;j++)for(let k=0;k<4;k++)r[i*4+j]+=a[i*4+k]*b[k*4+j];return r;}
function I(){return [1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1];}
function T(x,y,z){const m=I();m[3]=x;m[7]=y;m[11]=z;return m;}
function S(x,y,z){const m=I();m[0]=x;m[5]=y;m[10]=z;return m;}
function RX(d){const a=d*Math.PI/180,c=Math.cos(a),s=Math.sin(a);return [1,0,0,0,0,c,-s,0,0,s,c,0,0,0,0,1];}
function RY(d){const a=d*Math.PI/180,c=Math.cos(a),s=Math.sin(a);return [c,0,s,0,0,1,0,0,-s,0,c,0,0,0,0,1];}
function RZ(d){const a=d*Math.PI/180,c=Math.cos(a),s=Math.sin(a);return [c,-s,0,0,s,c,0,0,0,0,1,0,0,0,0,1];}
function ap(m,p){return [m[0]*p[0]+m[1]*p[1]+m[2]*p[2]+m[3],m[4]*p[0]+m[5]*p[1]+m[6]*p[2]+m[7],m[8]*p[0]+m[9]*p[1]+m[10]*p[2]+m[11]];}
function local(el, parent){
  const o = el.rotationOrigin || [0,0,0];
  let m = mul(parent, T(o[0],o[1],o[2]));
  m = mul(m, RX(el.rotationX||0)); m = mul(m, RY(el.rotationY||0)); m = mul(m, RZ(el.rotationZ||0));
  return mul(m, T(-o[0],-o[1],-o[2]));
}
const spec = JSON.parse(fs.readFileSync(process.argv[2],'utf8'));
const outDir = process.argv[3] || path.dirname(process.argv[2]);
// child-base matrix of every seraph element (what a child / step-child's coordinates are relative to)
const childBase = {};
if (spec.seraph) {
  const ent = parse(fs.readFileSync(spec.seraph,'utf8'));
  (function walk(els, parent){ for (const e of els){ const m = local(e,parent); const cb = mul(m, T(e.from[0],e.from[1],e.from[2])); childBase[e.name] = cb; walk(e.children||[], cb); } })(ent.elements, I());
}
const FACES = { north:[[0,0,0],[1,0,0],[1,1,0],[0,1,0]], south:[[0,0,1],[1,0,1],[1,1,1],[0,1,1]], west:[[0,0,0],[0,0,1],[0,1,1],[0,1,0]],
  east:[[1,0,0],[1,0,1],[1,1,1],[1,1,0]], down:[[0,0,0],[1,0,0],[1,0,1],[0,0,1]], up:[[0,1,0],[1,1,0],[1,1,1],[0,1,1]] };
const PAL = { band:[40,70,170], plate:[175,180,190], handle:[150,100,55], tip:[30,30,30] };
function colorFor(tex, faceName){ const k=(tex||'').replace('#',''); let c = PAL[k] || [200,60,200];
  if (/tip|brush-tip/.test(k)) c = PAL.tip; if (/handle/.test(k)) c = PAL.handle; return c; }
function quads(item){
  const s = parse(fs.readFileSync(item.shape,'utf8')); const out=[]; out.mats={};
  function walk(el, parent){
    const m = local(el, parent); out.mats[el.name]=m;
    for (const [fn, f] of Object.entries(el.faces||{})) {
      if (!f || f.enabled === false) continue;
      const pts = FACES[fn].map(c => ap(m, [c[0]?el.to[0]:el.from[0], c[1]?el.to[1]:el.from[1], c[2]?el.to[2]:el.from[2]].map(v=>v)));
      out.push({ pts: pts.map(p=>p.map(v=>v/16)), col: colorFor(f.texture, fn), el: el.name, face: fn });
    }
    const cm = mul(m, T(el.from[0],el.from[1],el.from[2]));
    for (const c of el.children||[]) walk(c, cm);
  }
  for (const e of s.elements) {
    let base = I();
    if (item.wearable && e.stepParentName) { base = childBase[e.stepParentName]; if (!base) throw new Error('no seraph element ' + e.stepParentName); }
    walk(e, base);
  }
  return out;
}
function guiMatrix(g, size=25.6, posX=24, posY=24, posZ=90){
  const o=g.origin, r=g.rotation, t=g.translation||[0,0,0], sc=g.scale;
  let m = T(posX-3, posY-1, posZ);
  m = mul(m, T(o[0]+t[0], o[1]+t[1], o[2]*size+t[2]));
  m = mul(m, S(size*sc,size*sc,size*sc));
  m = mul(m, RX(r[0])); m = mul(m, RY(r[1])); m = mul(m, RZ(r[2]));
  return mul(m, T(-o[0],-o[1],-o[2]));
}
function bounds(qs, M){ const mn=[1e9,1e9],mx=[-1e9,-1e9]; for(const q of qs) for(const p of q.pts){const s=ap(M,p); for(let i=0;i<2;i++){mn[i]=Math.min(mn[i],s[i]);mx[i]=Math.max(mx[i],s[i]);}} return {mn,mx}; }
function crc32(buf){let c,crc=0xffffffff;for(let n=0;n<buf.length;n++){c=(crc^buf[n])&0xff;for(let k=0;k<8;k++)c=c&1?0xedb88320^(c>>>1):c>>>1;crc=(crc>>>8)^c;}return (crc^0xffffffff)>>>0;}
function png(w,h,rgb){ const raw=Buffer.alloc((w*3+1)*h); for(let y=0;y<h;y++){raw[y*(w*3+1)]=0; rgb.copy(raw,y*(w*3+1)+1,y*w*3,(y+1)*w*3);}
  const chunk=(t,d)=>{const l=Buffer.alloc(4);l.writeUInt32BE(d.length);const td=Buffer.concat([Buffer.from(t),d]);const c=Buffer.alloc(4);c.writeUInt32BE(crc32(td));return Buffer.concat([l,td,c]);};
  const ih=Buffer.alloc(13); ih.writeUInt32BE(w,0); ih.writeUInt32BE(h,4); ih[8]=8; ih[9]=2;
  return Buffer.concat([Buffer.from([137,80,78,71,13,10,26,10]),chunk('IHDR',ih),chunk('IDAT',zlib.deflateSync(raw)),chunk('IEND',Buffer.alloc(0))]); }
// render several panels side by side: each 48x48 slot drawn at 5x with a 16 px margin (so overflow shows, dimmed)
function render(panels, file){
  const Z=5, M=16, P=48+2*M, W=P*panels.length*Z, H=P*Z; const img=Buffer.alloc(W*H*3,0); const zb=new Float32Array(W*H).fill(-1e9);
  panels.forEach((pn, k) => {
    for (let y=0;y<H;y++) for(let x=k*P*Z;x<(k+1)*P*Z;x++){ const sx=x/Z-k*P-M, sy=y/Z-M; const inside=sx>=0&&sx<48&&sy>=0&&sy<48; const v=inside?70:30; const i=(y*W+x)*3; img[i]=img[i+1]=img[i+2]=v; }
    for (const q of pn.qs) {
      const s = q.pts.map(p => ap(pn.M, p)); // screen px (slot space), z larger = nearer
      const e1=[s[1][0]-s[0][0],s[1][1]-s[0][1],s[1][2]-s[0][2]], e2=[s[3][0]-s[0][0],s[3][1]-s[0][1],s[3][2]-s[0][2]];
      const n=[e1[1]*e2[2]-e1[2]*e2[1], e1[2]*e2[0]-e1[0]*e2[2], e1[0]*e2[1]-e1[1]*e2[0]]; const nl=Math.hypot(...n)||1;
      const shade = 0.45 + 0.55*Math.abs(n[2]/nl);
      const xs=s.map(p=>(p[0]+M)*Z+k*P*Z), ys=s.map(p=>(p[1]+M)*Z);
      const x0=Math.max(k*P*Z,Math.floor(Math.min(...xs))), x1=Math.min((k+1)*P*Z-1,Math.ceil(Math.max(...xs))), y0=Math.max(0,Math.floor(Math.min(...ys))), y1=Math.min(H-1,Math.ceil(Math.max(...ys)));
      for (let y=y0;y<=y1;y++) for (let x=x0;x<=x1;x++) {
        // point in convex quad (either winding) + barycentric-ish depth from the two triangles
        const px=x+0.5, py=y+0.5; let z=null;
        for (const tri of [[0,1,2],[0,2,3]]) { const [a,b,c]=tri; const ax=xs[a],ay=ys[a],bx=xs[b],by=ys[b],cx=xs[c],cy=ys[c];
          const d=(by-cy)*(ax-cx)+(cx-bx)*(ay-cy); if (Math.abs(d)<1e-9) continue;
          const l1=((by-cy)*(px-cx)+(cx-bx)*(py-cy))/d, l2=((cy-ay)*(px-cx)+(ax-cx)*(py-cy))/d, l3=1-l1-l2;
          if (l1>=-1e-6&&l2>=-1e-6&&l3>=-1e-6){ z=l1*s[a][2]+l2*s[b][2]+l3*s[c][2]; break; } }
        if (z===null) continue; const i=y*W+x; if (z<=zb[i]) continue; zb[i]=z;
        const sx=(x-k*P*Z)/Z-M, sy=y/Z-M; const dim=(sx>=0&&sx<48&&sy>=0&&sy<48)?1:0.4;
        img[i*3]=q.col[0]*shade*dim; img[i*3+1]=q.col[1]*shade*dim; img[i*3+2]=q.col[2]*shade*dim;
      }
    }
  });
  fs.writeFileSync(file, png(W,H,img));
}
const panels=[]; const results={};
for (const it of spec.items) {
  const qs = quads(it); const row=[];
  if (it.gui) { const M=guiMatrix(it.gui); const b=bounds(qs,M); row.push({qs,M});
    console.log(it.name.padEnd(28),'current  px x', b.mn[0].toFixed(1)+'..'+b.mx[0].toFixed(1), 'y', b.mn[1].toFixed(1)+'..'+b.mx[1].toFixed(1)); }
  if (it.fit) {
    // centre: bounds centre of the 3D mesh, then shift so the projected 2D box is centred on the slot centre
    let rot = it.fit.rotation;
    if (it.fit.face) {
      // rotation that turns the named element's face (e.g. plate west) to the viewer with the element's +Y up on screen,
      // then tilts the view by [pitch, yaw] degrees (fit.view)
      const em = qs.mats[it.fit.face.element]; const dirs={west:[-1,0,0],east:[1,0,0],north:[0,0,-1],south:[0,0,1],up:[0,1,0],down:[0,-1,0]};
      const rv=v=>{const p=ap(em,v),o0=ap(em,[0,0,0]);return p.map((x,i)=>x-o0[i]);};
      const nrm=v=>{const l=Math.hypot(...v);return v.map(x=>x/l);}; const dot=(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2];
      const cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]];
      const n=nrm(rv(dirs[it.fit.face.dir])); let u=rv(it.fit.face.up||[0,1,0]); u=nrm(u.map((x,i)=>x-dot(u,n)*n[i]));
      const mu=u.map(x=>-x); const r=cross(mu,n);
      const R0=[r[0],r[1],r[2],0, mu[0],mu[1],mu[2],0, n[0],n[1],n[2],0, 0,0,0,1];
      const v=it.fit.view||[0,0]; const Rf=mul(mul(RX(v[0]),RY(v[1])),R0);
      const b=Math.asin(Math.max(-1,Math.min(1,Rf[2]))), c=Math.atan2(-Rf[1],Rf[0]), a=Math.atan2(-Rf[6],Rf[10]);
      rot=[a,b,c].map(x=>+(x*180/Math.PI).toFixed(1));
    } const R = mul(mul(RX(rot[0]),RY(rot[1])),RZ(rot[2]));
    const mn=[1e9,1e9,1e9],mx=[-1e9,-1e9,-1e9]; for(const q of qs) for(const p of q.pts) for(let i=0;i<3;i++){mn[i]=Math.min(mn[i],p[i]);mx[i]=Math.max(mx[i],p[i]);}
    let o = mn.map((v,i)=>(v+mx[i])/2);
    // projected extents with unit scale around o
    const proj = p => ap(R, [p[0]-o[0],p[1]-o[1],p[2]-o[2]]);
    let pmn=[1e9,1e9],pmx=[-1e9,-1e9]; for(const q of qs) for(const p of q.pts){const s=proj(p); for(let i=0;i<2;i++){pmn[i]=Math.min(pmn[i],s[i]);pmx[i]=Math.max(pmx[i],s[i]);}}
    const c2=[(pmn[0]+pmx[0])/2,(pmn[1]+pmx[1])/2]; // move origin by R^T * (c2,0)
    const Rt=[R[0],R[4],R[8],0,R[1],R[5],R[9],0,R[2],R[6],R[10],0,0,0,0,1]; const d=ap(Rt,[c2[0],c2[1],0]); o=o.map((v,i)=>v+d[i]);
    const ext=Math.max(pmx[0]-pmn[0],pmx[1]-pmn[1]); const fill=it.fit.fill||0.86;
    // guiMatrix adds origin X/Y unscaled (px) and the item offset (-3,-1): compensate with translation
    let scale = +(fill*48/(25.6*ext)).toFixed(2);
    const g = { origin:o.map(v=>+v.toFixed(3)), rotation:rot, scale, translation:[0,0,0] };
    for (let k=0;k<3;k++){ const b=bounds(qs,guiMatrix(g)); const dx=24-(b.mn[0]+b.mx[0])/2, dy=24-(b.mn[1]+b.mx[1])/2; g.translation=[+(g.translation[0]+dx).toFixed(2), +(g.translation[1]+dy).toFixed(2), 0]; }
    const M=guiMatrix(g); const b=bounds(qs,M); row.push({qs,M});
    console.log(it.name.padEnd(28),'fitted   px x', b.mn[0].toFixed(1)+'..'+b.mx[0].toFixed(1), 'y', b.mn[1].toFixed(1)+'..'+b.mx[1].toFixed(1), JSON.stringify(g));
    results[it.name]=g;
  }
  panels.push(...row);
}
render(panels, path.join(outDir, (spec.out||'gui-preview') + '.png'));
fs.writeFileSync(path.join(outDir, (spec.out||'gui-preview') + '.json'), JSON.stringify(results,null,1));
