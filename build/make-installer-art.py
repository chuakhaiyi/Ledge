"""Draws the pictures the Ledge installer shows (the side panel on the first and last pages, and the
small top-right picture on the other pages).

Both pictures are see-through: the sticky notes sit straight on the setup window's own colour, so
they look the same in light and dark mode instead of a pasted-in block.

Run once after changing the look: python build/make-installer-art.py
Writes PNGs to build/art/ at 100%, 150% and 200% scale so the setup window stays sharp on any screen.
Needs Pillow (pip install pillow).
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

root = Path(__file__).resolve().parent
out = root / 'art'
out.mkdir(exist_ok=True)

BUTTER, SKY, MOSS, COPPER = (240, 223, 174), (191, 210, 214), (199, 210, 184), (179, 94, 40)


def notes(width, height, cards):
    """cards: (colour, angle, centre x, centre y, size) as fractions of the picture."""
    s = 4  # draw large, then shrink, for smooth edges
    w, h = width * s, height * s
    image = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    for color, angle, cx, cy, size in cards:
        side = int(min(w, h) * size)
        pad = side // 3
        card = Image.new('RGBA', (side + pad * 2, side + pad * 2), (0, 0, 0, 0))
        box = (pad, pad, pad + side, pad + side)
        radius = side * .07
        shadow = Image.new('RGBA', card.size, (0, 0, 0, 0))
        ImageDraw.Draw(shadow).rounded_rectangle((box[0], box[1] + side * .04, box[2], box[3] + side * .04), radius, fill=(0, 0, 0, 70))
        card = Image.alpha_composite(card, shadow.filter(ImageFilter.GaussianBlur(side * .05)))
        d = ImageDraw.Draw(card)
        d.rounded_rectangle(box, radius, fill=color + (255,))
        ink = tuple(round(c * .62) for c in color) + (255,)
        for i in range(3):  # a few written lines
            y = box[1] + side * (.30 + i * .18)
            d.rounded_rectangle((box[0] + side * .16, y, box[0] + side * (.84 - (i == 2) * .25), y + side * .045), side * .03, fill=ink)
        card = card.rotate(angle, resample=Image.BICUBIC, expand=True)
        image.alpha_composite(card, (int(w * cx - card.width / 2), int(h * cy - card.height / 2)))
    return image.resize((width, height), Image.LANCZOS)


SIDE = [(BUTTER, -9, .40, .40, .46), (SKY, 7, .60, .50, .46), (MOSS, -3, .46, .61, .46)]
SMALL = [(COPPER, 8, .58, .46, .60), (BUTTER, -6, .44, .54, .62)]

for scale in (100, 150, 200):
    notes(round(164 * scale / 100), round(314 * scale / 100), SIDE).save(out / f'side-{scale}.png')
    notes(round(55 * scale / 100), round(55 * scale / 100), SMALL).save(out / f'small-{scale}.png')
print('Wrote installer pictures to', out)
