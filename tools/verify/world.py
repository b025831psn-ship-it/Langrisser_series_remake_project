"""Random battlefields inside the memory copy."""
import random,struct
from sh2 import *
from ai_model import C,Game
HB,LB=open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read()
UN=0x609cdb0;W,H=27,44
OK=[c for c in range(1,len(C)) if C[c][2]<17 and C[c][4]>0 and C[c][6]>0]
SOL=[c for c in OK if C[c][6]>=3]
def make(rng,n=10,size=(27,44),ailist=(0,1,2,0x40,0x20,0x80,0x10),types=(0,1,1,2,3),spells=None):
    load(HB,LB);t=bytes(rd(0x609a950,4*W*H)[1::4]);free=[(x,y) for x in range(1,size[0]-1) for y in range(1,size[1]-1)]
    us=[];occ={}
    ids=rng.sample(range(1,200),20)
    for i in range(20):
        b=bytearray(104)
        for k in range(8):struct.pack_into('>HBBBB',b,8*k,0xffff,0,10,0,0)
        b[70]=i
        if i<n:
            b[71]=ids[i];b[77]=rng.choice([1,3,4,4,8]);c=rng.choice([q for q in free if q not in occ])
            for k in range(8 if 0 else rng.randint(1,7)):
                near=[q for q in free if q not in occ and abs(q[0]-c[0])+abs(q[1]-c[1])<=(0 if k==0 else 4)]
                if not near:continue
                q=rng.choice(near);cl=rng.choice(SOL);dead=k>0 and rng.random()<.15
                struct.pack_into('>HBBBB',b,8*k,cl,130 if dead else 2,0 if dead else rng.choice([10,10,10,rng.randint(1,10)]),*q)
                if not dead:occ[q]=(i,k)
            b[72]=rng.choice([0,0,rng.randint(1,30)]);b[73]=rng.choice([0,0,rng.randint(1,30)]);b[74]=rng.choice([0,20,50])
            struct.pack_into('>H',b,68,rng.choice([0,0,0,1,2,0x200,0x800]));b[75]=rng.choice(types)
            a=rng.choice(ailist)|rng.choice(ailist);b[76]=a;b[78]=ids[rng.randrange(n)];b[81]=ids[rng.randrange(n)];b[82]=rng.randint(0,2)
            b[79],b[80]=rng.choice(free);b[83],b[84],b[85]=rng.randint(15,50),rng.randint(10,40),rng.randint(3,9)
            b[87]=rng.choice([0,rng.randint(1,30)]);b[86]=rng.randint(0,b[87]);b[89]=rng.randint(1,10);b[91],b[92],b[93]=rng.randint(1,5),rng.randint(5,12),rng.randint(5,12)
            if spells:struct.pack_into('>I',b,64,spells(rng))
        us.append(b);wr(UN+104*i,b)
    m=bytearray(rd(0x6097150,4*W*H));q=bytearray(rd(0x6091db0,4*W*H))
    for j in range(W*H):
        o=occ.get((j%W,j//W));m[4*j],m[4*j+1]=o if o else (255,255);q[4*j]=us[o[0]][77] if o else 0;q[4*j+1]=0
    wr(0x6097150,m);wr(0x6091db0,q)
    return b''.join(bytes(u) for u in us),t
def game(raw,t):return Game(raw,W,H,t)
