// How everything in the city is painted: one material for all buildings, the sky, and the light of a late afternoon.
import * as THREE from 'three';

export const SUN = new THREE.Vector3(Math.cos(.66) * Math.cos(1.0), Math.sin(.66), Math.cos(.66) * Math.sin(1.0)).normalize();
export const HAZE = new THREE.Color('#d9b79a');

/** Soft random spots that repeat without a seam. Everything rough, dirty or cloudy is made from it. */
export function noiseTexture() {
  const size = 256, data = new Uint8Array(size * size * 4), layers = [];
  for (const cells of [8, 16, 32, 64, 128]) layers.push([cells, Float32Array.from({ length: cells * cells }, Math.random)]);
  const smooth = t => t * t * (3 - 2 * t);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
    let sum = 0, part = .5;
    for (const [cells, grid] of layers) {
      const u = x / size * cells, v = y / size * cells, i = u | 0, j = v | 0, a = smooth(u - i), b = smooth(v - j), at = (p, q) => grid[(q % cells) * cells + p % cells];
      sum += part * ((at(i, j) * (1 - a) + at(i + 1, j) * a) * (1 - b) + (at(i, j + 1) * (1 - a) + at(i + 1, j + 1) * a) * b);
      part /= 2;
    }
    const k = (y * size + x) * 4;
    data[k] = Math.min(255, sum * 260); data[k + 1] = Math.random() * 255; data[k + 2] = 0; data[k + 3] = 255;
  }
  const map = new THREE.DataTexture(data, size, size);
  map.wrapS = map.wrapT = THREE.RepeatWrapping; map.magFilter = THREE.LinearFilter; map.minFilter = THREE.LinearMipmapLinearFilter; map.generateMipmaps = true; map.needsUpdate = true;
  return map;
}

/** The list of looks from models.json as a small picture that the graphics chip can read. */
function table(looks) {
  const rows = 3, data = new Float32Array(256 * rows * 4);
  looks.forEach((look, i) => {
    data.set([...look.c, look.e], i * 4);
    data.set([look.r, look.m, look.n, look.s], (256 + i) * 4);
    const plain = look.name.replace('_worn', '');
    data.set([look.b ? (/shingle|tile|slate/.test(plain) ? 2 : 1) : /^clap/.test(plain) ? 3 : /walk|pave/.test(plain) ? 4 : 0, look.a, plain === 'shopl' ? 1 : 0, /_worn/.test(look.name) && look.n > .3 ? 1 : 0], (512 + i) * 4);
  });
  const map = new THREE.DataTexture(data, 256, rows, THREE.RGBAFormat, THREE.FloatType);
  map.needsUpdate = true;
  return map;
}

export const cut = { value: new THREE.Vector4(0, 0, 0, 0) }; // Where on the screen the player is and how near, to see through what stands in front.

export function cityMaterial(looks, noise) {
  const material = new THREE.MeshStandardMaterial({ side: THREE.DoubleSide, alphaToCoverage: true });
  material.onBeforeCompile = shader => {
    shader.uniforms.uLooks = { value: table(looks) };
    shader.uniforms.uNoise = { value: noise };
    shader.uniforms.uCut = cut;
    const shared = `
      flat varying vec4 vColor0; flat varying vec4 vKind; flat varying vec4 vRough; flat varying vec2 vSeed; flat varying vec2 vSize;
      varying vec3 vP; varying vec3 vNo; varying vec3 vRay; varying vec2 vQ;`;
    shader.vertexShader = shader.vertexShader.replace('#include <common>', `#include <common>
      attribute vec4 look; uniform sampler2D uLooks;${shared}`).replace('#include <begin_vertex>', `#include <begin_vertex>
      {
        int id = int(look.x + .5), corner = int(look.y + .5);
        vColor0 = texelFetch(uLooks, ivec2(id, 0), 0); vRough = texelFetch(uLooks, ivec2(id, 1), 0); vKind = texelFetch(uLooks, ivec2(id, 2), 0);
        vP = position * .01; vNo = normal; vQ = vec2(corner == 1 || corner == 2 ? 1. : 0., corner >= 2 ? 1. : 0.); vSize = look.zw * .1;
        vec4 at = modelMatrix * instanceMatrix * vec4(position, 1.);
        vRay = transpose(mat3(instanceMatrix)) * (at.xyz - cameraPosition);
        vSeed = fract(instanceMatrix[3].xz * .0371);
      }`);
    shader.fragmentShader = shader.fragmentShader.replace('#include <common>', `#include <common>
      uniform sampler2D uNoise; uniform vec4 uCut;${shared}
      float hash(vec2 p) { vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
      // A small room behind the glass, so that a lit window has depth when you walk past it.
      vec3 room(vec3 warm, float shop) {
        vec3 side = normalize(vec3(vNo.z, 0., -vNo.x) + 1e-5), ray = normalize(vRay);
        float into = max(.05, -dot(ray, vNo)), sideways = dot(ray, side), up = ray.y, deep = shop > .5 ? 5. : 3.2, luck = hash(floor(vP.xz * 1.3 + vP.y) + vSeed * 91.);
        vec2 at = vQ * vSize, low = vec2(-.7, shop > .5 ? -.5 : -.7), high = vSize + vec2(.7, shop > .5 ? .25 : .45);
        float back = deep / into, wall = ((sideways > 0. ? high.x : low.x) - at.x) / (abs(sideways) < 1e-4 ? 1e-4 : sideways), floor_ = ((up > 0. ? high.y : low.y) - at.y) / (abs(up) < 1e-4 ? 1e-4 : up);
        float t = min(back, min(wall, floor_)), in_ = t * into / deep; vec2 hit = at + vec2(sideways, up) * t;
        vec3 paint = mix(vec3(.95, .82, .66), vec3(.7, .78, .8), luck * luck) * warm;
        float lamp = 1. / (1. + 2.2 * length(vec3(hit.x - vSize.x * .5, hit.y - high.y + .3, (in_ - .55) * deep)));
        vec3 seen = paint * (.22 + 1.5 * lamp);
        if (t == floor_ && up < 0.) seen *= vec3(.5, .36, .26);
        if (t == floor_ && up > 0.) seen *= 1.25;
        if (t == back) {
          float shelf = shop > .5 ? step(.25, fract(hit.y * 2.1)) * step(.12, fract(hit.x * 1.7 + luck)) : 1. - step(abs(hit.x - vSize.x * (.3 + .4 * luck)), .45) * step(abs(hit.y - vSize.y * .62), .34) * .6;
          seen *= shop > .5 ? mix(.55, 1.15 - .5 * hash(floor(hit * vec2(1.7, 2.1)) + luck), shelf) : shelf;
          seen *= 1. - .5 * smoothstep(.55, .0, hit.y - low.y) ;
        }
        if (shop < .5) { float drape = smoothstep(.30, .22, min(vQ.x, 1. - vQ.x) + (luck - .5) * .3); seen = mix(seen, paint * (.42 + .16 * sin(vQ.x * vSize.x * 60.)), drape * .85); }
        return seen;
      }`).replace('#include <clipping_planes_fragment>', `#include <clipping_planes_fragment>
      if (uCut.w > 0. && gl_FragCoord.z < uCut.z && vP.y > 3.2) {
        vec2 off = (gl_FragCoord.xy - uCut.xy) / uCut.w; float gone = 1. - smoothstep(.75, 1., length(off));
        if (gone > hash(floor(gl_FragCoord.xy)) * .98 + .01) discard;
      }`).replace('#include <color_fragment>', `
      vec3 turned = abs(vNo); vec2 flatAt = turned.y > .8 ? vP.xz : vec2(turned.x > turned.z ? vP.z : vP.x, vP.y / max(.35, sqrt(1. - vNo.y * vNo.y)));
      vec2 spot = (flatAt + vSeed * 40.) * vRough.w * .11; float far = length(vRay) , near = 1. - smoothstep(14., 60., far);
      float mottled = texture2D(uNoise, spot).r * .65 + texture2D(uNoise, spot * 5.3).r * .35;
      vec3 paint = vColor0.rgb * (1. + (mottled - .5) * 3.2 * vRough.z);
      int kind = int(vKind.x + .5);
      if (kind == 1 || kind == 2) {
        vec2 brick = kind == 1 ? vec2(.42, .15) : vec2(.3, .22), cell = flatAt / brick; cell.x += .5 * mod(floor(cell.y), 2.);
        float one = hash(floor(cell)); vec2 edge = abs(fract(cell) - .5) * brick, width = fwidth(flatAt) + .004;
        float joint = 1. - (1. - smoothstep(brick.x * .5 - .012 - width.x, brick.x * .5 - .012 + width.x, edge.x)) * (1. - smoothstep(brick.y * .5 - .012 - width.y, brick.y * .5 - .012 + width.y, edge.y));
        vec3 close = mix(paint * mix(.68, 1.06, one), kind == 1 ? paint * 1.15 + .05 : paint * .45, joint);
        paint = mix(paint * .92, close, near);
      } else if (kind == 3) { float board = fract(vP.y / .19); paint *= mix(1., mix(.62, 1.04, smoothstep(.0, .16, board)), near); }
      else if (kind == 4) { vec2 slab = abs(fract(flatAt / 1.5) - .5) * 1.5; float line = smoothstep(.735, .748, max(slab.x, slab.y)); paint *= mix(1., mix(1. + (hash(floor(flatAt / 1.5)) - .5) * .12, .6, line), near); }
      if (vKind.w > .5 && turned.y < .5) paint = mix(paint, vec3(.03, .024, .017), .5 * smoothstep(.5, .72, texture2D(uNoise, vec2(flatAt.x * .16, flatAt.y * .018) + vSeed).r));
      if (turned.y < .6) paint *= mix(.72, 1., smoothstep(0., 1.1, vP.y)); // Corners at the ground catch less light.
      diffuseColor.a = vKind.y;
      diffuseColor.rgb = max(paint, 0.);`).replace('#include <roughnessmap_fragment>', 'float roughnessFactor = clamp(vRough.x + (mottled - .5) * .15, .04, 1.);')
      .replace('#include <metalnessmap_fragment>', 'float metalnessFactor = vRough.y;')
      .replace('#include <emissivemap_fragment>', `
      if (vColor0.a > 0.) {
        bool isRoom = turned.y < .3 && vSize.y > .8 && vSize.x > .4 && vSize.y < 4.;
        totalEmissiveRadiance = isRoom ? room(mix(vec3(1.), vColor0.rgb, .55), vKind.z) * (.5 + vColor0.a * .75) : vColor0.rgb * vColor0.a;
        if (isRoom) { diffuseColor.rgb = vec3(.02); roughnessFactor = .08; }
      }`);
  };
  return material;
}

/** The evening sky from the game's pictures: warm at the horizon, blue above, a low sun and thin clouds. */
export function skyDome(noise) {
  const material = new THREE.ShaderMaterial({
    side: THREE.BackSide, depthWrite: false, fog: false, uniforms: { uNoise: { value: noise }, uSun: { value: SUN }, uHaze: { value: HAZE } },
    vertexShader: 'varying vec3 vD; void main() { vD = position; vec4 p = projectionMatrix * mat4(mat3(modelViewMatrix)) * vec4(position, 1.); gl_Position = p.xyww; }',
    fragmentShader: `varying vec3 vD; uniform sampler2D uNoise; uniform vec3 uSun, uHaze;
      void main() {
        vec3 d = normalize(vD); float h = max(d.y, 0.);
        vec3 c = mix(uHaze, vec3(.50, .60, .70), smoothstep(0., .22, h)); c = mix(c, vec3(.17, .32, .55), smoothstep(.15, .85, h));
        float sun = max(dot(d, uSun), 0.); c += vec3(1., .62, .32) * (pow(sun, 6.) * .28 + pow(sun, 60.) * .5) + vec3(1., .85, .6) * smoothstep(.9993, .9997, sun) * 6.;
        vec2 at = d.xz / (h + .18) * .09; float cloud = texture2D(uNoise, at).r * .6 + texture2D(uNoise, at * 3.1).r * .4;
        c = mix(c, vec3(1., .86, .74), smoothstep(.52, .78, cloud) * smoothstep(.03, .25, h) * .55);
        if (d.y < 0.) c = mix(c, vec3(.13, .13, .14), smoothstep(0., -.12, d.y));
        gl_FragColor = vec4(c, 1.);
        #include <tonemapping_fragment>
        #include <colorspace_fragment>
      }`,
  });
  const dome = new THREE.Mesh(new THREE.SphereGeometry(1, 32, 24), material);
  dome.frustumCulled = false; dome.renderOrder = 10;
  return dome;
}
