# Turns the photos that photos.py drew into the small JPG files the game carries.
# Usage: photos_to_jpg.py <folder with PNGs> <folder for JPGs>
import os, sys
from PIL import Image
source, target = sys.argv[1:3]
os.makedirs(target, exist_ok=True)
for name in sorted(os.listdir(source)):
    if not name.endswith('.png'): continue
    out = os.path.join(target, name[:-4] + '.jpg')
    if os.path.exists(out) and os.path.getmtime(out) >= os.path.getmtime(os.path.join(source, name)): continue
    # A multiple of 8 on both sides, which the phone's picture format needs.
    Image.open(os.path.join(source, name)).convert('RGB').resize((1008, 704), Image.LANCZOS).save(out, quality=82, optimize=True, progressive=False)
