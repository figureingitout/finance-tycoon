// Writes the countries of the world map: content/eras/modern/world.json, from places.json in this folder.
// The outlines come from world-atlas (ISC license), which is made from Natural Earth's public domain files.
//   npm install world-atlas@2 topojson-client@3 topojson-simplify@3 d3-geo@3 polygon-clipping@0.15
//   node tools/world_map/make.mjs <folder with node_modules>
import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const modules = path.resolve(process.argv[2], 'node_modules'), here = path.dirname(new URL(import.meta.url).pathname), pack = path.join(here, '../../content/eras/modern');
const load = name => {
  const about = JSON.parse(fs.readFileSync(path.join(modules, name, 'package.json'), 'utf8'));
  return import(pathToFileURL(path.join(modules, name, about.module || about.main)).href);
};
const topojson = await load('topojson-client'), simple = await load('topojson-simplify'), { geoNaturalEarth1, geoAzimuthalEqualArea, geoArea, geoPath } = await load('d3-geo');
const clip = createRequire(path.join(modules, 'x.js'))('polygon-clipping');
const places = JSON.parse(fs.readFileSync(path.join(here, 'places.json'), 'utf8'));

// The world is this wide and high, and every country has a square of this size for its own page.
const Wide = 12000, High = 6000, Square = 10000;

// Land that two countries claim belongs to nobody on the map: Crimea, Kashmir and the southern Kurils. It is drawn like land that is not open.
const disputed = [
  [[[32.2, 46.12], [33.6, 46.22], [34.6, 46.05], [35.35, 45.5], [36.75, 45.6], [36.75, 44.9], [35.2, 44.3], [33.8, 44.0], [32.0, 44.6], [32.2, 46.12]]],
  [[[73.3, 34.6], [73.7, 33.2], [74.6, 32.6], [75.4, 32.35], [75.9, 32.9], [76.8, 33.05], [77.9, 32.7], [78.5, 32.45], [79.3, 32.4], [79.7, 33.4], [80.3, 34.3], [80.4, 35.4], [79.3, 35.95], [77.8, 35.6], [76.2, 36.0], [74.9, 37.1], [73.0, 36.6], [73.3, 34.6]]],
  [[[145.2, 43.2], [146.2, 43.2], [149.3, 45.3], [148.6, 45.8], [145.2, 44.5], [145.2, 43.2]]],
];
// What a country's own page shows, where parts of it lie far away: west, south, east, north.
const near = { FRA: [-6, 41, 10, 52], ESP: [-10, 35.8, 5, 44.5], NLD: [3, 50, 8, 54], NOR: [4, 57, 32, 72], CHN: [73, 17.5, 136, 54], IND: [68, 6, 98, 36], AUS: [112, -45, 155, -9], GBR: [-9, 49, 2.5, 61], JPN: [128, 30, 146.5, 46] };
const named = { CHN: 'China', DEU: 'Germany', JPN: 'Japan', GBR: 'United Kingdom', IND: 'India', FRA: 'France', ITA: 'Italy', RUS: 'Russia', BRA: 'Brazil', CAN: 'Canada', AUS: 'Australia', MEX: 'Mexico', ESP: 'Spain', KOR: 'South Korea', TUR: 'Turkey', IDN: 'Indonesia', NLD: 'Netherlands', SAU: 'Saudi Arabia', CHE: 'Switzerland', POL: 'Poland', SGP: 'Singapore', ARE: 'United Arab Emirates', NOR: 'Norway', USA: 'United States of America' };

const read = (file, weight) => {
  const raw = JSON.parse(fs.readFileSync(path.join(modules, 'world-atlas', file), 'utf8')), atlas = weight ? simple.simplify(simple.presimplify(raw, simple.sphericalTriangleArea), weight) : raw;
  return { atlas, shape: name => topojson.feature(atlas, atlas.objects.countries.geometries.find(item => item.properties.name === name)).geometry };
};
const parts = geometry => geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates;
const close = ring => ring[0][0] === ring[ring.length - 1][0] && ring[0][1] === ring[ring.length - 1][1] ? ring : [...ring, ring[0]];
function without(geometry, id) {
  if (!['RUS', 'IND', 'CHN'].includes(id)) return geometry;
  // Russia goes on beyond the 180th meridian, so its longitudes do too.
  const whole = parts(geometry).map(part => part.map(ring => close(ring.map(([x, y]) => [x < -100 ? x + 360 : x, y])))).filter(part => part[0].length > 3);
  return { type: 'MultiPolygon', coordinates: disputed.reduce((left, piece) => clip.difference(left, piece), whole) };
}

/** Rings as whole numbers through a projection, the largest first. */
function rings(geometry, project, least, box) {
  const list = [];
  for (const part of parts(geometry)) {
    if (box && !part[0].some(([x, y]) => x >= box[0] && y >= box[1] && x <= box[2] && y <= box[3])) continue;
    const path = geoPath({ stream: out => project.stream(out) }), text = path({ type: 'Polygon', coordinates: [windRight(part[0])] });
    for (const piece of (text || '').split('M').filter(Boolean)) {
      const points = [];
      for (const pair of piece.replace('Z', '').split('L')) {
        const [x, y] = pair.split(',').map(Number), point = [Math.round(x), Math.round(y)], last = points[points.length - 1];
        if (!last || last[0] !== point[0] || last[1] !== point[1]) points.push(point);
      }
      while (points.length > 1 && points[0][0] === points[points.length - 1][0] && points[0][1] === points[points.length - 1][1]) points.pop();
      const size = Math.abs(points.reduce((sum, p, i) => sum + p[0] * points[(i + 1) % points.length][1] - points[(i + 1) % points.length][0] * p[1], 0) / 2);
      if (points.length > 2 && size >= least) list.push({ points, size });
    }
  }
  if (list.length === 0) throw new Error('nothing left');
  return list.sort((a, b) => b.size - a.size).slice(0, 50).map(item => item.points);
}
// Polygon clipping turns rings around, and a ring the wrong way round is the whole globe less the country.
const windRight = ring => geoArea({ type: 'Polygon', coordinates: [ring] }) > 2 * Math.PI ? [...ring].reverse() : ring;
const text = land => '[' + land.map(ring => `{"points": [${ring.flat().join(', ')}]}`).join(', ') + ']';

const far = read('countries-50m.json', 1.2e-5), all = read('countries-10m.json');
const globe = geoNaturalEarth1().rotate([-11, 0]);
const frame = { type: 'MultiPoint', coordinates: [...Array(36).keys()].flatMap(i => [[i * 10 - 168.9, -56], [i * 10 - 168.9, 78]]).concat([[-168.9, 0], [190.9, 0]]) };
globe.fitExtent([[60, 60], [Wide - 60, High - 60]], frame);
globe.precision(0);

const open = new Set([...places.countries.map(item => named[item.id]), named.USA]);
const rest = topojson.merge(far.atlas, far.atlas.objects.countries.geometries.filter(item => !open.has(item.properties.name) && item.properties.name !== 'Antarctica'));
const cutOut = ['Russia', 'India', 'China'].flatMap(name => disputed.flatMap(piece => clip.intersection(piece, parts(far.shape(name)).map(part => part.map(close)).filter(part => part[0].length > 3))));

let points = 0;
const count = land => { points += land.reduce((sum, ring) => sum + ring.length, 0); return land; };
const onGlobe = id => count(rings(without((id === 'SGP' ? all : far).shape(named[id]), id), globe, id === 'SGP' ? 4 : 60));
const lines = places.countries.map(item => {
  const whole = without(all.shape(named[item.id]), item.id), box = near[item.id];
  const seen = { type: 'MultiPolygon', coordinates: box ? parts(whole).filter(part => part[0].some(([x, y]) => x >= box[0] && y >= box[1] && x <= box[2] && y <= box[3])) : parts(whole) };
  const wound = { type: 'MultiPolygon', coordinates: seen.coordinates.map(part => [windRight(part[0])]) }, middle = item.id === 'RUS' ? [97, 62] : geoPath().centroid(wound);
  const project = geoAzimuthalEqualArea().rotate([-middle[0], -middle[1]]).precision(0).fitExtent([[200, 200], [Square - 200, Square - 200]], wound);
  const raw = rings(wound, project, 2500), land = count(raw.map(ring => thin(ring, 1500)).filter(ring => ring.length > 3));
  const at = (project, x, y) => project([x, y]).map(Math.round);
  const cities = item.cities.map(([id, name, north, east, about, size, level, growth, swing, rent, pay, prices, list]) => {
    const [x, y] = at(project, east, north), [wx, wy] = at(globe, east, north);
    return `      {"id": "${id}", "name": "${name}", "x": ${x}, "y": ${y}, "world_x": ${wx}, "world_y": ${wy}, "north": ${Math.round(north * 100)}, "west": ${Math.round(-east * 100)}, "about": "${about}", "size": ${size}, "level": ${level}, "growth": ${growth}, "swing": ${swing}, `
      + `"rent": ${rent}, "pay": ${pay}, "prices": ${prices}, "neighborhoods": [${list.split(',').map(part => `{"name": "${part.split(':')[0]}", "character": "${part.split(':')[1]}"}`).join(', ')}]}`;
  });
  const names = list => '[' + list.map(name => `"${name}"`).join(', ') + ']', part = value => (value / 100).toFixed(4).replace(/0+$/, '').replace(/\.$/, '.0');
  return `    {"id": "${item.id}", "name": "${item.name}", "money": "${item.money}", "part": "${item.part}", "about": "${item.about}", "extra_yield": ${part(item.risk)}, "real_growth": ${part(item.growth)}, "property_tax": ${part(item.property_tax)}, "rent_tax": ${part(item.rent_tax)}, "gain_tax": ${part(item.gain_tax)}, "business_tax": ${part(item.business_tax)}, "buying_fee": ${part(item.buying_fee)}, "costs": ${item.cost}, "number_after": ${item.number_after},\n`
    + `     "streets": ${names(item.streets)}, "owners": ${names(item.owners)}, "first_names": ${names(item.first)},\n     "world_land": ${text(onGlobe(item.id))},\n     "land": ${text(land)},\n     "cities": [\n${cities.join(',\n')}]}`;
});
/** Leaves out points until no corner is flatter than a small triangle of this size. */
function thin(ring, least) {
  const list = [...ring];
  const area = i => { const a = list[(i + list.length - 1) % list.length], b = list[i], c = list[(i + 1) % list.length]; return Math.abs((b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])) / 2; };
  for (;;) {
    let best = -1, small = least;
    for (let i = 0; i < list.length; i++) { const now = area(i); if (now < small) { small = now; best = i; } }
    if (best < 0 || list.length < 5) return list;
    list.splice(best, 1);
  }
}
const home = onGlobe('USA'), plain = count([...rings(rest, globe, 80), ...rings({ type: 'MultiPolygon', coordinates: cutOut }, globe, 5)]);
fs.writeFileSync(path.join(pack, 'world.json'), `{\n  "home_land": ${text(home)},\n  "plain_land": ${text(plain)},\n  "countries": [\n${lines.join(',\n')}\n  ]\n}\n`);
console.log(lines.length + ' countries, ' + places.countries.reduce((sum, item) => sum + item.cities.length, 0) + ' cities, ' + points + ' points');
