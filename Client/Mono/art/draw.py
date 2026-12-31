# SPDX-License-Identifier: GPL-3.0-only
import math, re
import numpy as np
from PIL import Image, ImageDraw
N, U = 768, 32
GAP, SOFT = 1.15, .42
_t = [(1, 0, 0, 1, 0, 0)]

class at:
    def __init__(s, x=12, y=12, turn=0, size=1, to=None, flip=False):
        a = math.radians(turn); c, d = math.cos(a) * size, math.sin(a) * size; f = -1 if flip else 1; tx, ty = to or (x, y)
        s.m = (c * f, d * f, -d, c, tx - c * f * x + d * y, ty - d * f * x - c * y)
    def __enter__(s):
        a, b, c, d, e, f = _t[-1]; g, h, i, j, k, l = s.m
        _t.append((a*g + c*h, b*g + d*h, a*i + c*j, b*i + d*j, a*k + c*l + e, b*k + d*l + f))
    def __exit__(s, *_): _t.pop()

def _p(q): a, b, c, d, e, f = _t[-1]; return [((a*x + c*y + e) * U, (b*x + d*y + f) * U) for x, y in q]
def _scale(): a, b, *_ = _t[-1]; return math.hypot(a, b)

def poly(q):
    im = Image.new('1', (N, N)); ImageDraw.Draw(im).polygon(_p(q), fill=1); return np.array(im)

def _arc(x0, y0, rx, ry, rot, big, sweep, x, y):
    if (x0, y0) == (x, y): return []
    a = math.radians(rot); c, s = math.cos(a), math.sin(a); dx, dy = (x0-x)/2, (y0-y)/2; p, q = c*dx + s*dy, -s*dx + c*dy
    k = p*p/rx/rx + q*q/ry/ry
    if k > 1: rx *= math.sqrt(k); ry *= math.sqrt(k)
    m = math.sqrt(max(0, (rx*rx*ry*ry - rx*rx*q*q - ry*ry*p*p) / (rx*rx*q*q + ry*ry*p*p))) * (-1 if big == sweep else 1)
    u, v = m*rx*q/ry, -m*ry*p/rx; cx, cy = c*u - s*v + (x0+x)/2, s*u + c*v + (y0+y)/2
    b = math.atan2((q-v)/ry, (p-u)/rx); e = math.atan2((-q-v)/ry, (-p-u)/rx) - b
    if sweep and e < 0: e += 2*math.pi
    if not sweep and e > 0: e -= 2*math.pi
    n = max(6, int(abs(e) * 18))
    return [(cx + rx*math.cos(b+e*i/n)*c - ry*math.sin(b+e*i/n)*s, cy + rx*math.cos(b+e*i/n)*s + ry*math.sin(b+e*i/n)*c) for i in range(1, n+1)]

def flat(d):
    out, cur, x, y, sx, sy, cmd = [], [], 0, 0, 0, 0, ''
    t = re.findall(r'[A-Za-z]|-?(?:\d*\.\d+|\d+)', d); i = 0
    def get(n):
        nonlocal i; v = [float(q) for q in t[i:i+n]]; i += n; return v
    while i < len(t):
        if t[i].isalpha(): cmd = t[i]; i += 1
        if cmd.upper() not in 'MLHVCQAZ': raise ValueError(cmd + ' in ' + d)
        r = cmd.islower(); C = cmd.upper(); ox, oy = (x, y) if r else (0, 0)
        if C == 'Z': out.append((cur, True)); cur = []; x, y = sx, sy; continue
        if C == 'M':
            if len(cur) > 1: out.append((cur, False))
            a, b = get(2); x, y = sx, sy = ox+a, oy+b; cur = [(x, y)]; cmd = 'l' if r else 'L'; continue
        if not cur: cur = [(x, y)]
        if C == 'L': a, b = get(2); x, y = ox+a, oy+b; cur.append((x, y))
        elif C == 'H': x = ox + get(1)[0]; cur.append((x, y))
        elif C == 'V': y = oy + get(1)[0]; cur.append((x, y))
        elif C in 'CQ':
            v = get(6 if C == 'C' else 4); q = [(x, y)] + [(ox+v[k], oy+v[k+1]) for k in range(0, len(v), 2)]
            for k in range(1, 25):
                w = q
                while len(w) > 1: w = [(g[0]+(h[0]-g[0])*k/24, g[1]+(h[1]-g[1])*k/24) for g, h in zip(w, w[1:])]
                cur.append(w[0])
            x, y = q[-1]
        elif C == 'A': v = get(7); q = _arc(x, y, *v[:5], ox+v[5], oy+v[6]); cur += q; x, y = ox+v[5], oy+v[6]
    if len(cur) > 1: out.append((cur, False))
    return out

def none(): return np.zeros((N, N), bool)
def fill(d):
    m = none()
    for q, _ in flat(d): m ^= poly(q)
    return m
def line(d, w=2, square=False):
    im = Image.new('1', (N, N)); g = ImageDraw.Draw(im); w = w * U * _scale()
    for q, shut in flat(d) if isinstance(d, str) else [(d, False)]:
        q = _p(q + q[:1] if shut else q)
        for a, b in zip(q, q[1:]):
            l = math.hypot(b[0]-a[0], b[1]-a[1])
            if l: nx, ny = (a[1]-b[1])/l*w/2, (b[0]-a[0])/l*w/2; g.polygon([(a[0]+nx, a[1]+ny), (b[0]+nx, b[1]+ny), (b[0]-nx, b[1]-ny), (a[0]-nx, a[1]-ny)], fill=1)
        for x, y in q[1:-1] if square else q: g.ellipse((x-w/2, y-w/2, x+w/2, y+w/2), fill=1)
    return np.array(im)
def oval(x, y, rx, ry=None): ry = ry or rx; return poly([(x+rx*math.cos(a*math.pi/90), y+ry*math.sin(a*math.pi/90)) for a in range(180)])
def ring(x, y, r, w=2): return oval(x, y, r+w/2) & ~oval(x, y, r-w/2)
def box(x, y, w, h, r=1):
    r = min(r, w/2, h/2); return fill(f'M{x+r} {y}H{x+w-r}A{r} {r} 0 0 1 {x+w} {y+r}V{y+h-r}A{r} {r} 0 0 1 {x+w-r} {y+h}H{x+r}A{r} {r} 0 0 1 {x} {y+h-r}V{y+r}A{r} {r} 0 0 1 {x+r} {y}Z')

def _move(m, dx, dy):
    o = np.zeros_like(m); a, b = max(0, dy), max(0, dx); h, w = m.shape[0]-abs(dy), m.shape[1]-abs(dx)
    o[a:a+h, b:b+w] = m[max(0, -dy):max(0, -dy)+h, max(0, -dx):max(0, -dx)+w]; return o
def grow(m, r):
    if r <= 0: return m
    n = 8; l = 2 * r * U * math.tan(math.pi / (2 * n)); o = m
    for i in range(n):
        a = math.pi * i / n; c, s = math.cos(a), math.sin(a); big = max(1, round(l * max(abs(c), abs(s)))); done = 0; q = o
        while done < big:
            k = min(done + 1, big - done); f = l * k / big; q = q | _move(q, round(c * f), round(s * f)); done += k
        o = _move(q, -round(c * l / 2), -round(s * l / 2))
    return o
def shrink(m, r): return ~grow(~m, r)
def soft(m, out=SOFT, inn=SOFT * .6):
    m = np.pad(m, 2 * U); m = grow(shrink(m, out), out); return shrink(grow(m, inn), inn)[2*U:-2*U, 2*U:-2*U]
def over(back, *front):
    for f in front: back = (back & ~grow(f, GAP)) | f
    return back
def tip(x, y, turn, s=3.4):
    with at(0, 0, turn, 1, (x, y)): return poly([(0, 0), (-s*1.05, -s), (-s*1.05, s)])
def arrow(x0, y0, x1, y1, w=2.3, s=3.4):
    a = math.degrees(math.atan2(y1-y0, x1-x0)); l = math.hypot(x1-x0, y1-y0); k = (l - s*.9) / l
    return line([(x0, y0), (x0+(x1-x0)*k, y0+(y1-y0)*k)], w, True) | tip(x1, y1, a, s)
def turning(x, y, r, a, b, w=2.3, s=3.3):
    e = 1 if b > a else -1; q = [(x+r*math.cos(math.radians(a+(b-a)*i/60)), y+r*math.sin(math.radians(a+(b-a)*i/60))) for i in range(61)]
    c = math.radians(b); d = b + 90*e
    return line(q, w, True) | tip(x+r*math.cos(c)+s*.95*math.cos(math.radians(d)), y+r*math.sin(c)+s*.95*math.sin(math.radians(d)), d - 9*e, s)
def picture(m, n=128):
    k = N // n; a = m[:n*k, :n*k].reshape(n, k, n, k).mean((1, 3)); return Image.fromarray((a * 255 + .5).astype('uint8'))
