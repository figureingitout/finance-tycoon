// The neighborhood: where every building stands, which of them are drawn right now, and what one can bump into.
import * as THREE from 'three';

// The same measures as the game's map, in meters.
export const LOT = 14.6, BLOCK = 2 * LOT, STREET = 11, PITCH = BLOCK + STREET, WALK = 2.2, SIDE = 7;
const CELL = .25, PLAIN = 49;

export async function unpack(url, seen) {
  const reader = (await fetch(url)).body.getReader(), parts = [];
  for (let got = 0; ;) { const { done, value } = await reader.read(); if (done) break; parts.push(value); seen(got += value.length); }
  // The corners travel as text (gzip, then base64), since a page here can't carry a plain data file.
  const text = JSON.parse(await new Blob(parts).text()).gzip, bytes = Uint8Array.from(atob(text), c => c.charCodeAt(0));
  return new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).arrayBuffer();
}

/** One kind of building: its faces, largest first, so that the first part of the list is enough from far away. */
class Model {
  constructor(name, info, corners, looks) {
    Object.assign(this, info);
    this.name = name;
    const n = info.n, order = new Uint32Array(n), size = new Float32Array(n), a = [0, 0, 0], b = [0, 0, 0];
    const read = (face, corner, to) => { const k = (info.at + face) * 12 + corner * 3; to[0] = corners[k]; to[1] = corners[k + 1]; to[2] = corners[k + 2]; };
    const p = [[0, 0, 0], [0, 0, 0], [0, 0, 0], [0, 0, 0]], normals = new Float32Array(n * 3);
    for (let i = 0; i < n; i++) {
      for (let c = 0; c < 4; c++) read(i, c, p[c]);
      for (let k = 0; k < 3; k++) { a[k] = p[2][k] - p[0][k]; b[k] = p[3][k] - p[1][k]; }
      const x = a[1] * b[2] - a[2] * b[1], y = a[2] * b[0] - a[0] * b[2], z = a[0] * b[1] - a[1] * b[0], long = Math.hypot(x, y, z) || 1;
      normals[i * 3] = x / long; normals[i * 3 + 1] = y / long; normals[i * 3 + 2] = z / long;
      size[i] = long / 20000; order[i] = i;
    }
    order.sort((i, j) => size[j] - size[i]);
    const place = new Int16Array(n * 16), normal = new Int8Array(n * 16), look = new Uint8Array(n * 16), index = new (n * 4 > 65535 ? Uint32Array : Uint16Array)(n * 6);
    this.farFaces = n;
    this.solid = new Uint8Array(Math.ceil(info.w / CELL) * Math.ceil(info.d / CELL)); this.across = Math.ceil(info.w / CELL);
    for (let i = 0; i < n; i++) {
      const face = order[i];
      if (size[face] < .3 && this.farFaces === n) this.farFaces = i;
      for (let c = 0; c < 4; c++) read(face, c, p[c]);
      const wide = Math.min(255, Math.hypot(p[1][0] - p[0][0], p[1][1] - p[0][1], p[1][2] - p[0][2]) / 10), high = Math.min(255, Math.hypot(p[3][0] - p[0][0], p[3][1] - p[0][1], p[3][2] - p[0][2]) / 10);
      for (let c = 0; c < 4; c++) {
        const k = (i * 4 + c) * 4;
        // The scripts count up as z. Here up is y.
        place[k] = p[c][0]; place[k + 1] = p[c][2]; place[k + 2] = -p[c][1];
        normal[k] = normals[face * 3] * 127; normal[k + 1] = normals[face * 3 + 2] * 127; normal[k + 2] = -normals[face * 3 + 1] * 127;
        look[k] = looks[info.at + face]; look[k + 1] = c; look[k + 2] = wide; look[k + 3] = high;
      }
      index.set([0, 1, 2, 0, 2, 3].map(c => i * 4 + c), i * 6);
      this.block(p);
    }
    const share = { position: new THREE.BufferAttribute(place, 4), normal: new THREE.BufferAttribute(normal, 4, true), look: new THREE.BufferAttribute(look, 4) }, faces = new THREE.BufferAttribute(index, 1);
    this.shapes = [n, this.farFaces].map(count => {
      const shape = new THREE.BufferGeometry();
      for (const key in share) shape.setAttribute(key, share[key]);
      shape.setIndex(faces); shape.setDrawRange(0, count * 6);
      shape.boundingSphere = new THREE.Sphere(new THREE.Vector3(), 1e6);
      return shape;
    });
  }

  /** Marks the ground under everything that stands between the knees and the head. */
  block(p) {
    const low = Math.min(p[0][2], p[1][2], p[2][2], p[3][2]), high = Math.max(p[0][2], p[1][2], p[2][2], p[3][2]);
    if (low > 170 || high < 60) return;
    const xs = p.map(c => c[0] / 100), ys = p.map(c => c[1] / 100), rows = this.solid.length / this.across, clamp = (v, most) => Math.max(0, Math.min(most, v));
    const x0 = clamp(Math.floor(Math.min(...xs) / CELL), this.across - 1), x1 = clamp(Math.floor(Math.max(...xs) / CELL), this.across - 1), y0 = clamp(Math.floor(Math.min(...ys) / CELL), rows - 1), y1 = clamp(Math.floor(Math.max(...ys) / CELL), rows - 1);
    for (let y = y0; y <= y1; y++) this.solid.fill(1, y * this.across + x0, y * this.across + x1 + 1);
  }

  isSolid(x, y) {
    if (x < 0 || y < 0 || x >= this.w || y >= this.d) return false;
    return this.solid[Math.floor(y / CELL) * this.across + Math.floor(x / CELL)] === 1;
  }
}

/** All buildings. A model is only prepared when a neighborhood needs it. */
export class Models {
  constructor(list, buffer) {
    this.list = list; this.looks = list.looks;
    this.corners = new Int16Array(buffer, 0, list.faces * 12); this.ids = new Uint8Array(buffer, list.faces * 24, list.faces);
    this.made = new Map();
  }
  get(name) {
    if (!this.made.has(name)) this.made.set(name, new Model(name, this.list.models[name], this.corners, this.ids));
    return this.made.get(name);
  }
}

const mod = (a, n) => ((a % n) + n) % n;

export class Town {
  constructor(data, models, material, scene) {
    this.data = data; this.models = models; this.group = new THREE.Group(); scene.add(this.group);
    this.rows = data.lots.some(lot => lot.block >= PLAIN) ? SIDE + 1 : SIDE;
    this.blocks = Array.from({ length: SIDE * this.rows }, () => []);
    const worn = data.poor ? '_worn' : '', pick = (kind, number, count) => (models.list.models[kind + worn + '-0'] ? kind + worn : kind) + '-' + mod(number, count);
    for (const lot of data.lots) {
      const size = lot.size, x = lot.corner % 2 * LOT, y = size === 4 || lot.corner >= 2 ? 0 : LOT;
      // Buildings on the upper side of a block look at the street above it.
      lot.back = size < 4 && lot.corner < 2;
      lot.x = x; lot.y = y; lot.wide = size === 1 ? LOT : BLOCK; lot.deep = size === 4 ? BLOCK : LOT;
      lot.model = models.get(lot.picture);
      this.blocks[lot.block].push({ model: lot.model, x, y, back: lot.back, lot });
    }
    this.blocks.forEach((things, block) => {
      this.blocks[block].isPark = things.length === 0;
      if (things.length === 0) things.push({ model: models.get(pick('park', block, 2)), x: 0, y: 0, back: false });
      things.push({ model: models.get(pick('street', block * 7 + data.index, 3)), x: 0, y: 0, back: false, isStreet: true });
      things.push({ model: models.get('front-' + mod(block * 5 + data.index, 3)), x: 0, y: 0, back: false, isStreet: true });
      for (const thing of things) {
        const { w, d } = thing.model, turn = ([x, y]) => thing.back ? [thing.x + w - x, thing.y + d - y] : [thing.x + x, thing.y + y];
        thing.trees = thing.model.trees.map(([x, y, z, wide, high, angle]) => [...turn([x, y]), z, ...(z > 1 ? [wide, high] : thing.isStreet ? [wide * 1.5, high * 1.95] : wide < .8 ? [wide * 1.35, high * 1.5] : [wide, high]), angle]); // In the pictures from above they are small, so that one sees the buildings.
        // Cars that stood in the middle of the road in the pictures drive here.
        thing.cars = thing.model.cars.filter(([x, y]) => !thing.isStreet || (x < BLOCK + STREET / 2 && y > -STREET / 2)).map(([x, y, along, color]) => [...turn([x, y]), along, color]);
      }
    });
    this.meshes = new Map(); this.material = material;
    this.shown = new THREE.Vector4(1e9);
  }

  /** The things of a block. Beyond the edge the neighborhood begins again, so that no street ends in nothing. */
  at(column, row) { return this.blocks[(row === SIDE ? SIDE : 0) * SIDE + (row === SIDE ? 0 : (SIDE - 1 - row) * SIDE) + column]; }
  things(column, row) { return this.at(mod(column, SIDE), mod(row, this.rows)); }

  mesh(model, far) {
    const key = model.name + (far ? '~' : '');
    if (!this.meshes.has(key)) {
      const mesh = new THREE.InstancedMesh(model.shapes[far ? 1 : 0], this.material, 160);
      mesh.castShadow = !far; mesh.receiveShadow = true; mesh.frustumCulled = false; mesh.count = 0;
      this.meshes.set(key, mesh); this.group.add(mesh);
    }
    return this.meshes.get(key);
  }

  /** Puts together what is to be drawn around a point (in map meters), nearest things first. */
  show(x, y, camera, force) {
    const angle = camera.rotation.y, tilt = camera.rotation.x;
    if (!force && Math.hypot(this.shown.x - x, this.shown.y - y) < 1.2 && Math.abs(this.shown.z - angle) < .05 && Math.abs(this.shown.w - tilt) < .05) return false;
    this.shown.set(x, y, angle, tilt);
    const view = new THREE.Frustum().setFromProjectionMatrix(new THREE.Matrix4().multiplyMatrices(camera.projectionMatrix, camera.matrixWorldInverse)), ball = new THREE.Sphere();
    const column = Math.floor(x / PITCH), row = Math.floor(y / PITCH), found = [], trees = [], cars = [], reach = this.reach ?? 5;
    for (let r = row - reach; r <= row + reach; r++) for (let c = column - reach; c <= column + reach; c++) {
      const bx = c * PITCH, by = r * PITCH;
      for (const thing of this.things(c, r)) {
        const { w, d, h } = thing.model, mx = bx + thing.x + w / 2, my = by + thing.y + d / 2, away = Math.hypot(mx - x, my - y), round = thing.isStreet ? 34 : Math.hypot(w, d, h) / 2;
        ball.center.set(mx, h / 2, -my); ball.radius = round + 3;
        if (away > 230 || (away > 45 + h && !view.intersectsSphere(ball))) continue;
        found.push([away, thing, bx, by]);
        if (away < 150) { for (const tree of thing.trees) trees.push([bx + tree[0], by + tree[1], ...tree.slice(2)]); for (const car of thing.cars) cars.push([bx + car[0], by + car[1], car[2], car[3]]); }
      }
    }
    found.sort((a, b) => a[0] - b[0]);
    for (const mesh of this.meshes.values()) mesh.count = 0;
    for (const [away, thing, bx, by] of found) {
      const mesh = this.mesh(thing.model, away > 62 + thing.model.h * .3), s = thing.back ? -.01 : .01, i = mesh.count++;
      if (i >= 160) { mesh.count = 160; continue; }
      mesh.instanceMatrix.array.set([s, 0, 0, 0, 0, .01, 0, 0, 0, 0, s, 0, bx + thing.x + (thing.back ? thing.model.w : 0), thing.isStreet ? 0 : .05, -(by + thing.y + (thing.back ? thing.model.d : 0)), 1], i * 16);
    }
    for (const mesh of this.meshes.values()) { mesh.visible = mesh.count > 0; mesh.instanceMatrix.needsUpdate = true; }
    this.trees = trees; this.cars = cars;
    return true;
  }

  /** The lot at a point, or null. */
  lotAt(x, y) {
    const c = Math.floor(x / PITCH), r = Math.floor(y / PITCH), lx = x - c * PITCH, ly = y - r * PITCH;
    if (lx > BLOCK || ly > BLOCK) return null;
    for (const thing of this.things(c, r)) if (thing.lot && lx >= thing.x && lx < thing.x + thing.lot.wide && ly >= thing.y && ly < thing.y + thing.lot.deep) return { lot: thing.lot, x: c * PITCH + thing.x, y: r * PITCH + thing.y };
    return null;
  }

  /** Whether something stands here, remembered on squares of 15 cm so that long ways are found quickly. */
  isSolid(x, y) {
    const c = Math.floor(x / PITCH), r = Math.floor(y / PITCH), key = c + r * 1000, fine = Math.ceil(PITCH / .15); let known = (this.known ??= new Map()).get(key);
    if (!known) this.known.set(key, known = new Uint8Array(fine * fine));
    const i = Math.floor((x - c * PITCH) / .15), j = Math.floor((y - r * PITCH) / .15), at = j * fine + i;
    if (!known[at]) known[at] = this.stands(c * PITCH + (i + .5) * .15, r * PITCH + (j + .5) * .15) ? 2 : 1;
    return known[at] === 2;
  }
  stands(x, y) {
    const c = Math.floor(x / PITCH), r = Math.floor(y / PITCH), lx = x - c * PITCH, ly = y - r * PITCH;
    for (const thing of this.things(c, r)) {
      for (const tree of thing.trees) if (tree[2] < 1 && Math.hypot(lx - tree[0], ly - tree[1]) < .3) return true;
      for (const car of thing.cars) { const dx = Math.abs(lx - car[0]), dy = Math.abs(ly - car[1]); if (car[2] ? dx < 1 && dy < 2.35 : dx < 2.35 && dy < 1) return true; }
      if (thing.isStreet) continue;
      const mx = lx - thing.x, my = ly - thing.y;
      if (mx < 0 || my < 0 || mx > thing.model.w || my > thing.model.d) continue;
      if (thing.back ? thing.model.isSolid(thing.model.w - mx, thing.model.d - my) : thing.model.isSolid(mx, my)) return true;
    }
    return false;
  }

  /** Walls only, for the camera: it may pass fences, trees and cars. */
  isWall(x, y) {
    const hit = this.lotAt(x, y); if (!hit || hit.lot.units === 0) return false;
    const m = hit.lot.model; return m.isSolid(hit.lot.back ? m.w - (x - hit.x) : x - hit.x, hit.lot.back ? m.d - (y - hit.y) : y - hit.y);
  }

  /** What a line of sight meets first: a building or the ground. All in map meters, z up. */
  trace(from, way) {
    for (let t = 0; t < 220; t += .4) {
      const x = from.x + way.x * t, y = from.y + way.y * t, z = from.z + way.z * t;
      if (z <= .15) return { ground: true, x, y };
      const hit = this.lotAt(x, y);
      if (!hit) continue;
      const m = hit.lot.model, lx = hit.lot.back ? m.w - (x - hit.x) : x - hit.x, ly = hit.lot.back ? m.d - (y - hit.y) : y - hit.y;
      if (z < m.h * .96 && (hit.lot.units === 0 ? z < 2.6 && Math.min(lx, ly, m.w - lx, m.d - ly) < 1 : lx > 1.2 && ly > 1.2 && lx < m.w - 1.2 && ly < m.d - 1.2 && (z < 3 || m.h > 9))) return { ...hit, height: z };
    }
    return null;
  }

  dispose() { for (const mesh of this.meshes.values()) mesh.dispose(); this.group.removeFromParent(); }
}
