"""Summoning and teleport against summon_model. Arguments: seed seconds."""
import sys,random,time
from world import *
import summon_model as S
from ai_model import C
rng=random.Random(int(sys.argv[1]));t0=time.time();n=[0,0];bad=[0,0]
ST=[0x601e874,0x6012f38,0x601c420,0x601c718,0x6017988,0x601ca90,0x6046cb0,0x601cb2c,0x601bcd0]
while time.time()-t0<float(sys.argv[2]):
    raw,t=make(rng,10,rng.choice([(27,44),(12,12)]));i=rng.randrange(10);U=[bytearray(raw[104*j:104*j+104]) for j in range(20)]
    taken={tuple(u[8*k+4:8*k+6]) for u in U for k in range(8) if u[8*k]!=255 and not u[8*k+2]&128};stubs(ST);T0=set(taken)
    if rng.random()<.5:
        m=rng.randrange(10);w32(0x609cd94,UN+104*i);w32(0x60a74f4,m);k7=tuple(U[i][60:62])
        call(0x06022354);S.summon(U[i],m,t,W,H,taken);q=0
    else:
        q=1;own={tuple(U[i][8*k+4:8*k+6]) for k in range(8) if U[i][8*k]!=255 and not U[i][8*k+2]&128}
        for x,y in own:c=FLG=0x6091db0+4*(y*W+x);wr(c,bytes([r8(c)&0xf0]))
        x,y=rng.randint(1,W-2),rng.randint(1,H-2);call(0x0601bef4,x,y,UN+104*i);S.teleport(U[i],x,y,t,W,H,taken-own)
    g_=rd(UN+104*i,104);n[q]+=1
    if g_!=U[i]:
        bad[q]+=1
        if bad[q]<4:print('teleport' if q else 'summon',[(a,raw[104*i+a],g_[a],U[i][a]) for a in range(104) if g_[a]!=U[i][a]],'around',(x,y) if q else U[i][4:6].hex(),[(p,p in T0,S.COST[S.C[(g_[56]<<8|g_[57]) if not q else 0][2]][t[p[1]*W+p[0]]],r8(0x6091db0+4*(p[1]*W+p[0])),'tile',t[p[1]*W+p[0]],rd(0x609a950+4*(p[1]*W+p[0]),2).hex(),'cls',g_[56:58].hex(),'type',S.C[g_[56]<<8|g_[57]][2],'game cost',struct.unpack('>h',rd(0x607120c+58*S.C[g_[56]<<8|g_[57]][2]+2*t[p[1]*W+p[0]],2))) for p in [tuple(g_[60:62]),tuple(U[i][60:62])] if not q])
print('summon',n[0],'different',bad[0],'teleport',n[1],'different',bad[1]);print(S.SUMMON,[(e,S.item(e)) for e in range(1,37) if S.item(e) is not None])
