"""Builds the Barohaka headset's texture (content/visor/barohaka.png) from its art (art/visor).

Sources:
  art/visor/perfil_1024.png  the headset worn, side view, on the game's head cell: 1024 px = the 128 px cell, face to the
                             right, the cell's centre at the image centre (the head sprite's origin)
  art/visor/frente.png       the headset from the front, any size: the inventory icon

Atlas (384 x 256):
  0,0,256,256     worn: 2 texture px per head px (Wearable sprite scale 0.5, origin 0.5,0.5)
  256,0,128,128   inventory icon
  256,128,64,64   on the floor (item scale 0.5): the worn art, as the game's headset lies on the floor as it is worn

Usage: python3 visor_atlas.py   (from anywhere; paths are the repository's)
"""
import os
import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
ART = os.path.join(ROOT, 'art', 'visor')
OUT = os.path.join(ROOT, 'content', 'visor', 'barohaka.png')


def clean(img):
    """Opaque where the art is (its painter left it at 252), nothing where it only left noise."""
    a = np.asarray(img.convert('RGBA')).astype(np.float32)
    alpha = np.clip(a[..., 3] * 255.0 / 252.0, 0, 255)
    alpha[alpha < 10] = 0
    a[..., 3] = alpha
    return Image.fromarray(a.astype(np.uint8), 'RGBA')


def reduce(img, size, sharpen=50):
    """Premultiplied reduction (no dark or light fringe at the edges), then a light sharpen of the colour."""
    a = np.asarray(img).astype(np.float32) / 255.0
    alpha = a[..., 3:4]

    def small(channel):
        return np.asarray(Image.fromarray(np.ascontiguousarray(channel * 255.0, dtype=np.float32), mode='F').resize(size, Image.LANCZOS))

    al = np.clip(small(alpha[..., 0]), 0, 255)
    pre = np.stack([small(a[..., c] * alpha[..., 0]) for c in range(3)], axis=-1)
    rgb = np.where(al[..., None] > 0.5, pre / np.maximum(al[..., None], 0.5) * 255.0, 0.0)
    out = Image.fromarray(np.dstack([np.clip(rgb, 0, 255), al]).astype(np.uint8), 'RGBA')
    r, g, b, al_img = out.split()
    colour = Image.merge('RGB', (r, g, b)).filter(ImageFilter.UnsharpMask(radius=0.7, percent=sharpen, threshold=1))
    return Image.merge('RGBA', (*colour.split(), al_img))


def fitted(img, size, margin):
    """The art's opaque part, centred in a square of size with a margin."""
    box = img.getchannel('A').point(lambda v: 255 if v > 20 else 0).getbbox()
    part = img.crop(box)
    scale = (size - 2 * margin) / max(part.size)
    small = reduce(part, (max(1, round(part.width * scale)), max(1, round(part.height * scale))))
    square = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    square.alpha_composite(small, ((size - small.width) // 2, (size - small.height) // 2))
    return square


def main():
    worn = clean(Image.open(os.path.join(ART, 'perfil_1024.png')))
    if worn.size != (1024, 1024):
        raise SystemExit('perfil_1024.png must stay 1024 x 1024, aligned to the head cell')
    front = clean(Image.open(os.path.join(ART, 'frente.png')))
    atlas = Image.new('RGBA', (384, 256), (0, 0, 0, 0))
    atlas.alpha_composite(reduce(worn, (256, 256)), (0, 0))
    atlas.alpha_composite(fitted(front, 128, 2), (256, 0))
    atlas.alpha_composite(fitted(worn, 64, 1), (256, 128))
    atlas.save(OUT, optimize=True)
    print(f'{OUT}: {atlas.size[0]}x{atlas.size[1]}')


if __name__ == '__main__':
    main()
