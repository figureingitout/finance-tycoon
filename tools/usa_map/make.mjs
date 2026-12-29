// Writes the states and the cities of the map: content/eras/modern/states.json and the cities in map.json.
// The outlines come from us-atlas (ISC license), which is made from public files of the U.S. Census Bureau.
//   npm install us-atlas@3 topojson-client@3 topojson-simplify@3 d3-geo@3
//   node tools/usa_map/make.mjs <folder with node_modules>
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const modules = path.resolve(process.argv[2], 'node_modules'), here = path.dirname(new URL(import.meta.url).pathname), pack = path.join(here, '../../content/eras/modern');
const load = name => {
  const about = JSON.parse(fs.readFileSync(path.join(modules, name, 'package.json'), 'utf8'));
  return import(pathToFileURL(path.join(modules, name, about.module || about.main)).href);
};
const topojson = await load('topojson-client'), simple = await load('topojson-simplify'), { geoAlbersUsa } = await load('d3-geo');
const places = JSON.parse(fs.readFileSync(path.join(here, 'places.json'), 'utf8'));

// Ten units for one of the atlas, so everything can be a whole number, and room on the left for the islands of Alaska.
const Units = 10, Left = 600, Least = 14, Detail = 1.6;
let atlas = JSON.parse(fs.readFileSync(path.join(modules, 'us-atlas/states-albers-10m.json'), 'utf8'));
atlas = simple.filter(simple.simplify(simple.presimplify(atlas), Detail), simple.filterAttachedWeight(atlas, Least));
const outlines = new Map(topojson.feature(atlas, atlas.objects.states).features.map(state => [state.properties.name, state.geometry]));
const project = geoAlbersUsa().scale(1300).translate([487.5, 305]);

function rings(geometry) {
  const all = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates;
  return all.map(parts => parts[0].slice(0, -1)).map(ring => {
    const points = [];
    for (const [x, y] of ring) {
      const point = [Math.round(x * Units) + Left, Math.round(y * Units)], last = points[points.length - 1];
      if (!last || last[0] !== point[0] || last[1] !== point[1]) points.push(point);
    }
    return points;
  }).filter(ring => ring.length > 2).sort((a, b) => b.length - a.length);
}

let points = 0;
const states = places.states.map(([id, name, income, property]) => {
  const land = rings(outlines.get(id === 'DC' ? 'District of Columbia' : name));
  points += land.reduce((sum, ring) => sum + ring.length, 0);
  const text = land.map(ring => `{"points": [${ring.flat().join(', ')}]}`).join(', ');
  return `    {"id": "${id}", "name": "${name}", "income_tax": ${(income / 100).toFixed(3)}, "property_tax": ${(property / 100).toFixed(3)}, "by_road": ${id !== "HI"}, "land": [${text}]}`;
});
fs.writeFileSync(path.join(pack, 'states.json'), `{\n  "states": [\n${states.join(',\n')}\n  ]\n}\n`);

const file = path.join(pack, 'map.json'), map = JSON.parse(fs.readFileSync(file, 'utf8')), before = new Map(map.cities.map(city => [city.id, city]));
const line = (id, name, state, north, west, rent, pay, prices, city) => {
  const at = project([-west, north]), x = Math.round(at[0] * Units) + Left, y = Math.round(at[1] * Units);
  const parts = city.neighborhoods.map(part => `{"name": "${part.name}", "character": "${part.character}"}`).join(', ');
  return `    {"id": "${id}", "name": "${name}", "state": "${state}", "x": ${x}, "y": ${y}, "north": ${Math.round(north * 100)}, "west": ${Math.round(west * 100)}, "region": "${city.region}", "about": "${city.about}", `
    + `"size": ${city.size}, "level": ${city.level.toFixed(2)}, "growth": ${city.growth}, "swing": ${city.swing}, "rent": ${rent.toFixed(2)}, "pay": ${pay.toFixed(2)}, "prices": ${prices.toFixed(2)}, "neighborhoods": [${parts}]}`;
};
const lines = places.old.map(([id, name, state, north, west, rent, pay, prices, about]) => {
  const old = before.get(id);
  return line(id, name, state, north, west, rent, pay, prices, { ...old, region: id === 'maplemouth' ? 'east' : old.region, about: about || old.about });
});
for (const [id, name, state, north, west, rent, pay, prices, about, region, size, level, growth, swing, parts] of places.new)
  lines.push(line(id, name, state, north, west, rent, pay, prices, { about, region, size, level, growth, swing, neighborhoods: parts.split(',').map(part => ({ name: part.split(':')[0], character: part.split(':')[1] })) }));
let text = fs.readFileSync(file, 'utf8');
const start = text.indexOf('  "cities": ['), end = text.indexOf('  "streets": [');
text = text.slice(0, start) + `  "cities": [\n${lines.join(',\n')}\n  ],\n` + text.slice(end);
fs.writeFileSync(file, text);
console.log(states.length + ' states with ' + points + ' points, ' + lines.length + ' cities');
