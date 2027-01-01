# Pieces of beach lie side by side. The outermost pixels of a drawn piece are soft and a little dark, which shows as a thin line where two pieces
# meet. So the last pixels of every row take the color from a little further in, and the piece goes on under its neighbor as if it were solid.
# Usage: bleed.py <pictures>, before they are made smaller with pngquant.
import sys
import numpy as np
from PIL import Image

for path in sys.argv[1:]:
    picture = np.array(Image.open(path).convert('RGBA')); wide = picture.shape[1]
    band = max(3, round(wide / 300)) # pixels
    for row in picture:
        for line in (row, row[::-1]): # from the left and from the right
            seen = np.nonzero(line[:, 3] >= 60)[0]
            if len(seen) == 0: continue
            first = seen[0]; inner = first + band
            if inner + 20 >= wide or line[first:inner + 20, 3].min() < 60: continue # a lamp or a pole that stands out, not the piece
            line[max(0, first - 2):inner] = line[inner]
    Image.fromarray(picture).save(path)
