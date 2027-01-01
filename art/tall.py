# Buildings that got floors on top, a side wing or a pool. Same look and same lit windows as the pictures of city.py and grand.py, only bigger.
# Usage: tall.py <folder> <part> <parts> [names...]
import json, os, sys, time
import city, grand, ranch, shore
# kind: parts with at least this many floors grow, by this many floors. Kinds with 99 only grow in the part that adds kit.MORE itself.
TALL = dict(cottage=(1, 1), house=(1, 1), townhouse=(1, 1), walkup=(1, 2), apartments=(1, 2), home_tower=(5, 5), shop=(1, 1), shop_row=(1, 1),
            office_small=(1, 2), office_block=(1, 3), office_tower=(5, 7), hotel=(1, 3), residence=(5, 4), luxury_tower=(99, 11), grand_hotel=(5, 5), resort=(5, 3), skyscraper=(99, 14),
            shopping_center=(1, 1), villa=(99, 1), mansion=(1, 1), estate=(1, 1), gallery=(1, 1), grand_mall=(1, 2), ranch_house=(99, 1), ranch=(99, 1), beach_cottage=(99, 1), beach_shop=(99, 1))
now = [1, 0]
def grow(fl): return fl + now[1] if fl >= now[0] else fl
bldg, wing, home = city.bldg, grand.wing, city.home
def tall_bldg(G, m, R, x, y, w, d, fl, *a, **k): return bldg(G, m, R, x, y, w, d, grow(fl), *a, **k)
def tall_wing(G, m, R, x, y, w, d, fl, *a, **k): return wing(G, m, R, x, y, w, d, grow(fl), *a, **k)
def tall_home(G, m, R, w, d, fl, *a, **k): return home(G, m, R, w, d, grow(fl), *a, **k)
city.bldg = grand.bldg = tall_bldg; grand.wing = tall_wing; city.home = tall_home
WIDE = ('cottage', 'house', 'villa', 'mansion', 'estate', 'ranch_house', 'ranch', 'beach_cottage'); POOL = ('cottage', 'house', 'mansion', 'ranch_house', 'ranch', 'beach_cottage')
def looks(kind):
    """Every mix of a new story, a side wing and a pool that this kind can have, but not the plain one."""
    for wide in (False, True) if kind in WIDE else (False,):
        for pool in (False, True) if kind in POOL else (False,):
            for tall in (False, True):
                if tall or wide or pool: yield tall, wide, pool
if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); part, parts = int(sys.argv[2]), int(sys.argv[3])
    names = sys.argv[4:] or sorted((n for n in city.T if n.rsplit('-', 1)[0] in TALL), key=lambda n: -city.T[n][0] * city.T[n][1] * (city.T[n][2] + 10))
    jobs = [(n,) + look for n in names for look in looks(n.rsplit('-', 1)[0])]
    for i, (n, tall, wide, pool) in enumerate(jobs):
        kind, k = n.rsplit('-', 1); name = kind + '_tall' * tall + '_wide' * wide + '_pool' * pool + '-' + k
        if i % parts != part or os.path.exists('%s/%s.json' % (folder, name)): continue
        now[:] = TALL[kind] if tall else (99, 0); city.MORE[0] = now[1]; city.ADDED.clear(); city.ADDED.update(['wide'] * wide + ['pool'] * pool)
        t = time.time(); w, d, h, f = city.T[n]; own = '%s/part%d' % (folder, part); os.makedirs(own, exist_ok=True)
        city.shot(own, n, w, d, h + now[1] * city.FH, f, int(os.environ.get('SAMPLES', '48')))
        for e in ('png', 'json'):
            if os.path.exists('%s/%s.%s' % (own, n, e)): os.replace('%s/%s.%s' % (own, n, e), '%s/%s.%s' % (folder, name, e))
        print('DONE', name, round(time.time() - t, 1), flush=True)
