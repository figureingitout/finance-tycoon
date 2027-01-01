# The Android icon, made from the iPhone's. Android cuts every icon into a shape of its own, often a circle, so the
# picture is smaller and its dark ground goes on around it. python art/android_icon.py
import numpy as np
from PIL import Image, ImageFilter
ALL, PICTURE = 432, 250  # Android shows at most the 288 pixels in the middle.
icon = Image.open('app/ios/icon.png').convert('RGB')
small = icon.resize((PICTURE, PICTURE), Image.LANCZOS)
rim = (ALL - PICTURE) // 2
soft = np.asarray(icon.resize((PICTURE, PICTURE), Image.LANCZOS).filter(ImageFilter.GaussianBlur(3)))
ground = Image.fromarray(np.pad(soft, ((rim, rim), (rim, rim), (0, 0)), mode='edge')).filter(ImageFilter.GaussianBlur(9))
fade = Image.new('L', (PICTURE, PICTURE), 0)
fade.paste(255, (7, 3, PICTURE - 7, PICTURE - 7))
ground.paste(small, (rim, rim), fade.filter(ImageFilter.GaussianBlur(2)))
ground.save('app/android/res/mipmap-xxxhdpi/bricks_picture.png', optimize=True)
