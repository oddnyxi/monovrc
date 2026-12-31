# SPDX-License-Identifier: GPL-3.0-only
import glob, os, sys
from PIL import Image, ImageDraw, ImageFont
f = ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf', 14); l = sorted(glob.glob(sys.argv[1] + '/*.png')); l = [p for p in l if len(sys.argv) < 4 or os.path.basename(p)[:-4] in sys.argv[3:]]; n = 12
w = Image.new('RGB', (n*116, (len(l)+n-1)//n*124), (12, 12, 28)); d = ImageDraw.Draw(w)
for i, p in enumerate(l):
    a = Image.open(p).convert('RGBA').getchannel('A').resize((76, 76), 3); x, y = i % n*116, i//n*124; w.paste((255, 0, 71), (x+20, y+12), a); d.text((x+58, y+106), os.path.basename(p)[:-4], font=f, fill=(190, 190, 205), anchor='mm')
w.save(sys.argv[2])
