import base64,io,json,glob,os
from PIL import Image
os.chdir(os.path.dirname(os.path.abspath(__file__))); b=lambda d,t:f'data:{t};base64,'+base64.b64encode(d).decode()
def pic(f,n): o=io.BytesIO(); Image.open(f).convert('RGBA').resize((n,n),1).save(o,'PNG'); return b(o.getvalue(),'image/png')
s=open('page.html',encoding='utf8').read().replace('url(MONO)','url('+pic('../assets/mono.png',128)+')')
s=s.replace('SND=SOUNDS','SND='+json.dumps({os.path.basename(f)[:-4]:b(open(f,'rb').read(),'audio/wav') for f in sorted(glob.glob('sounds/*.wav'))}))
open('hud-popups.html','w',encoding='utf8').write(s); print(len(s)//1024,'KB')
