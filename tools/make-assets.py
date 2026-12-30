"""Draws the app's icons and tiles. Needs Pillow. Run from anywhere: python tools/make-assets.py"""
import os
from PIL import Image, ImageDraw

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'app', 'Assets')
os.makedirs(OUT, exist_ok=True)

def mark(size):
    """An open box seen from the front, with an arrow dropping into it. Drawn at 4x and shrunk."""
    s = size * 4
    m = Image.new('L', (s, s), 0)
    d = ImageDraw.Draw(m)
    p = lambda *xy: [(x * s, y * s) for x, y in xy]
    w = max(1, round(s * 0.062))
    d.line(p((.14, .50), (.14, .88), (.86, .88), (.86, .50)), fill=255, width=w, joint='curve')      # the box
    for x in (.14, .86): d.ellipse([x * s - w / 2, .50 * s - w / 2, x * s + w / 2, .50 * s + w / 2], fill=255)
    for a, b in (((.14, .50), (.03, .34)), ((.86, .50), (.97, .34))):                                  # its flaps
        d.line(p(a, b), fill=255, width=w)
        d.ellipse([b[0] * s - w / 2, b[1] * s - w / 2, b[0] * s + w / 2, b[1] * s + w / 2], fill=255)
    d.rectangle([.435 * s, .08 * s, .565 * s, .48 * s], fill=255)                                       # the arrow
    d.polygon(p((.27, .44), (.73, .44), (.50, .74)), fill=255)
    image = Image.new('RGBA', (s, s), (255, 255, 255, 0))
    image.putalpha(m)
    return image.resize((size, size), Image.LANCZOS)

# See-through, so Start shows them in the phone's accent colour like the built-in apps.
for name, w, h, scale in (('Square71', 71, 71, .60), ('Square150', 150, 150, .46), ('Wide310', 310, 150, .50), ('Square310', 310, 310, .42),
                          ('Square44', 44, 44, .80), ('StoreLogo', 50, 50, .80), ('Splash', 620, 300, .50)):
    for percent in (100, 140, 200, 240, 400) if name != 'Splash' else (100, 200):
        W, H = round(w * percent / 100), round(h * percent / 100)
        plate = Image.new('RGBA', (W, H), (0, 0, 0, 0))
        size = int(min(W, H) * scale)
        plate.alpha_composite(mark(size), ((W - size) // 2, (H - size) // 2))
        plate.save(os.path.join(OUT, f'{name}.scale-{percent}.png'), optimize=True)
