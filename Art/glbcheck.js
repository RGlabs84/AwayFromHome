// GLB verifier for Meshy output, per .agents/skills/meshy/SKILL.md:
// parse the JSON chunk for counts/bounds, then rasterise the triangles with a
// barycentric point-in-triangle test. A bounding-box fill over-reports coverage
// and would hide a missing hole, so it is deliberately not used.
const fs = require('fs');
const file = process.argv[2];
const buf = fs.readFileSync(file);

if (buf.readUInt32LE(0) !== 0x46546c67) throw new Error('not a GLB');
let off = 12, json = null, bin = null;
while (off < buf.length) {
  const len = buf.readUInt32LE(off), type = buf.readUInt32LE(off + 4);
  const data = buf.slice(off + 8, off + 8 + len);
  if (type === 0x4e4f534a) json = JSON.parse(data.toString('utf8'));
  else if (type === 0x004e4942) bin = data;
  off += 8 + len + ((4 - (len % 4)) % 4);
}

const CT = { 5120: [Int8Array, 1], 5121: [Uint8Array, 1], 5122: [Int16Array, 2],
             5123: [Uint16Array, 2], 5125: [Uint32Array, 4], 5126: [Float32Array, 4] };
const NC = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT4: 16 };

function read(ai) {
  const a = json.accessors[ai];
  const bv = json.bufferViews[a.bufferView];
  const [Arr, sz] = CT[a.componentType];
  const nc = NC[a.type];
  const base = (bv.byteOffset || 0) + (a.byteOffset || 0);
  const stride = bv.byteStride || sz * nc;
  const out = [];
  for (let i = 0; i < a.count; i++) {
    const o = base + i * stride;
    const v = [];
    for (let c = 0; c < nc; c++) {
      // Copy into an aligned buffer: byteStride can put a float on a non-multiple-of-4
      // offset, which a direct TypedArray view would refuse to read.
      const tmp = Buffer.alloc(sz);
      bin.copy(tmp, 0, o + c * sz, o + c * sz + sz);
      v.push(new Arr(tmp.buffer)[0]);
    }
    out.push(nc === 1 ? v[0] : v);
  }
  return out;
}

let V = [], T = [];
for (const m of json.meshes || []) {
  for (const p of m.primitives) {
    const base = V.length;
    const pos = read(p.attributes.POSITION);
    V = V.concat(pos);
    if (p.indices !== undefined) {
      const idx = read(p.indices);
      for (let i = 0; i < idx.length; i += 3) T.push([base + idx[i], base + idx[i + 1], base + idx[i + 2]]);
    } else {
      for (let i = 0; i < pos.length; i += 3) T.push([base + i, base + i + 1, base + i + 2]);
    }
  }
}

const mn = [Infinity, Infinity, Infinity], mx = [-Infinity, -Infinity, -Infinity];
for (const v of V) for (let i = 0; i < 3; i++) { if (v[i] < mn[i]) mn[i] = v[i]; if (v[i] > mx[i]) mx[i] = v[i]; }
const dim = [0, 1, 2].map(i => mx[i] - mn[i]);
const axis = 'XYZ';
const up = dim.indexOf(Math.max(...dim));

console.log(`file       : ${file.split(/[\\/]/).pop()}  (${(buf.length/1024).toFixed(0)} KB)`);
console.log(`meshes     : ${(json.meshes||[]).length}   primitives: ${(json.meshes||[]).reduce((a,m)=>a+m.primitives.length,0)}`);
console.log(`vertices   : ${V.length}`);
console.log(`triangles  : ${T.length}`);
console.log(`materials  : ${(json.materials||[]).length}   images: ${(json.images||[]).length}   uvs: ${json.meshes?.[0]?.primitives?.[0]?.attributes?.TEXCOORD_0 !== undefined ? 'yes' : 'NO'}`);
console.log(`bounds min : ${mn.map(n=>n.toFixed(3)).join(', ')}`);
console.log(`bounds max : ${mx.map(n=>n.toFixed(3)).join(', ')}`);
console.log(`dimensions : X=${dim[0].toFixed(3)}  Y=${dim[1].toFixed(3)}  Z=${dim[2].toFixed(3)}`);
console.log(`longest    : ${axis[up]}  -> treat as UP for an upright asset`);

// --- silhouette, barycentric ---
function view(hAx, vAx, label, W = 62, H = 30) {
  const grid = Array.from({ length: H }, () => new Array(W).fill(0));
  const h0 = mn[hAx], h1 = mx[hAx], v0 = mn[vAx], v1 = mx[vAx];
  const sx = (W - 1) / (h1 - h0 || 1), sy = (H - 1) / (v1 - v0 || 1);
  for (const t of T) {
    const p = t.map(i => [(V[i][hAx] - h0) * sx, (V[i][vAx] - v0) * sy]);
    const minX = Math.max(0, Math.floor(Math.min(p[0][0], p[1][0], p[2][0])));
    const maxX = Math.min(W - 1, Math.ceil(Math.max(p[0][0], p[1][0], p[2][0])));
    const minY = Math.max(0, Math.floor(Math.min(p[0][1], p[1][1], p[2][1])));
    const maxY = Math.min(H - 1, Math.ceil(Math.max(p[0][1], p[1][1], p[2][1])));
    const d = (p[1][1]-p[2][1])*(p[0][0]-p[2][0]) + (p[2][0]-p[1][0])*(p[0][1]-p[2][1]);
    if (Math.abs(d) < 1e-12) continue;
    for (let y = minY; y <= maxY; y++) for (let x = minX; x <= maxX; x++) {
      const px = x + 0.5, py = y + 0.5;
      const a = ((p[1][1]-p[2][1])*(px-p[2][0]) + (p[2][0]-p[1][0])*(py-p[2][1])) / d;
      const b = ((p[2][1]-p[0][1])*(px-p[2][0]) + (p[0][0]-p[2][0])*(py-p[2][1])) / d;
      const c = 1 - a - b;
      if (a >= -0.02 && b >= -0.02 && c >= -0.02) grid[y][x]++;
    }
  }
  let filled = 0;
  console.log(`\n--- ${label} (${axis[hAx]} horizontal, ${axis[vAx]} vertical, up is top) ---`);
  for (let y = H - 1; y >= 0; y--) {
    console.log('|' + grid[y].map(n => { if (n) filled++; return n === 0 ? ' ' : n < 3 ? '.' : n < 8 ? 'o' : '#'; }).join('') + '|');
  }
  console.log(`coverage: ${(100 * filled / (W * H)).toFixed(1)}% of the frame`);
}

const others = [0, 1, 2].filter(i => i !== up);
view(others[0], up, 'FRONT');
view(others[1], up, 'SIDE');
