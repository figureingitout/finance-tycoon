"""Where words stand on a picture of the screen, for the trial on a simulated phone.
find_words.py <picture> [words]: prints the middle as "x y" and fails if they are not there. Without words, prints all lines."""
import os
import subprocess
import sys

from PIL import Image, ImageOps

# On a busy computer, several threads wait for each other and take a hundred times as long as one.
QUICK = {**os.environ, "OMP_THREAD_LIMIT": "1"}


def lines(path):
    """Every run of words that stand close together, with its edges."""
    picture = Image.open(path).convert("L")
    found = []
    # Light words on dark, and dark words on light buttons.
    for look in (ImageOps.invert(picture), picture, picture.point(lambda light: 255 if light > 140 else 0)):
        look = ImageOps.autocontrast(look)
        look.save("look.png")
        table = subprocess.run(["tesseract", "look.png", "-", "--psm", "11", "tsv"], capture_output=True, text=True, check=True, env=QUICK).stdout
        last = None
        for row in table.splitlines()[1:]:
            cells = row.split("\t")
            if len(cells) < 12 or not cells[11].strip() or float(cells[10]) < 30:
                continue
            left, top, width, height = map(int, cells[6:10])
            if last == cells[1:5]:
                line = found[-1]
                line[:] = [line[0] + " " + cells[11], line[1], min(line[2], top), left + width, max(line[4], top + height)]
            else:
                found.append([cells[11], left, top, left + width, top + height])
            last = cells[1:5]
    return found


if __name__ == "__main__":
    all_lines = lines(sys.argv[1])
    if len(sys.argv) < 3:
        print("\n".join(dict.fromkeys(line[0] for line in all_lines)))
        sys.exit()
    wanted = sys.argv[2].lower()
    fitting = [line for line in all_lines if wanted in line[0].lower()]
    if not fitting:
        sys.exit("\"" + sys.argv[2] + "\" is not on the screen. There is: " + " | ".join(dict.fromkeys(line[0] for line in all_lines)))
    text, left, top, right, bottom = min(fitting, key=lambda line: len(line[0]))
    start = text.lower().index(wanted) + len(wanted) / 2  # The words may be only a part of the line.
    print(int(left + (right - left) * start / len(text)), (top + bottom) // 2)
