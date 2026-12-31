# The gold letters in silver, for the names of rivals. Usage: silver.py <folder with the gold letters> <folder for the silver ones>
import os, sys
from PIL import Image

gold, silver = sys.argv[1:3]
os.makedirs(silver, exist_ok=True)
for name in sorted(os.listdir(gold)):
    if not name.endswith('.png'): continue
    picture = Image.open(gold + '/' + name).convert('RGBA'); red, green, blue, clear = picture.split()
    # The gold's red is its brightness already. Silver is the same brightness with a little blue in it.
    done = Image.merge('RGBA', (red.point(lambda v: round(v * .86)), red.point(lambda v: round(v * .91)), red.point(lambda v: min(255, round(v * .99))), clear))
    done.save(silver + '/' + name, optimize=True)
