"""Turn start, rest and experience for a kill against turn_model. Arguments: seed seconds."""
import sys,random,time
from world import *
import turn_model as T
from check_blow import R
ST=[0x601e874,0x6011840,0x601518c,0x601ca90,0x601cb2c,0x6017988,0x601aee0,0x601b4b0,0x601ded0,0x6013880]
rng=random.Random(int(sys.argv[1]));t0=time.time();n={};bad={}
def drain(a):
    if r32(0x6091dac)!=r32(0x6093db0):
        for q in range(r32(0x6093db0),r32(0x6091dac)):
            p=r32(0x609f300+4*q)+8*r32(0x609f210+4*q)+3;wr(p,bytes([T.heal(r8(p))]))
        w32(0x6093db0,r32(0x6091dac))
    return 0
def rnd(raw):
    us=[bytearray(raw[104*i:104*i+104]) for i in range(20)]
    for u in us[:10]:
        for k in range(8):
            if rng.random()<.3:u[8*k+2]|=rng.choice([8,16,24,1])
        if rng.random()<.2:u[2]|=32
        v=rng.choice([0,0,8,4,12,0x1e0f,rng.getrandbits(13)]);u[68],u[69]=v>>8,v&255;u[94]=rng.choice([0,0,1,4,8]);u[74]=rng.choice([0,20,50,100,rng.randint(0,100)]);u[90]=rng.randint(0,255)
        u[72]=rng.choice([0,11,rng.randint(1,30)])
    return us
def note(name,ok,d):
    n[name]=n.get(name,0)+1
    if not ok:
        bad[name]=bad.get(name,0)+1
        if bad[name]<4:print(name,d)
while time.time()-t0<float(sys.argv[2]):
    raw,t=make(rng,10,(20,20));us=rnd(raw);raw0=b''.join(us)
    for i in range(20):wr(UN+104*i,us[i])
    x=rng.randrange(65536);wr(0x6081158,struct.pack('>H',x));s=rng.choice([1,3,4,8,12,2]);wr(0x609f2f1,bytes([s]));w32(0x609efe0,1);w32(0x6091dac,0);w32(0x6093db0,0)
    stubs(ST[1:]);traps([0x601e874]);run(0x06022c24,handler=drain)
    r=R(x);T.turn_start(us,s,lambda:r()%100);g=rd(UN,2080);m=b''.join(us)
    note('turn start',g==m and r16(0x6081158)==r.x,[(a//104,a%104,raw[a],g[a],m[a]) for a in range(2080) if g[a]!=m[a]][:4]+[('sides',s)]+[(q,raw0[104*q:104*q+3].hex(),[raw0[104*q+z] for z in(68,69,72,73,74,77,94)]) for q in sorted({a//104 for a in range(2080) if g[a]!=m[a]})[:2]])
    i=rng.randrange(10);u=us[i];w32(0x609cd94,UN+104*i);w32(0x609cda4,0);w32(0x6091dac,0);w32(0x6093db0,0)
    run(0x060229bc,handler=drain);T.rest(u);g=rd(UN+104*i,104);note('rest',g==u,[(a,g[a],u[a]) for a in range(104) if g[a]!=u[a]])
    # a kill in a fight: the commander on the other side gains the experience of the fallen
    j=(i+1+rng.randrange(9))%10;v=us[j];k,l=rng.randrange(8),rng.randrange(8)
    if u[8*k]!=255 and v[8*l]!=255:
        for w,z in((u,k),(v,l)):w[8*z+3]=rng.choice([0,0,rng.randint(1,10)])
        wr(UN+104*i,u);wr(UN+104*j,v);w32(0x609cda4,k);w32(0x609cda0,UN+104*j);w32(0x609cd9c,l);call(0x06021338)
        ex=lambda w,z:C[w[8*z]<<8|w[8*z+1]][15]
        if u[8*k+3]==0:T.gain(v,ex(u,k))
        if v[8*l+3]==0:T.gain(u,ex(v,l))
        a,b=rd(UN+104*i,96),rd(UN+104*j,96);note('kill exp',a==u[:96] and b==v[:96],((a[90],u[90]),(b[90],v[90])))
        for i in range(20):us[i][96:]=rd(UN+104*i+96,8)
print({k:(v,'different',bad.get(k,0)) for k,v in n.items()})
