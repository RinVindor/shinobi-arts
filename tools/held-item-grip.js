// Held-item grip check: which shape point (px) lands on the seraph hand anchor for a tpHandTransform,
// and where the given shape axis points (anchor frame ~ world: -x forward, +y up, -z = player's right).
// Mirrors EntityShapeRenderer.LoadHeldItemModelMatrix (1.22.7 and 1.23.0-pre3): T(o) S(s) T(t) R(rot + AP(0,-180,0)) T(-o).
// Usage: node tools/held-item-grip.js   (edit the info(...) lines at the bottom)
const d=Math.PI/180;
const RX=a=>{a*=d;const c=Math.cos(a),s=Math.sin(a);return[[1,0,0],[0,c,-s],[0,s,c]]};
const RY=a=>{a*=d;const c=Math.cos(a),s=Math.sin(a);return[[c,0,s],[0,1,0],[-s,0,c]]};
const RZ=a=>{a*=d;const c=Math.cos(a),s=Math.sin(a);return[[c,-s,0],[s,c,0],[0,0,1]]};
const mm=(A,B)=>A.map((r,i)=>B[0].map((_,j)=>r.reduce((t,_,k)=>t+A[i][k]*B[k][j],0)));
const mv=(A,v)=>A.map(r=>r[0]*v[0]+r[1]*v[1]+r[2]*v[2]);
const tr=A=>A[0].map((_,j)=>A.map(r=>r[j]));
const f=v=>v.map(x=>+x.toFixed(3)).join(',');
function R(rot){return mm(mm(RX(rot[0]),RY(rot[1]-180)),RZ(rot[2]));}
function info(name,t,rot,o,s,axis){const Rm=R(rot);const v=o.map((x,i)=>x/s+t[i]);const pg=o.map((x,i)=>x-mv(tr(Rm),v)[i]);
 const q=p=>o.map((x,i)=>x+s*t[i]+s*mv(Rm,p.map((y,k)=>y-o[k]))[i]);
 console.log(name.padEnd(14),'grip(px)',f(pg.map(x=>x*16)),' axis dir',f(mv(Rm,axis)));return q;}
module.exports={info,R,mv,tr};
if(require.main===module){
info('chisel',[-0.5599,0.04,-0.65],[-3,0,-170],[0.5,0,0.5],0.76,[1,0,0]);
info('solderingiron',[-0.78,-0.09,-0.67],[9,-1,-16],[0.5,0,0.5],0.76,[1,0,0]);
info('stick',[-1.22,0.06,-0.89],[-6,30,18],[0.5,0,0.5],0.59,[1,0,0]);
info('quill',[-0.91,-0.18,-0.73],[-3,1,-22],[0.5,0.2,0.5],0.7,[0,1,0]);
info('brush-0.75.1',[-0.9,-0.15,-0.6],[0,0,-20],[0.5,0.2,0.5],0.8,[0,1,0]);
info('brush-0.75.2',[-0.769,-0.385,-0.769],[0,0,-35],[0.5,0.25,0.5],0.65,[0,1,0]);
}
