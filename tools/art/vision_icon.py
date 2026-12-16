"""Draws the Enhanced vision buff's icon (content/visor/enhancedvision.png) in the game's style for buffs.

The game draws an affliction's icon in grey and tints it with the affliction's colour, and nearly every buff shares one
frame (Hyperactivity, Strengthen, the resistances: Content/UI/MainIconsAtlas.png and the talents' icons): a shield
filling the 128 px cell, its top rising to a point, its sides straight and then curving to a point below; from its edge
inward a black outline 2.5 px wide, a flat light grey rim 6 px wide and a near-black field; on the field one bold symbol
in white shading to light grey downward. Measured on the game's own shield; the outline here is a curve through those
measurements, drawn eight times larger and reduced.

The symbol: an eye (an almond of even stroke, a full iris with the pupil cut out) and a four-pointed glint above it to
the right, the game's own mark for what is heightened.

Icon: 128 x 128, grey with alpha (the affliction's colour tints it).

Usage: python3 vision_icon.py   (from anywhere; paths are the repository's)
"""
import os
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
OUT = os.path.join(ROOT, 'content', 'visor', 'enhancedvision.png')

CELL, SCALE = 128, 8            # the icon, and how much larger it is drawn
OUTLINE, RIM = 2.5, 6.0         # widths, cell pixels, from the shield's edge inward
RIM_GREY, FIELD_GREY = 0.69, 0.012
SYMBOL_TOP, SYMBOL_BOTTOM = 0.95, 0.80

# The shield's left half, cell pixels, from its top point down to its bottom point (the right half mirrors it).
SHIELD_LEFT = [(64, 3), (60, 6), (56, 9), (48, 13), (40, 17), (32, 20), (24, 22.8), (16, 24.4), (10.5, 25.4), (7.8, 27.3),
               (7, 30), (7, 40), (8, 46), (9.3, 52), (11, 60), (15, 70), (20, 80), (26, 90), (34, 100), (42, 108),
               (48, 113.6), (54, 118), (59, 121.8), (62, 124.4), (64, 126)]

EYE = (64.0, 64.0, 72.0, 40.0)  # centre x, y, width, height
EYE_STROKE = 7.0
IRIS, PUPIL = 14.0, 5.5         # radii
GLINT = (96.0, 36.0, 12.0)      # centre x, y, reach of its points


def catmull_rom(points, steps=24):
    """A smooth curve through the points (their ends kept)."""
    p = np.asarray(points, np.float64)
    p = np.vstack([p[0], p, p[-1]])
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = p[i - 1], p[i], p[i + 1], p[i + 2]
        for t in np.linspace(0, 1, steps, endpoint=False):
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(p[-2])
    return np.asarray(out)


def shield_mask(size):
    left = catmull_rom(SHIELD_LEFT)
    right = np.column_stack([CELL - left[::-1, 0], left[::-1, 1]])
    outline = np.vstack([left, right]) * SCALE
    img = Image.new('L', (size, size), 0)
    ImageDraw.Draw(img).polygon([tuple(v) for v in outline], fill=255)
    return np.asarray(img) > 127


def grid(size):
    """Cell coordinates of every drawn pixel's centre."""
    c = (np.arange(size) + 0.5) / SCALE
    return np.meshgrid(c, c)


def eye(x, y):
    cx, cy, w, h = EYE
    # An almond: inside both circles through its corners and its top or bottom, one centred below, one above.
    d = (w * w - h * h) / (4 * h)
    r = d + h / 2
    almond = ((x - cx) ** 2 + (y - cy - d) ** 2 <= r * r) & ((x - cx) ** 2 + (y - cy + d) ** 2 <= r * r)
    stroke = almond & (ndimage.distance_transform_edt(almond) / SCALE <= EYE_STROKE)
    iris = ((x - cx) ** 2 + (y - cy) ** 2 <= IRIS ** 2) & ((x - cx) ** 2 + (y - cy) ** 2 > PUPIL ** 2)
    return stroke | iris


def glint(size):
    """A four-pointed star with curved-in sides."""
    gx, gy, reach = GLINT
    points = []
    for k in range(8):
        angle = k * np.pi / 4 - np.pi / 2
        radius = reach if k % 2 == 0 else reach * 0.26
        points.append(((gx + radius * np.cos(angle)) * SCALE, (gy + radius * np.sin(angle)) * SCALE))
    img = Image.new('L', (size, size), 0)
    ImageDraw.Draw(img).polygon(points, fill=255)
    return np.asarray(img) > 127


def reduce(grey, alpha):
    """Premultiplied reduction to the cell, so the edges get no fringe."""
    def small(channel):
        return np.asarray(Image.fromarray(np.ascontiguousarray(channel, dtype=np.float32), mode='F').resize((CELL, CELL), Image.LANCZOS))
    a = np.clip(small(alpha), 0, 1)
    g = np.where(a > 1e-3, small(grey * alpha) / np.maximum(a, 1e-3), 0)
    return np.clip(g, 0, 1), a


def build():
    size = CELL * SCALE
    shield = shield_mask(size)
    depth = ndimage.distance_transform_edt(shield) / SCALE
    grey = np.zeros((size, size), np.float32)
    grey[(depth > OUTLINE) & (depth <= OUTLINE + RIM)] = RIM_GREY
    field = depth > OUTLINE + RIM
    grey[field] = FIELD_GREY

    x, y = grid(size)
    symbol = (eye(x, y) | glint(size)) & field
    ys = y[symbol]
    shade = np.clip((y - ys.min()) / (ys.max() - ys.min()), 0, 1)
    grey[symbol] = (SYMBOL_TOP + (SYMBOL_BOTTOM - SYMBOL_TOP) * shade)[symbol]

    g, a = reduce(grey, shield.astype(np.float32))
    rgba = np.zeros((CELL, CELL, 4), np.float32)
    rgba[..., :3] = g[..., None]
    rgba[..., 3] = a
    Image.fromarray(np.round(rgba * 255).astype(np.uint8), 'RGBA').save(OUT, optimize=True)
    print(f'{OUT}: {CELL} x {CELL}')


if __name__ == '__main__':
    build()
