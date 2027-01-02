// Trees, cars and people.
import * as THREE from 'three';
import { BLOCK, PITCH, STREET, WALK } from './town.js';

const TAU = Math.PI * 2;
function rng(seed) { return () => { seed = seed + 0x6d2b79f5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }

function merged(parts) {
  const place = [], normal = [], color = [], uv = [], index = [];
  for (const { shape, paint, at } of parts) {
    if (at) shape.applyMatrix4(at);
    const start = place.length / 3, p = shape.attributes.position, n = shape.attributes.normal, u = shape.attributes.uv, c = new THREE.Color(paint ?? '#ffffff');
    for (let i = 0; i < p.count; i++) { place.push(p.getX(i), p.getY(i), p.getZ(i)); normal.push(n.getX(i), n.getY(i), n.getZ(i)); uv.push(u ? u.getX(i) : 0, u ? u.getY(i) : 0); color.push(c.r, c.g, c.b); }
    if (shape.index) for (const i of shape.index.array) index.push(start + i); else for (let i = 0; i < p.count; i++) index.push(start + i);
  }
  const all = new THREE.BufferGeometry();
  all.setAttribute('position', new THREE.Float32BufferAttribute(place, 3)); all.setAttribute('normal', new THREE.Float32BufferAttribute(normal, 3)); all.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2)); all.setAttribute('color', new THREE.Float32BufferAttribute(color, 3)); all.setIndex(index);
  return all;
}
const moved = (x, y, z, rx = 0, ry = 0, rz = 0) => new THREE.Matrix4().compose(new THREE.Vector3(x, y, z), new THREE.Quaternion().setFromEuler(new THREE.Euler(rx, ry, rz)), new THREE.Vector3(1, 1, 1));

function crowd(shape, material, most, scene) {
  const mesh = new THREE.InstancedMesh(shape, material, most);
  mesh.castShadow = true; mesh.receiveShadow = true; mesh.frustumCulled = false; mesh.count = 0; scene.add(mesh);
  return mesh;
}

// ---- Trees ----

function leafPicture() {
  const canvas = document.createElement('canvas'), size = canvas.width = canvas.height = 256, g = canvas.getContext('2d'), random = rng(5);
  for (let i = 0; i < 620; i++) {
    const a = random() * TAU, r = Math.sqrt(random()) * 104, x = size / 2 + Math.cos(a) * r, y = size / 2 + Math.sin(a) * r, light = 120 + random() * 110;
    g.save(); g.translate(x, y); g.rotate(random() * TAU); g.fillStyle = `rgb(${light * .92},${light},${light * .8})`;
    g.beginPath(); g.moveTo(-8, 0); g.quadraticCurveTo(0, -6, 8, 0); g.quadraticCurveTo(0, 6, -8, 0); g.fill(); g.restore();
  }
  const map = new THREE.CanvasTexture(canvas); map.colorSpace = THREE.SRGBColorSpace; map.anisotropy = 4;
  return map;
}

export class Trees {
  constructor(scene) {
    const leaf = new THREE.MeshLambertMaterial({ map: leafPicture(), alphaTest: .45, side: THREE.DoubleSide, color: '#93b064' }), bark = new THREE.MeshLambertMaterial({ color: '#4a3a2d' });
    this.kinds = [1, 2, 3].map(seed => {
      const random = rng(seed * 77), place = [], normal = [], uv = [], index = [], blobs = Array.from({ length: 9 }, () => [(random() - .5) * 2.1, 3.3 + random() * 2.1, (random() - .5) * 2.1, 1.05 + random() * .55]);
      for (const [x, y, z, r] of blobs) for (let i = 0; i < 15; i++) {
        const out = new THREE.Vector3(random() - .5, random() - .42, random() - .5).normalize(), mid = out.clone().multiplyScalar(r * (.55 + random() * .4)).add(new THREE.Vector3(x, y, z)), q = new THREE.Quaternion().setFromEuler(new THREE.Euler(random() * 6, random() * 6, random() * 6)), half = .5 + random() * .28, from = place.length / 3;
        const shade = mid.clone().sub(new THREE.Vector3(0, 3.7, 0)).normalize();
        for (const [u, v] of [[0, 0], [1, 0], [1, 1], [0, 1]]) { const p = new THREE.Vector3((u * 2 - 1) * half, (v * 2 - 1) * half, 0).applyQuaternion(q).add(mid); place.push(p.x, p.y, p.z); normal.push(shade.x, shade.y, shade.z); uv.push(u, v); }
        index.push(from, from + 1, from + 2, from, from + 2, from + 3);
      }
      const crown = new THREE.BufferGeometry(); crown.setAttribute('position', new THREE.Float32BufferAttribute(place, 3)); crown.setAttribute('normal', new THREE.Float32BufferAttribute(normal, 3)); crown.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2)); crown.setIndex(index);
      const limbs = [{ shape: new THREE.CylinderGeometry(.1, .17, 3.2, 9), at: moved(0, 1.6, 0) }];
      for (let i = 0; i < 4; i++) limbs.push({ shape: new THREE.CylinderGeometry(.035, .085, 1.9, 6).translate(0, .95, 0), at: moved(0, 2.5 + i * .16, 0, 0, i * 1.7, .55) });
      return { crown: crowd(crown, leaf, 400, scene), trunk: crowd(merged(limbs), bark, 400, scene) };
    });
  }
  show(trees) {
    const m = new THREE.Matrix4(), q = new THREE.Quaternion(), up = new THREE.Vector3(0, 1, 0);
    for (const kind of this.kinds) kind.crown.count = kind.trunk.count = 0;
    for (const [x, y, z, wide, high, angle] of trees) {
      const kind = this.kinds[Math.floor(Math.abs(x * 7.3 + y * 3.1)) % 3]; if (kind.crown.count >= 400) continue;
      m.compose(new THREE.Vector3(x, z, -y), q.setFromAxisAngle(up, angle), new THREE.Vector3(wide, high, wide));
      kind.crown.setMatrixAt(kind.crown.count++, m); kind.trunk.setMatrixAt(kind.trunk.count++, m);
    }
    for (const { crown, trunk } of this.kinds) crown.instanceMatrix.needsUpdate = trunk.instanceMatrix.needsUpdate = true;
  }
}

// ---- Cars ----

const PAINTS = ['#15171a', '#c9ccce', '#8b9198', '#22364f', '#5c1f22', '#e4e3df'];

/** A body from cross sections: at each place along the car half its width, its lower and its upper edge. */
function hull(sections, round) {
  const place = [], index = [], ring = 28;
  sections.forEach(([x, half, low, high]) => {
    for (let i = 0; i < ring; i++) {
      const a = i / ring * TAU, c = Math.cos(a), s = Math.sin(a), power = 2 / round, mid = (low + high) / 2;
      place.push(x, mid + Math.sign(s) * Math.abs(s) ** power * (high - low) / 2, Math.sign(c) * Math.abs(c) ** power * half);
    }
  });
  for (let s = 0; s + 1 < sections.length; s++) for (let i = 0; i < ring; i++) { const a = s * ring + i, b = s * ring + (i + 1) % ring; index.push(a, b, a + ring, b, b + ring, a + ring); }
  for (const [start, flip] of [[0, true], [(sections.length - 1) * ring, false]]) for (let i = 1; i + 1 < ring; i++) flip ? index.push(start, start + i + 1, start + i) : index.push(start, start + i, start + i + 1);
  const shape = new THREE.BufferGeometry(); shape.setAttribute('position', new THREE.Float32BufferAttribute(place, 3)); shape.setIndex(index); shape.computeVertexNormals();
  return shape;
}

export class Cars {
  constructor(scene) {
    const body = hull([[-2.3, .7, .42, .8], [-2.27, .78, .34, .9], [-2.18, .84, .27, .97], [-1.95, .885, .22, 1], [-1.4, .905, .2, 1.005], [-.6, .91, .2, .98], [.3, .91, .2, .96], [1, .905, .2, .94], [1.6, .89, .21, .89], [1.98, .86, .23, .83], [2.18, .81, .26, .77], [2.27, .74, .32, .7], [2.3, .66, .38, .62]], 7);
    const cabin = hull([[-1.85, .7, .9, .98], [-1.6, .74, .88, 1.08], [-1.3, .735, .88, 1.22], [-1.0, .71, .88, 1.345], [-.7, .69, .88, 1.41], [-.3, .68, .88, 1.44], [.05, .68, .88, 1.435], [.35, .69, .88, 1.38], [.65, .71, .88, 1.25], [.95, .735, .87, 1.09], [1.25, .75, .85, .93]], 6);
    const roof = hull([[-1.0, .62, 1.33, 1.365], [-.7, .645, 1.36, 1.43], [-.3, .65, 1.38, 1.462], [.05, .65, 1.38, 1.457], [.36, .63, 1.33, 1.395]], 6);
    const wheels = [], lights = [];
    for (const x of [-1.38, 1.4]) for (const z of [-.76, .76]) {
      wheels.push({ shape: new THREE.CylinderGeometry(.33, .33, .22, 20), paint: '#08090a', at: moved(x, .33, z, Math.PI / 2) }, { shape: new THREE.CylinderGeometry(.21, .21, .235, 14), paint: '#8d9298', at: moved(x, .33, z, Math.PI / 2) });
      if (x < 0) lights.push({ shape: new THREE.BoxGeometry(.1, .1, .36), paint: '#a01512', at: moved(-2.2, .72, z * .74) }); else lights.push({ shape: new THREE.BoxGeometry(.12, .1, .32), paint: '#ffe6bd', at: moved(2.17, .62, z * .72) });
    }
    const paint = new THREE.MeshStandardMaterial({ roughness: .28, metalness: .35 }), glass = new THREE.MeshStandardMaterial({ color: '#0a1016', roughness: .07 }), rubber = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: .6 }), lamp = new THREE.MeshBasicMaterial({ vertexColors: true });
    this.parts = [crowd(merged([{ shape: body }, { shape: roof }]), paint, 200, scene), crowd(cabin, glass, 200, scene), crowd(merged(wheels), rubber, 200, scene), crowd(merged(lights), lamp, 200, scene)];
    this.parked = []; this.driving = [];
    const random = rng(9);
    for (let i = 0; i < 16; i++) this.driving.push({ along: i % 2, line: Math.floor(i / 2) - 4, at: random() * 280, speed: 0, color: Math.floor(random() * 6), fast: 6.5 + random() * 2 });
  }
  /** Streets are one way, and every other one runs the other way. */
  static lane(car, line) { return car.along ? [line * PITCH + BLOCK + STREET / 2 + 1.1, line % 2 ? -1 : 1] : [line * PITCH - STREET / 2 + 1.1, line % 2 ? 1 : -1]; }
  drive(dt, time, x, y) {
    const phase = time % 24, span = PITCH * 7, close = (value, middle) => middle + ((value - middle + span / 2) % span + span) % span - span / 2;
    for (const car of this.driving) {
      const line = car.line + Math.floor((car.along ? x : y) / PITCH), [side, way] = Cars.lane(car, line);
      car.at = close(car.at, car.along ? y : x); car.way = way; car.x = car.along ? side : car.at; car.y = car.along ? car.at : side;
      // Each crossing lies between two blocks. Cars stop before it while the others have green.
      const middle = car.along ? -STREET / 2 : BLOCK + STREET / 2, next = way > 0 ? Math.ceil((car.at - middle + 9) / PITCH) * PITCH + middle - 9 - car.at : car.at - (Math.floor((car.at - middle - 9) / PITCH) * PITCH + middle + 9);
      const green = car.along ? phase < 10 : phase > 12 && phase < 22;
      let room = green ? 99 : next;
      const ahead = (ox, oy, wide) => { const along = (car.along ? oy : ox) - car.at, off = Math.abs((car.along ? ox : oy) - side); if (off < wide && along * way > 2.4) room = Math.min(room, along * way - 6.2); };
      ahead(x, y, 2); for (const other of this.driving) if (other !== car && other.x !== undefined) ahead(other.x, other.y, 1.5);
      const wish = Math.max(0, Math.min(car.fast, room * .9));
      car.speed += Math.max(-7 * dt, Math.min(2.2 * dt, wish - car.speed)); if (room < .1) car.speed = 0;
      car.at += car.speed * way * dt;
    }
    this.draw();
  }
  blocks(x, y) { return this.driving.some(car => { const dx = Math.abs(x - car.x), dy = Math.abs(y - car.y); return car.along ? dx < 1.15 && dy < 2.5 : dx < 2.5 && dy < 1.15; }); }
  draw() {
    const m = new THREE.Matrix4(), q = new THREE.Quaternion(), up = new THREE.Vector3(0, 1, 0), one = new THREE.Vector3(1, 1, 1), tint = new THREE.Color(); let i = 0;
    const put = (x, y, angle, color) => { if (i >= 200) return; m.compose(new THREE.Vector3(x, .02, -y), q.setFromAxisAngle(up, angle), one); for (const part of this.parts) part.setMatrixAt(i, m); this.parts[0].setColorAt(i, tint.set(PAINTS[color])); i++; };
    for (const [x, y, along, color] of this.parked) put(x, y, along ? Math.PI / 2 : 0, color);
    for (const car of this.driving) if (car.x !== undefined) put(car.x, car.y, car.along ? car.way * Math.PI / 2 : car.way > 0 ? 0 : Math.PI, car.color);
    for (const part of this.parts) { part.count = i; part.instanceMatrix.needsUpdate = true; }
    this.parts[0].instanceColor.needsUpdate = true;
  }
}

// ---- People ----

/** A rounded limb or body from rings, from top to bottom: height, half width, half depth, how far forward. */
function rings(list, sides = 14) {
  const place = [], index = [];
  for (const [y, wide, deep, front = 0] of list) for (let i = 0; i < sides; i++) { const a = i / sides * TAU; place.push(Math.cos(a) * wide, y, Math.sin(a) * deep + front); }
  for (let r = 0; r + 1 < list.length; r++) for (let i = 0; i < sides; i++) { const a = r * sides + i, b = r * sides + (i + 1) % sides; index.push(a, b, a + sides, b, b + sides, a + sides); }
  const cap = (row, flip) => { const [y, , , front = 0] = list[row], middle = place.length / 3; place.push(0, y, front); for (let i = 0; i < sides; i++) { const a = row * sides + i, b = row * sides + (i + 1) % sides; flip ? index.push(middle, b, a) : index.push(middle, a, b); } };
  cap(0, true); cap(list.length - 1, false);
  const shape = new THREE.BufferGeometry(); shape.setAttribute('position', new THREE.Float32BufferAttribute(place, 3)); shape.setIndex(index); shape.computeVertexNormals();
  return shape;
}

const SKIN = ['#e0ac8a', '#c98d68', '#9a6243', '#6d4430', '#efc3a4'], HAIR = ['#1d1714', '#3a2a1f', '#6b4a2e', '#8b8782', '#a98352'], COATS = ['#20293a', '#3b3f45', '#5a4636', '#2f3e36', '#6b2f33', '#8a7a62', '#1b1c20', '#58677a'], LEGS = ['#1d2129', '#2c3038', '#3d3a36', '#27364d'];
const PARTS = {
  // Everything hangs from a joint at height 0 and looks towards +z.
  body: [rings([[.545, .05, .055, .005], [.5, .07, .065, 0], [.475, .15, .085, -.005], [.43, .2, .105, -.005], [.33, .205, .122, .005], [.18, .185, .12, .01], [.05, .17, .115, .005], [-.08, .185, .125, 0], [-.22, .195, .132, 0], [-.3, .197, .134, 0]], 18), 'coat'],
  shirt: [rings([[.555, .058, .062, .006], [.44, .06, .05, .062]], 10), 'shirt'],
  neck: [rings([[.63, .05, .055, .01], [.52, .056, .06, 0]], 10), 'skin'],
  head: [rings([[.875, .02, .025, 0], [.865, .055, .07, 0], [.835, .076, .094, .002], [.785, .083, .104, .006], [.735, .08, .104, .01], [.69, .072, .096, .018], [.655, .058, .08, .03], [.632, .036, .05, .036]], 16), 'skin'],
  nose: [rings([[.775, .008, .012, .108], [.735, .016, .02, .12], [.725, .012, .012, .116]], 8), 'skin'],
  hair: [rings([[.895, .03, .035, -.006], [.882, .066, .08, -.008], [.845, .087, .103, -.01], [.8, .092, .1, -.02], [.75, .089, .082, -.036], [.71, .078, .066, -.046], [.69, .06, .05, -.046]], 16), 'hair'],
  upper: [rings([[.03, .035, .035], [0, .056, .058], [-.12, .053, .056], [-.29, .045, .048]], 10), 'coat'],
  fore: [rings([[.02, .044, .046], [-.12, .042, .044], [-.25, .037, .04], [-.26, .03, .032]], 10), 'coat'],
  hand: [rings([[-.25, .022, .028], [-.3, .024, .04, .004], [-.36, .02, .036, .01], [-.41, .013, .024, .014]], 8), 'skin'],
  thigh: [rings([[.06, .07, .085], [-.05, .088, .098], [-.25, .074, .082], [-.44, .06, .066]], 12), 'legs'],
  shin: [rings([[.03, .058, .062], [-.12, .058, .064, -.008], [-.3, .05, .056, -.004], [-.42, .052, .06]], 12), 'legs'],
  shoe: [rings([[-.38, .042, .05, 0], [-.42, .046, .1, .04], [-.455, .048, .135, .06], [-.475, .048, .138, .062]], 12), 'shoe'],
};

export class People {
  constructor(scene, count) {
    const cloth = new THREE.MeshStandardMaterial({ roughness: .85 });
    this.meshes = {}; for (const part in PARTS) this.meshes[part] = crowd(PARTS[part][0], cloth, (count + 1) * 2, scene);
    const random = rng(41), any = list => list[Math.floor(random() * list.length)];
    const person = () => ({ skin: any(SKIN), hair: any(HAIR), coat: any(COATS), legs: any(LEGS), shoe: '#17130f', shirt: any(['#e8e6e0', '#c5d3e3', '#d9d0bc']), size: .94 + random() * .1, step: random() * 6, speed: 1.05 + random() * .45 });
    this.walkers = Array.from({ length: count }, () => ({ ...person(), column: Math.floor(random() * 7), row: Math.floor(random() * 7), at: random() * 4 * BLOCK, way: random() < .5 ? 1 : -1, off: .55 + random() * .4 }));
    this.player = { ...person(), skin: SKIN[0], hair: HAIR[1], coat: COATS[0], legs: LEGS[1], shirt: '#e8e6e0', size: 1, x: 0, y: 0, angle: 0, pace: 0, shown: false };
    this.everyone = [...this.walkers, this.player];
    this.everyone.forEach((one, i) => { for (const part in PARTS) for (const k of [0, 1]) this.meshes[part].setColorAt(i * 2 + k, new THREE.Color(one[PARTS[part][1]])); });
  }
  walk(dt, x, y) {
    const span = 7 * PITCH, side = BLOCK;
    for (const one of this.walkers) {
      const near = one.x !== undefined && Math.hypot(one.x - x, one.y - y) < 1.3, wish = near ? 0 : one.speed;
      one.pace = (one.pace ?? one.speed) + (wish - (one.pace ?? one.speed)) * Math.min(1, dt * 5);
      one.at = ((one.at + one.pace * one.way * dt) % (4 * side) + 4 * side) % (4 * side);
      const edge = Math.floor(one.at / side), t = one.at % side, o = one.off, reach = -o + t * (side + 2 * o) / side, far = side + o;
      const [lx, ly, angle] = edge === 0 ? [reach, -o, 0] : edge === 1 ? [far, reach, Math.PI / 2] : edge === 2 ? [side - reach, far, Math.PI] : [-o, side - reach, -Math.PI / 2];
      const wrap = (v, middle) => middle + ((v - middle + span / 2) % span + span) % span - span / 2;
      one.x = wrap(one.column * PITCH + side / 2, x) + lx - side / 2; one.y = wrap(one.row * PITCH + side / 2, y) + ly - side / 2;
      const goal = angle + (one.way > 0 ? 0 : Math.PI), turn = Math.atan2(Math.sin(goal - (one.angle ?? goal)), Math.cos(goal - (one.angle ?? goal)));
      one.angle = (one.angle ?? goal) + turn * Math.min(1, dt * 6);
    }
    this.draw(dt);
  }
  draw(dt) {
    const root = new THREE.Matrix4(), joint = new THREE.Matrix4(), low = new THREE.Matrix4(), tool = new THREE.Object3D(), nothing = new THREE.Matrix4().makeScale(0, 0, 0);
    this.everyone.forEach((one, i) => {
      const put = (part, k, m) => this.meshes[part].setMatrixAt(i * 2 + k, m);
      for (const part of ['body', 'shirt', 'neck', 'head', 'nose', 'hair']) put(part, 1, nothing);
      if (one === this.player && !one.shown) { for (const part in PARTS) { put(part, 0, nothing); put(part, 1, nothing); } return; }
      const pace = one.pace ?? 0, swing = Math.min(1, pace / 1.3); one.step += dt * (pace > .05 ? 3.1 + pace * 2.2 : 0);
      const s = Math.sin(one.step), hip = .93 - Math.abs(Math.cos(one.step)) * -.012 * swing - .012;
      tool.position.set(one.x, .18 + hip * one.size, -one.y); tool.rotation.set(0, one.angle + Math.PI / 2, 0); tool.scale.setScalar(one.size); tool.updateMatrix(); root.copy(tool.matrix);
      const limb = (from, x, y, z, bend, out = 0) => { tool.position.set(x, y, z); tool.rotation.set(bend, 0, out); tool.scale.setScalar(1); tool.updateMatrix(); return new THREE.Matrix4().multiplyMatrices(from, tool.matrix); };
      const trunk = limb(root, 0, .02, 0, .035 * swing); for (const part of ['body', 'shirt', 'neck', 'head', 'nose', 'hair']) put(part, 0, trunk);
      for (const k of [0, 1]) {
        const w = k ? -1 : 1, sway = s * w * swing;
        joint.copy(limb(root, w * .092, -.02, 0, -sway * .44)); put('thigh', k, joint);
        low.copy(limb(joint, 0, -.42, 0, Math.max(.04, (.5 - .5 * Math.cos(one.step * 1 + (w > 0 ? 0 : Math.PI) + 1.2)) * .95 * swing))); put('shin', k, low); put('shoe', k, low);
        joint.copy(limb(trunk, w * .212, .425, -.005, sway * .4, w * .07)); put('upper', k, joint);
        low.copy(limb(joint, 0, -.27, 0, -.16 - .22 * swing - Math.max(0, -sway) * .2)); put('fore', k, low); put('hand', k, low);
      }
    });
    for (const part in PARTS) { this.meshes[part].count = this.everyone.length * 2; this.meshes[part].instanceMatrix.needsUpdate = true; }
  }
}
