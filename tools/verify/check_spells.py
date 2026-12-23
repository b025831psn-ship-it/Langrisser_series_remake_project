"""Spell effects and experience (0x0601911C) against spell_model. Argument: seed."""
import random,struct,sys
from sh2 import *
import spell_model as S
from ai_model import C
from check_blow import R
UN=0x609cdb0
load(open(RAM+'/hi.bin','rb').read(),open(RAM+'/lo.bin','rb').read());stubs([0x6013880,0x601cb2c,0x60181e8,0x60180a0])
ok=[c for c in range(1,len(C)) if C[c][2]<18 and C[c][4]>0];res={};n3=tn=tw=0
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
    tt=bytes([random.choice([20,random.randrange(256)]),random.choice([6,20,random.randrange(29)])]);wr(0x609a950+4*cell,tt)
    wr(0x6094304,b'\0\0');call(0x0601911c);xp,kills=rd(0x6094304,2);z=rd(UN+104,104)
    m=bytearray(b);wx,lost=S.apply(a,m,k,sp,tt,R(x));hp=b[8*k+3];n3+=sp==22 and b[77]!=1 and m[77]==3!=b[77];tn+=sp==2 and tt[0]==20!=tt[1];tw+=sp==2 and tt[1]==20!=tt[0]
    r=res.setdefault(sp,[0,0,None]);r[0]+=1
    if bytes(m[:96])!=z[:96] or xp!=wx or kills!=lost:
        D=[(i,b[i],m[i],z[i]) for i in range(96) if m[i]!=z[i]]
        r[1]+=1;r[2]=r[2] or ('k',k,'hp',hp,'L',a[89],b[89],'eq',b[72:74].hex(),a[72:74].hex(),'byte,before,ours,game',D[:4],'exp game',xp,'ours',wx,'kills',kills)
for s in sorted(res):print(s,res[s])
print('charmed from another side to 3:',n3,'- thunder on metatile 20:',tn,'on terrain 20 (no bonus):',tw)
