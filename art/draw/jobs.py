# The jobs of .github/workflows/new-look.yml, as JSON. Without the file only.txt it is everything, else only the kinds in it.
import json, os
JOBS = [('city', 0, 10)] + [('city', t, 4) for t in (1, 2, 3)] + [('photo', 0, 8), ('rooms', 0, 1), ('markphoto', 0, 1)] + [(w, t, 1) for w in ('lights', 'snow', 'leaves', 'mark') for t in range(4)]
only = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'only.txt'); only = open(only).read().split() if os.path.exists(only) else None
print(json.dumps([dict(what=w, turn=t, part=p, parts=n) for w, t, n in JOBS for p in range(n) if not only or w in only or '%s%d' % (w, t) in only]))
