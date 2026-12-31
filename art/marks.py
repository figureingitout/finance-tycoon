# Which parts of a picture a player can paint: walls red, roof green, front door blue. Same size and place as the picture itself.
# Usage: marks.py <folder> <part> <parts> [names...]   (TURNS and SMALL as in city.py)
import os, sys, time
import kit, city, grand, ranch, homes
from kit import mat
NOW = {}
quad, facade, hip, dormer, home = kit.Geo.quad, kit.facade, grand.hip, grand.dormer, city.home
def tagged(s, m, *a): return quad(s, mat(NOW[m.name], '#ffffff') if m.name in NOW else m, *a)
kit.Geo.quad = tagged
class As:
    """While a part of a building is drawn, these materials are paint."""
    def __init__(s, **names): s.new = names
    def __enter__(s): s.old = dict(NOW); NOW.update({k: v for k, v in s.new.items() if k})
    def __exit__(s, *_): NOW.clear(); NOW.update(s.old)
LUXURY = {}
def own_facade(G, m, R, o, u, n, ln, z0, fl, st, wall, *a, **k):
    with As(**({wall: 'W'} if LUXURY.get('walls') and wall in LUXURY['walls'] else {})): facade(G, m, R, o, u, n, ln, z0, fl, st, wall, *a, **k)
def own_hip(G, mt, *a, **k):
    with As(**({mt.name: 'R'} if LUXURY else {})): hip(G, mt, *a, **k)
def own_dormer(G, m, x, y, z, ax, roof):
    with As(**{roof: 'R'}): dormer(G, m, x, y, z, ax, roof)
def own_home(G, m, R, w, d, fl, wall, roof, *a, **k):
    with As(**{wall: 'W', roof: 'R', 'navy': 'D'}): home(G, m, R, w, d, fl, wall, roof, *a, **k)
kit.facade = city.facade = grand.facade = ranch.facade = own_facade; grand.hip = own_hip; grand.dormer = own_dormer; city.home = own_home
def mark_of(name):
    kind = name.rsplit('-', 1)[0]; w, d, h, f = city.T[name]
    def g(G, m, R):
        LUXURY.clear()
        if kind == 'townhouse':
            LUXURY['walls'] = {'redbrick', 'lime', 'brown', 'sage', 'buff'}
            with As(navy='D'): f(G, m, R)
        elif kind == 'villa':
            LUXURY['walls'] = {'white', 'lime'}
            with As(concrete='R'): f(G, m, R)
        elif kind in ('mansion', 'estate'):
            LUXURY['walls'] = {'marble', 'redbrick', 'stone', 'white'}
            with As(wine='D'): f(G, m, R)
        elif kind in ('ranch', 'ranch_house'):
            with As(navy='D', **RANCH[name]): f(G, m, R)
        else: f(G, m, R)
        LUXURY.clear()
    return w, d, h, g
# The barn, the fence and the stone parts keep their own look.
RANCH = {'ranch_house-0': dict(redbrick='W', shingle='R', clap='W'), 'ranch_house-1': dict(clap='W', tin='R'), 'ranch_house-2': dict(buff='W', tile='R'), 'ranch-0': dict(clap='W', shingle='R'), 'ranch-1': dict(fieldstone='W')}
KINDS = ('cottage', 'house', 'townhouse', 'villa', 'mansion', 'estate', 'ranch_house', 'ranch')
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3]); os.makedirs(folder, exist_ok=True)
    names = sys.argv[4:] or [n for n in city.T if n.rsplit('-', 1)[0].split('_')[0] in KINDS]
    city.render, city.fade = homes.mark, lambda *a: None
    for i, n in enumerate(names):
        if i % parts != part: continue
        t = time.time(); w, d, h, g = mark_of(n); city.shot(folder, n, w, d, h, g, 0); print('DONE', n, round(time.time() - t, 1), flush=True)
