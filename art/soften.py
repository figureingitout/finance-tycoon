"""Fades the cut-off shadows of the building pictures, as app/Unity/Assets/Editor/SoftEdges.cs does when the app is built.
python3 soften.py <folder with pictures> <new folder>      Only for screenshots: the pictures in the app's folder stay as they are."""
import glob, os, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image

SIDES, ENDS = .22, .12


def soften(job):
    source, target = job
    im = np.array(Image.open(source).convert('RGBA')); h, w = im.shape[:2]
    if os.path.basename(os.path.dirname(source)).startswith('city'):
        shade = (im[..., :3].max(-1) < 40) & (im[..., 3] < 235)
        x, y = np.arange(w), np.arange(h)
        near = np.minimum((np.minimum(x, w - 1 - x) / (w * SIDES))[None, :], (np.minimum(y, h - 1 - y) / (h * ENDS))[:, None]).clip(0, 1)
        im[..., 3] = np.where(shade, im[..., 3] * (near * near * (3 - 2 * near)), im[..., 3]).astype('uint8')
    os.makedirs(os.path.dirname(target), exist_ok=True)
    Image.fromarray(im).save(target, compress_level=1)


if __name__ == '__main__':
    a, b = sys.argv[1:3]
    jobs = [(f, os.path.join(b, os.path.relpath(f, a))) for f in glob.glob(a + '/**/*.png', recursive=True)]
    with ProcessPoolExecutor(4) as pool: list(pool.map(soften, jobs))
    print(len(jobs))
