# Notes where the pictures of lights, snow and leaves show anything, so that a turning map only draws those parts.
# Usage, after layers.py: coats_to_file.py <Art folder> <city-coats.bytes>
import os, sys
import numpy as np
from PIL import Image
art, target = sys.argv[1:3]
cells, count = 16, 0
with open(target, 'wb') as out:
    for kind in ('leaves', 'lights', 'snow'):
        for side in range(4):
            folder = kind + str(side)
            for name in sorted(os.listdir(os.path.join(art, folder))):
                if not name.endswith('.png'): continue
                seen = np.asarray(Image.open(os.path.join(art, folder, name)).convert('RGBA'))[:, :, 3] > 10
                high, wide = seen.shape
                rows, columns = np.nonzero(seen)
                grid = np.zeros((cells, cells), bool)
                grid[rows * cells // high, columns * cells // wide] = True
                whole = (folder + '/' + name[:-4]).encode()
                out.write(bytes([len(whole)]) + whole + np.packbits(grid, axis=1, bitorder='little').tobytes())
                count += 1
print(count, 'pictures,', os.path.getsize(target), 'bytes')
