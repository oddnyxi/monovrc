# SPDX-License-Identifier: GPL-3.0-only
import os, sys
import numpy as np
from PIL import Image, ImageFilter
import draw, icons
from draw import N, U, at, soft, grow, shrink
S = 640
C = lambda h: np.array([int(h[i:i+2], 16) for i in (0, 2, 4)], float) / 255
def blur(m, r): return np.asarray(Image.fromarray((m * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(r * U)), float) / 255
yy, xx = np.mgrid[0:N, 0:N] / U
out = np.zeros((N, N, 3)); alpha = np.zeros((N, N))
def lay(colour, a):
    global out, alpha
    a = np.clip(a, 0, 1); new = a + alpha * (1 - a); w = np.where(new > 0, a / np.maximum(new, 1e-6), 0)[..., None]; out = out * (1 - w) + colour * w; alpha = new
def shape(m, dark, mid, edge, line, glow):
    m = soft(m); lay(C(edge), blur(m, glow) * .55 * ~m)
    near = np.clip(blur(~m, 1.1) * 1.9, 0, 1)[..., None]; body = C(dark) * (1 - near) + C(mid) * near
    lay(body, blur(m, .03)); rim = m & ~shrink(m, line); lay(C(edge), blur(rim, .035) * 1.15)
with at(12, 12, 0, .93):
    low, high = icons.moonway(); way = low | high; body = icons.moon() & ~grow(low, 1.0)
    d = np.hypot(xx - 12, yy - 12); lay(C('2a0a78'), np.exp(-(d / 6.4) ** 2) * .5)
    shape(body, '240440', 'd0065e', 'ff2a80', .2, .9)
    shape(way, '1c0650', '7a1ee0', 'ff0a6c', .15, .55)
    shape(icons.moonstar(), 'ff0a6c', 'ff3d88', 'ff8ab8', .16, .6)
im = np.dstack([out, alpha]); Image.fromarray((np.clip(im, 0, 1) * 255 + .5).astype('uint8'), 'RGBA').resize((S, S), 3).save(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'logo.png'), optimize=True)
