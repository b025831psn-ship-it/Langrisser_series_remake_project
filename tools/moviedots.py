#!/usr/bin/env python3
"""Give the remastered movies the light dot look of the portraits (the look chosen on 2026-12-25).

Usage: moviedots.py MOVIES_DIR OUT_DIR NUMBER...
480x360 dots (3 pixels each on a 1080 line screen), 64 colours at a time, no dither. The colours follow a fade. Same recipe as the portraits' dots: the shrinking keeps
dark lines. Colours stay put where the picture rests, else flat areas would sizzle. Stored at 960x720, each dot 2x2, so that the halved
colour resolution of video files still gives every dot its own colour. Then run tools/pcmovies.py on OUT_DIR.
"""
import glob
import os
import shutil
import subprocess
import sys
import tempfile

import cv2
import numpy as np

cv2.setNumThreads(1)


def lab(c):
    c=np.asarray(c,float)/255;c=np.where(c>.04045,((c+.055)/1.055)**2.4,c/12.92)
    x=c@np.array([[.4124,.2126,.0193],[.3576,.7152,.1192],[.1805,.0722,.9505]])/[.9505,1,1.089]
    f=np.where(x>.008856,np.cbrt(x),7.787*x+16/116);return np.stack([116*f[...,1]-16,500*(f[...,0]-f[...,1]),200*(f[...,1]-f[...,2])],-1)
def spread(v):
    """colours present, in Lab, each weighed by the square root of its area: small but striking colours (eyes, jewels) keep a place"""
    key=(v>>3).astype(int)@[1024,32,1];u,inv,cnt=np.unique(key,return_inverse=True,return_counts=True)
    m=np.stack([np.bincount(inv,v[:,i]) for i in range(3)],1)/cnt[:,None];return m,lab(m).astype(np.float32),np.sqrt(cnt)
def dist(X,C):return np.maximum((X**2).sum(1)[:,None]+(C**2).sum(1)-2*X@C.T,0)
def palette(v,n,old=None):
    """n colours by k-means; with the palette before, its colours only move as far as they must, and one that serves nothing
    is given to what is served worst"""
    m,X,w=spread(v);new=np.zeros(n,bool)
    if old is None:
        C=[X[w.argmax()]];d=((X-C[0])**2).sum(1)
        for _ in range(n-1):i=(d*w).argmax();C.append(X[i]);d=np.minimum(d,((X-X[i])**2).sum(1))
        C=np.array(C);rounds=12
    else:
        C=lab(old).astype(np.float32);rounds=5
        for _ in range(16):
            D=dist(X,C);k=D.argmin(1);d=D.min(1)*w;i=d.argmax()
            S=np.partition(D,1,1)[:,1];loss=np.bincount(k,(S-D.min(1))*w,n);j=loss.argmin()    # what it costs to do without j
            near=dist(X,X[i:i+1])[:,0];won=(np.maximum(D.min(1)-near,0)*w).sum()
            if won<1.5*loss[j]+400:break
            C[j]=X[i];new[j]=True
    for _ in range(rounds):
        k=dist(X,C).argmin(1);W=np.bincount(k,w,n);N=np.stack([np.bincount(k,w*X[:,i],n) for i in range(3)],1);C=np.where(W[:,None]>0,N/np.maximum(W,1e-9)[:,None],C).astype(np.float32)
    w=w*w;W=np.bincount(k,w,n);P=np.stack([np.bincount(k,w*m[:,i],n) for i in range(3)],1)/np.maximum(W,1e-9)[:,None]    # by area: flat parts keep their exact colour
    if old is None:return np.where(W[:,None]>0,P,m[w.argmax()]),new
    stay=((lab(P)-lab(old))**2).sum(1)<2.;return np.where((W[:,None]>0)&(~stay[:,None]|new[:,None]),P,old),new&(W>0)
def shrink(im,W,H,sharp):
    a=cv2.resize(im,(W*2,H*2),interpolation=cv2.INTER_AREA).astype(np.float32); B=a.reshape(H,2,W,2,3).transpose(0,2,1,3,4).reshape(H,W,4,3)
    c=B.mean(2); L=B@np.array([.3,.59,.11],np.float32); i=L.argmin(2); dk=np.take_along_axis(B,i[...,None,None],2)[:,:,0]
    k=np.clip((c@np.array([.3,.59,.11],np.float32)-L.min(2)-14)/50,0,1)[...,None]*sharp; return (c*(1-k)+dk*k).clip(0,255).astype(np.uint8)
def cuts(F,mini=4):
    """new shot = the mix of colours changes at once (moving things alone must not change the palette)"""
    h=[]
    for f in F:
        x=cv2.resize(f,(64,48),interpolation=cv2.INTER_AREA).reshape(-1,3); h.append(cv2.GaussianBlur(np.histogramdd(x,bins=6,range=[(0,256)]*3)[0].reshape(36,6),(3,3),0)/6144)
    C=[0]
    for i in range(1,len(h)):
        if abs(h[i]-h[i-1]).sum()>.25 and i-C[-1]>=mini and len(h)-i>=mini: C.append(i)
    return C+[len(F)]
COLOURS=64
STEP=6       # pictures between two palettes; between them the colours glide
def despeck(k,LP,far=12.):
    """a lone dot that hardly differs from its four equal neighbours is noise, not drawing"""
    e=np.pad(k,1,mode='edge'); u,d,l,r=e[:-2,1:-1],e[2:,1:-1],e[1:-1,:-2],e[1:-1,2:]
    m=np.where((u==d)|(u==l)|(u==r),u,d); n=(u==m).astype(int)+(d==m)+(l==m)+(r==m)
    return np.where((n>=3)&(k!=m)&(((LP[k]-LP[m])**2).sum(2)<far*far),m,k)
def run(src,out,k,first=0,length=None):
    f=glob.glob(f'{src}/{k:02d}_*.mp4')[0]; o=f'{out}/{os.path.basename(f)}'; W,H=480,360; cut='' if length is None else f'-vf trim=start_frame={first}:end_frame={first+length}'
    p=subprocess.Popen(f'ffmpeg -v error -i {f} -map 0:v -fps_mode passthrough {cut} -f rawvideo -pix_fmt rgb24 -',shell=True,stdout=subprocess.PIPE); S=[]
    while len(b:=p.stdout.read(960*1280*3))==960*1280*3: S.append(shrink(np.frombuffer(b,np.uint8).reshape(960,1280,3),W,H,.6))
    C=cuts(S); t=os.path.join(tempfile.gettempdir(),'dots_'+os.path.basename(f))
    e=subprocess.Popen(f'ffmpeg -v error -y -f rawvideo -pix_fmt rgb24 -s 960x720 -r 771743/51501 -i - -i {f} -map 0:v -map 1:a -vf scale=out_color_matrix=bt709:out_range=tv:flags=area -c:v libx264 -crf 6 -preset fast -threads 1 -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv -c:a copy -movflags +faststart {t}',shell=True,stdin=subprocess.PIPE); err=[]
    for a,b in zip(C,C[1:]):
        def around(c):
            i=np.unique(np.linspace(max(a,c-STEP//2),min(b-1,c+STEP//2),5).astype(int));return np.concatenate([S[j].reshape(-1,3)[j%2::2] for j in i])
        keys=[*range(a,b-2,STEP),b-1] if b-a>2 else [a]; Q=[(palette(around(a),COLOURS)[0],None)]
        for c in keys[1:]: Q.append(palette(around(c),COLOURS,Q[-1][0]))
        old=None
        for i in range(a,b):
            j=max(x for x in range(len(keys)) if keys[x]<=i); P=Q[j][0]
            if j+1<len(Q): f=(i-keys[j])/(keys[j+1]-keys[j]); x=np.where(Q[j+1][1],float(f>=.5),f)[:,None]; P=P*(1-x)+Q[j+1][0]*x      # a colour given to something new jumps
            P=P.round().clip(0,255).astype(np.uint8); LP=lab(P).astype(np.float32)
            u,q=np.unique((S[i]>>2).astype(int)@[4096,64,1],return_inverse=True); q=q.reshape(H,W); D=np.sqrt(dist(lab(np.stack([u>>12,u>>6&63,u&63],1)*4+2).astype(np.float32),LP)); n=D.argmin(1)[q]
            if old is not None:
                mv=cv2.blur(np.abs(S[i].astype(np.float32)-S[i-1]).max(2),(5,5)); n=np.where((D[q,old]<=D.min(1)[q]+5)&(mv<5),old,n)
            n=despeck(n,LP); old=n; err.append(float(D[q,n].mean())); e.stdin.write(P[n].repeat(2,0).repeat(2,1).tobytes())
    e.stdin.close(); e.wait(); os.makedirs(out,exist_ok=True)
    size=os.path.getsize(t); shutil.copyfile(t,o); os.remove(t); w=np.argsort(err)[::-1][:1]; print(k,os.path.basename(o),len(S),'shots',len(C)-1,'longest',max(np.diff(C)),'err mean',round(np.mean(err),2),'max',round(err[w[0]],2),'at',w[0],'rc',e.returncode,size>>20,'MB',flush=True)

if __name__=='__main__':
    if len(sys.argv)<4: sys.exit(__doc__)
    for k in map(int,sys.argv[3:]): run(sys.argv[1],sys.argv[2],k)
