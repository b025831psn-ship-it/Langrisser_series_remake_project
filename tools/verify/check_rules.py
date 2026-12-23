"""Rules around fights and turns against rule_model: casts by the player and the computer, teleport cells, the end of a fight
(kill credit, loot, vampires), clear experience, result screen, menus, orders, shop, hiring, loading of units.
Arguments: seed seconds [part ...]."""
import sys,random,time,collections
from world import *
import rule_model as M
import summon_model as S
from spell_choice import SP
from check_blow import R
OCC,MARK,TILES,ATTR,BAG,HREC,MONEY,SCEN=0x6097150,0x6091db0,0x609a950,0x6093f00,0x609cce8,0x609c9c8,0x609c9ce,0x609c960
CUR,MEM,TGT,TMEM,BTN,WAIT,EVENTS,SAY=0x609cd94,0x609cda4,0x609cda0,0x609cd9c,0x60811bc,0x601e874,0x60244cc,0x6013880
n=collections.Counter();bad=collections.Counter();seen=collections.Counter()
def note(name,ok,d=lambda:''):
    n[name]+=1
    if not ok:
        bad[name]+=1
        if bad[name]<4:print(name,d())
def units():return [bytearray(rd(UN+104*i,104)) for i in range(20)]
def store(us):
    for i,u in enumerate(us):wr(UN+104*i,u)
def diff(g,m,raw):return [(a//104,a%104,raw[a],g[a],m[a]) for a in range(len(m)) if g[a]!=m[a]][:8]
def field(count=10,size=(20,20),heroes=False,**k):
    """random battlefield; with heroes some units get numbers below 20"""
    raw,_=make(rng,count,size,**k);us=units();ids=rng.sample(range(1,20),19)
    for i,u in enumerate(us):
        if i<count:
            u[90]=rng.randint(0,255);put(u,96,rng.choice([0,0,1,7,254,255]));u[94]=rng.choice([0,0,0,1,3,4,8])
            if heroes and rng.random()<.6:u[71]=ids.pop()
            if rng.random()<.4 and M.cls(u,7)!=0xffff:put(u,56,rng.randint(191,200))
            for j in range(8):
                if rng.random()<.2:u[8*j+2]|=rng.choice([1,8,16])
    store(us);call(0x0601b5f8);call(0x0601ca90);call(0x0601cb2c);return us
put=M.put
def tiles():return bytearray(rd(TILES,4*W*H))
def heroes():return bytearray(rd(HREC,800))
# --- casts
SHOW=[0x601d794,0x6013880,0x60208ec,0x6046cb0,0x6016ff0,0x601ded0,0x60181e8,0x60180a0,0x601aee0,0x6020760,0x60381d0,0x6012f38,0x601c420,0x601c718,0x6017988,0x601b4b0]
def test_cast():
    def spells(r):return r.getrandbits(32)
    us=field(heroes=True,spells=spells,ailist=(0,1,2,0x40,0x20,0x10,8));live=[(i,k) for i in range(10) for k in(0,7) if M.live(us[i],k) and M.onmap(us[i])]
    if not live:return
    i,k=rng.choice(live);u=us[i];sp=rng.choice([s for s in range(26) if s!=20]+[2,4,8,13,7,1,5]);u[2]&=0xf7
    if k==0 and rng.random()<.1:put(u,0,0x5d)
    for v in us:
        v[69]|=rng.choice([0,0,0,0,32]) if v is not u else 0
        if rng.random()<.1 and M.cls(v,0)!=0xffff:put(v,0,0x5d)
        for m in range(8):v[8*m+3]=rng.choice([v[8*m+3],1,2]) if v[8*m+3] else 0
    store(us);call(0x0601b5f8);call(0x0601ca90);call(0x0601cb2c);raw=b''.join(us);tl=tiles();at=bytearray(rd(ATTR,1024))
    for c in range(256):at[4*c],at[4*c+1]=rng.randrange(29),rng.randrange(256)
    wr(ATTR,at);h=heroes();player=rng.random()<.5 or k==7
    x0,y0=u[8*k+4:8*k+6];rg=SP[4*sp];rg+=M.eff(u[72:74],6) if rg else 0
    near=[(a,b) for b in range(1,H-1) for a in range(1,W-1) if abs(a-x0)+abs(b-y0)<=rg]
    hit=[c for c in near if rd(OCC+4*(c[1]*W+c[0]),1)[0]<20];x,y=rng.choice(hit if hit and rng.random()<.8 else near)
    T=M.area(us,i,k,sp,x,y,W,H);empty=SP[4*sp+1]>=128 and not T
    z=rng.randrange(65536);wr(0x6081158,struct.pack('>H',z));r=R(z)
    for a,v in((CUR,UN+104*i),(MEM,k),(0x60a7150,sp),(0x6099864,x0),(0x609986c,y0),(0x609988c,x),(0x6099874,y),(0x6099a44,x),(0x6099a48,y),(0x6094328,0),(0x609c970,0)):w32(a,v)
    w32(0x609e7d0,y*W+x);press=[0];early=[]
    def hd(a):
        if a==0x6019214:early.append(tiles());return 'go'
        if a==WAIT:
            press[0]+=1;wr(BTN,b'\x02\0' if press[0]<(2 if empty else 8) else b'\x01\0');w32(0x6093db0,r32(0x6091dac))
            if press[0]>50:raise RuntimeError('waits')
        return 0
    if empty and not player:return
    stubs(SHOW+[0x601d90c]);traps([WAIT,EVENTS,0x6019214]);run(0x06021cf4 if player else 0x060288a0,handler=hd);traps([])
    if empty:note('cast refused',rd(UN,2080)==raw);return
    M.cast(us,i,k,sp,x,y,tl,at,W,H,r,player,h);m=b''.join(us);gm=rd(UN,2080)
    seen['cast member 7']+=k==7;seen['several hit']+=len(T)>1;seen['computer kills without credit']+=not player and any(raw[a*104+b*8+3] and not gm[a*104+b*8+3] for a,b in T)
    if sp in(4,8):note('terrain breaks before the damage',early[0]==tl)
    note('cast by '+('player' if player else 'computer'),gm==m and r16(0x6081158)==r.x and tiles()==tl and heroes()==h,lambda:('spell',sp,'by',(i,k),'at',(x,y),'hits',T,diff(gm,m,raw),'rng',r16(0x6081158),r.x,'tiles',tiles()==tl,'heroes',heroes()==h))
def test_call():
    """a whole summoning (0x06021CF4 with number 26): the old monster goes, the commander pays"""
    us=field(ailist=(0,));i=rng.randrange(10);u=us[i];k=rng.randrange(10)
    if not M.onmap(u):return
    if M.live(u,7):seen['old monster replaced']+=1
    for a,v in((CUR,UN+104*i),(MEM,0),(0x60a7150,26),(0x60a74f4,k),(0x6099864,u[4]),(0x609986c,u[5]),(0x6094328,0),(0x609c970,0)):w32(a,v)
    taken={(v[8*m+4],v[8*m+5]) for j,v in enumerate(us) if M.onmap(v) for m in range(8) if M.live(v,m) and(j!=i or m<7)};t=bytes(tiles()[1::4])
    stubs(SHOW+[0x601d90c]);traps([WAIT,EVENTS]);run(0x06021cf4,handler=lambda a:wr(BTN,b'\x02\0'));traps([])
    S.summon(u,k,t,W,H,taken);M.pay(u,0,S.SUMMON[k][1]);u[2]|=1;M.spell_end(us,u,0,0,heroes());gm=rd(UN,2080);m=b''.join(us);note('summoning',gm==m,lambda:(k,diff(gm,m,m)))
def test_teleport():
    us=field(ailist=(0,));i,j=rng.randrange(10),rng.randrange(10);u,v=us[i],us[j]
    if not(M.onmap(u) and M.onmap(v)):return
    if rng.random()<.5:u[73]=rng.choice([29,4,28,33]);wr(UN+104*i,u)
    items=[e for e in range(1,36) if M.eff((e,0),6)]
    if rng.random()<.5:u[72]=rng.choice(items);wr(UN+104*i,u)
    ok=M.teleport_cells(us,i,v,tiles(),W,H);w32(CUR,UN+104*i);w32(MEM,0);w32(0x60a7150,20);w32(0x6099864,u[4]);w32(0x609986c,u[5]);w32(0x609431c,UN+104*j)
    stubs([0x601f3f8]);call(0x060193ac);f=rd(MARK,4*W*H);g_={(a,b) for a in range(W) for b in range(H) if not f[4*(b*W+a)]&0x8f}
    note('teleport cells',g_==ok,lambda:(sorted(g_^ok)[:6],u[4:6].hex()));seen['teleport range over 16']+=M.eff(u[72:74],6)>0
    if any(abs(a-u[4])+abs(b-u[5])>16 for b in range(1,H-1) for a in range(1,W-1)):seen['cells out of reach']+=1
def test_attack():
    us=field(ailist=(0,8));i=rng.randrange(10);u=us[i];k=rng.randrange(8)
    if not(M.onmap(u) and M.live(u,k)):return
    if rng.random()<.5:u[72]=rng.choice([16,17]);wr(UN+104*i,u)
    w32(0x60a001c,u[77]);w32(0x609988c,u[8*k+4]);w32(0x6099874,u[8*k+5]);call(0x0601a170,UN+104*i,k);f=rd(MARK,4*W*H)
    note('attack cells',{(a,b) for a in range(W) for b in range(H) if not f[4*(b*W+a)]&128}==M.attack_cells(us,i,k,W,H))
# --- fights
def test_fight():
    us=field(heroes=True,ailist=(0,));a,b=rng.sample([i for i in range(10)],2);ka,kb=rng.choice([0,0,rng.randrange(8)]),rng.choice([0,0,rng.randrange(8)]);ua,ub=us[a],us[b]
    for v in us:v[69]|=rng.choice([0,0,0,32]);v[72],v[73]=rng.choice([0,11,rng.randint(1,19)]),rng.choice([0,25,rng.randint(20,35)])
    for v,k in((ua,ka),(ub,kb)):
        if not M.live(v,k) or not M.onmap(v):return
        if rng.random()<.35:put(v,0,0x5d)
        v[8*k+3]=rng.choice([0,0,rng.randint(1,10)])
    store(us);raw=b''.join(us);h=heroes();bag=bytearray(160)
    for q in range(40):bag[4*q],bag[4*q+1]=rng.choice([0,rng.randint(1,35)]),255
    for q in rng.sample(range(40),8):bag[4*q]=0
    wr(BAG,bag);sc=rng.randint(1,98);w32(SCEN,sc)
    for x,v in((CUR,UN+104*a),(MEM,ka),(TGT,UN+104*b),(TMEM,kb)):w32(x,v)
    stubs(SHOW+[WAIT,0x6027ff4,0x6011840,0x601518c,0x6017a1c]);call(0x06021338);M.fight_end(us,ua,ka,ub,kb,h);gm=rd(UN,2080);m=b''.join(us)
    note('end of a fight',gm==m and heroes()==h,lambda:(diff(gm,m,raw),(a,ka,b,kb)));store(us)
    seen['vampire marked']+=any(v[69]&16 for v in us);seen['lord fell']+=any(v[69]&32 and not v[3] and raw[104*i+3] for i,v in enumerate(us))
    raw=b''.join(us);call(0x060243f0);M.loot(us,bag,sc);gm=rd(UN,2080);m=b''.join(us);note('loot',gm==m and rd(BAG,160)==bag,lambda:(diff(gm,m,raw),rd(BAG,160)==bag))
    seen['loot taken']+=gm!=raw;raw=gm
    def hd(x):
        if r32(0x60997c0)==1:w32(0x6099750,0)
        return 0
    stubs(SHOW+[0x6027ff4,0x6011840,0x601518c,0x6017a1c]);traps([WAIT]);run(0x0601d328,handler=hd);traps([]);M.clear_fallen(us);gm=rd(UN,2080);m=b''.join(us);note('fallen units',gm==m,lambda:diff(gm,m,raw))
    # the turn start does not free a vampire
# --- end of a scenario
def test_end():
    us=field(heroes=True,ailist=(0,))
    for v in us:
        v[69]|=rng.choice([0,0,32]);v[69]|=rng.choice([0,0,0,128])
        for k in range(8):
            if rng.random()<.3:v[8*k+3]=0;v[8*k+2]|=rng.choice([0,128,128])
        if M.home(v)==1 and v[71]>19:v[71]=0
    free=[q for q in range(1,20) if q not in [v[71] for v in us]]
    for v in us:
        if v[71]==0 and M.cls(v,0)!=0xffff:
            v[71]=free.pop() if free else 1
    store(us);raw=b''.join(us);sc=rng.randint(1,98);w32(SCEN,sc);h=heroes()
    for q in range(1,20):put(h,40*q+36,rng.randint(0,15));h[40*q+33]=rng.randint(0,8);h[40*q+7]=rng.randint(0,8)
    wr(HREC,h);money=rng.choice([rng.randint(0,30000),rng.randint(0,65535)]);put(h,6,money);wr(MONEY,struct.pack('>H',money))
    stubs([0x604256c]);call(0x0602036c);M.clear_exp(us,sc);gm=rd(UN,2080);m=b''.join(us);note('clear experience',gm==m,lambda:diff(gm,m,raw));store(us)
    seen['clear exp to side 4/8 or 3']+=any(M.home(v)!=1 and raw[104*i+90]!=gm[104*i+90] for i,v in enumerate(us))
    stubs([0x604ac3c,0x601e6ac,0x601c420,0x601c718,0x6015280,0x6011ab0,0x6011840,0x60151b8,0x60501b0,0x6012d58,0x603e26c,0x604a1b0,0x603e7ac,0x6013438,WAIT,0x6015090,0x601e728,0x604a640,0x603e80c,0x603e2e0,SAY,0x601ea44,0x6012d70,0x601528c,0x604a268,0x604a4fc,0x604a4b8,0x6038c24,0x603e5a4,0x603e4a4,0x603e24c,0x603a64c])
    traps([0x603e124,0x603e1f4,0x604abdc]);run(0x0604ac8c,handler=lambda a:1);traps([])
    money=M.result(us,h,money,sc);put(h,6,money);gh=heroes();note('result screen',gh==h and rd(UN,2080)==b''.join(us),lambda:[(a//40,a%40,gh[a],h[a]) for a in range(800) if gh[a]!=h[a]][:6])
    stubs([]);call(0x0601ce20);M.save_heroes(us,h);gh=heroes();note('hero records',gh==h,lambda:[(a//40,a%40,gh[a],h[a]) for a in range(800) if gh[a]!=h[a]][:6])
def test_side():
    us=field(20,ailist=(0,1,8));raw=b''.join(us)
    for u in us:u[69]|=rng.choice([0,0,32,128]);u[94]=rng.choice([0,0,1,3,4,8])
    store(us);s=rng.choice([1,3,4,8]);w32(0x609fee0,s);NL.value=0;stubs([0x6028420]);call(0x060281b4);got=[(x[1]-UN)//104 for x in log()];want=M.movers(us,s)
    for u in us:
        for k in range(8):u[8*k+2]&=254
    note('units of a side',got==want and rd(UN,2080)==b''.join(us),lambda:(got,want))
# --- menus
def test_menu():
    us=field(spells=lambda r:rng.choice([0,rng.getrandbits(26),rng.getrandbits(6)<<26,rng.getrandbits(32)]),types=(0,1,2,3));i=rng.randrange(10);u=us[i];k=rng.choice([0,0,0,7,7,rng.randint(1,6)])
    if not M.live(u,k):return
    if k==7:put(u,56,rng.randint(191,200))
    for j in rng.sample(range(10),rng.randint(0,5)):
        if M.cls(us[j],7)==0xffff:put(us[j],56,191);us[j][58]=rng.choice([0,128,128]);wr(UN+104*j,us[j])
    u[69]|=rng.choice([0,0,32]);u[95]=rng.randint(0,40);u[86]=rng.randint(0,40);u[72],u[73]=rng.choice([0,10,3]),rng.choice([0,20,34,35]);wr(UN+104*i,u);w32(CUR,UN+104*i);w32(MEM,k);wr(0x609f2f0,b'\0');w32(0x60a545c,0)
    draw=[0x603e124,0x6038d04,0x603e26c,0x603e18c,0x6015358,0x603e29c,0x6039a14,0x603e4a4,0x6039bc0,0x603e2e0,0x601e728,0x601ea44,WAIT,0x603e7ac,0x6038a98,0x6039f60,0x603a024,0x603e648,0x6021cf4]
    show={0x60397c8:'idle',0x603956c:'menu',0x60396c0:'ally',0x6039744:'enemy'};NL.value=0;stubs(draw+list(show));call(0x06039860);L=log()
    got=(list(rd(0x60a5450,r32(0x60a53e8))),show[L[-1][0]&0xfffffff]);want=(M.menu(u,k),M.answer(u,k));note('unit menu',got==want,lambda:(got,want,k,u[64:80].hex()))
    seen['summon by equipment only: no command']+=k==0 and not u[64]>>2 and bool(M.choices(u)) and 3 not in got[0] and not u[2]&9
    # order: the line chosen becomes +75
    if k==0:
        o=rng.choice([-1,0,1,2,3]);stubs(draw);traps([0x603eb94]);run(0x06039454,handler=lambda a:w32(0x60a5584,o));traps([]);note('order',r8(UN+104*i+75)==(u[75] if o<0 else o))
    # choose a line, then cancel: is the cast started?
    if k in(0,7):
        for kind,f in(('spell',0x06039c28),('summon',0x0603a084)):
            if kind=='summon' and k:continue
            L=M.spell_list(u,k) if kind=='spell' else M.summon_list(us,u);turn=[0];pick=rng.randrange(len(L)) if L else 0;took=[None]
            def hd(a):
                took[0]=list(rd(0x60a5560,r32(0x60a53e0)));turn[0]+=1;w32(0x60a5584,pick%5 if turn[0]==1 and L else -1);w32(0x60a6ea0,pick//5);w32(0x60a5594,pick%5);return 0
            NL.value=0;stubs(draw);traps([0x603ee80]);run(f,handler=hd);traps([]);go=any(x[0]&0xfffffff==0x6021cf4 for x in log())
            want=bool(L) and(M.castable(u,k,L[pick]) if kind=='spell' else M.summonable(u,L[pick]))
            note(kind+' list',took[0]==L and go==want,lambda:(took[0],L,go,want,k));seen['fourth summon refused']+=kind=='summon' and L is None
            if kind=='summon' and L is None:seen['  with fallen ones counted']+=sum(M.live(v,7) for v in us)<4
# --- shop and hiring
def test_shop():
    us=field(3,ailist=(0,));u=us[0];u[71]=rng.randint(1,19);put(u,0,rng.choice(OK));store(us);d=[0x603e5a4,0x603f61c,0x603e24c,0x6038c24,0x603e958,0x603e9ec]
    w32(0x60a53a0,0);w32(0x60a53b0,UN);w32(0x60a5554,1);wr(0x60a5440,bytes([u[71]]));wr(0x60a70ba,rd(0x6074d28+2*M.C[M.cls(u,0)][2],2))
    for e in range(1,36):
        NL.value=0;stubs(d);call(0x0603ff50,e);g_=any(x[0]&0xfffffff==0x603e958 for x in log());note('who can equip',g_==M.can_equip(u,e) and rd(UN,104)==u,lambda:(u[71],M.cls(u,0),e,g_))
    wins=[0x603e124,0x603f840,0x603e29c,0x60401f8,0x60401dc,0x603e2e0,0x603eac8,0x603f774,0x603e24c,SAY,0x6040888,0x601fb30]
    for sale in(0,1):
        bag=bytearray(160);full=rng.random()<.2
        for q in range(40):
            if full or rng.random()<.6:bag[4*q],bag[4*q+1]=rng.randint(1,35),rng.choice([255,255,3,9])
            else:bag[4*q+1]=rng.choice([255,3])
        wr(BAG,bag);money=rng.choice([rng.randint(0,2000),rng.randint(0,65535),rng.randint(65000,65535)]);wr(MONEY,struct.pack('>H',money));sc=rng.randint(1,98);w32(SCEN,sc);w32(0x60a70c0,0);w32(0x60a6edb&~3,0);said=[];st=[0,0,1]
        def hd(a):
            if a==0x603ee80:
                st[0]+=1;c=r32(0x60a708c);e=rng.randrange(c);w32(0x60a5594,e%5);w32(0x60a6ea0,e//5);w32(0x60a5584,0 if st[0]==1 else -1);st[1]=st[1] if st[0]>1 else r8(0x60a6fe0+4*e);return 0
            if a==0x6040828:said.append(1);return 0
            st[2]=rng.randrange(2);w32(0x60a5584,st[2]);return 0
        L=[bag[4*q] for q in range(40) if bag[4*q] and bag[4*q+1]==255 and M.u16(M.PRICE,2*bag[4*q])]
        stubs(wins);traps([0x603ee80,0x6040828,0x603f46c]);run(0x06040ed4 if sale else 0x06040c24,handler=hd);traps([]);e=st[1]
        if sale:
            if L:money=M.sell(money,bag,e)
        elif all(bag[4*q] for q in range(40)) or M.can_equip(u,e) or st[2]==0:money,_=M.buy(money,bag,e)
        note('sale' if sale else 'purchase',r16(MONEY)==money and rd(BAG,160)==bag,lambda:(e,r16(MONEY),money,[(q,rd(BAG+q,1)[0],bag[q]) for q in range(160) if rd(BAG+q,1)[0]!=bag[q]]))
    h=heroes();q=40*u[71];h[q+6]=rng.randrange(256);h[q+20:q+29]=rng.randbytes(9);wr(HREC,h);stubs([0x601c52c]);call(0x0603b33c);lim=r32(0x60a5434);L=[r16(0x60a54a0+2*i) for i in range(r32(0x60a5404))]
    note('hiring list',lim==M.hire_limit(h[q:q+40]) and L==M.hire_list(h[q:q+40]));c=rng.randint(119,187)
    for k in range(1,8):put(u,8*k,0xffff)
    for k in range(1,rng.randint(1,lim+1)):put(u,8*k,c)
    wr(UN,u);cnt=call(0x0603b698);w32(0x60a549c,cnt);wr(0x60a5410,b'\xff\xff');money=rng.choice([rng.randint(0,100),rng.randint(0,65535)]);wr(MONEY,struct.pack('>H',money));stubs([0x603ab3c,0x603e24c,WAIT,0x601c154,0x603e2e0,0x601c784,0x603b6d4]);ok=call(0x0603b944,c)
    money,m=M.hire(money,u,c,lim);note('hire',(ok,r16(MONEY),rd(UN,104))==(m,money,u));w32(0x60a549c,cnt+m)
    if cnt+m:call(0x0603ba6c,c);money=M.fire(money,u,c);note('dismiss',(r16(MONEY),rd(UN,104))==(money,u))
# --- loading
def test_load():
    load(HB,LB);h=heroes();T=range(1,20)
    for q in T:
        a=40*q;h[a:a+40]=rng.randbytes(40);put(h,a,rng.choice(OK));h[a+31]=rng.choice([0,12,3]);h[a+2]=rng.randint(0,99)
    wr(HREC,h);ids=rng.sample(T,rng.randint(1,8));sec=bytearray(rng.randbytes(2));N=rng.randint(1,16)
    a=8;b=a+1+len(ids);c=b+1+2*len(ids);sec+=b''.join(x.to_bytes(2,'little') for x in(a,b,c))+bytes([len(ids)]+ids)+bytes([rng.randrange(2)])+rng.randbytes(2*len(ids))+bytes([N])
    for _ in range(N):
        r=bytearray(rng.randbytes(44));r[25]=rng.choice([rng.randint(1,19),rng.randint(20,255)]);put(r,26,rng.choice(OK));r[23]=rng.choice([255,rng.randint(1,30)]);r[6]=rng.choice([0,12,5]);r[20]=rng.randint(0,99);sec+=r;seen['records with number under 20']+=r[25]<20
    wr(0x20292800,sec);w32(SCEN,1);stubs([0x601c040,0x601c420,0x601c718]);call(0x0601c8d8);m=M.load_units(sec,h);gm=rd(UN,2080);mm=b''.join(m)
    note('loading units',gm==mm,lambda:[(a//104,a%104,gm[a],mm[a]) for a in range(2080) if gm[a]!=mm[a]][:8])
if __name__=='__main__':
    rng=random.Random(int(sys.argv[1]));t=[globals()['test_'+x] for x in(sys.argv[3:] or ['cast','call','teleport','attack','fight','end','side','menu','shop','load'])]
    for f in t:
        T=time.time()
        while time.time()-T<float(sys.argv[2])/len(t):f()
    for k in n:print('%-22s cases %6d different %d'%(k,n[k],bad[k]))
    print('covered:',dict(seen))
