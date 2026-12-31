import os, shutil, sys
a, b = map(os.path.abspath, sys.argv[1:3])
if not os.path.exists(a + '/UserData/LegacyEndpoint.txt'): sys.exit('the first folder is not a prepared copy')
if os.path.exists(b): sys.exit('the second folder is already there')
own = ('MelonLoader', 'Plugins', 'Mods', 'UserData', 'UserLibs')
for d, ds, fs in os.walk(a):
    r = os.path.relpath(d, a); top = r.split(os.sep)[0]
    if top == 'originals' or r == os.path.join('MelonLoader', 'Logs'): ds[:] = []; continue
    os.makedirs(os.path.join(b, r), exist_ok=True)
    for f in fs:
        if f == 'Latest.log': continue
        x, y = os.path.join(d, f), os.path.join(b, r, f)
        if top in own or f == 'globalgamemanagers': shutil.copy2(x, y)
        else: os.link(x, y)
p = b + '/VRChat_Data/globalgamemanagers'; g = open(p, 'rb').read()
if g.count(b'\x06\0\0\0MONO18\0\0') != 1: sys.exit('the game name was not found')
open(p, 'wb').write(g.replace(b'\x06\0\0\0MONO18\0\0', b'\x06\0\0\0MONO19\0\0')); print('ready:', b)
