# Turns the pictures that moments.py drew into the files the app fills the screen with. The words stand at the bottom, so it gets darker there.
# Usage: moments_to_jpg.py <folder with PNGs> <folder for the files>
import os, sys
import numpy as np
from PIL import Image
source, target = sys.argv[1:3]
os.makedirs(target, exist_ok=True)
for name in sorted(os.listdir(source)):
    if not name.endswith(('-dim.png', '-lit.png')): continue
    im = np.asarray(Image.open(os.path.join(source, name)).convert('RGB')).astype(float); h = im.shape[0]
    t = ((np.arange(h) + .5) / h - .54) / .46
    a = np.where(t < 0, 0, np.where(t < .4, t / .4 * .72, .72 + (t - .4) / .6 * .13))[:, None, None]
    # A trace of noise, or the evening sky shows steps.
    im = im * (1 - a) + np.array([10, 18, 36]) * a + np.random.default_rng(1).uniform(-.7, .7, im.shape[:2])[:, :, None]
    Image.fromarray(np.clip(im + .5, 0, 255).astype('uint8')).save(os.path.join(target, name[:-4] + '.jpg.bytes'), 'JPEG', quality=86, optimize=True)
