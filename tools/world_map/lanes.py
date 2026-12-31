#!/usr/bin/env python3
"""Finds the way ships go between each region of the United States and each country, and writes it into trade.json.

    python3 tools/world_map/lanes.py content/eras/modern

A new country needs one line in PORTS: where its largest port lies, and the point at sea next to it.
Distances are over the globe, so a ship from Los Angeles to Tokyo leaves the map on the left and comes back on the right.
"""
import heapq
import json
import math
import re
import sys

SEAS = {
    'west': (-119, 33.5), 'east': (-73.5, 40.2), 'south': (-94.5, 28.8), 'north': (-87, 43.5),
    # From the Great Lakes to the Atlantic
    'mackinac': (-84.7, 45.8), 'huron': (-82.4, 44.5), 'erie': (-81, 42.2), 'ontario': (-77.5, 43.6), 'quebec': (-71, 47), 'gulf_lawrence': (-61.5, 48.2), 'cabot': (-58, 46.2),
    # Around the Americas
    'halifax': (-63, 43), 'hatteras': (-72, 35), 'bahamas': (-76, 27), 'florida': (-79.6, 25.5), 'keys': (-82.5, 24.2), 'gulf': (-89, 26), 'yucatan': (-85.8, 21.8), 'jamaica': (-79, 16.5), 'colon': (-79.8, 10), 'balboa': (-79.5, 7.5),
    'windward': (-74, 20), 'mona': (-67.5, 19.5), 'natal': (-33, -5), 'cabo_frio': (-40, -23.5), 'acapulco': (-101, 15.5), 'baja': (-113, 24.5), 'seattle': (-126, 47.5),
    # The Atlantic and Europe
    'grand_banks': (-48, 43), 'mid_north': (-28, 48), 'mid': (-40, 36), 'azores': (-22, 37), 'lands_end': (-7, 49), 'channel': (-1.5, 50.2), 'dover': (1.6, 51.1), 'north_sea': (4, 54), 'skagen': (9.5, 58), 'sound': (12.8, 55.4), 'baltic': (18, 55.8),
    'finland': (24, 59.7), 'finisterre': (-10.5, 43.5), 'saint_vincent': (-9.8, 36.6), 'gibraltar': (-5.4, 35.9), 'alboran': (0.5, 37.5), 'sardinia': (8, 38.2), 'liguria': (8.8, 42.5), 'malta': (15, 36), 'crete': (24, 34.6), 'aegean': (25.3, 38.5), 'said': (32.3, 31.8),
    # Around Africa and to Asia
    'suez': (32.6, 29.8), 'red_sea': (38, 20.5), 'mandeb': (43.4, 12.4), 'aden': (50, 13), 'oman': (60, 22.5), 'hormuz': (56.5, 26.3), 'arabia': (66, 14), 'ceylon': (80, 5.3), 'aceh': (94.5, 6.2), 'malacca': (100.5, 3), 'singapore': (104.3, 1.2),
    'verde': (-19, 14), 'liberia': (-11, 3), 'cape': (18, -35.5), 'madagascar': (48, -27), 'mid_indian': (75, -8),
    'south_china': (110, 9), 'hong_kong': (115, 20.5), 'taiwan': (120, 24.8), 'east_china': (123.5, 30.5), 'korea': (129, 34.3), 'kyushu': (130.8, 30.6), 'japan': (140.5, 34.6), 'java': (107.5, -5), 'lombok': (115.7, -9.5),
    # Australia and the Pacific
    'perth': (114, -32), 'bight': (130, -36.5), 'bass': (146, -39.7), 'sydney': (153, -34.5), 'coral': (156, -22), 'fiji': (178, -16), 'hawaii': (-157, 23), 'aleutian': (-175, 47), 'kuril': (160, 42), 'east_pacific': (-150, 40), 'tahiti': (-150, -15),
}
LANES = '''north mackinac huron erie ontario quebec gulf_lawrence cabot halifax east
cabot grand_banks
halifax grand_banks mid_north lands_end channel dover north_sea skagen sound baltic finland
east hatteras bahamas florida keys gulf south
gulf yucatan jamaica colon balboa acapulco baja west seattle
keys yucatan
bahamas windward colon
windward jamaica
east windward
hatteras mona natal cabo_frio
windward mona colon
grand_banks east
grand_banks hatteras
grand_banks azores finisterre lands_end
bahamas mid azores saint_vincent gibraltar alboran sardinia malta crete said suez red_sea mandeb aden arabia ceylon aceh malacca singapore
hatteras mid
mid mid_north
sardinia liguria
crete aegean
finisterre saint_vincent
hormuz oman arabia
oman aden
saint_vincent verde liberia cape madagascar mid_indian java
natal verde
cabo_frio cape
natal cape
madagascar ceylon
singapore south_china hong_kong taiwan east_china korea
taiwan kyushu japan
east_china kyushu
korea kyushu
singapore java lombok perth bight bass sydney coral fiji hawaii west
cape perth
balboa tahiti fiji
japan kuril aleutian seattle
aleutian east_pacific west
hawaii balboa
hawaii japan
coral japan
hong_kong lombok'''.split('\n')
PORTS = {
    'CHN': (121.9, 31, 'east_china'), 'DEU': (8.6, 53.6, 'north_sea'), 'JPN': (139.8, 35.4, 'japan'), 'GBR': (0.6, 51.5, 'dover'), 'IND': (72.8, 18.9, 'arabia'), 'FRA': (0.1, 49.5, 'channel'), 'ITA': (8.9, 44.4, 'liguria'), 'RUS': (30, 59.9, 'finland'),
    'BRA': (-46.3, -24, 'cabo_frio'), 'CAN': (-73.5, 45.5, 'quebec'), 'AUS': (151.2, -33.9, 'sydney'), 'MEX': (-96.1, 19.2, 'gulf'), 'ESP': (-5.4, 36.1, 'gibraltar'), 'KOR': (129, 35.1, 'korea'), 'TUR': (28.9, 40.9, 'aegean'), 'IDN': (106.9, -6.1, 'java'),
    'NLD': (4, 52, 'dover'), 'SAU': (39.1, 21.5, 'red_sea'), 'CHE': (4, 52, 'dover'), 'POL': (18.7, 54.4, 'baltic'), 'SGP': (103.8, 1.2, 'singapore'), 'ARE': (55, 25, 'hormuz'), 'NOR': (10.6, 59.2, 'skagen'),
}
# West coast ports of countries that have one there
OTHER_PORTS = {('CAN', 'west'): (-123.2, 49.2, 'seattle'), ('MEX', 'west'): (-104.3, 19, 'acapulco')}
REGIONS = ['north', 'east', 'south', 'west']


def apart(a, b):
    (x, y), (u, v) = [(math.radians(p[0]), math.radians(p[1])) for p in (a, b)]
    return 6371 * math.acos(min(1, math.sin(y) * math.sin(v) + math.cos(y) * math.cos(v) * math.cos(x - u)))


def globe(east, north):
    """The same projection as make.mjs, before it is made larger."""
    x, y = math.radians((east - 11 + 180) % 360 - 180), math.radians(north)
    p, q = y * y, y ** 4
    return x * (0.8707 - 0.131979 * p + q * (-0.013791 + q * (0.003971 * p - 0.001529 * q))), y * (1.007226 + p * (0.015085 + q * (-0.044475 + 0.028874 * p - 0.005916 * q)))


def main(pack):
    world = json.load(open(pack + '/world.json'))
    known = [(globe(-c['west'] / 100, c['north'] / 100), (c['world_x'], c['world_y'])) for n in world['countries'] for c in n['cities']]

    def line(i):
        n, sa, sb = len(known), sum(k[0][i] for k in known), sum(k[1][i] for k in known)
        slope = (n * sum(k[0][i] * k[1][i] for k in known) - sa * sb) / (n * sum(k[0][i] ** 2 for k in known) - sa * sa)
        return slope, (sb - slope * sa) / n
    fit = [line(0), line(1)]

    def at(east, north):
        return [round(value * a + b) for value, (a, b) in zip(globe(east, north), fit)]
    assert all(abs(at(-c['west'] / 100, c['north'] / 100)[0] - c['world_x']) < 3 for n in world['countries'] for c in n['cities'])

    near = {name: {} for name in SEAS}
    for lane in LANES:
        names = lane.split()
        for a, b in zip(names, names[1:]):
            near[a][b] = near[b][a] = apart(SEAS[a], SEAS[b])

    def way(start, end):
        heap, seen = [(0, start, [start])], set()
        while heap:
            far, name, path = heapq.heappop(heap)
            if name == end:
                return path
            if name in seen:
                continue
            seen.add(name)
            for other, more in near[name].items():
                heapq.heappush(heap, (far + more, other, path + [other]))
        raise SystemExit('No way from ' + start + ' to ' + end)

    text = open(pack + '/trade.json').read()
    text = re.sub(r'  "seas": \{.*?\n  \},\n', '', text, flags=re.S)
    text = re.sub(r', "port": \[[^]]*\], "lanes": \{[^}]*\}', '', text)
    used = set()
    for country in json.loads(text)['countries']:
        lanes = {}
        for region in REGIONS:
            sea = OTHER_PORTS.get((country['id'], region), PORTS[country['id']])[2]
            lanes[region] = ' '.join(way(region, sea))
            used.update(lanes[region].split())
        port = at(*PORTS[country['id']][:2])
        start = text.index('{"id": "' + country['id'] + '"')
        spot = text.index(', "makes"', start)
        text = text[:spot] + ', "port": ' + json.dumps(port) + ', "lanes": ' + json.dumps(lanes) + text[spot:]
    seas = ',\n'.join('    "%s": [%d, %d]' % (name, *at(*SEAS[name])) for name in SEAS if name in used)
    text = text.replace('  "countries": [', '  "seas": {\n' + seas + '\n  },\n  "countries": [')
    json.loads(text)
    open(pack + '/trade.json', 'w').write(text)


main(sys.argv[1])
