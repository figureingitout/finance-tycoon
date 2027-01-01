# Collects the sizes of the pictures for a check against src/Screens/CitySprites.cs. Usage: places.py <drawn> <file>
import glob, json, os, sys
json.dump({'/'.join(p[:-5].split(os.sep)[-2:]): json.load(open(p)) for p in sorted(glob.glob(sys.argv[1] + '/city*/*.json'))}, open(sys.argv[2], 'w'), indent=0)
