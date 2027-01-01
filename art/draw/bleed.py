# Pieces of beach lie side by side, and where two soft edges meet the night shines through as a thin line. So each piece goes on under its
# neighbor for two pixels. Usage: bleed.py <pictures>, before they are made smaller with pngquant.
import sys
import numpy as np
from PIL import Image

for path in sys.argv[1:]:
    picture = Image.open(path).convert('RGBA')
    solid = np.array(picture); solid[(solid[..., :3].max(-1) < 24) & (solid[..., 3] < 250)] = 0 # not the shadows that fall next to the piece
    solid = Image.fromarray(solid); under = Image.new('RGBA', picture.size)
    for left in (2, -2, 1, -1):
        moved = Image.new('RGBA', picture.size); moved.paste(solid, (left, 0)); under.alpha_composite(moved)
    under.alpha_composite(picture); under.save(path)
