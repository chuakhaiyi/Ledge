"""Draws the pictures the Ledge installer shows (the tall side panel and the small top-right icon).

Run once after changing the look: python build/make-installer-art.py
Writes PNGs to build/art/ at 100%, 150% and 200% scale so the setup window stays sharp on any screen.
Needs Pillow (pip install pillow).
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageFont

root = Path(__file__).resolve().parent
out = root / 'art'
out.mkdir(exist_ok=True)
icon = Image.open(root.parent / 'assets' / 'icon.png').convert('RGBA')

COPPER_TOP, COPPER_BOTTOM = (179, 94, 40), (106, 50, 20)
NOTES = [((240, 223, 174), -9, (0.32, 0.45)), ((191, 210, 214), 7, (0.66, 0.54)), ((199, 210, 184), -3, (0.42, 0.68))]


def font(size, bold=True):
    for name in (['segoeuib.ttf', 'seguisb.ttf'] if bold else ['segoeui.ttf']):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def side(width, height):
    s = 4  # draw large, then shrink, for smooth edges
    w, h = width * s, height * s
    image = Image.new('RGBA', (w, h))
    pixels = image.load()
    for y in range(h):
        t = y / (h - 1)
        row = tuple(round(a + (b - a) * t) for a, b in zip(COPPER_TOP, COPPER_BOTTOM)) + (255,)
        for x in range(w):
            pixels[x, y] = row

    note = int(w * 0.36)
    for color, angle, (cx, cy) in NOTES:
        card = Image.new('RGBA', (note + 80 * s, note + 80 * s), (0, 0, 0, 0))
        d = ImageDraw.Draw(card)
        box = (40 * s, 40 * s, 40 * s + note, 40 * s + note)
        shadow = Image.new('RGBA', card.size, (0, 0, 0, 0))
        ImageDraw.Draw(shadow).rounded_rectangle((box[0], box[1] + 6 * s, box[2], box[3] + 6 * s), 6 * s, fill=(40, 16, 4, 110))
        card = Image.alpha_composite(card, shadow.filter(ImageFilter.GaussianBlur(8 * s)))
        d = ImageDraw.Draw(card)
        d.rounded_rectangle(box, 6 * s, fill=color + (255,))
        for i in range(3):  # a few written lines
            y = box[1] + note * (0.30 + i * 0.18)
            d.rounded_rectangle((box[0] + note * 0.16, y, box[0] + note * (0.84 - (i == 2) * 0.25), y + 3 * s), 2 * s, fill=tuple(round(c * .62) for c in color) + (255,))
        card = card.rotate(angle, resample=Image.BICUBIC, expand=True)
        image.alpha_composite(card, (int(w * cx - card.width / 2), int(h * cy - card.height / 2)))

    mark = int(w * 0.34)
    image.alpha_composite(icon.resize((mark, mark), Image.LANCZOS), ((w - mark) // 2, int(h * 0.08)))
    d = ImageDraw.Draw(image)
    f = font(int(w * 0.17))
    text = 'Ledge'
    tw = d.textlength(text, font=f)
    d.text(((w - tw) / 2, h * 0.86), text, font=f, fill=(247, 246, 243, 255))
    return image.resize((width, height), Image.LANCZOS).convert('RGB')


for scale in (100, 150, 200):
    side(round(164 * scale / 100), round(314 * scale / 100)).save(out / f'side-{scale}.png')
    size = round(55 * scale / 100)
    small = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    small.alpha_composite(icon.resize((size, size), Image.LANCZOS))
    small.save(out / f'small-{scale}.png')
print('Wrote installer pictures to', out)
