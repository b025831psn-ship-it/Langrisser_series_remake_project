"""The computer's spell choice (0x060294C8) and its healing with 7 HP or less (0x06028E58) against spell_choice. Arguments: seed seconds."""
import sys,random,time
from world import *
import spell_choice as magic
rng=random.Random(int(sys.argv[1]));T=time.time();n=bad=non=hn=hb=hc=odd=0;by={};shown=0
def sp(r):
    k=r.random();return 1<<r.randrange(26)|(0 if k<.6 else r.getrandbits(27)&0x7dfffff)
while time.time()-T<float(sys.argv[2]):
    raw,t=make(rng,10,(20,20),spells=sp,ailist=(0,1,2,0x40,0x20,0x80,0x10,8));G=game(raw,t)
    for i in range(10):
        u=G.u[i]
        if not u.mp:continue
        w32(0x609cd94,UN+104*i);w32(0x609cda4,0);w32(0x60a0028,u.spells);w32(0x60a0044,(4 if u.ai&128 else 0)|(8 if u.ai&32 else 0));w32(0x60a001c,u.side)
        call(0x0601cb2c);call(0x06028368,UN+104*i)
        wr(0x60a0050,b'\xff'*80);call(0x0602914c);call(0x060294c8)
        z=rd(0x60a0050,10);gm=None if z[0]==255 else (z[0],z[2],z[6],z[8])
        c=r32(0x6093dfc);cell=rd(0x609a950+4*c,2);m=magic.choose(G,u,cell);n+=1;non+=gm is None
        key=gm[0] if gm else -1;r=by.setdefault(key,[0,0]);r[0]+=1
        if gm!=m:
            r[1]+=1;bad+=1
            if shown<5:shown+=1;print('game',gm,'ours',m,'spells',hex(u.spells),'mp',u.mp,'ai',hex(u.ai),'at',u.m[0][3:5],'cell',c,list(cell))
    for i in range(10):
        a=UN+104*i;q=rng.randint(1,7);s=rng.getrandbits(14)|rng.choice([0,0x200,0x400,0x800,0x1000]);w32(a+64,s);wr(a+3,bytes([q]));wr(a+86,bytes([rng.randint(0,20)]))
        if rng.random()<.1:wr(a+2,bytes([16]))
    G=game(rd(UN,2080),t)
    for i in range(10):
        u=G.u[i];w32(0x609cd94,UN+104*i);w32(0x609cda4,0);w32(0x60a001c,u.side);stubs([0x602bbfc]);call(0x06028e58,UN+104*i);stubs([])
        gm=(r32(0x60a7150),r32(0x609988c),r32(0x6099874)) if r8(0x60a0050)==3 else None;m=magic.heal(G,u);hn+=1;hb+=gm!=m;hc+=gm is not None;odd+=gm is not None and not u.spells>>gm[0]&1
        if gm!=m and hb<5:print('heal: game',gm,'ours',m,hex(u.spells),u.mp,u.m)
print('healing decisions',hn,'casts',hc,'of a spell not learned',odd,'different',hb)
print('choices',n,'none',non,'different',bad,{k:v for k,v in sorted(by.items()) })
