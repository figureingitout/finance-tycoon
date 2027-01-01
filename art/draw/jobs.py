# The jobs of .github/workflows/new-look.yml, as JSON. Without the file only.txt it is everything, else only what is in it: kinds (photo), sides (city2) or shares (city2-1).
import json, os
# The short ones first, so that a mistake shows early.
JOBS = [('rooms', 0, 1), ('markphoto', 0, 1)] + [(w, t, 1) for t in range(4) for w in ('mark', 'lights', 'snow', 'leaves')] + [('photo', 0, 8), ('city', 0, 10)] + [('city', t, 4) for t in (1, 2, 3)]
only = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'only.txt'); only = open(only).read().split() if os.path.exists(only) else None
print(json.dumps([dict(what=w, turn=t, part=p, parts=n) for w, t, n in JOBS for p in range(n) if not only or w in only or '%s%d' % (w, t) in only or '%s%d-%d' % (w, t, p) in only]))
