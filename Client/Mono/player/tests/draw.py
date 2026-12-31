import json,sys
from PIL import Image,ImageDraw
F=json.load(open(sys.argv[1])); acts=[]
for f in F:
    if f['act'] not in acts: acts.append(f['act'])
bones=[(0,1),(1,2),(2,3),(3,4),(4,5),(5,6),(0,7),(7,8),(8,9),(9,10),(0,11),(11,12),(12,13),(13,14),(3,15),(15,16),(16,17),(17,18),(18,19),(3,20),(20,21),(21,22),(22,23),(23,24)]
W,H=118,150; cols=8; two=2; per=(len(acts)+1)//2
im=Image.new('RGB',(W*cols*two+20,H*per),(16,17,22)); d=ImageDraw.Draw(im)
import math
for ai,a in enumerate(acts):
    ox=(ai//per)*(W*cols+20); oy=(ai%per)*H
    for i,f in enumerate([f for f in F if f['act']==a][:8]):
        c=math.radians(35); P=[]
        for x,y,z in f['p']: P.append((ox+i*W+W/2+ (x*math.cos(c)+z*math.sin(c))*62, oy+H-14-y*62))
        d.line((ox+i*W+8,oy+H-14,ox+(i+1)*W-8,oy+H-14),fill=(50,52,64))
        for u,v in bones:
            col=(120,200,255) if 7<=v<=10 or 15<=v<=19 else (255,150,190) if v>=11 else (235,235,240)
            d.line((*P[u],*P[v]),fill=col,width=3)
        r=6; d.ellipse((P[6][0]-r,P[6][1]-1,P[6][0]+r,P[6][1]+2*r+3),outline=(235,235,240),width=2)
    d.text((ox+4,oy+3),a,fill=(255,220,120))
im.save(sys.argv[2])
