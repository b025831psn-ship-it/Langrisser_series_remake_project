"""Level-up and class change (0x06042304) against level_model. Arguments: seed seconds."""
import sys,random,time
from world import *
import level_model as levels
HR=0x609c9c8;F=0x60a70f0
load(HB,LB)
T=dict(cls=[rd(0x20290c00-0x20000000+28*i,28) for i in range(260)],growth=rd(0x60752cb,2600),spell_level=rd(0x6075378,40),spell_bit=[r32(0x6074c00+4*i) for i in range(32)],hero={i:rd(0x6070f90+4*(i-1),4) for i in range(1,20)},change={})
for i in range(1,20):
    p=r32(0x607527c+4*i);L=[]
    while r8(p)!=255:L.append(tuple(rd(p,3)));p+=3
    T['change'][i]=L
if __name__=='__main__':
    rng=random.Random(int(sys.argv[1]));t0=time.time();n=bad=ups=cc=ally=stop=0
    while time.time()-t0<float(sys.argv[2]):
        load(HB,LB) if n%200==0 else None
        u=bytearray(rd(UN,104));i=rng.choice(list(range(1,20))*3+[rng.randint(20,200)]);u[71]=i;u[2]=2
        u[77]=rng.choice([1,1,3,4]);u[94]=rng.choice([0,0,0,1,3,4]);u[72]=rng.choice([0,12,3]);u[73]=rng.choice([0,0,35,4])
        cl=rng.choice([a for a,_,_ in T['change'].get(i,[(5,0,0)])]+[rng.choice(OK)]);u[0],u[1]=0,cl
        u[89]=rng.choice([10,9,8,rng.randint(1,10)]);u[90]=rng.randint(0,127);u[83],u[84]=rng.randint(10,99),rng.randint(10,99);u[87]=rng.randint(0,99);u[86]=rng.randint(0,u[87]);u[64:68]=rng.randbytes(4);u[68:70]=bytes([0,rng.choice([0,0,0,32])])
        h=bytearray(rd(HR+40*i,40)) if i<20 else bytearray(40)
        h[2]=rng.randint(0,99);h[6]=rng.randint(0,6);h[7],h[8]=rng.randint(0,5),rng.randint(0,5);h[20:36]=rng.randbytes(16)
        bag=bytearray(rd(0x609cce8,160));q=rng.randrange(40);bag[4*q],bag[4*q+1]=35,i
        wr(UN,u);wr(0x609cce8,bag)
        if i<20:wr(HR+40*i,h)
        picks=[rng.randint(0,1) for _ in range(9)];k=[0]
        def hd(a):
            two=r8(F+2)!=255;c=picks[k[0]] if two else 0;k[0]+=1;wr(F,bytes([c]));return 0
        stubs([0x601d90c,0x602070c,0x6012f38,0x601c420,0x601c718,0x6020760,0x601e874,0x6017988,0x601ded0]);traps([0x6042c64]);s=0
        while s<20:
            run(0x06042304,UN,handler=hd)
            if r8(F)==255:break
            s+=1
        j=[0]
        def ch(a,b):
            c=picks[j[0]] if b!=255 else 0;j[0]+=1;return b if c else a
        U0,h0=bytes(u),bytes(h);m=levels.level_up(u,h,T,ch,bag=bag)
        gu,gh,gb=rd(UN,104),rd(HR+40*i,40) if i<20 else bytes(h),rd(0x609cce8,160)
        n+=1;ups+=m;cc+=j[0];ally+=j[0] and (U0[94] or U0[77])==3;stop+=u[89]==10;ok=gu==bytes(u) and gh==bytes(h) and gb==bytes(bag)
        if not ok:
            bad+=1
            if bad<6:print('hero',i,'steps',s,m,'cc',k,j,'unit',[(x,U0[x],gu[x],u[x]) for x in range(104) if gu[x]!=u[x]],'hero',[(x,h0[x],gh[x],h[x]) for x in range(40) if gh[x]!=h[x]],'bag',gb!=bytes(bag))
    print('cases',n,'level steps',ups,'class changes',cc,'of units of side 3',ally,'left at level 10',stop,'different',bad)
