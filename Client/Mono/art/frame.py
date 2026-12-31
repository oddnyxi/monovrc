# SPDX-License-Identifier: GPL-3.0-only
import os, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from draw import flat
here = os.path.dirname(os.path.abspath(__file__)); K = 8; W, H = 700, 240; CX, TOP = 350, 72; PW, PH = 620, 130
def new(): return Image.new('L', (W * K, H * K))
def stroke(im, d, wide):
    g = ImageDraw.Draw(im); q = flat(d)[0][0]; l = [0]
    for a, b in zip(q, q[1:]): l.append(l[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    n = int(l[-1] * 6)
    for i in range(n + 1):
        s = l[-1] * i / n; k = max(j for j, v in enumerate(l) if v <= s + 1e-9); k = min(k, len(q) - 2); f = (s - l[k]) / max(1e-6, l[k+1] - l[k])
        x, y = q[k][0] + (q[k+1][0] - q[k][0]) * f, q[k][1] + (q[k+1][1] - q[k][1]) * f; r = wide(i / n) / 2
        for m in (1, -1): X = (CX + m * x) * K; Y = (TOP + y) * K; g.ellipse((X - r*K, Y - r*K, X + r*K, Y + r*K), fill=255)
swell = lambda lo, hi, at=.5, p=1.6: lambda t: lo + (hi - lo) * max(0, 1 - abs(t - at) / max(at, 1 - at)) ** p
line = new(); g = ImageDraw.Draw(line); box = [(CX - PW/2) * K, TOP * K, (CX + PW/2) * K, (TOP + PH) * K]
g.rounded_rectangle(box, PH/2 * K, outline=255, width=int(2.4 * K))
stroke(line, 'M-88 1C-112 -3 -122 -16 -137 -24C-152 -33 -147 -50 -133 -49C-121 -48 -118 -35 -128 -32', swell(1.8, 4.6, .62))
stroke(line, 'M-134 -22C-152 -34 -176 -43 -194 -35C-208 -28 -207 -11 -197 1', swell(1.6, 6.2, .66))
stroke(line, 'M-128 1C-146 -6 -158 -20 -176 -21C-187 -21 -190 -12 -183 -9', swell(1.2, 3.2, .7))
stroke(line, 'M-199 1C-206 -14 -224 -20 -236 -12C-241 -8 -243 -3 -243 1', swell(1.4, 6, .5))
stroke(line, 'M-246 1C-252 -5 -262 -6 -270 2', swell(1, 3.4, .45))
stroke(line, 'M-129 -47C-90 -44 -40 -43 0 -43', lambda t: 1.9)
S = 44; mono = Image.open(os.path.join(here, '..', 'assets', 'mono.png')).convert('RGBA').getchannel('A').resize((S * K, S * K), 3); at = (int((CX - S/2) * K), int((TOP + PH - 1.2 - S/2) * K))
gap = new(); ImageDraw.Draw(gap).ellipse(((CX - 25) * K, (TOP + PH - 21) * K, (CX + 25) * K, (TOP + PH + 19) * K), fill=255)
line.paste(0, (0, 0), gap)
inside = new(); g = ImageDraw.Draw(inside); g.rounded_rectangle(box, PH/2 * K, fill=255); g.polygon([((CX + x) * K, (TOP + y) * K) for x, y in ((-119, -46), (119, -46), (124, -26), (92, 3), (-92, 3), (-124, -26))], fill=255)
sign = new(); sign.paste(mono, at)
R = 2; size = (W * R, H * R); A = lambda im: np.asarray(im.resize(size, Image.BOX), float) / 255; blur = lambda im, r: np.asarray(im.resize(size, Image.BOX).filter(ImageFilter.GaussianBlur(r * R)), float) / 255
C = lambda h: np.array([int(h[i:i+2], 16) for i in (0, 2, 4)], float) / 255
y = (np.arange(H * R)[:, None] / R - TOP) / PH; fade = np.clip((y - .05) / .95, 0, 1) ** 1.1
col = C('ff1450') * (1 - fade[..., None]) + C('3c0719') * fade[..., None]
out = np.zeros((H * R, W * R, 3)); al = np.zeros((H * R, W * R))
def lay(c, a):
    global out, al
    a = np.clip(a, 0, 1); n = a + al * (1 - a); w = np.where(n > 0, a / np.maximum(n, 1e-6), 0)[..., None]; out = out * (1 - w) + c * w; al = n
lay(C('07040c'), blur(inside, .4) * (.6 + .1 * np.clip(y, 0, 1)))
lay(col, blur(line, 5) * .75 * (1 - .7 * fade)); lay(col, A(line))
lay(C('ff0047'), blur(sign, 4) * .8); lay(C('ff1450'), A(sign))
Image.fromarray((np.clip(np.dstack([out, al]), 0, 1) * 255 + .5).astype('uint8'), 'RGBA').save(sys.argv[1] if len(sys.argv) > 1 else os.path.join(here, '..', 'assets', 'frame.png'), optimize=True)
