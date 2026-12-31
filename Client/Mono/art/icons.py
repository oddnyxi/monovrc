# SPDX-License-Identifier: GPL-3.0-only
import os, sys, math
from draw import *
ICONS = {}
def icon(f): ICONS[f.__name__.rstrip('_')] = f; return f

def bust(x=12, y=12, s=1):
    with at(12, 12, 0, s, (x, y)): return oval(12, 7.3, 4.5) | fill('M3.6 21.4C3.6 16.4 7 13.6 12 13.6C17 13.6 20.4 16.4 20.4 21.4Z')
def head(x=12, y=12, s=1, eyes='open', bulb=True):
    with at(12, 13, 0, s, (x, y)):
        m = box(3.6, 7.2, 16.8, 13, 5.2) | box(1.2, 11.2, 5, 5.4, 1.6) | box(17.8, 11.2, 5, 5.4, 1.6)
        m |= line('M12 8V4.6', 1.7) | (oval(12, 3.6, 1.9) if bulb else none())
        m &= ~box(6.1, 10.1, 11.8, 6.9, 3.4)
        if eyes == 'open': m |= oval(9.3, 13.55, 1.45, 1.75) | oval(14.7, 13.55, 1.45, 1.75)
        if eyes == 'out': m |= line('M8.1 12.4l2.4 2.4M10.5 12.4l-2.4 2.4M13.5 12.4l2.4 2.4M15.9 12.4l-2.4 2.4', 1.15)
        return m
def badge(x, y, sign, r=4.6):
    m = oval(x, y, r); d = r * .52
    return m & ~line(f'M{x-d} {y}H{x+d}' + (f'M{x} {y-d}V{y+d}' if sign == '+' else ''), 1.7)
def bubble(): return fill('M6 3H18A4 4 0 0 1 22 7V13A4 4 0 0 1 18 17H12.4L7 21.6V17H6A4 4 0 0 1 2 13V7A4 4 0 0 1 6 3Z')
def speaker(x=0): 
    with at(0, 0, 0, 1, (x, 0)): return fill('M2.4 9.2H6L12 4.2V19.8L6 14.8H2.4Z')
def star(x, y, r, inner=.46, n=5, turn=-90): return poly([(x+r*(1 if i % 2 == 0 else inner)*math.cos(math.radians(turn+i*180/n)), y+r*(1 if i % 2 == 0 else inner)*math.sin(math.radians(turn+i*180/n))) for i in range(2*n)])
def spark(x, y, r): return fill(f'M{x} {y-r}Q{x+r*.16} {y-r*.16} {x+r} {y}Q{x+r*.16} {y+r*.16} {x} {y+r}Q{x-r*.16} {y+r*.16} {x-r} {y}Q{x-r*.16} {y-r*.16} {x} {y-r}Z')
def board(): return over(box(4, 3.8, 16, 18, 2.4), box(8, 1.8, 8, 4.4, 1.6))
def hand(fingers=4):
    m = fill('M6.6 11H18.6V15.4C18.6 19.6 16 22.2 12.6 22.2C9.8 22.2 8.2 21 6.8 18.8L3 13.4C2.2 12.2 2.8 11 3.9 10.7C4.8 10.5 5.6 11 6.6 12.4Z')
    for i, (x, y) in enumerate([(7.8, 5), (10.95, 3), (14.1, 3.6), (17.25, 6)]):
        if i < fingers: m = m | box(x-1.25, y, 2.5, 11, 1.25)
        if i: m = m & ~box(x-1.575-.27, 2, .54, 9.6, .2)
    return m
def door(): return fill('M4 3.6L13 1.8V22.2L4 20.4Z') & ~oval(10.6, 12.3, 1.15)

@icon
def photon():
    m = none()
    for t in (30, 90, 150):
        with at(12, 12, t): m |= oval(12, 12, 10.4, 4.3) & ~oval(12, 12, 8.8, 2.75)
    return over(m, oval(12, 12, 2.5))
@icon
def firewall():
    m = fill('M12 1.6L20.8 4.6V11.4C20.8 16.8 17.4 20.6 12 22.6C6.6 20.6 3.2 16.8 3.2 11.4V4.6Z')
    return m & ~line('M0 7.6H24M0 12.4H24M0 17.2H24M12 0V7.6M7.6 7.6V12.4M16.4 7.6V12.4M12 12.4V17.2', 1.1, True)
@icon
def party():
    m = fill('M8.2 7.6L16.4 15.8L3.6 21.6C2.6 22 2 21.4 2.4 20.4Z') & ~line('M5.9 13L11 18.1', 1.15)
    m |= line('M12.2 8.6C12 6.6 13.4 5.8 12.6 3.2', 1.7) | line('M15.4 11.8C17.4 12 18.2 10.6 20.8 11.4', 1.7) | line('M14 10L16.6 7.4', 1.7)
    return m | oval(18.2, 3.6, 1.45) | oval(7.8, 3.8, 1.25) | oval(20.4, 16.4, 1.25) | spark(20.6, 7, 2)
@icon
def join(): return line('M12 3.2H17.6A3.2 3.2 0 0 1 20.8 6.4V17.6A3.2 3.2 0 0 1 17.6 20.8H12', 2.5) | arrow(1.8, 12, 16, 12, 2.8, 5)
@icon
def leave(): return door() | arrow(15, 12, 22.6, 12, 2.3, 3.5) | line('M15 3.6H17.6A1.6 1.6 0 0 1 19.2 5.2V6.6M15 20.4H17.6A1.6 1.6 0 0 0 19.2 18.8V17.4', 1.9)
@icon
def rejoin(): return door() | (line('M15.4 7H17.2A4.6 4.6 0 0 1 17.2 16.2H17', 2.3) | tip(14, 16.2, 180, 3.3))
@icon
def power(): return line('M7 5.6A8.6 8.6 0 1 0 17 5.6', 2.6) | line('M12 2.8V11.6', 2.6)
@icon
def unplug():
    with at(12, 11, 45, .92, (12, 12)):
        m = fill('M6.6 10.4H17.4V13A5.4 5.4 0 0 1 6.6 13Z') | line('M9.4 11V7M14.6 11V7', 2) | line('M12 18V23', 2.3)
        m |= box(6.6, 1, 10.8, 3.6, 1.2) | line('M12 1.4V-1', 2.3)
    return m
@icon
def roster():
    m = board()
    for y in (10, 13.7, 17.4): m &= ~(oval(8, y, 1.05) | line(f'M11 {y}H16.4', 1.5))
    return m
@icon
def mimic():
    b = bust(15.4, 10.4, .8); f = bust(8.8, 13.4, .86); return over(b & ~shrink(b, 1.35), f)
@icon
def orbit():
    m = oval(12, 12, 5.6)
    with at(12, 12, -28):
        r = oval(12, 12, 11, 4.2) & ~oval(12, 12, 9.1, 2.5); front = r & (poly([(0, 12), (24, 12), (24, 24), (0, 24)])); back = r & ~front & ~grow(m, .9)
        m = over(m, front) | back
    return m | oval(18.6, 3.6, 1.8)
@icon
def dance():
    m = oval(10.4, 3.8, 2.4) | line('M10.8 9.2L12.4 14.6', 4) | line('M10.4 8.8L5.6 11.2L3.2 7.4', 2.1) | line('M11.6 8.8L16.4 7.6L19 3', 2.1)
    return m | line('M11.8 14.8L8.6 18L9 22', 2.3) | line('M13 14.8L17.4 16.6L16.6 21.6', 2.3) | line('M20.4 10.6L21.6 13M2 13.8L3 16', 1.5)
@icon
def cassette():
    m = box(1.8, 4.4, 20.4, 15.2, 2.4) & ~box(5, 8, 14, 5.2, 2.6)
    return (m | oval(7.7, 10.6, 1.35) | oval(16.3, 10.6, 1.35) | box(10.4, 9.4, 3.2, 2.4, .3)) & ~fill('M7.2 20L8.4 16.2H15.6L16.8 20Z')
@icon
def record(): return ring(12, 12, 9.1, 2.3) | oval(12, 12, 4.9)
@icon
def vinyl():
    m = oval(10.4, 13, 9) & ~oval(10.4, 13, 3.4) | oval(10.4, 13, 2) & ~oval(10.4, 13, .7)
    m &= ~(line('M4.4 13A6 6 0 0 1 10.4 7', 1.05) | line('M16.4 13A6 6 0 0 1 10.4 19', 1.05))
    return over(m, line('M20.4 4.2V11.6L16 16.6', 1.9) | oval(20.4, 3.8, 2.1))
@icon
def singmic():
    with at(12, 12, 45): m = oval(12, 5.4, 4.8) & ~line('M4 8.2H20', 1.1, True) | fill('M8.6 11H15.4L13.9 23.4H10.1Z')
    return m | spark(5.4, 6.2, 3) | spark(10, 2.9, 1.7)
@icon
def keys():
    m = box(2, 3.4, 20, 17.2, 2.2)
    for x in (7, 12, 17): m &= ~line(f'M{x} 8V21', 1.05, True)
    for x in (7, 12, 17): m &= ~box(x-1.75, 2, 3.5, 10.6, .7)
    return m
@icon
def speak():
    m = fill('M8.4 2.4C12.6 2.2 15 4.9 14.9 8.4L16.8 11.6C17 12.1 16.8 12.6 16.2 12.7L15 12.9C15 13.6 15 14 14.6 14.4C15 14.8 14.9 15.4 14.5 15.8C14.6 17.6 13.6 18.4 11.4 18.1V21.8H3.6V17.6C2 15.6 1.4 13.2 1.6 10.4C1.8 5.8 4.6 2.6 8.4 2.4Z')
    return m | line('M18.2 13.4A3.6 3.6 0 0 1 18.2 17.6', 1.8) | line('M20.6 11.2A7.4 7.4 0 0 1 20.6 19.8', 1.8)
@icon
def words():
    m = bubble()
    for x in (6.6, 12.8): m &= ~fill(f'M{x} 10.4C{x} 8 {x+1.2} 6.6 {x+3.6} 6.2V7.8C{x+2.6} 8.1 {x+2.2} 8.6 {x+2.2} 9.4H{x+3.9}V13.2H{x}Z')
    return m
@icon
def typing(): return bubble() & ~(oval(7.2, 10, 1.5) | oval(12, 10, 1.5) | oval(16.8, 10, 1.5))
@icon
def hanger(): return line('M9.2 6.4A2.9 2.9 0 1 1 12 9.2V11.4', 2) | line('M12 11.4L21 17.2C22.2 18 21.6 19.8 20.2 19.8H3.8C2.4 19.8 1.8 18 3 17.2Z', 2.3)
@icon
def mask():
    m = fill('M3 4.2C9 6 15 6 21 4.2V11.4C21 17.4 17 21.2 12 22.4C7 21.2 3 17.4 3 11.4Z')
    return m & ~(line('M6.4 11.2C7.2 9.6 9.2 9.6 10 11.2M14 11.2C14.8 9.6 16.8 9.6 17.6 11.2', 1.5) | fill('M7.2 14.2H16.8C16.4 17.4 14.4 19 12 19C9.6 19 7.6 17.4 7.2 14.2Z'))
@icon
def portal():
    m = oval(12, 12, 8.4, 10.6); q = []
    for i in range(130):
        a = math.radians(-60 + i*5.2); r = 1 - i/150; q.append((12+7.3*r*math.cos(a), 12+9.3*r*math.sin(a)))
    return m & ~line(q[14:], 1.25)
@icon
def portalshut():
    m = oval(12, 12, 9.2, 10.8) & ~oval(12, 12, 6.8, 8.4)
    for a in range(0, 360, 45): m &= ~line([(12, 12), (12+14*math.cos(math.radians(a+22)), 12+14*math.sin(math.radians(a+22)))], 1.5)
    return m | line('M9.2 9.2L14.8 14.8M14.8 9.2L9.2 14.8', 2.4)
@icon
def bookmark(): return fill('M7.4 2H16.6A2.4 2.4 0 0 1 19 4.4V22.2L12 17L5 22.2V4.4A2.4 2.4 0 0 1 7.4 2Z') & ~star(12, 9.4, 3.9)
@icon
def save():
    m = fill('M4.6 2.4H16.4L21.6 7.6V19.4A2.2 2.2 0 0 1 19.4 21.6H4.6A2.2 2.2 0 0 1 2.4 19.4V4.6A2.2 2.2 0 0 1 4.6 2.4Z')
    return m & ~box(6.6, 2, 8.8, 5.8, .8) & ~box(6, 12.4, 12, 9.8, 1.2) | box(11.6, 2.4, 2.2, 4.2, .3) | line('M8.6 15.6H15.4M8.6 18.7H13', 1.3)
@icon
def tag(): return fill('M11.6 2.2H19.6A2.2 2.2 0 0 1 21.8 4.4V12.4L12.6 21.6A2.2 2.2 0 0 1 9.5 21.6L2.4 14.5A2.2 2.2 0 0 1 2.4 11.4Z') & ~oval(17.3, 6.7, 1.7) & ~line('M8 12.8L12 16.8M11 9.8L15 13.8', 1.35)
@icon
def magnet():
    with at(12, 11, 45, .86, (10.6, 13.4)):
        m = fill('M3.6 6.4H9V13.4A3 3 0 0 0 15 13.4V6.4H20.4V13.4A8.4 8.4 0 0 1 3.6 13.4Z') & ~line('M2 9.9H22', 1.15, True)
        return m | line('M6.3 1.2V3.6M17.7 1.2V3.6M12 1.6V5.4', 1.8)
@icon
def freeze():
    m = none()
    for a in range(0, 360, 60):
        with at(12, 12, a): m |= line('M12 12V1.8M8.9 3.2L12 6.2L15.1 3.2', 1.75)
    return m
@icon
def respawn(): return turning(12, 12, 9.4, -40, 262, 2.2, 3.3) | bust(12, 12.2, .5)
@icon
def bot(): return head(12, 12.4, 1)
@icon
def addbot(): return over(head(10.8, 10.8, .88), badge(18.4, 18.2, '+'))
@icon
def dropbot(): return over(head(10.8, 10.8, .88), badge(18.4, 18.2, '-'))
@icon
def deadbot(): return head(12, 12.4, 1, 'out', False)
@icon
def bomb():
    m = oval(9.8, 14.4, 7.6)
    with at(9.8, 14.4, 45): m |= box(7.2, 4.6, 5.2, 4, .8)
    return m & ~line('M5.2 14.4A4.7 4.7 0 0 1 9.2 9.8', 1.4) | over(line('M15.6 8.2C16.2 6.8 17 6.2 18.4 6', 1.7), star(19.3, 4.9, 3.6, .42, 7))
@icon
def pickall(): return over(box(2.2, 2.2, 13.6, 13.6, 2.4), box(7, 7, 14.8, 14.8, 2.6)) & ~line('M10.6 14.6L13.3 17.3L18.4 11.6', 1.9)
@icon
def picknone():
    m = box(2.6, 2.6, 18.8, 18.8, 3.4) & ~box(5, 5, 14, 14, 1.6); return m & ~line('M0 8.4H24M0 15.6H24M8.4 0V24M15.6 0V24', 1.6, True)
@icon
def megaphone():
    m = fill('M10.6 7.6L19 2.8V17.2L10.6 12.9Z') | box(2, 7.2, 7.4, 5.9, 2.4) | fill('M4.6 14.4H9L10.2 20.4A1.4 1.4 0 0 1 8.8 22H7.4A1.6 1.6 0 0 1 5.8 20.8Z')
    return m | line('M21.2 7.6A3.6 3.6 0 0 1 21.2 12.4', 1.8)
@icon
def dice():
    with at(12, 12, -14):
        m = box(3.4, 3.4, 17.2, 17.2, 3.8)
        for x, y in ((7.9, 7.9), (16.1, 7.9), (12, 12), (7.9, 16.1), (16.1, 16.1)): m &= ~oval(x, y, 1.55)
    return m
@icon
def wand():
    with at(12, 12, 45): m = box(10.3, 5.4, 3.4, 18.4, 1) & ~line('M8 9.8H16', 1.1, True)
    return m | spark(7, 6, 4.2) | spark(20.4, 14.6, 2.7) | spark(13.6, 2.8, 1.6)
@icon
def idcard():
    m = box(1.6, 4, 20.8, 16, 2.6) & ~(oval(7.7, 10, 2.25) | fill('M3.9 16.6C3.9 14.2 5.4 13 7.7 13C10 13 11.5 14.2 11.5 16.6Z') | line('M14.4 9.4H19M14.4 12.4H19M14.4 15.4H17', 1.35)); return m
@icon
def link():
    m = none()
    with at(12, 12, -45):
        a = box(.6, 8, 12.6, 8, 4) & ~box(3, 10.4, 7.8, 3.2, 1.6); b = box(10.8, 8, 12.6, 8, 4) & ~box(13.2, 10.4, 7.8, 3.2, 1.6)
        low = poly([(0, 12), (24, 12), (24, 24), (0, 24)]); x = (b & ~grow(a & ~low, .8)) | (a & ~low); return x | (a & low & ~grow(b, .8))
@icon
def tower():
    m = fill('M10.7 10.4H13.3L18 22.2H15.2L12 13.6L8.8 22.2H6Z') | line('M8.8 17.6H15.2', 1.6) | oval(12, 8.4, 2.3)
    for x in (0, 1):
        with at(12, 12, flip=bool(x)): m |= line('M7.6 4.4A6 6 0 0 0 7.6 12.4M4.4 1.8A10.2 10.2 0 0 0 4.4 15', 1.8)
    return m
@icon
def paste(): return board() & ~(arrow(12, 8.6, 12, 18.8, 1.9, 3.2))
@icon
def copy(): 
    b = box(2.2, 2.2, 13.4, 13.4, 2.6); return over(b, box(7, 7, 14.8, 14.8, 2.8)) & ~line('M10.6 12H18.2M10.6 16.6H15.6', 1.4)
@icon
def barcode():
    m = none()
    for x, w in ((3, 2.2), (6.5, 1.1), (9, 2.6), (13, 1.1), (15.4, 1.1), (17.9, 3.1)): m |= box(x, 5.4, w, 13.2, .25)
    return m
@icon
def pen():
    with at(12, 11, 45): m = box(9.2, -.6, 5.6, 4, 1.2) | box(9.2, 4.6, 5.6, 11.4, .2) | poly([(9.2, 17.1), (14.8, 17.1), (12, 22.4)])
    return m | line('M12.4 21.4H21.2', 1.9)
@icon
def halt(): return hand()
@icon
def poke(): 
    m = box(7.4, 1.8, 3.5, 14, 1.75) | fill('M7.4 11.6H19.2V15.6C19.2 19.8 16.6 22.4 13 22.4C10 22.4 8.3 21.2 7 19L3.4 13.8C2.8 12.8 3.2 11.8 4.1 11.5C5.2 11.2 6 11.8 7.4 13.6Z') | box(11.4, 8.8, 2.5, 7, 1.25) | box(14.1, 9.4, 2.5, 7, 1.25) | box(16.75, 10.3, 2.45, 7, 1.2)
    return m & ~line('M11.2 7V13M14 7V13.4M16.7 7V13.8', .55, True) | line('M4 5.8L2.4 5M5 2.6L4 1.4M14.2 2.6L15.2 1.4M14.6 5.8L16.4 5', 1.4)
@icon
def stand():
    m = oval(12, 3.9, 2.6); return m | fill('M9.4 7.6H14.6A2.6 2.6 0 0 1 17.2 10.2V15.2H15.2V22.4H12.6V16.4H11.4V22.4H8.8V15.2H6.8V10.2A2.6 2.6 0 0 1 9.4 7.6Z')
@icon
def mirror():
    m = oval(12, 10, 8, 8.8) & ~oval(12, 10, 6, 6.8); with_ = bust(12, 10.7, .46) & oval(12, 10, 5.4, 6.2); return m | with_ | line('M12 19V20.6M7.4 21.6H16.6', 2)
@icon
def target(): return ring(12, 12, 8.4, 2.1) & ~line('M12 0V24M0 12H24', 4.4, True) | line('M12 1.6V5.4M12 18.6V22.4M1.6 12H5.4M18.6 12H22.4', 2.1) | bust(12, 12, .44)
@icon
def reverse(): return turning(12, 12.6, 8.4, 35, -225, 2.4, 3.8) | oval(12, 12.6, 3)
def ten(x, y): return line(f'M{x-3.6} {y-2}L{x-2.1} {y-3}V{y+3}', 1.6) | (box(x-.6, y-3.8, 4.9, 7.6, 2.4) & ~box(x+1, y-2.2, 1.7, 4.4, .8))
@icon
def back10(): return _ten(True)
@icon
def on10(): return _ten(False)
def _ten(back):
    with at(12, 12, flip=back): m = turning(12, 12.8, 8.9, 12, 288, 2.2, 3.3)
    return m | ten(11.7, 12.9)
@icon
def eraser():
    with at(12, 11, -40): m = box(2.6, 6.4, 18, 9.4, 1.8) & ~line('M9.6 4V18', 1.15, True)
    return m | line('M9 21.6H21.4', 2)
@icon
def broom():
    with at(12, 12, 38):
        m = line('M12 -2V7.4', 2.2) | fill('M8.6 8.6H15.4L16.2 11.2H7.8Z') | fill('M7.4 12.5H16.6C17 16.4 18 19.4 19.6 22H4.4C6 19.4 7 16.4 7.4 12.5Z')
        return m & ~line('M10 17.4L9.2 23M14 17.4L14.8 23', 1.05)
@icon
def stopwatch(): return oval(12, 13.4, 8.9) & ~line('M12 13.4V8.6', 2) & ~oval(12, 13.4, 1.6) | box(9.2, 1.2, 5.6, 2.3, .8) | line('M19 4.6L20.8 6.4', 2.3)
@icon
def refresh(): return turning(12, 12, 8.8, -165, -32, 2.4, 3.6) | turning(12, 12, 8.8, 15, 148, 2.4, 3.6)
@icon
def trash():
    m = fill('M5 8.4H19L18 20A2.4 2.4 0 0 1 15.6 22.2H8.4A2.4 2.4 0 0 1 6 20Z') & ~line('M9.9 11.8L10.2 18.6M14.1 11.8L13.8 18.6', 1.4)
    with at(12, 5, -9, 1, (12, 4.6)): m |= box(3.4, 3.8, 17.2, 2.7, 1.1) | box(8.8, 1.6, 6.4, 3.4, 1.1) & ~box(10.4, 3, 3.2, 1, .1)
    return m
@icon
def folder():
    b = fill('M4 3.4H9.2L11.4 6H18.4A2 2 0 0 1 20.4 8V12H1.8V5.6A2.2 2.2 0 0 1 4 3.4Z'); return over(b, fill('M5.4 10H21.4C22.4 10 23 10.8 22.7 11.7L20.2 19.2A2 2 0 0 1 18.3 20.6H3.4C2.2 20.6 1.6 19.6 2 18.6L3.8 11.2A1.7 1.7 0 0 1 5.4 10Z'))
@icon
def home(): return fill('M12 2.2L23 11.8L21.2 13.7L12 5.8L2.8 13.7L1 11.8Z') | fill('M4.8 13.7L12 7.4L19.2 13.7V21.8H14.4V15.4H9.6V21.8H4.8Z')
@icon
def map_():
    m = fill('M2 8.4L8.2 6.2L15.8 8.8L22 6.6V19.6L15.8 21.8L8.2 19.2L2 21.4Z') & ~line('M8.2 5V20M15.8 8V22', 1.05, True)
    return over(m, fill('M12 14.4C8.8 10.8 7.4 8.8 7.4 6.2A4.6 4.6 0 0 1 16.6 6.2C16.6 8.8 15.2 10.8 12 14.4Z')) & ~oval(12, 6.2, 1.7)
@icon
def podium(): return box(8.7, 8.6, 6.6, 13.2, .9) | box(1.6, 13, 6, 8.8, .9) | box(16.4, 15.4, 6, 6.4, .9) | star(12, 4.2, 3.3)
@icon
def tally(): return over(line('M4.6 4V20M9.5 4V20M14.4 4V20M19.3 4V20', 2.2), line('M1.8 16.8L22.2 7.2', 2.2))
@icon
def monitor(): return (box(1.8, 2.8, 20.4, 14.2, 2.4) & ~line('M4 10.2H7.4L9.4 6.4L12.8 13.8L14.9 10.2H20', 1.5)) | line('M8 20.8H16', 2.2)
@icon
def capture(): return line('M2.8 13.6V18.4A2.8 2.8 0 0 0 5.6 21.2H18.4A2.8 2.8 0 0 0 21.2 18.4V13.6', 2.4) | arrow(12, 7.6, 12, 17, 2.6, 4.4) | box(10.7, 1.6, 2.6, 2, .3) | box(10.7, 4.7, 2.6, 2, .3)
@icon
def rig():
    m = line('M12 9V14.6M3.6 11.8L7.8 9L16.2 9L20.4 11.8M6.6 21.2L12 14.8L17.4 21.2', 1.5)
    for x, y in ((3.6, 11.8), (20.4, 11.8), (12, 9), (12, 14.8), (6.6, 21), (17.4, 21)): m |= oval(x, y, 1.95)
    for x, y in ((3.6, 11.8), (20.4, 11.8), (12, 14.8), (6.6, 21), (17.4, 21)): m &= ~oval(x, y, .8)
    return m | oval(12, 3.7, 2.6)
@icon
def addfriend(): return over(bust(10.4, 11.6, .92), badge(18, 17.6, '+'))
@icon
def teleport():
    with at(12, 11, 0, .62, (12, 10.4)): m = stand()
    b = oval(12, 19.6, 9.6, 3) & ~oval(12, 19.6, 7.2, 1.5); m |= b & ~grow(m, .8)
    return m | line('M4.4 8V15M19.6 8V15M7 4V7.4M17 4V7.4', 1.6)
@icon
def flag(): return line('M5 2.6V21.6', 2.3) | fill('M7.4 3.2C10.6 1.8 13 5 16.4 4.2C18 3.8 19.4 3.4 20.8 2.8V13.4C17 15.8 14 13.4 11.4 13.2C9.8 13 8.6 13.4 7.4 14Z')
@icon
def gaze():
    m = fill('M1.4 12C4.4 7.2 8 5 12 5C16 5 19.6 7.2 22.6 12C19.6 16.8 16 19 12 19C8 19 4.4 16.8 1.4 12Z')
    return m & ~oval(12, 12, 4.7) | oval(12, 12, 3) & ~oval(13.1, 10.9, .95)
@icon
def louder(): return speaker(-.6) | line('M14.8 12H22.2M18.5 8.3V15.7', 2.3)
@icon
def quieter(): return speaker(-.6) | line('M14.8 12H22.2', 2.3)
@icon
def silent(): return speaker(-.6) | line('M15.4 9L21.4 15M21.4 9L15.4 15', 2.3)
@icon
def star_(): return star(12, 12.7, 11, .47)
@icon
def shuffle(): return over(line('M2.4 7H5.4C10.6 7 11.6 17 17 17H18', 2.4), line('M2.4 17H5.4C10.6 17 11.6 7 17 7H18', 2.4)) | tip(22.4, 7, 0, 3.8) | tip(22.4, 17, 0, 3.8)
@icon
def ticket():
    with at(12, 12, -18): return (box(1.2, 5.6, 21.6, 12.8, 1.8) & ~(oval(15.4, 5.4, 1.7) | oval(15.4, 18.6, 1.7))) & ~line('M15.4 9V9.4M15.4 11.8V12.2M15.4 14.6V15', 1.2) & ~star(8, 12.2, 3.6)
@icon
def sit():
    m = oval(8.2, 4, 2.6) | line('M8 9.4V14.8H14.6V21', 3.3); return m | line('M3.4 9V18.6H10.6M3.8 18.6V22M10.4 18.6V22', 1.8)
@icon
def nameplate(): return box(1, 5.6, 22, 12.8, 6.4) & ~(oval(7.2, 12, 3.7) | line('M13.4 10H19M13.4 14H17', 1.7)) | oval(7.2, 10.9, 1.45) | fill('M4.7 14.4C5 13 6 12.7 7.2 12.7C8.4 12.7 9.4 13 9.7 14.4C8.6 15.7 5.8 15.7 4.7 14.4Z')
@icon
def players(): return bust(7.6, 12, .72) | line('M16 7.4H21.6M16 12H21.6M16 16.6H21.6', 2.2)
@icon
def play(): return fill('M6.4 3.4C6.4 2.4 7.4 1.9 8.2 2.4L20.8 10.8C21.7 11.4 21.7 12.6 20.8 13.2L8.2 21.6C7.4 22.1 6.4 21.6 6.4 20.6Z')
@icon
def stop(): return box(3.8, 3.8, 16.4, 16.4, 3)

@icon
def toolbox(): return (box(1.6, 7.2, 20.8, 13.8, 2.2) | line('M8 7.4V5.4A2 2 0 0 1 10 3.4H14A2 2 0 0 1 16 5.4V7.4', 2.2)) & ~line('M0 13.4H9M15 13.4H24', 1.15, True) & ~(box(8.6, 10.6, 6.8, 5.8, 1.2) & ~box(9.8, 11.8, 4.4, 3.4, .5))
@icon
def film():
    m = box(2, 9.4, 20, 12, 2) & ~fill('M10 12.4L15.4 15.4L10 18.4Z')
    with at(3, 8, -11): m |= box(2, 3.4, 20.4, 4.2, .9) & ~line('M7.4 2.4L5 8.6M12.6 2.4L10.2 8.6M17.8 2.4L15.4 8.6', 1.5, True)
    return m

@icon
def status(): return over(bust(9.6, 12.6, .86), fill('M15 1.8H20.4A2.4 2.4 0 0 1 22.8 4.2V7.4A2.4 2.4 0 0 1 20.4 9.8H18.6L15.4 12.8V9.8H15A2.4 2.4 0 0 1 12.6 7.4V4.2A2.4 2.4 0 0 1 15 1.8Z'))
@icon
def touchoff():
    with at(12, 12, 0, .9): m = hand()
    return over(m, line('M3 2.6L21 21.6', 2.2))
def foot(x, y, turn, flip=False):
    with at(12, 12, turn, .5, (x, y), flip): return fill('M12.6 1C17.4 1 18.6 5.6 17.8 9.6C17.2 12.6 16.6 14.4 16.4 16H8.2C8 13 6 10.4 6.4 6.8C6.8 3 9.2 1 12.6 1Z') | fill('M8.6 18H16.2C16.4 21.6 15 23.4 12.6 23.4C10 23.4 8.8 21.4 8.6 18Z')
@icon
def follow(): return foot(7, 15, 8) | foot(17, 8.6, 8, True)
@icon
def trail(): return bust(17.4, 7.6, .5) | oval(4.4, 20, 2) | oval(9.6, 19.2, 1.55) | oval(13.4, 16, 1.4)
@icon
def fast(): return fill('M13.6 1.4L4 13.6C3.6 14.2 3.9 14.8 4.6 14.8H10.6L9 22.4L19.8 9.9C20.3 9.2 20 8.6 19.2 8.6H12.8Z')
@icon
def several():
    m = none()
    for y in (5, 12, 19): m |= line(f'M11.4 {y}H21.4', 2.3)
    for y in (4.8, 11.8): m |= line(f'M2.6 {y}L4.6 {y+2}L8 {y-2}', 2)
    return m | box(2.8, 16.8, 4.6, 4.6, 1.1)
@icon
def together():
    m = none()
    for x in (6.2, 17.8): m |= figure((x, 5), (x, 10), (x, 14.2), ((x-4, 14), (x+4, 5)), None, ((x-2.3, 21.6), (x+2.3, 21.6)), None, .92)
    return m
def loops(): return line('M4 11V9.6A3.6 3.6 0 0 1 7.6 6H16.6', 2.2) | tip(20.4, 6, 0, 3.4) | line('M20 13V14.4A3.6 3.6 0 0 1 16.4 18H7.4', 2.2) | tip(3.6, 18, 180, 3.4)
@icon
def repeatone(): return loops() | line('M10.8 10.6L12.4 9.6V14.4', 1.7)
@icon
def loop(): return loops()
@icon
def soundloop(): return loops() | line('M8.6 11.2V12.8M12 9.4V14.6M15.4 11.2V12.8', 1.7)
@icon
def sayagain():
    with at(12, 12, 0, .74, (9.6, 9.8)): m = bubble()
    return over(m, oval(17.4, 17.2, 5.6)) & ~oval(17.4, 17.2, 5.7) | turning(17.4, 17.4, 4.1, 20, 280, 1.8, 2.3)
@icon
def emoji(): return oval(12, 12, 10.2) & ~(oval(8.4, 9.2, 1.55, 1.9) | oval(15.6, 9.2, 1.55, 1.9) | fill('M6 13.4H18C17.6 17 15.2 18.9 12 18.9C8.8 18.9 6.4 17 6 13.4Z'))
@icon
def ear():
    m = line('M5.2 9.2A6.8 6.8 0 0 1 18.8 9.2C18.8 13.4 15.2 14 14.8 17.4C14.4 20.6 12.4 21.6 10.6 21.4C8.6 21.2 7.6 19.6 7.8 17.8', 2.4)
    return m | line('M9.2 10.4V9.2A2.8 2.8 0 0 1 14.8 9.2C14.8 11.4 12 11.4 12 14.4', 2)
@icon
def headphones(): return line('M4 14V11.4A8 8 0 0 1 20 11.4V14', 2.3) | box(2.4, 13, 5.2, 8.6, 2) | box(16.4, 13, 5.2, 8.6, 2)
@icon
def badvoice(): return over(line('M3 10.4V13.6M7.5 6.4V17.6M12 3V21M16.5 6.4V17.6M21 10.4V13.6', 2.3), line('M4.6 19.8L19.4 4.2', 2.2))
@icon
def loud():
    m = speaker(-1.4); 
    return m | box(16.4, 4, 3.4, 10.4, 1.5) | oval(18.1, 18, 1.95)
@icon
def badmoves(): return over(bones(), line('M3.4 3.4L8 8M8 3.4L3.4 8', 2)) 
@icon
def flood():
    m = none()
    for y in (6, 12, 18): m |= line(f'M2 {y+1}C4 {y+1} 4.8 {y-1.6} 7 {y-1.6}C9.2 {y-1.6} 9.8 {y+1} 12 {y+1}C14.2 {y+1} 14.8 {y-1.6} 17 {y-1.6}C19.2 {y-1.6} 20 {y+1} 22 {y+1}', 2.3)
    return m
@icon
def emojiflood():
    m = none()
    for x, y, k in ((18.4, 5.2, .36), (12.6, 9, .5)):
        with at(12, 12, 0, k, (x, y)): f = emoji()
        m = over(m, f)
    with at(12, 12, 0, .68, (8, 15)): f = emoji()
    return over(m, f)
@icon
def code(): return line('M7.2 6L1.8 12L7.2 18M16.8 6L22.2 12L16.8 18', 2.4) | line('M13.8 4L10.2 20', 2.2)
@icon
def botpass(): return over(head(10.8, 10.8, .88), oval(18.4, 18.2, 4.6)) & ~line('M16.3 18.3L17.9 19.9L20.6 16.7', 1.6)
@icon
def journal(): return fill('M6.4 1.8H13.6L20 8.2V20A2.2 2.2 0 0 1 17.8 22.2H6.4A2.2 2.2 0 0 1 4.2 20V4A2.2 2.2 0 0 1 6.4 1.8Z') & ~line('M13.4 1V8.4H21', 1.15) & ~line('M7.8 12.4H16.2M7.8 15.4H16.2M7.8 18.4H12.6', 1.4)
@icon
def binoculars():
    m = none()
    for f in (False, True):
        with at(12, 12, flip=f): m |= fill('M5.4 4H9.4V9L10.4 11V17H1.6V13.6Z') | oval(6, 16.6, 4.6)
    return (m | box(9, 9, 6, 4.4, .6)) & ~(oval(6, 16.6, 2) | oval(18, 16.6, 2)) & ~line('M4.6 7H9.8M14.2 7H19.4', .9, True)
@icon
def binary():
    m = none()
    for x, y, o in ((5, 7, 1), (12, 7, 0), (19, 7, 1), (5, 17, 0), (12, 17, 1), (19, 17, 0)): m |= line(f'M{x-1.4} {y-2.6}L{x+.4} {y-3.4}V{y+3.4}', 1.9) if o else oval(x, y, 2.7, 4.3) & ~oval(x, y, 1, 2.5)
    return m
@icon
def incoming(): return arrow(19.6, 4.4, 5.4, 18.6, 2.6, 4.6) | line('M10 21H20.8', 2.3)
@icon
def outgoing(): return arrow(4.4, 17, 19.4, 3.6, 2.6, 4.6) | line('M3.2 21H14', 2.3)
@icon
def funnel(): return fill('M2.6 3H21.4C22.4 3 22.8 4 22.2 4.7L14.8 13V20.4L9.2 22.4V13L1.8 4.7C1.2 4 1.6 3 2.6 3Z')
@icon
def mic(): return box(8.2, 1.6, 7.6, 13, 3.8) | line('M4.6 11.4A7.4 7.4 0 0 0 19.4 11.4M12 18.8V21.6M8 21.8H16', 2.1)
@icon
def formation():
    m = none()
    for x, y in ((12, 4.6), (7.6, 11.8), (16.4, 11.8), (3.4, 19), (12, 19), (20.6, 19)): m |= oval(x, y, 2.5)
    return m
@icon
def botspeak(): return head(9.4, 12.4, .8) | line('M19.4 9.6A6 6 0 0 1 19.4 17M22 7.2A10 10 0 0 1 22 19.4', 1.8)
@icon
def behind(): return bust(8, 15.6, .68) | box(10.4, 1.8, 7.6, 7, 1.5) | fill('M18.8 4.6L22.6 2.4V8.2L18.8 6Z')
@icon
def jet(): return fill('M12 1.4C13.3 1.4 14 3.2 14 5.2V9L22.4 14.6V17L14 14.4V18.6L16.8 20.6V22.4L12 21.2L7.2 22.4V20.6L10 18.6V14.4L1.6 17V14.6L10 9V5.2C10 3.2 10.7 1.4 12 1.4Z')
@icon
def ghost(): return fill('M12 1.8A8.2 8.2 0 0 1 20.2 10V22L16.9 19.6L14.4 22.2L12 19.6L9.6 22.2L7.1 19.6L3.8 22V10A8.2 8.2 0 0 1 12 1.8Z') & ~(oval(9, 10, 1.6, 2) | oval(15, 10, 1.6, 2))
@icon
def jump():
    m = oval(11, 4, 2.5) | line('M11 9.4V14', 3.8) | line('M10 9L5.6 6M12 9L16.6 6', 2) | line('M10.4 14.2L6.4 15.4L7 19M12 14.4L14.8 17.2L12.6 19.8', 2.2)
    return m | line('M4 22.4H17', 1.6) | arrow(20.4, 17, 20.4, 7.4, 2, 2.9)
@icon
def pickups(): return fill('M12 1.4L21.4 6.6V17.4L12 22.6L2.6 17.4V6.6Z') & ~line('M2.6 6.7L12 11.9L21.4 6.7M12 11.9V23', 1.2)
@icon
def chair(): return box(6, 1.8, 12, 9.4, 2) & ~line('M10 4.6V8.6M14 4.6V8.6', 1.4) | box(4.6, 12.4, 14.8, 3.4, 1.2) | line('M6.6 16V22M17.4 16V22', 2.2)
@icon
def glow():
    m = oval(12, 12, 4.7)
    for a in range(0, 360, 45):
        with at(12, 12, a): m |= line('M12 2V4.4', 2.1)
    return m
@icon
def unveil():
    with at(12, 12, 0, .58, (15.8, 17.2)): e = gaze()
    return over(bust(9.4, 11, .84), e | oval(15.8, 17.2, 3)) & (grow(e, .1) | ~oval(15.8, 17.2, 3.2) | e)
@icon
def unstar(): return over(star(11, 11.6, 10, .47), badge(18, 18, '-'))
@icon
def weight(): return (line('M8.6 9C6.6 2 17.4 2 15.4 9', 2.4) | fill('M7 7.8H17C20.4 11 21 15 19.6 18.4L18 21.4H6L4.4 18.4C3 15 3.6 11 7 7.8Z')) & ~(line('M8.4 12.2V17.4M8.4 15.2L11 12.2M8.8 14.8L11 17.4', 1.3) | line('M16 12.8A2.2 2.6 0 1 0 16 16.8V15H14.6', 1.3))
@icon
def loadnote():
    m = none()
    for a in range(0, 360, 30): m |= oval(12+9.8*math.cos(math.radians(a)), 12+9.8*math.sin(math.radians(a)), 1.35)
    return m | oval(9.8, 15, 2.1) | line('M11.2 15V7.6L15.6 6.8V9.4', 1.7)
@icon
def chat():
    with at(12, 12, 0, .68, (15, 14.8), True): b = bubble()
    with at(12, 12, 0, .68, (8.8, 8.6)): f = bubble()
    return over(b, f)
@icon
def panels(): return box(7, 3, 10, 18, 2) | box(1.6, 6, 3.8, 12, 1.2) | box(18.6, 6, 3.8, 12, 1.2)
@icon
def bell(): return fill('M12 2A6.6 6.6 0 0 1 18.6 8.6V13L21 16.8C21.3 17.4 21 18 20.2 18H3.8C3 18 2.7 17.4 3 16.8L5.4 13V8.6A6.6 6.6 0 0 1 12 2Z') | fill('M8.8 19.4H15.2A3.2 3.2 0 0 1 8.8 19.4Z')
@icon
def window(): return box(1.8, 3.2, 20.4, 17.6, 2.4) & ~box(4, 8.2, 5, 10.4, .7) & ~box(10.6, 8.2, 9.4, 10.4, .7) & ~(oval(5, 5.8, .8) | oval(7.6, 5.8, .8))
@icon
def medal(): return over(fill('M5.4 1.8H10.4L14.6 10H9.4Z') | fill('M18.6 1.8H13.6L9.4 10H14.6Z'), oval(12, 15.6, 6.6)) & ~star(12, 15.8, 3.7)
@icon
def bars(): return line('M3 9.6V14.4M7.5 5V19M12 8.4V15.6M16.5 2.8V21.2M21 9.6V14.4', 2.5)
@icon
def signal(): return box(2, 15.4, 4.2, 6, 1.2) | box(7.3, 11.2, 4.2, 10.2, 1.2) | box(12.6, 6.8, 4.2, 14.6, 1.2) | box(17.9, 2.4, 4.2, 19, 1.2)
@icon
def devices(): return over(box(1.6, 3.4, 17.6, 12.4, 2) & ~box(3.8, 5.6, 13.2, 8, .5) | line('M6 19.4H12', 2.1), box(14.8, 8.8, 7.4, 12.8, 1.8)) & ~box(16.4, 11, 4.2, 6.8, .4)
@icon
def hash_(): return line('M9.4 3L6.8 21M17.2 3L14.6 21M3.6 8.6H21M3 15.4H20.4', 2.4)
@icon
def lock(): return line('M7.2 11V7.4A4.8 4.8 0 0 1 16.8 7.4V11', 2.4) | box(4, 10, 16, 12, 2.4) & ~(oval(12, 15, 1.7) | line('M12 15V18.4', 1.5))
@icon
def hourglass(): return box(4.4, 1.6, 15.2, 2.8, 1) | box(4.4, 19.6, 15.2, 2.8, 1) | fill('M6.4 5.4H17.6C17.6 9.4 14.8 10.6 13.2 12C14.8 13.4 17.6 14.6 17.6 18.6H6.4C6.4 14.6 9.2 13.4 10.8 12C9.2 10.6 6.4 9.4 6.4 5.4Z') & ~fill('M8.6 6.6H15.4C15.2 7.6 14.8 8.2 14.2 8.8H9.8C9.2 8.2 8.8 7.6 8.6 6.6Z')
def dial(turn):
    m = oval(12, 13.4, 10.2) & ~poly([(12, 13.4), (24, 24), (24, 30), (0, 30), (0, 24)]) & ~oval(12, 13.4, 7.4)
    with at(12, 13.4, turn): m |= poly([(10.7, 13.4), (13.3, 13.4), (12.4, 4.4+3), (11.6, 4.4+3)])
    return m | oval(12, 13.4, 2.3) | box(7.6, 19, 8.8, 2.2, 1)
@icon
def fps60(): return dial(-90)
@icon
def fps90(): return dial(-35)
@icon
def fps144(): return dial(35)
@icon
def fps240(): return dial(90)
@icon
def incognito():
    m = fill('M7.4 3.2C9 2.2 10.6 3.4 12 3.4C13.4 3.4 15 2.2 16.6 3.2L18 9H6Z') | box(1.6, 10, 20.8, 2.5, 1.2)
    return m | ring(7, 17.4, 3, 1.9) | ring(17, 17.4, 3, 1.9) | line('M10 16.6C11.2 15.8 12.8 15.8 14 16.6', 1.7)
@icon
def accounts():
    m = over(bust(9.4, 11.4, .86), oval(18, 16.8, 5)); return m & ~(line('M16.4 15.4A1.7 1.7 0 1 1 18 17.2V17.6', 1.4) | oval(18, 19.6, .85))
@icon
def everyone(): return over(bust(4.6, 15, .5) | bust(19.4, 15, .5), bust(12, 15.4, .66)) | line('M7.6 5.4A6.4 6.4 0 0 1 16.4 5.4M4.6 2.6A10.6 10.6 0 0 1 19.4 2.6', 1.7)
@icon
def gather():
    m = oval(12, 12, 2.5)
    for a in range(0, 360, 90):
        with at(12, 12, 45+a): m |= arrow(12, -.8, 12, 7.8, 2.3, 3.2)
    return m
@icon
def unlink():
    m = none()
    with at(12, 12, -45): m |= (box(-.6, 8, 11, 8, 4) & ~box(1.8, 10.4, 10, 3.2, 1.6)) & ~box(9, 6, 4, 12, 0.1) | (box(13.6, 8, 11, 8, 4) & ~box(12.2, 10.4, 10, 3.2, 1.6)) & ~box(11, 6, 4, 12, .1)
    return m | line('M8.4 2V4.8M2 8.4H4.8M15.6 22V19.2M22 15.6H19.2', 1.7)
@icon
def stars(): return star(9, 14, 8.2, .47) | star(18.6, 6, 4.6, .47) | star(20, 17.6, 3.2, .47)
@icon
def soundwave(): return line('M2 12H5.2L8 5L12 19.4L15.6 8L17.6 12H22', 2.3)
@icon
def myself(): return over(bust(10.4, 11.6, .92), oval(18, 17.6, 4.6)) & ~line('M15.9 17.7L17.5 19.3L20.2 16.1', 1.6)
@icon
def selfbody():
    m = figure((12, 6), (12, 10.2), (12, 13.4), ((8.2, 13.8), (15.8, 13.8)), None, ((10.5, 19.6), (13.5, 19.6)), None, .82)
    return m | line('M2.4 7V4.6A2.2 2.2 0 0 1 4.6 2.4H7M17 2.4H19.4A2.2 2.2 0 0 1 21.6 4.6V7M21.6 17V19.4A2.2 2.2 0 0 1 19.4 21.6H17M7 21.6H4.6A2.2 2.2 0 0 1 2.4 19.4V17', 2.1)
@icon
def byme(): return over(bust(10.4, 11.6, .92), oval(18, 17.4, 4.9)) & ~poly([(16.6, 14.9), (16.6, 19.9), (20.7, 17.4)])
@icon
def nametag(): return line('M2.6 19.4L8 4.6L13.4 19.4M4.6 14.6H11.4', 2.5) | line('M16 3H21.6M18.8 3V21M16 21H21.6', 1.9)
@icon
def goback(): return line('M10.4 5L3.8 12L10.4 19M4.4 12H20.4', 2.7)
@icon
def tick(): return line('M4.4 12.8L9.8 18L19.8 6.6', 3.4)

@icon
def kindall(): return box(2.4, 2.4, 8.6, 8.6, 2) | box(13, 2.4, 8.6, 8.6, 2) | box(2.4, 13, 8.6, 8.6, 2) | box(13, 13, 8.6, 8.6, 2)
@icon
def kindin():
    with at(12, 12, 0, .54, (12, 8.4)): h = head()
    return h | (oval(12, 18.4, 10.4, 3.6) & ~oval(12, 18.4, 8, 1.8)) & ~grow(h, .8)
@icon
def kindkey(): return ring(7.4, 12, 4.1, 2.7) | line('M12.6 12H21.6M17.2 12.4V16M21 12.4V15.4', 2.5)
@icon
def kindoff(): return fill('M20.6 14.8A9.4 9.4 0 1 1 10 2.6A7.6 7.6 0 0 0 20.6 14.8Z') | line('M14.6 3H19.4L14.6 8.6H19.4', 1.7)

@icon
def novoice(): return over(mic(), line('M3.4 2.6L20.6 21.4', 2.2))
@icon
def noemoji(): return over(emoji(), line('M2.6 2.6L21.4 21.4', 2.2))
@icon
def nomoves(): return over(bones(), line('M2.8 2.6L21.2 21.6', 2.2))

def bones():
    return rig()
def figure(top, neck, hip, hands, elbows, feet, knees, s=1, r=2.5):
    m = oval(*top, r * s) | line([neck, hip], 3.9 * s)
    for i in (0, 1):
        m |= line([(neck[0] + (-.7, .7)[i] * s, neck[1] - .5 * s)] + ([elbows[i]] if elbows else []) + [hands[i]], 2 * s)
        m |= line([(hip[0] + (-.7, .7)[i] * s, hip[1] + .4 * s)] + ([knees[i]] if knees else []) + [feet[i]], 2.2 * s)
    return m
def do(name, f): f.__name__ = name; icon(f)
do('act_random', lambda: figure((8.6, 5), (8.6, 10.2), (8.6, 14.6), ((3.4, 6.4), (13.8, 6.4)), None, ((6, 21.8), (11.2, 21.8)), None) | line('M17 7.2A2.7 2.7 0 1 1 19.7 10V12.2', 2.1) | oval(19.7, 16, 1.35))
do('act_wave', lambda: figure((10.4, 4), (10.4, 9.4), (10.4, 14.2), ((6.4, 14.6), (17.6, 3.6)), ((7.2, 12), (15.6, 8.6)), ((8.2, 21.8), (12.6, 21.8)), None) | line('M20.4 2A5 5 0 0 1 21 6.4', 1.6))
do('act_dance', lambda: ICONS['dance']())
do('act_jacks', lambda: figure((12, 5.4), (12, 10), (12, 14), ((6, 2.8), (18, 2.8)), ((6.6, 8), (17.4, 8)), ((5.6, 21.4), (18.4, 21.4)), None) | line('M2.6 9.6L4 11M21.4 9.6L20 11', 1.6))
do('act_squat', lambda: figure((10, 5.8), (10, 11.2), (8, 15.6), ((18.4, 11), (18.4, 11.2)), ((14, 11), (14, 11.4)), ((11.2, 21.8), (12, 21.8)), ((14.2, 16), (14.6, 16.2))) | arrow(19.6, 1.8, 19.6, 7.8, 1.6, 2.2))
do('act_march', lambda: figure((12, 3.8), (12, 9.2), (12, 14), ((7.4, 13.6), (17.4, 8.8)), ((8, 11.4), (16, 12.2)), ((11.4, 21.8), (17, 19.4)), ((11.6, 18), (17, 15))))
do('act_kick', lambda: figure((8, 3.8), (8.4, 9.2), (9.6, 13.8), ((3, 11), (14.4, 8.6)), None, ((8.4, 21.8), (20.8, 11)), ((9, 18), (15.4, 13.4))) | line('M21.4 5.4L22.4 7.4M18.4 6L18.2 8', 1.5))
do('act_flail', lambda: figure((12, 4.8), (12, 10), (12, 14.4), ((4.4, 4), (19.6, 14.6)), ((6.6, 10.4), (17.4, 9.4)), ((8.6, 21.8), (16.6, 21.6)), None) | line('M2 7.2C1.2 5.2 1.6 3 2.8 1.8M22.4 11.4C23.4 13.4 23 15.6 22 17', 1.5))
do('act_headbang', lambda: figure((15.4, 7.4), (11.6, 11), (9.2, 15.4), ((17, 14.6), (6, 12)), ((13.4, 14.8), (8, 13)), ((8, 21.8), (13, 21.8)), None) | line('M12.6 2.4A6.4 6.4 0 0 1 20.8 6.6M9.6 5.4A7 7 0 0 0 9 6.6', 1.7))
def face(x=12, y=12, r=6.6): return oval(x, y, r, r*1.12) & ~(oval(x-2.4, y-1, 1.1, 1.35) | oval(x+2.4, y-1, 1.1, 1.35) | line(f'M{x-2} {y+3}H{x+2}', 1.3))
do('act_nod', lambda: face(9.4) | arrow(20, 11, 20, 4, 2, 2.9) | arrow(20, 13, 20, 20, 2, 2.9))
do('act_no', lambda: face(12, 9.2) | arrow(11, 20.6, 3.6, 20.6, 2, 2.6) | arrow(13, 20.6, 20.4, 20.6, 2, 2.6))
do('act_look', lambda: bust(12, 14.4, .74) | arrow(6, 7, 1, 7, 1.9, 2.6) | arrow(18, 7, 23, 7, 1.9, 2.6))
do('act_stretch', lambda: figure((12, 7.4), (12, 12), (12, 15.4), ((10.6, 1.8), (13.4, 1.8)), ((7.6, 6.6), (16.4, 6.6)), ((9.6, 22), (14.4, 22)), None))
do('act_bow', lambda: oval(17.6, 10.4, 2.5) | line('M13.4 8.6L7.6 10.4', 3.9) | line('M13 9L13.8 15', 2) | line('M7.2 11L7.6 16.4L7 21.8', 2.5) | line('M12 3.4A8 8 0 0 1 18.6 5.4', 1.7))
do('act_twist', lambda: figure((12, 3.8), (12, 9.2), (12, 14.2), ((5.4, 11.6), (18.6, 6.8)), ((8.4, 9.4), (15.6, 9.6)), ((9.4, 21.8), (14.6, 21.8)), None) | line('M3.6 16.4A5 5 0 0 0 6.8 20.4M20.4 16.4A5 5 0 0 1 17.2 20.4', 1.6) | tip(20.6, 14.2, -84, 2) | tip(3.4, 14.2, -96, 2))
do('act_robot', lambda: box(9, 1.6, 6, 5.2, 1) & ~line('M10.8 4.2V4.3M13.2 4.2V4.3', 1.2) | box(8.4, 8, 7.2, 7, .8) | line('M7 9.4H4V4.4M17 9.4H20V14.4', 2.1, True) | line('M10.2 16V22M13.8 16V22', 2.3, True))
do('act_zombie', lambda: figure((9, 4), (9, 9.4), (8.6, 14.2), ((20, 8.2), (19.4, 11.4)), None, ((5, 21.8), (12, 21.8)), ((7, 18), (11.6, 17.6))) | line('M20 8.2V10M19.4 11.4V13', 2))
do('act_spin', lambda: figure((12, 3.4), (12, 8.6), (12, 13), ((8.4, 13), (15.6, 13)), None, ((10.8, 20.6), (13.2, 20.6)), None) | (line('M7.4 15.4C3.4 16 1.8 17.4 2.4 18.8C3.2 20.4 6 21.2 8.4 21.4M16.6 15.4C20.6 16 22.2 17.4 21.6 18.8C21 20 19.4 20.8 18 21', 1.8)) | tip(14.6, 21.6, 172, 2.4))
do('act_tpose', lambda: figure((12, 3.6), (12, 9.2), (12, 14), ((2.4, 8.8), (21.6, 8.8)), None, ((10.4, 21.8), (13.6, 21.8)), None))
do('act_wiggle', lambda: oval(12, 3.8, 2.5) | line('M12 8.8C8.8 10.6 15.4 12.8 12 15.2', 3.4) | line('M11 9L6.4 12.4M13 9L17.6 12.4M11.6 15.4L10 21.8M12.4 15.4L14.4 21.8', 2.1) | line('M4 5C2.8 6.4 5 7.6 3.8 9M20 5C21.2 6.4 19 7.6 20.2 9', 1.5))
def _glitch():
    m = figure((12, 3.8), (12, 9.2), (12, 14), ((5, 12.6), (19, 5.4)), ((8, 10), (16.4, 9.6)), ((8.6, 21.8), (16.4, 21.8)), None)
    for y0, y1, d in ((5.4, 8.6, 2.4), (12.2, 15, -2.6), (18, 20, 2)):
        a, b = int(y0*U), int(y1*U); r = none(); r[a:b] = np.roll(m[a:b], int(d*U), 1); r[a:b, :0] = 0; m = m.copy(); m[a-10:b+10] = False; m |= r
    return m
do('act_glitch', _glitch)
do('act_noodle', lambda: oval(12, 3.8, 2.5) | line('M12 9V13.4', 3.4) | line('M11.4 8.8C7 8 8.6 12.6 5.6 12C2.8 11.4 5 15.4 2.8 15.6M12.6 8.8C17 8 15.4 12.6 18.4 12C21.2 11.4 19 15.4 21.2 15.6', 1.9) | line('M11.6 13.6C8.6 15.6 12 17.4 9.6 18.8C8 19.8 9.4 21.6 8.4 22M12.4 13.6C15.4 15.6 12 17.4 14.4 18.8C16 19.8 14.6 21.6 15.6 22', 2))
do('act_helicopter', lambda: figure((12, 7), (12, 12), (12, 15.8), ((4.6, 11.4), (19.4, 11.4)), None, ((9.8, 22), (14.2, 22)), None) | (oval(12, 3.4, 10, 2.2) & ~oval(12, 3.4, 8, .7)) & ~oval(12, 7, 3.3))
do('act_mirror', lambda: figure((6, 5), (6, 10), (6, 14.4), ((1.8, 6), (9.4, 14)), None, ((4, 21), (8.2, 21)), None, .92) | figure((18, 5), (18, 10), (18, 14.4), ((22.2, 6), (14.6, 14)), None, ((20, 21), (15.8, 21)), None, .92) | line('M12 2V4M12 7.4V9.4M12 12.8V14.8M12 18.2V20.2', 1.3))
do('act_backwards', lambda: figure((15.4, 3.8), (15, 9.2), (14.6, 14), ((11.4, 13), (19, 12.8)), None, ((11, 21.8), (18, 21.4)), ((13, 18), (16.6, 17.8))) | arrow(9, 7.6, 1.6, 7.6, 2.2, 3.2))

def me(x=12, y=12): return ring(x, y, 1.75, 1.35)
def dots(q, r=1.9):
    m = none()
    for x, y in q: m |= oval(x, y, r)
    return m
def spread(f, n, shut=True):
    q = [f(i/400) for i in range(401)]; l = [0]
    for a, b in zip(q, q[1:]): l.append(l[-1] + math.hypot(b[0]-a[0], b[1]-a[1]))
    o = []; k = 0
    for i in range(n):
        want = l[-1] * i / (n if shut else n - 1)
        while l[k] < want - 1e-9 and k < 400: k += 1
        o.append(q[k])
    return o
def around(n, r, x=12, y=12, ry=None, turn=-90): return [(x+r*math.cos(math.radians(turn+360*i/n)), y+(ry or r)*math.sin(math.radians(turn+360*i/n))) for i in range(n)]
def along(f, n, a=0, b=1): return [f(a+(b-a)*i/n) for i in range(n)]
SHAPES = {
 'ring': lambda: me() | dots(around(8, 9.3)),
 'counter': lambda: me() | turning(12, 12, 9.6, 200, 330, 2, 2.7) | turning(12, 12, 5.6, 120, 20, 1.8, 2.3) | dots([(12, 21.6), (6.6, 12.6)], 1.7),
 'halo': lambda: bust(12, 16, .62) | (oval(12, 5, 9, 3.2) & ~oval(12, 5, 6.8, 1.5)),
 'wheel': lambda: me() | ring(12, 12, 8.2, 1.3) & ~grow(dots(around(6, 8.2), 2.2), .8) | dots(around(6, 8.2), 2.2) | none(),
 'helix': lambda: over(line([(12-5.8*math.sin(t*.0943), 2+t*.2) for t in range(101)], 2.1), line([(12+5.8*math.sin(t*.0943), 2+t*.2) for t in range(101)], 2.1)) | line('M9.4 3.9H14.6M9.4 7H14.6M9.4 10.6H14.6M9.4 13.8H14.6M9.4 17.2H14.6M9.4 20.2H14.6', 1.1),
 'atom': lambda: over(ring(12, 12, 1, .1) | _orbits(), me()) | dots([(12, 1.9), (3.4, 17), (20.6, 17)], 1.9),
 'figure8': lambda: (lambda f: over(line([f(i/120) for i in range(121)], 1.7), dots([f(t) for t in (0, .5)], 2.4), dots([(12, 12)], 2.4)))(lambda t: (12+9.2*math.cos(2*math.pi*t)/(1+math.sin(2*math.pi*t)**2), 12+17*math.sin(2*math.pi*t)*math.cos(2*math.pi*t)/(1+math.sin(2*math.pi*t)**2))),
 'galaxy': lambda: me() | dots([p for k in (0, math.pi) for p in spread(lambda t: (12+(4.6+t*6)*math.cos(t*3+k), 12+(4.6+t*6)*math.sin(t*3+k)), 5, False)], 1.65),
 'wave': lambda: dots([(2.4+i*2.4, 12+5.6*math.sin(i*.79)) for i in range(9)], 1.75),
 'pulse': lambda: me() | dots(around(6, 5.6), 1.3) | dots(around(6, 9.8), 1.9),
 'bounce': lambda: dots([(3, 18), (7.5, 9), (12, 18), (16.5, 9), (21, 18)], 2) | line('M7.5 4.4V2.6M16.5 4.4V2.6M2 22H22', 1.5),
 'swarm': lambda: dots([(5, 6), (11, 3.4), (18, 5.4), (8.6, 10), (15, 10.6), (20.6, 12.6), (3.6, 13.4), (10.4, 16.4), (17, 17.6), (6, 20), (13, 21.4)], 1.7),
 'heart': lambda: dots(spread(lambda t: (12+.6*16*math.sin(2*math.pi*t)**3, 11-.6*(13*math.cos(2*math.pi*t)-5*math.cos(4*math.pi*t)-2*math.cos(6*math.pi*t)-math.cos(8*math.pi*t))), 14), 1.6),
 'square': lambda: me() | dots([(3.4, 3.4), (12, 3.4), (20.6, 3.4), (20.6, 12), (20.6, 20.6), (12, 20.6), (3.4, 20.6), (3.4, 12)]),
 'star': lambda: dots([(12+(10 if i % 2 == 0 else 4.6)*math.cos(math.radians(-90+36*i)), 12.6+(10 if i % 2 == 0 else 4.6)*math.sin(math.radians(-90+36*i))) for i in range(10)], 1.75),
 'clover': lambda: me() | dots(spread(lambda t: (12+10.4*abs(math.sin(4*math.pi*t))**.8*math.cos(2*math.pi*t), 12+10.4*abs(math.sin(4*math.pi*t))**.8*math.sin(2*math.pi*t)), 400), .75),
 'sphere': lambda: dots([(12+r*math.cos(math.radians(a)), y) for y, r in ((2.6, 0), (7, 7.6), (12, 9.6), (17, 7.6), (21.4, 0)) for a in ((0,) if r == 0 else (0, 65, 115, 180))], 1.6),
 'tornado': lambda: line('M3 4H21M5 8.4H19M8 12.8H17.4M10.4 17.2H15.6M12.4 21.4H13.4', 2.3),
 'grid': lambda: dots([(4+i*5.33, 4+j*5.33) for i in range(4) for j in range(4)], 1.8),
 'arc': lambda: me(12, 17) | dots([(12+10*math.cos(math.radians(a)), 17+10*math.sin(math.radians(a))) for a in (180, 216, 252, 288, 324, 360)]),
 'stairs': lambda: line('M2.6 21H7.2V16.4H11.8V11.8H16.4V7.2H21.4', 2.1, True) | dots([(4.6, 15.8), (9.2, 11.2), (13.8, 6.6), (18.8, 2.8)], 1.75),
 'sides': lambda: me() | dots([(3, 12), (7.2, 12), (16.8, 12), (21, 12)]),
 'wings': lambda: me(12, 7) | dots([(8, 11), (5.4, 14.6), (2.8, 18.2), (16, 11), (18.6, 14.6), (21.2, 18.2)]),
 'wall': lambda: me(12, 19.6) | dots([(3, 5), (7.5, 5), (12, 5), (16.5, 5), (21, 5), (3, 10.4), (7.5, 10.4), (12, 10.4), (16.5, 10.4), (21, 10.4)], 1.8),
 'train': lambda: me(3.8, 12) | dots([(9, 12), (13.2, 12), (17.4, 12), (21.4, 12)], 1.8) | line('M2 17.4H22', 1.5),
 'tower': lambda: me(12, 20.2) | dots([(12, 2.8), (12, 7), (12, 11.2), (12, 15.4)], 1.9),
}
def _orbits():
    m = none()
    for t in (30, 90, 150):
        with at(12, 12, t): m |= oval(12, 12, 10.2, 4) & ~oval(12, 12, 9, 2.9)
    return m
for k, f in SHAPES.items(): do('shape_' + k, f)
def looks(q):
    m = me()
    for a in (0, 90, 180, 270):
        with at(12, 12, a): m |= oval(12, 2.6, 1.9) | q()
    return m
do('face_in', lambda: looks(lambda: tip(12, 9.2, 90, 2.3)))
do('face_out', lambda: ring(12, 12, 1.75, 1.35) | sum_([(a, lambda: oval(12, 7.6, 1.9) | tip(12, .9, -90, 2.5)) for a in (0, 90, 180, 270)]))
do('face_same', lambda: me(12, 18.4) | dots([(4.4, 12), (12, 12), (19.6, 12)]) | tip(4.4, 4.6, -90, 2.3) | tip(12, 4.6, -90, 2.3) | tip(19.6, 4.6, -90, 2.3))
do('face_ahead', lambda: me() | turning(12, 12, 9, -75, 10, 2, 2.8) | turning(12, 12, 9, 105, 190, 2, 2.8))
def sum_(q):
    m = none()
    for a, f in q:
        with at(12, 12, a): m |= f()
    return m

do('tone_sine', lambda: line('M2 12C4.6 2 7.4 2 12 12C16.6 22 19.4 22 22 12', 2.5))
do('tone_triangle', lambda: line('M2 12L7 5L17 19L22 12', 2.5))
do('tone_square', lambda: line('M2 12V5.4H12V18.6H22V12', 2.5))
do('tone_saw', lambda: line('M2 18.4L11.4 5.6V18.4L21.4 5.6V18.4', 2.5))
do('tone_voice', lambda: fill('M1.6 12C5 7.8 7.6 5.6 9.4 5.6C10.6 5.6 11.2 6.4 12 6.4C12.8 6.4 13.4 5.6 14.6 5.6C16.4 5.6 19 7.8 22.4 12C19 16.8 16 18.8 12 18.8C8 18.8 5 16.8 1.6 12Z') & ~fill('M4.8 11.8C8 10.6 10 10.4 12 10.8C14 10.4 16 10.6 19.2 11.8C16.6 14.2 14.4 15 12 15C9.6 15 7.4 14.2 4.8 11.8Z'))
do('tone_noise', lambda: line('M2 12L3.8 8L5.4 17L7.2 3.6L9 19L10.8 7.4L12.6 21L14.4 4.4L16.2 16.4L18 8.6L19.8 14.6L22 12', 1.7))

@icon
def palette():
    with at(12, 12, 0, .9, (11.7, 12)):
        m = oval(11.4, 12.2, 11) & ~fill('M15 11.4C13.9 13.6 13.9 16.9 16.4 17.9C17.6 18.4 18.8 18.6 19.8 19.6L27 16V8.6L21.6 11.9Z')
        m &= ~(oval(4.9, 11.9, 2.55) | oval(10.2, 18.3, 2.55))
        head = fill('M8.4 2.6C12.8 2.4 16.6 3.4 17 7.4C17.1 8.6 16.7 9.6 16.3 10.2C15.4 10.9 14.4 11.3 13.2 11.2C9.6 10.9 9.4 6.6 8.4 2.6Z')
        return over(m & ~head, line('M16 10L24 17.6', 1.9, False))
@icon
def book():
    m = box(3.1, 1, 19.8, 22, .5)
    for y in (5.2, 11.8, 18): m = (m & ~box(-1, y - 1.95, 7.5, 3.9, 1.95)) | box(1, y - 1.2, 4.8, 2.4, 1.2)
    him = oval(13.8, 6.4, 2.85) | fill('M10.5 19.6L11.6 13.2C11.9 11.4 12.6 10.6 13.6 10.6C14.6 10.6 15.2 11 15.8 12.4L17.6 12.1L18.1 10.6C18.6 9.7 20.4 9.9 20 11.4L19.3 13.4C18.9 14.3 18.4 14.4 17.6 14.6L16 14.9L16.7 19.6Z')
    return m & ~(him | fill('M10.4 14.4L9.5 18.7C9.2 19.7 7.7 19.4 8.1 18.4Z'))
@icon
def player(): return oval(12, 5.9, 4.7) | fill('M5.2 21.6C5.5 15.4 7 11.8 12 11.8C17 11.8 18.5 15.4 18.8 21.6C18.8 22.6 18.4 23 17.6 23H6.4C5.6 23 5.2 22.6 5.2 21.6Z')

def moon(): return oval(11.6, 12, 7.6) & ~oval(15.6, 9.4, 6.6)
def moonway():
    with at(12, 12, -24):
        r = oval(12, 12.4, 11.6, 3.9) & ~oval(12, 12.1, 10.2, 2.65); low = r & box(-9, 12.2, 42, 12, 0)
        return low, r & ~low & ~grow(oval(11.6, 12, 7.6), .7)
def moonstar(): return star(16.6, 7.2, 2.6)
do('mono', lambda: over(moon(), moonway()[0]) | moonway()[1] | moonstar())

def photo(x, y, w, h, r=1.8):
    with_ = box(x, y, w, h, r) & ~box(x+1.7, y+1.7, w-3.4, h-3.4, r*.5); k = h/18
    hills = fill(f'M{x} {y+h}L{x+w*.33} {y+h*.46}L{x+w*.55} {y+h*.74}L{x+w*.7} {y+h*.58}L{x+w} {y+h}Z') & box(x+1, y+1, w-2, h-2, r*.6)
    return with_ | hills | oval(x+w*.72, y+h*.33, 1.75*min(1.1, max(.7, k)))
do('picture', lambda: photo(1.6, 3, 20.8, 18))
do('picnone', lambda: over((box(1.6, 3, 20.8, 18, 1.8) & ~box(3.3, 4.7, 17.4, 14.6, .9)) | fill('M10.6 19.6L16 12.4L21 19.6Z'), line('M3 22.4L21 1.6', 2.2)))
do('piceverywhere', lambda: (box(6.4, 1.6, 16, 13, 1.8) & ~box(8.1, 3.3, 12.6, 9.6, .8) & ~box(.4, 6.4, 18.8, 17, 2.4)) | photo(1.6, 7.6, 16.4, 14.4))
do('bgmenu', lambda: photo(4.6, 1.4, 14.8, 14.8) | sum_([(0, lambda x=x: box(x, 18.4, 3.3, 4, .8)) for x in (3.2, 7.95, 12.7, 17.45)]))
do('bglist', lambda: over(box(1.6, 2, 11.4, 20, 1.8) & ~line('M4.4 6.6H10.2M4.4 10.8H10.2M4.4 15H10.2M4.4 19H8.4', 1.7), photo(10, 9.2, 13, 11.6)))
do('bgstats', lambda: over(box(11.2, 2, 11.2, 20, 1.8) & ~line('M14 5.8H19.8M14 9.6H19.8M17 13.4H19.8M17 17.2H19.8', 1.6), photo(1, 9.2, 13, 11.6)))
do('bgbig', lambda: photo(1, 6.6, 22, 15.2) | sum_([(0, lambda x=x: box(x, 2.2, 6.2, 3, .8)) for x in (1, 8.9, 16.8)]))
do('corner', lambda: poly([(1.4, 1.4), (22.6, 1.4), (22.6, 22.6)]))
do('startover', lambda: turning(12, 12.4, 8.6, 20, -240, 2.6, 3.9) | oval(12, 12.4, 2.5))

do('hudtop', lambda: (box(1.2, 3, 21.6, 18, 2.6) & ~box(3.1, 4.9, 17.8, 14.2, 1.2)) | box(5.4, 7, 13.2, 4.6, 2.3))
do('comet', lambda: over(fill('M1.4 22.2C3.6 15 7.6 8.4 13.6 3.6L20.4 10.4C15.6 16.4 9 20.4 1.4 22.2Z') & ~line('M7.2 17L15 8.8', 1.5), oval(16.9, 7.1, 5.4)))
do('friendsonly', lambda: over(person_(), fill('M17.4 22.6C13.6 19.9 11.9 18 11.9 15.7C11.9 14 13.2 12.8 14.7 12.8C15.8 12.8 16.8 13.4 17.4 14.4C18 13.4 19 12.8 20.1 12.8C21.6 12.8 22.9 14 22.9 15.7C22.9 18 21.2 19.9 17.4 22.6Z')))
def person_():
    with at(12, 12, 0, 1, (9.4, 12)): return oval(12, 6.2, 4.8) | fill('M3.4 21.4C3.4 15.6 7 12.8 12 12.8C17 12.8 20.6 15.6 20.6 21.4Z')
do('hudtry', lambda: (box(1.2, 5.4, 21.6, 13.2, 6.6) & ~box(3.2, 7.4, 17.6, 9.2, 4.6)) | soft(fill('M9.6 8.4L16.4 12L9.6 15.6Z')))
do('chime', lambda: box(2, 1.8, 20, 2.8, 1.4) | box(3.4, 6, 3, 16.2, 1.5) | box(8.1, 6, 3, 13, 1.5) | box(12.8, 6, 3, 9.8, 1.5) | box(17.5, 6, 3, 6.6, 1.5))
do('woodblock', lambda: over((box(1.4, 11.4, 21.2, 9.6, 2.2) & ~box(5, 14.6, 14, 1.9, .95)), line('M9.6 9.6L19.2 3.4', 1.9) | oval(8.4, 7.6, 3.1)))
do('droplet', lambda: fill('M12 1.2C14.6 5.4 17 8 17 11.2A5 5 0 0 1 7 11.2C7 8 9.4 5.4 12 1.2Z') | (oval(12, 18.6, 10.6, 3.9) & ~oval(12, 18.6, 8.8, 2.4)) | oval(12, 18.6, 4.4, 1.1))
do('breath', lambda: line('M1.8 9H13.6C17 9 17.2 3.8 13.8 3.8C12.2 3.8 11.4 4.8 11.4 6', 2.1) | line('M1.8 13H19C23 13 23 7.2 19.4 7.2C18 7.2 17.2 8 17 9', 2.1) | line('M4.6 17H14C17.2 17 17.2 21.8 14 21.8C12.6 21.8 11.8 20.9 11.8 19.8', 2.1))
do('soundoff', lambda: over(fill('M2 8.8H6.4L12.8 3.4V20.6L6.4 15.2H2Z'), none()) | line('M16 9L22 15M22 9L16 15', 2.2))

do('colors', lambda: over(over(oval(12, 7.7, 6.3), oval(7, 15.9, 6.3)), oval(17, 15.9, 6.3)))
do('applycolors', lambda: over(fill('M3 3.4H17.4C18.6 3.4 19.4 4.2 19.4 5.4V9.4C19.4 10.6 18.6 11.4 17.4 11.4H3C1.8 11.4 1 10.6 1 9.4V5.4C1 4.2 1.8 3.4 3 3.4Z')) | line('M19.4 7.4H22.2V14.4H11.6V16.4', 1.7) | box(9.4, 16, 4.4, 7, 1.2))
do('animations', lambda: over(over(oval(14, 9.2, 4.9, 8), oval(10.6, 9.2, 4.9, 8)) & ~star(10.6, 9.2, 3.1), line('M2 14.6C2.6 22.4 19 23.4 21.2 16.6', 2.1)) | tip(21.9, 13.6, -78, 3.6))
do('prompt', lambda: box(1.4, 3, 21.2, 18, 2.8) & ~line('M5.6 8.2L10 12.2L5.6 16.2', 2.1) & ~line('M12.2 16.2H18.4', 2.1))

SMALLER = dict.fromkeys('animations broom ticket film botspeak everyone shape_atom shape_galaxy shape_arc'.split(), .92) | {'botspeak': .84, 'everyone': .84}

if __name__ == '__main__':
    here = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets'); out = os.environ.get('ICONS_TO', here)
    for name in sys.argv[1:] or ICONS:
        with at(12, 12, 0, SMALLER.get(name, 1)): a = picture(soft(ICONS[name]())); im = Image.new('RGBA', a.size, (255, 255, 255, 0)); im.putalpha(a); im.save(os.path.join(out, name + '.png'), optimize=True)
