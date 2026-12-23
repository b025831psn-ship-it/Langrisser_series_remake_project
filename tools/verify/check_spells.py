"""Spell effects and experience (0x0601911C) against spell_model. Argument: seed."""
import random,struct,sys
from sh2 import *
import spell_model as S
from ai_model import C,eff
from check_blow import R
UN=0x609cdb0
load(open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read());stubs([0x6013880,0x601cb2c,0x60181e8,0x60180a0])
ok=[c for c in range(1,len(C)) if C[c][2]<18 and C[c][4]>0];res={}
random.seed(int(sys.argv[1]))
for it in range(60000):
    sp=random.randrange(26);
    if sp==20:continue
    un=[]
    for i in(0,1):
        b=bytearray(104)
        for k in range(8):struct.pack_into('>HBBBB',b,8*k,random.choice(ok),random.choice([2,2,3,8,16]),random.randint(1,10),random.randint(1,25),random.randint(1,40))
        b[70]=i;b[71]=1+i;b[72]=random.choice([0,random.randint(1,30)]);b[73]=random.choice([0,29,random.randint(1,30)])
        struct.pack_into('>H',b,68,random.choice([0,0,1,2,4,8,0x200,0x400,0x800,0x1000,0x1004]));b[74]=random.choice([0,20,50,100])
        b[77]=random.choice([1,3,4,8]) ;b[89]=random.randint(1,10);b[94]=random.choice([0,0,1,4]);un.append(b);wr(UN+104*i,b)
    a,b=un;k=random.randrange(8)
    if sp in(14,15,16,17,18,19,21,23,25) :k=random.choice([0,0,7]) if sp==14 else 0
    x=random.randrange(65536);wr(0x6081158,struct.pack('>H',x));cell=random.randrange(W:=27*40)
    w32(0x609cd94,UN);w32(0x609431c,UN+104);w32(0x6087ad8,k);w32(0x60a7150,sp);w32(0x6094320,1);w32(0x6093dfc,cell);w32(0x609cda4,0)
    tt=rd(0x609a950+4*cell,2)
    wr(0x6094304,b'\0\0');call(0x0601911c);xp,kills=rd(0x6094304,2);z=rd(UN+104,104)
    # model
    m=bytearray(b);cl=struct.unpack_from('>H',b,8*k)[0];ty=C[cl][2];st=struct.unpack_from('>H',b,68)[0];rs=S.resist(b[72:74],b[74],k,cl,st);hp=b[8*k+3];rr=R(x);L=a[89]
    def land():
        if rs>=100:return False
        return rr()%101>=rs-4*(L-b[89])
    def setst(v):struct.pack_into('>H',m,68,st|v)
    if sp in(0,1,2,3,4,5,6,8):
        if not(sp==8 and ty==5):
            P,c=S.power(sp,L,C[struct.unpack_from('>H',a,0)[0]][3],ty,tt[1],tt[0]);m[8*k+3]=hp-S.dmg(P,rs,c,eff(b[72:74],7) if k==0 else 0,hp)
    elif sp==7:
        if k and ty in(13,14):m[8*k+3]=0
    elif sp in(9,11):m[8*k+3]=min(10,hp+3)
    elif sp in(10,12):m[8*k+3]=10
    elif sp==13:
        if ty!=14 and not b[8*k+2]&8 and land():m[8*k+2]|=8
    elif sp==14:
        if k in(0,7) and not b[8*k+2]&16 and land():m[8*k+2]|=16
    elif sp in(15,16):
        if not st&0x402:setst({15:2,16:0x400}[sp])
    elif sp in(17,18):
        if not st&0x201:setst({17:1,18:0x200}[sp])
    elif sp==19:
        if not st&8 and land():setst(8)
    elif sp==21:setst(4)
    elif sp==23:setst(0x800)
    elif sp==24:m[8*k+2]&=254
    elif sp==25:setst(0x1000)
    elif sp==22:
        if ty!=14 and land():
            o=b[94] or b[77];n=a[77]
            if o!=1 and n==1:n=3
            m[77]=n;m[94]=0 if o==n else o
    # experience gathered: the fallen's class byte 15, or 1 for a member healed
    lost=hp>0 and m[8*k+3]==0;wx=C[cl][15] if lost else int(sp in(9,10,11,12) and hp!=10)
    r=res.setdefault(sp,[0,0,None]);r[0]+=1
    if bytes(m[:96])!=z[:96] or xp!=wx or kills!=lost:
        D=[(i,b[i],m[i],z[i]) for i in range(96) if m[i]!=z[i]]
        r[1]+=1;r[2]=r[2] or ('k',k,'ty',ty,'res',rs,'L',L,b[89],'hp',hp,'eq',b[72:74].hex(),a[72:74].hex(),'st',hex(st),'byte,before,ours,game',D[:4],'exp game',xp,'ours',wx,'kills',kills)
for s in sorted(res):print(s,res[s])
