"""A commander's whole turn (0x06029BD4) against ai_model. Arguments: seed seconds shown."""
import sys,random,time,struct,collections
from world import *
import ai_model as ai
MAP,FL=0x6097150,0x6091db0
class Jump(Exception):pass
def play(i,own=False):
    """run the original's turn of unit i; carries out its orders and returns them"""
    log=[];cur=[i]
    pos=lambda u,k:tuple(rd(UN+104*u+8*k+4,2));idx=lambda p:(p-UN)//104
    def kill(u,k):
        for j in(range(8) if k==0 else [k]):
            a=UN+104*u+8*j
            if r16(a)!=0xffff and not r8(a+2)&128:
                x,y=pos(u,j);c=4*(y*W+x);wr(MAP+c,b'\xff\xff');wr(FL+c,bytes([r8(FL+c)&0xf0]));
            wr(a+2,bytes([r8(a+2)|128]))
    def hurt(u,k,d):
        a=UN+104*u+8*k+3;h=max(0,r8(a)-d);wr(a,bytes([h]))
        if not h:kill(u,k)
    def handler(t):
        if t&0xfffffff==0x606f390:raise Jump
        o=rd(0x60a0050,24);u=idx(r32(0x609cd94));k=r32(0x609cda4)
        if o[0] in(1,5):
            if o[0]==1:k=0
            a=UN+104*u+8*k;p=pos(u,k);q=(r32(0x609988c),r32(0x6099874));c,d=4*(p[1]*W+p[0]),4*(q[1]*W+q[0])
            if p!=q:
                wr(a+4,bytes(q));wr(MAP+d,rd(MAP+c,2));wr(MAP+c,b'\xff\xff');n=r8(FL+c)&15;wr(FL+c,bytes([r8(FL+c)&0xf0]));wr(FL+d,bytes([r8(FL+d)&0xf0|n]));log.append(('move',u,k,q))
        elif o[0]==2:
            v,j=idx(r32(0x609cda0)),r32(0x609cd9c);log.append(('attack',u,k,(v,j),o[2],o[4]));hurt(v,j,o[2]);hurt(u,k,o[4]);a=UN+104*u+8*k+2;wr(a,bytes([r8(a)|1]))
        elif o[0]==4:log.append(('rest',u));a=UN+104*u+2;wr(a,bytes([r8(a)|1]))
        elif o[0]==8:a=UN+104*u+8*k+2;wr(a,bytes([r8(a)|1]))
        elif o[0] not in(6,7):log.append(('order',o[0]))
        return 0
    stubs([0x601e7f0]);traps([0x602bbfc,0x606f390]);w32(0x609fee4,0);w32(0x609fee0,int(own));w32(0x609c96c,1);w32(0x6099cf8,0);w32(0x609a730,UN+104*i)
    call(0x06028368,UN+104*i)
    for _ in range(3):
        try:run(0x06029bd4,handler=handler,steps=30000000);break
        except Jump:pass
    traps([]);return log
if __name__=='__main__':
    rng=random.Random(int(sys.argv[1]));T=time.time();n=bad=shown=0;st={};seen=collections.Counter()
    while time.time()-T<float(sys.argv[2]):
        raw,t=make(rng,10,(20,20),ailist=(0,1,2,0x40,0x20,0x80,0x10,4,8));i=rng.randrange(10)
        if rng.random()<.5:   # sleeping or finished members
            q=bytearray(raw)
            for a in range(0,1040,104):
                for k in range(8):
                    if rng.random()<.2:q[a+8*k+2]|=rng.choice([1,8])
            raw=bytes(q);wr(UN,raw)
        G=game(raw,t);u=G.u[i];own=rng.random()<.1
        if G.captor(u):continue   # 0x060281B4 skips it
        try:gm=play(i,own)
        except RuntimeError as e:print('runner',e);continue
        try:G.act(u,own);m=G.log
        except Exception as e:m=[repr(e)]
        led=[v for v in G.u if raw[104*v.i+76]&8 and raw[104*v.i+81]==u.id and v is not u and raw[104*v.i]!=255 and not raw[104*v.i+2]&128]
        movers={x[1] for x in gm};seen['two or more led']+=len(led)>1 and u.id<128;seen['  second one acted']+=any(v.i in movers for v in led[1:]) and u.id<128
        seen['led by number 128 up']+=bool(led) and u.id>127;seen['  led one acted']+=bool(led) and u.id>127 and led[0].i in movers
        seen['type 2']+=u.typ==2 and not u.charm;seen['  soldier attacked']+=u.typ==2 and not u.charm and any(x[0]=='attack' and x[1]==i and x[2] for x in gm);seen['  commander attacked']+=u.typ==2 and not u.charm and any(x[0]=='attack' and x[1]==i and not x[2] for x in gm)
        z=raw[104*i+2]&9;seen['commander asleep or done']+=bool(z);seen['  soldiers acted']+=bool(z) and any(x[1]==i and x[2] for x in gm if x[0]!='rest');seen['commander acted in own pass']+=own and any(x[1]==i and (x[0]=='rest' or not x[2]) for x in gm)
        n+=1;same=gm==m;bad+=not same;q=st.setdefault((u.typ),[0,0]);q[0]+=1;q[1]+=not same
        if not same and shown<int(sys.argv[3]):
            shown+=1;j=next((a for a in range(min(len(gm),len(m))) if gm[a]!=m[a]),min(len(gm),len(m)))
            print(n,'unit',i,'ai',hex(u.ai),'typ',u.typ,'charm',u.charm,'at step',j,'of',len(gm),'\n  game',gm[j:j+3],'\n  ours',m[j:j+3])
    print('turns',n,'different',bad,'by type',st);print(dict(seen))
