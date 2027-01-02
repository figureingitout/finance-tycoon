// The walking mode: your steps, the three ways to see the city, and what a tap does.
import * as THREE from 'three';
import { SUN, HAZE, noiseTexture, cityMaterial, skyDome, cut } from './looks.js';
import { unpack, Models, Town, BLOCK, PITCH, STREET, LOT, SIDE } from './town.js';
import { Trees, Cars, People } from './life.js';

const $ = id => document.getElementById(id), clamp = (v, a, b) => Math.max(a, Math.min(b, v)), short = a => Math.atan2(Math.sin(a), Math.cos(a));
const TOWNS = ['cobble-village', 'exchange-row', 'park-crest'], EYE = 1.68, ASK = new URLSearchParams(location.search);

const renderer = new THREE.WebGLRenderer({ canvas: $('view'), antialias: true, powerPreference: 'high-performance' });
renderer.toneMapping = THREE.AgXToneMapping; renderer.toneMappingExposure = 1.25;
renderer.shadowMap.enabled = true; renderer.shadowMap.type = THREE.PCFShadowMap; renderer.shadowMap.autoUpdate = false;
const scene = new THREE.Scene(), camera = new THREE.PerspectiveCamera(70, 1, .12, 900); camera.rotation.order = 'YXZ';
scene.fog = new THREE.FogExp2(HAZE, .0052);
const noise = noiseTexture(), sky = skyDome(noise); scene.add(sky);
{
  const around = new THREE.Scene(); around.add(skyDome(noise));
  const maker = new THREE.PMREMGenerator(renderer); scene.environment = maker.fromScene(around, .02).texture; scene.environmentIntensity = .8;
}
const sun = new THREE.DirectionalLight('#ffcf9c', 6); sun.castShadow = true; sun.shadow.mapSize.set(2048, 2048);
Object.assign(sun.shadow.camera, { left: -62, right: 62, top: 62, bottom: -62, near: 1, far: 420 }); sun.shadow.bias = -.0006; sun.shadow.normalBias = .05;
scene.add(sun, sun.target);
const ground = new THREE.Mesh(new THREE.PlaneGeometry(1400, 1400).rotateX(-Math.PI / 2), new THREE.MeshStandardMaterial({ color: '#2b2d31', roughness: .9 })); ground.position.y = -.03; ground.receiveShadow = true; scene.add(ground);

const trees = new Trees(scene), cars = new Cars(scene), people = new People(scene, 44), me = people.player;
let models, material, town, signs = new THREE.Group(), time = 0, picked = null; scene.add(signs);
const look = { yaw: 0, tilt: 0, yawGoal: 0, tiltGoal: 0, speed: 0 }, push = { x: 0, y: 0 }, keys = new Set(), route = { points: [], then: null };
let way = ASK.get('way') ?? 'eyes', gentle = true;

// The edge of the lot that was tapped
const edge = new THREE.Mesh(new THREE.BufferGeometry(), new THREE.MeshBasicMaterial({ color: '#ffc266', fog: false })); edge.visible = false; scene.add(edge);

// ---- Loading ----

async function start() {
  const list = await (await fetch('models.json')).json();
  const buffer = await unpack('corners.json', got => { $('bar').style.width = Math.min(100, got / 21800) + '%'; });
  models = new Models(list, buffer); material = cityMaterial(models.looks, noise);
  await open(ASK.get('town') ?? TOWNS[0]);
  $('wait').hidden = true; setWay(way); resize();
  window.walk = { me, look, camera, renderer, town: () => town, open, setWay, tap, goTo, step, route, cars, people }; // For the checks in walk/check.js
  if (!ASK.has('still')) renderer.setAnimationLoop(frame);
}

async function open(name) {
  const data = await (await fetch('towns/' + name + '.json')).json();
  town?.dispose(); town = new Town(data, models, material, scene); town.name = name; close();
  Object.assign(me, { x: 3 * PITCH + 9, y: 3 * PITCH - 1.0, angle: .12, pace: 0 }); look.yaw = look.yawGoal = .1; look.tilt = look.tiltGoal = .06; route.points = [];
  $('place').textContent = data.name; putSigns(); where();
  document.querySelectorAll('#towns button').forEach(b => b.setAttribute('aria-pressed', b.dataset.town === name));
}

const money = v => '$' + (v >= 1e9 ? (v / 1e9).toFixed(v >= 1e10 ? 1 : 2) + 'B' : v >= 1e6 ? (v / 1e6).toFixed(v >= 1e8 ? 0 : v >= 1e7 ? 1 : 2) + 'M' : Math.round(v / 1e3) + 'K');

/** A wooden sign with the price in front of everything that is for sale. */
function putSigns() {
  signs.traverse(one => { one.material?.map?.dispose(); one.geometry?.dispose(); }); signs.clear();
  const wood = new THREE.MeshStandardMaterial({ color: '#d8d5cc', roughness: .6 });
  for (const lot of town.data.lots) {
    if (!lot.asking) continue;
    const canvas = document.createElement('canvas'); canvas.width = 256; canvas.height = 192; const g = canvas.getContext('2d');
    g.fillStyle = '#14223b'; g.fillRect(0, 0, 256, 192); g.fillStyle = '#ffc266'; g.fillRect(0, 0, 256, 62); g.textAlign = 'center';
    g.fillStyle = '#14223b'; g.font = '600 40px Inter, sans-serif'; g.fillText('For sale', 128, 45); g.fillStyle = '#f5f7fb'; g.font = '600 56px Inter, sans-serif'; g.fillText(money(lot.asking), 128, 134);
    const map = new THREE.CanvasTexture(canvas); map.colorSpace = THREE.SRGBColorSpace; map.anisotropy = 8;
    const sign = new THREE.Group(), face = new THREE.MeshStandardMaterial({ map, roughness: .5, emissive: '#fff', emissiveMap: map, emissiveIntensity: .35 }), plate = new THREE.Mesh(new THREE.BoxGeometry(1.2, .9, .05), [wood, wood, wood, wood, face, face]);
    plate.position.y = 1.75; plate.castShadow = true; sign.add(plate);
    for (const x of [-.66, .66]) { const post = new THREE.Mesh(new THREE.BoxGeometry(.08, 2.4, .08), wood); post.position.set(x, 1.2, 0); post.castShadow = true; sign.add(post); }
    const c = lot.block % SIDE, r = lot.block >= 49 ? SIDE : SIDE - 1 - Math.floor(lot.block / SIDE), x = c * PITCH + lot.x + lot.wide * .5 + (lot.back ? -1 : 1) * (lot.wide * .5 - 1.6), y = r * PITCH + lot.y + (lot.back ? lot.deep - .45 : .45);
    sign.position.set(x, .18, -y); if (lot.back) sign.rotation.y = Math.PI; sign.userData.lot = lot; signs.add(sign);
  }
}

// ---- Walking ----

const most = () => PITCH * SIDE + 20, top = () => PITCH * town.rows + 6;
function free(x, y) {
  if (x < -20 || y < -20 || x > most() || y > top()) return false;
  for (const [a, b] of [[0, 0], [.15, 0], [-.15, 0], [0, .15], [0, -.15], [.3, 0], [-.3, 0], [0, .3], [0, -.3]]) if (town.isSolid(x + a, y + b)) return false;
  return !cars.blocks(x, y);
}
/** Slides along walls. */
function move(dx, dy) {
  if (free(me.x + dx, me.y + dy)) { me.x += dx; me.y += dy; return true; }
  if (Math.abs(dx) > 1e-4 && free(me.x + dx, me.y)) { me.x += dx; return true; }
  if (Math.abs(dy) > 1e-4 && free(me.x, me.y + dy)) { me.y += dy; return true; }
  if (!free(me.x, me.y)) { me.x += dx; me.y += dy; } // Never stay stuck in something that drove up.
  return false;
}

/** Whether you fit all along a straight line; it looks close enough together to see a thin fence. */
function clear(ax, ay, bx, by) {
  const n = Math.max(1, Math.ceil(Math.hypot(bx - ax, by - ay) / .2));
  for (let s = 1; s <= n; s++) { const x = ax + (bx - ax) * s / n, y = ay + (by - ay) * s / n; for (const [a, b] of [[0, 0], [.17, 0], [-.17, 0], [0, .17], [0, -.17], [.33, 0], [-.33, 0], [0, .33], [0, -.33]]) if (town.isSolid(x + a, y + b)) return false; if (route.again && cars.blocks(x, y)) return false; }
  return true;
}
/** Too close to a wall or fence to set off from: the nearest spot with room, without passing through anything. */
function stepOff() {
  if (clear(me.x, me.y, me.x, me.y)) return;
  for (let far = .1; far < 1; far += .1) for (let i = 0; i < 16; i++) {
    const x = me.x + Math.cos(i * Math.PI / 8) * far, y = me.y + Math.sin(i * Math.PI / 8) * far; if (!clear(x, y, x, y)) continue;
    let open = true; for (let t = .1; t < 1; t += .1) if (town.isSolid(me.x + (x - me.x) * t, me.y + (y - me.y) * t)) open = false;
    if (open) { me.x = x; me.y = y; return; }
  }
}
/** The way around buildings to a point: a search on squares of one meter, counted from where you stand. */
function findWay(tx, ty) {
  stepOff();
  const half = clamp(Math.ceil(Math.hypot(tx - me.x, ty - me.y)) + 45, 60, 330), size = half * 2 + 1, ox = me.x - half, oy = me.y - half, from = new Int32Array(size * size).fill(-1), cost = new Float32Array(size * size).fill(1e9), open = [[0, half * size + half]], goalX = clamp(Math.round(tx) - ox, 0, size - 1), goalY = clamp(Math.round(ty) - oy, 0, size - 1), start = half * size + half;
  const inside = (x, y) => x > -20 && y > -20 && x < most() && y < top();
  // Streets cost more than sidewalks, so the way uses the sidewalks.
  const price = k => { const lx = (((ox + k % size) % PITCH) + PITCH) % PITCH, ly = (((oy + Math.floor(k / size)) % PITCH) + PITCH) % PITCH; return (lx > BLOCK + 2.2 && lx < PITCH - 2.2) || (ly > BLOCK + 2.2 && ly < PITCH - 2.2) ? 2.2 : 1; };
  cost[start] = 0; let best = start, bestFar = 1e9;
  const pop = () => { const first = open[0], last = open.pop(); if (open.length) { let i = 0; for (;;) { let c = i * 2 + 1; if (c >= open.length) break; if (c + 1 < open.length && open[c + 1][0] < open[c][0]) c++; if (open[c][0] >= last[0]) break; open[i] = open[c]; i = c; } open[i] = last; } return first; };
  const add = one => { let i = open.length; open.push(one); while (i) { const p = i - 1 >> 1; if (open[p][0] <= one[0]) break; open[i] = open[p]; i = p; } open[i] = one; };
  for (let n = 0; open.length && n < 60000; n++) {
    const [, k] = pop(), x = k % size, y = Math.floor(k / size), far = Math.hypot(x - goalX, y - goalY);
    if (far < bestFar) { bestFar = far; best = k; if (far < 1) break; }
    for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1], [1, 1], [1, -1], [-1, 1], [-1, -1]]) {
      const nx = x + dx, ny = y + dy, next = ny * size + nx; if (nx < 0 || ny < 0 || nx >= size || ny >= size || !inside(ox + nx, oy + ny)) continue;
      const total = cost[k] + Math.hypot(dx, dy) * price(next); if (total < cost[next] - 1e-4 && clear(ox + x, oy + y, ox + nx, oy + ny)) { cost[next] = total; from[next] = k; add([total + Math.hypot(nx - goalX, ny - goalY) * 1.25, next]); }
    }
  }
  const points = []; for (let k = best; k !== start && k >= 0; k = from[k]) points.push([ox + k % size, oy + Math.floor(k / size)]);
  points.reverse();
  // Straight pieces instead of steps
  const smooth = []; let at = [me.x, me.y];
  for (let i = 0; i < points.length;) {
    let far = i; for (let j = Math.min(points.length - 1, i + 24); j > i; j--) if (clear(at[0], at[1], ...points[j])) { far = j; break; }
    smooth.push(points[far]); at = points[far]; i = far + 1;
  }
  if (clear(at[0], at[1], tx, ty)) smooth.push([tx, ty]);
  return smooth;
}
function goTo(x, y, then) { route.points = findWay(x, y); route.then = then ?? null; route.stuck = 0; route.again = 0; route.goal = [x, y]; if (!route.points.length) then?.(); }

function step(dt) {
  time += dt;
  let ahead = push.y + (keys.has('w') || keys.has('ArrowUp') ? 1 : 0) - (keys.has('s') || keys.has('ArrowDown') ? 1 : 0), aside = push.x + (keys.has('d') ? 1 : 0) - (keys.has('a') ? 1 : 0);
  if (keys.has('ArrowLeft')) look.yawGoal += dt * 1.3; if (keys.has('ArrowRight')) look.yawGoal -= dt * 1.3;
  const strength = Math.min(1, Math.hypot(ahead, aside)); let goal = 0, heading = me.angle, longest = 9;
  if (strength > .08) { route.points = []; heading = (way === 'above' ? Math.PI / 2 : look.yaw) + Math.atan2(-aside, ahead); goal = strength * (keys.has('Shift') ? 5 : strength > .92 ? 3.1 : 2.1); }
  else if (route.points.length) {
    const [x, y] = route.points[0], far = longest = Math.hypot(x - me.x, y - me.y);
    if (far < .06) { route.points.shift(); if (!route.points.length) { route.then?.(); route.then = null; } } else { heading = Math.atan2(y - me.y, x - me.x); goal = route.points.length === 1 ? clamp(far * 1.6, .8, 3.1) : 3.1; }
  }
  me.pace += (goal - me.pace) * Math.min(1, dt * 7);
  if (goal) {
    const long = Math.min(me.pace * dt, longest), moved = move(Math.cos(heading) * long, Math.sin(heading) * long); // Exactly along the way found
    if (!moved) { me.pace *= .8; if (route.points.length && (route.stuck += dt) > .8) { route.stuck = 0; route.points = ++route.again > 8 ? [] : findWay(...route.goal); } } else route.stuck = 0;
    me.angle += short(heading - me.angle) * Math.min(1, dt * 9);
    // On a tapped way the view turns along, slowly and never more than needed.
    if (route.points.length && !turning) { const off = short(heading - look.yawGoal), free_ = way === 'eyes' ? .12 : .35; if (Math.abs(off) > free_) look.yawGoal += clamp((off - Math.sign(off) * free_) * 1.7, -1, 1) * (gentle ? .62 : 1.5) * dt; }
    else if (way === 'behind' && !turning && strength > .08) look.yawGoal += clamp(short(heading - look.yawGoal), -.9, .9) * dt * .55;
  }
  const soft = 1 - Math.exp(-dt * (gentle ? 9 : 22)), was = look.yaw;
  look.yaw += (look.yawGoal - look.yaw) * soft; look.tilt += (look.tiltGoal - look.tilt) * soft; look.speed += (Math.abs(look.yaw - was) / dt - look.speed) * Math.min(1, dt * 8);
  me.shown = way !== 'eyes';
  people.walk(dt, me.x, me.y); cars.drive(dt, time, me.x, me.y); place(dt);
}

// ---- The camera ----

let far = 4.4; const TILT = .95;
function place(dt) {
  const eye = EYE + .18;
  if (way === 'eyes') { camera.position.set(me.x, eye, -me.y); camera.rotation.set(look.tilt, look.yaw - Math.PI / 2, 0); }
  else if (way === 'behind') {
    // Comes closer before a wall gets behind you, softly, and goes back slowly.
    const tilt = look.tilt - .16, dx = -Math.cos(look.yaw), dy = -Math.sin(look.yaw), sx = Math.sin(look.yaw) * .45, sy = -Math.cos(look.yaw) * .45;
    const reach = (turn, on) => { const ax = -Math.cos(look.yaw + turn), ay = -Math.sin(look.yaw + turn), px = me.x + Math.cos(me.angle) * on + sx, py = me.y + Math.sin(me.angle) * on + sy; for (let t = .4; t <= 4.6; t += .1) if (town.isWall(px + ax * t, py + ay * t)) return Math.max(.9, t - .35); return 4.4; };
    const now = reach(0, 0), soon = Math.min(now, ...[-.5, -.25, .25, .5].map(a => reach(a, 0)), reach(0, me.pace * .5), reach(0, me.pace));
    far += (far > now ? Math.max(now - far, -10 * dt) : clamp((soon - far) * 4, -7, 1.5) * dt); // Never a jump, even if a wall is in the way for a blink.
    camera.position.set(me.x + sx + dx * far * Math.cos(tilt), Math.max(.5, eye + .12 - Math.sin(tilt) * far), -(me.y + sy + dy * far * Math.cos(tilt))); camera.rotation.set(tilt, look.yaw - Math.PI / 2, 0);
  } else {
    const away = 62, heading = Math.PI / 2; // From the south, as one reads a map.
    camera.position.set(me.x - Math.cos(heading) * Math.cos(TILT) * away, 1 + Math.sin(TILT) * away, -(me.y - Math.sin(heading) * Math.cos(TILT) * away)); camera.rotation.set(-TILT, heading - Math.PI / 2, 0);
  }
  camera.updateMatrixWorld(); sky.position.copy(camera.position);
}
function resize() {
  const w = innerWidth, h = innerHeight; renderer.setPixelRatio(quality); renderer.setSize(w, h, false); camera.aspect = w / h;
  camera.fov = way === 'above' ? (w < h ? 44 : 28) : w < h ? 74 : 56; camera.updateProjectionMatrix(); if (town) town.shown.set(1e9, 0, 0, 0);
}
function setWay(name) {
  way = name; if (way === 'behind') { me.angle = look.yaw; far = 4.4; }
  document.querySelectorAll('#ways button').forEach(b => b.setAttribute('aria-pressed', b.dataset.way === name)); resize();
}

// ---- Drawing ----

let quality = Math.min(devicePixelRatio || 1, 2), last = 0, slow = 0, quick = 0; const lit = new THREE.Vector2(1e9, 0);
function draw() {
  const fresh = town.show(me.x, me.y, camera);
  if (fresh) { trees.show(town.trees); cars.parked = town.cars; cars.draw(); }
  if (Math.hypot(me.x - lit.x, me.y - lit.y) > 9) {
    lit.set(me.x, me.y); sun.target.position.set(me.x, 0, -me.y); sun.position.copy(sun.target.position).addScaledVector(SUN, 210); sun.target.updateMatrixWorld(); renderer.shadowMap.needsUpdate = true;
  }
  if (way === 'above') { const p = new THREE.Vector3(me.x, 1, -me.y).project(camera), size = renderer.getDrawingBufferSize(new THREE.Vector2()); cut.value.set((p.x + 1) / 2 * size.x, (p.y + 1) / 2 * size.y, (p.z + 1) / 2 - .00002, size.y * .3); } else cut.value.w = 0;
  $('soft').style.opacity = gentle && way !== 'above' ? clamp((look.speed - .5) * .7, 0, .85) : 0;
  renderer.render(scene, camera);
}
function frame(now) {
  const dt = Math.min(.05, (now - last) / 1000 || .016); last = now;
  step(dt); draw();
  // Fewer dots instead of jerky steps
  if (dt > .024) slow++; else quick++;
  if (slow + quick >= 90) { if (slow > 45 && quality > 1) { quality = Math.max(1, quality - .25); resize(); } slow = quick = 0; }
  if ((frame.n = (frame.n ?? 0) + 1) % 20 === 0) where();
}

// ---- The words on the screen ----

/** The street you are on, from the addresses next to you. */
function where() {
  const row = Math.floor((me.y + STREET / 2) / PITCH), column = clamp(Math.floor(me.x / PITCH), 0, SIDE - 1), name = r => { for (const c of [column, column + 1, column - 1, 0, 1, 2, 3]) { const lot = (r >= 0 && r < town.rows && c >= 0 && c < SIDE ? town.at(c, r) : []).find?.(t => t.lot && t.lot.corner >= 2)?.lot ?? null; if (lot) return lot.address.replace(/^\S+ /, ''); } return ''; };
  $('street').textContent = name(row) || town.data.city;
}
function show(lot) {
  picked = lot; const land = lot.units === 0, rows = [[lot.asking ? 'Asking price' : 'Worth about', money(lot.asking || lot.value)]];
  if (!land) rows.push(['Rent a year', money(lot.rent)], ['Condition', lot.condition >= 85 ? 'Very good' : lot.condition >= 70 ? 'Good' : lot.condition >= 55 ? 'Fair' : 'Poor'], ['Built', lot.built]);
  rows.push(['Owner', lot.owner || 'Private owner']);
  $('address').textContent = lot.address; $('kind').textContent = lot.kind + (lot.units > 1 ? ', ' + lot.units + ' ' + lot.space : '') + (lot.area && !land ? ', ' + lot.area.toLocaleString('en-US') + ' sq ft' : ''); $('sale').hidden = !lot.asking;
  $('facts').replaceChildren(...rows.map(([a, b]) => { const div = document.createElement('div'), dt = document.createElement('dt'), dd = document.createElement('dd'); dt.textContent = a; dd.textContent = b; div.append(dt, dd); return div; }));
  $('card').hidden = false; $('hint').hidden = true;
}
function close() { picked = null; edge.visible = false; $('card').hidden = true; }
function mark(x, y, w, d) {
  const t = .14, a = [[x, y, x + w, y + t], [x, y + d - t, x + w, y + d], [x, y, x + t, y + d], [x + w - t, y, x + w, y + d]], place = [];
  for (const [x0, y0, x1, y1] of a) place.push(x0, .36, -y0, x1, .36, -y0, x1, .36, -y1, x0, .36, -y0, x1, .36, -y1, x0, .36, -y1);
  edge.geometry.dispose(); edge.geometry = new THREE.BufferGeometry().setAttribute('position', new THREE.Float32BufferAttribute(place, 3)); edge.visible = true;
}

function tap(px, py) {
  const ray = new THREE.Raycaster(); ray.setFromCamera(new THREE.Vector2(px / innerWidth * 2 - 1, 1 - py / innerHeight * 2), camera);
  const board = ray.intersectObjects(signs.children, true)[0], from = { x: ray.ray.origin.x, y: -ray.ray.origin.z, z: ray.ray.origin.y }, dir = { x: ray.ray.direction.x, y: -ray.ray.direction.z, z: ray.ray.direction.y };
  let hit = town.trace(from, dir);
  if (board && board.distance < 90) { let one = board.object; while (!one.userData.lot) one = one.parent; const lot = one.userData.lot, c = lot.block % SIDE, r = lot.block >= 49 ? SIDE : SIDE - 1 - Math.floor(lot.block / SIDE); hit = { lot, x: c * PITCH + lot.x, y: r * PITCH + lot.y }; }
  if (!hit) return close();
  if (hit.ground) { close(); goTo(hit.x, hit.y); $('hint').hidden = true; return; }
  show(hit.lot); picked = hit; mark(hit.x, hit.y, hit.lot.wide, hit.lot.deep);
}

// ---- Fingers, mouse and keys ----

const fingers = new Map(); let turning = false;
const pad = $('view');
pad.addEventListener('pointerdown', e => {
  pad.setPointerCapture(e.pointerId); const left = e.pointerType !== 'mouse' && (way === 'above' || e.clientX < innerWidth * .46) && ![...fingers.values()].some(f => f.stick);
  fingers.set(e.pointerId, { x: e.clientX, y: e.clientY, fromX: e.clientX, fromY: e.clientY, at: performance.now(), stick: left, moved: false });
});
pad.addEventListener('pointermove', e => {
  const f = fingers.get(e.pointerId); if (!f) return;
  const dx = e.clientX - f.x, dy = e.clientY - f.y; f.x = e.clientX; f.y = e.clientY;
  if (Math.hypot(f.x - f.fromX, f.y - f.fromY) > 9) f.moved = true;
  if (!f.moved) return;
  if (f.stick) {
    let x = f.x - f.fromX, y = f.y - f.fromY; const long = Math.hypot(x, y), reach = 52; if (long > reach) { x *= reach / long; y *= reach / long; }
    push.x = x / reach; push.y = -y / reach; const s = $('stick'); s.hidden = false; s.style.transform = `translate(${f.fromX - 60}px,${f.fromY - 60}px)`; s.firstElementChild.style.transform = `translate(${x}px,${y}px)`; $('hint').hidden = true;
  } else if (way !== 'above') { turning = true; const k = .0052; look.yawGoal += dx * k; look.tiltGoal = clamp(look.tiltGoal + dy * k * .8, -.7, 1.1); }
});
const lift = e => {
  const f = fingers.get(e.pointerId); if (!f) return; fingers.delete(e.pointerId);
  if (f.stick) { push.x = push.y = 0; $('stick').hidden = true; } if (![...fingers.values()].some(one => !one.stick)) turning = false;
  if (e.type === 'pointerup' && !f.moved && performance.now() - f.at < 600) tap(e.clientX, e.clientY);
};
pad.addEventListener('pointerup', lift); pad.addEventListener('pointercancel', lift);
addEventListener('keydown', e => { keys.add(e.key.length === 1 ? e.key.toLowerCase() : e.key); if (e.key.startsWith('Arrow') && e.target === document.body) e.preventDefault(); if (e.key === 'Escape') close(); });
addEventListener('keyup', e => keys.delete(e.key.length === 1 ? e.key.toLowerCase() : e.key)); addEventListener('blur', () => keys.clear());
addEventListener('resize', resize);
document.addEventListener('gesturestart', e => e.preventDefault()); document.addEventListener('dblclick', e => e.preventDefault());

document.querySelectorAll('#ways button').forEach(b => b.addEventListener('click', () => setWay(b.dataset.way)));
document.querySelectorAll('#towns button').forEach(b => b.addEventListener('click', async () => { $('towns').hidden = true; $('go').setAttribute('aria-expanded', false); await open(b.dataset.town); lit.set(1e9, 0); town.shown.set(1e9, 0, 0, 0); }));
$('go').addEventListener('click', () => { $('towns').hidden = !$('towns').hidden; $('go').setAttribute('aria-expanded', !$('towns').hidden); });
$('gentle').addEventListener('click', () => { gentle = !gentle; $('gentle').setAttribute('aria-pressed', gentle); });
$('close').addEventListener('click', close);
$('there').addEventListener('click', () => { const { lot, x, y } = picked; const tx = x + lot.wide / 2, ty = lot.back ? y + lot.deep + 1 : y - 1; $('card').hidden = true; goTo(tx, ty, () => { look.yawGoal += short((lot.back ? -Math.PI / 2 : Math.PI / 2) - look.yawGoal); look.tiltGoal = .22; }); });

window.claude?.hot?.snapshot?.(() => ({ way, town: town?.name, x: me.x, y: me.y, yaw: look.yaw }));
start().catch(error => { console.error(error); $('wait').hidden = false; $('note').textContent = 'The city could not be loaded. Please open the page again.'; });
export { draw };
window.drawOnce = draw;
