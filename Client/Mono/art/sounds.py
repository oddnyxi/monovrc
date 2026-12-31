# SPDX-License-Identifier: GPL-3.0-only
import numpy as np, wave, os
R=22050; rng=np.random.default_rng(5); here=os.path.dirname(os.path.abspath(__file__))
def T(s): return np.arange(int(R*s))/R
def env(t,a,d): return np.minimum(1,t/a)**1.5*np.exp(-np.maximum(0,t-a)/d)
def low(x,f):
    X=np.fft.rfft(x,axis=0); q=np.fft.rfftfreq(len(x),1/R); g=1/(1+(q/f)**4); return np.fft.irfft(X*(g[:,None] if x.ndim>1 else g),len(x),axis=0)
def put(o,x,at,vol=1,pan=0):
    i=int(at*R); n=min(len(x),len(o)-i); o[i:i+n,0]+=x[:n]*vol*np.sqrt((1-pan)/2); o[i:i+n,1]+=x[:n]*vol*np.sqrt((1+pan)/2)
def room(o,wet,long,dark):
    t=T(long*3); n=rng.standard_normal((len(t),2))*np.exp(-t/long)[:,None]*np.minimum(1,t/.012)[:,None]; n=low(n,dark); n/=np.sqrt((n**2).sum(0)); N=len(o)+len(n)
    w=np.fft.irfft(np.fft.rfft(o,N,axis=0)*np.fft.rfft(n,N,axis=0),N,axis=0)[:len(o)]; return o+w*wet
def save(name,o,peak=.3,cut=3800):
    o=low(o,cut); f=int(.06*R); o[-f:]*=np.linspace(1,0,f)[:,None]**2; o*=peak/np.abs(o).max()
    with wave.open(f'{here}/../assets/sounds/{name}.wav','wb') as w: w.setnchannels(2); w.setsampwidth(2); w.setframerate(R); w.writeframes((o*32767).astype('<i2').tobytes())
def bell(f,d): t=T(1.4); return sum(v*np.sin(2*np.pi*f*k*t)*env(t,.012,d/q) for k,v,q in((1,1,1),(2.0,.22,1.7),(3.01,.06,3)))
def wood(f,d=.16): t=T(1); return np.sin(2*np.pi*f*t)*env(t,.006,d)+.18*np.sin(2*np.pi*f*3.9*t)*env(t,.004,.03)+.3*np.sin(np.pi*f*t)*env(t,.01,d*1.2)
def drop(a,b,s): t=T(.5); f=b+(a-b)*np.exp(-t/s); return np.sin(2*np.pi*np.cumsum(f)/R)*env(t,.008,.07)
def air(up,s=.42):
    t=T(s); n=rng.standard_normal(len(t)); u=t/s; u=u if up else 1-u; bands=[low(n,c)-low(n,c*.45) for c in(400,800,1500)]; m=u*2; w=[np.clip(1-abs(m-i),0,1) for i in range(3)]
    return sum(b*x for b,x in zip(bands,w))*np.sin(np.pi*np.clip(t/s,0,1))**2
E4,G4,A4,B4,C5,D5,E5,G5=329.6,392,440,493.9,523.3,587.3,659.3,784
def new(s=1.3): return np.zeros((int(R*s),2))
o=new(1.5); put(o,bell(A4,.34),0,1,-.2); put(o,bell(E5,.42),.11,.8,.2); save('moonlight-join',room(o,.35,.22,2200),.2)
o=new(1.5); put(o,bell(E5,.28),0,.7,.2); put(o,bell(A4,.42),.12,.9,-.2); save('moonlight-leave',room(o,.35,.22,1800),.19)
o=new(); [put(o,wood(f),i*.075,v,p) for i,(f,v,p) in enumerate(((E4,.8,-.25),(A4,.9,0),(C5,1,.25)))]; save('wood-join',room(o,.2,.12,2000))
o=new(); [put(o,wood(f),i*.085,v,p) for i,(f,v,p) in enumerate(((C5,.8,.25),(E4,1,-.1)))]; save('wood-leave',room(o,.2,.12,1700),.24)
o=new(); put(o,drop(300,520,.045),0,1,-.1); put(o,drop(420,700,.04),.09,.7,.15); save('drop-join',room(o,.22,.13,1900))
o=new(); put(o,drop(620,330,.06),0,1,.1); save('drop-leave',room(o,.22,.13,1600),.36)
t=T(1); sub=np.sin(2*np.pi*(98*t+14*.05*(1-np.exp(-t/.05))))*env(t,.012,.16)
o=new(); put(o,air(True),0,1.1); put(o,sub,.25,.55); put(o,bell(D5,.25),.27,.22,.1); save('breath-join',room(o,.25,.18,1800))
o=new(); put(o,sub,0,.5); put(o,air(False),.03,1.1); save('breath-leave',room(o,.25,.18,1500),.24)
o=new(1.5); put(o,bell(C5,.4),0,1); put(o,bell(G5,.3),.02,.28); save('moonlight-note',room(o,.35,.22,2000),.18)
o=new(); put(o,wood(A4),0,1); put(o,wood(A4),.12,.5); save('wood-note',room(o,.2,.12,1900),.24)
o=new(); put(o,drop(360,600,.05),0,1); save('drop-note',room(o,.22,.13,1800),.3)
o=new(); put(o,air(True,.3),0,.8); put(o,bell(G4,.25),.16,.3); save('breath-note',room(o,.25,.18,1700),.24)
