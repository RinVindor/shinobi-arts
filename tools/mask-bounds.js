// node attach.js <entityShape.json> <maskShape.json>... : bounds of mask elements when step-parented to the entity's Head (block units)
const fs = require('fs');
function parse(t){ return Function('"use strict";return (' + t + ')')(); }
function mul(a,b){const r=new Array(16).fill(0);for(let i=0;i<4;i++)for(let j=0;j<4;j++)for(let k=0;k<4;k++)r[i*4+j]+=a[i*4+k]*b[k*4+j];return r;}
function I(){return [1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1];}
function T(x,y,z){const m=I();m[3]=x;m[7]=y;m[11]=z;return m;}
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
const ent = parse(fs.readFileSync(process.argv[2],'utf8'));
let headM=null, headEl=null;
(function find(els, parent){ for (const e of els){ const m = local(e,parent); if (e.name==='head'||e.name==='Head'){headM=m;headEl=e;} find(e.children||[], mul(m, T(e.from[0],e.from[1],e.from[2]))); } })(ent.elements, I());
console.log('head from', headEl.from, 'to', headEl.to, 'rotOrigin', headEl.rotationOrigin, 'rot', headEl.rotationX||0, headEl.rotationY||0, headEl.rotationZ||0);
const headChildBase = mul(headM, T(headEl.from[0],headEl.from[1],headEl.from[2]));
// head element bounds
{const mn=[1e9,1e9,1e9],mx=[-1e9,-1e9,-1e9];for(const x of [headEl.from[0],headEl.to[0]])for(const y of [headEl.from[1],headEl.to[1]])for(const z of [headEl.from[2],headEl.to[2]]){const p=ap(headM,[x,y,z]);for(let i=0;i<3;i++){mn[i]=Math.min(mn[i],p[i]);mx[i]=Math.max(mx[i],p[i]);}}
 console.log('head cube blocks min', mn.map(v=>(v/16).toFixed(3)).join(','), 'max', mx.map(v=>(v/16).toFixed(3)).join(','));}
const all=[[1e9,1e9,1e9],[-1e9,-1e9,-1e9]];
for (const f of process.argv.slice(3)) {
  const s = parse(fs.readFileSync(f,'utf8'));
  const mn=[1e9,1e9,1e9], mx=[-1e9,-1e9,-1e9];
  function walk(el, parent){
    const m = local(el, parent);
    if (el.faces && Object.keys(el.faces).length) for (const x of [el.from[0],el.to[0]]) for (const y of [el.from[1],el.to[1]]) for (const z of [el.from[2],el.to[2]]) {
      const p = ap(m,[x,y,z]); for(let i=0;i<3;i++){mn[i]=Math.min(mn[i],p[i]);mx[i]=Math.max(mx[i],p[i]);}
    }
    const cm = mul(m, T(el.from[0],el.from[1],el.from[2]));
    for (const c of el.children||[]) walk(c, cm);
  }
  for (const e of s.elements) {
    // top-level elements with stepParentName are attached to the head: their coords are relative to the head's from
    for (const c of [e]) walk(c, e.stepParentName ? headChildBase : I());
  }
  for(let i=0;i<3;i++){all[0][i]=Math.min(all[0][i],mn[i]);all[1][i]=Math.max(all[1][i],mx[i]);}
  const r=v=>v.map(x=>(x/16).toFixed(3)).join(',');
  console.log(f.split(/[\\/]/).pop().padEnd(18), 'min', r(mn), 'max', r(mx), 'center', r(mn.map((v,i)=>(v+mx[i])/2)));
}
const r=v=>v.map(x=>(x/16).toFixed(3)).join(',');
console.log('ALL'.padEnd(18), 'min', r(all[0]), 'max', r(all[1]), 'center', r(all[0].map((v,i)=>(v+all[1][i])/2)), 'size', r(all[0].map((v,i)=>all[1][i]-v)));
