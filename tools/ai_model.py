"""Reference model of part II's computer turns, written from the code to compare with the running game."""
import os,sys,struct
import lgdata as lg
g=lg.Game(os.environ.get('LANG_FILES','files'),2);C=lg.classes(g);COST,DEF=lg.terrain_tables(g);MT=g.exe_bytes(0x0607315E,36*18)
ITEM=g.exe_bytes(0x06070FDC,16*48)
def eff(eq,n):
    r=0
    for i in eq:
        for j in range(4):
            a,b=struct.unpack_from('>Hh',ITEM,16*(i-1)+4*j) if 0<i<48 else (-1,0)
            if a==n:r+=b
    return r
class U:
    def __init__(s,i,b):
        s.i=i;s.m=[[struct.unpack_from('>H',b,8*k)[0],b[8*k+2],b[8*k+3],b[8*k+4],b[8*k+5]] for k in range(8)]
        s.id=b[71];s.ai=b[76];s.typ=b[75];s.side=b[77];s.tu,s.tx,s.ty,s.ru,s.dist=b[78:83];s.at,s.df=b[83:85];s.mv=b[85];s.lv=b[89]
        s.rng,s.A,s.D=b[91:94];s.st=struct.unpack_from('>H',b,68)[0];s.eq=b[72:74];s.at+=eff(s.eq,0);s.df+=eff(s.eq,1);s.mv+=eff(s.eq,2);s.mp=b[86];s.mag=b[88];s.charm=b[94];s.spells=struct.unpack_from('>I',b,64)[0]
    def ok(s):return s.m[0][0]!=0xffff and not s.m[0][1]&128 and not s.st&0x80
    def live(s,k):return s.m[k][0]!=0xffff and not s.m[k][1]&128
    def troops(s):return any(s.live(k) for k in range(1,8))
class Game:
    def __init__(s,raw,W,H,ter):s.u=[U(i,raw[104*i:104*i+104]) for i in range(20)];s.W,s.H,s.t=W,H,ter;s.log=[]
    def occ(s):
        o={}
        for u in s.u:
            if u.ok() or 1:
                for k in range(8):
                    if u.live(k) and u.ok() and u.m[k][3]!=255:o[u.m[k][3],u.m[k][4]]=(u,k)
        return o
    def find(s,n):
        for u in s.u:
            if u.id==n:return u if u.ok() else None
    def ty(s,u,k):return C[u.m[k][0]][2]
    def flags(s,u):
        """0x8 captives of this unit count as friends for its side"""
        fr=set()
        for v in s.u:
            if v.ai&8 and v.ok():
                fr.add(v.i)
        return fr
    def reach(s,u,k,n=0,ghost=False):
        if not n:
            n=(u.mv if k==0 else C[u.m[k][0]][6])+1+(3 if u.st&0x800 else 0)
        o=s.occ();T=COST[s.ty(u,k)];x,y=u.m[k][3:5];v={(x,y):n};q=[(x,y)]
        side=u.side
        if s.captor(u):side=15
        while q:
            x,y=q.pop(0)
            for dx,dy in((-1,0),(1,0),(0,-1),(0,1)):
                a,b=x+dx,y+dy
                if not(0<a<s.W-1 and 0<b<s.H-1):continue
                z=o.get((a,b))
                if z and not ghost and not (z[0].side&side or z[0].i==u.i or s.captor(z[0]) is u):continue
                c=T[s.t[b*s.W+a]]
                if c<0:continue
                r=v[x,y]-c
                if r>0 and r>v.get((a,b),0):v[a,b]=r;q.append((a,b))
        return v
    def captor(s,u):
        return s.find(u.ru) if u.ai&8 else None
    def points(s,u,k):
        if k:return 0
        n=u.mv+1+(3 if u.st&0x800 else 0)
        if u.ai&0x40:return n>>1 if n>1 else n
        return n-1 if u.troops() and n>1 else n
    def stops(s,u,k,v):
        o=s.occ();me=tuple(u.m[k][3:5]);return {c for c in v if c==me or c not in o}
    def inrange(s,u):
        x,y=u.m[0][3:5];r=0 if u.st&8 or not u.rng else u.rng+1
        return {(a,b) for a in range(x-r,x+r+1) for b in range(y-r,y+r+1) if r and abs(a-x)+abs(b-y)<r and 0<a<s.W-1 and 0<b<s.H-1}
    def terr(s,u,k,c):return DEF[s.ty(u,k)][s.t[c[1]*s.W+c[0]]]
    def prep(s,u,k,c):
        cl=u.m[k][0];ty=C[cl][2];d=dict(ty=ty,lv=u.lv,hp=u.m[k][2],t=s.terr(u,k,c),k=k,cl=cl)
        if k==0:d.update(at=u.at,df=u.df,A=0,D=0)
        else:
            i=abs(c[0]-u.m[0][3])+abs(c[1]-u.m[0][4])<u.rng+1
            d.update(at=C[cl][4],df=C[cl][5],A=u.A*i,D=u.D*i)
        return d
    def dmg(s,x,y):
        p=max(1,(x['at']+(x['at']+x['A'])*MT[36*x['ty']+2*y['ty']]//100+x['A'])-(y['df']+(y['df']+y['D'])*MT[36*y['ty']+2*x['ty']+1]//100+y['D']))
        h=p*(100-y['t'])//10;d=100-2*(x['lv']-y['lv']);n=x['hp'] if x['k'] else x['hp']//2+5
        return n if h>=d else h*n//d
    def best(s,u,k,want,move,cells):
        """0x0602B3B0: (stand cell, enemy unit, member) or None"""
        o=s.occ();me=tuple(u.m[k][3:5]);R=s.inrange(u);fl=(2 if u.ai&16 or(not u.charm and u.typ==2) else 0)|(4 if u.ai&128 else 0)|(8 if u.ai&32 else 0)
        L=[me] if k==0 or me in R else []
        if move:L+=[(x,y) for y in range(1,s.H-1) for x in range(1,s.W-1) if (x,y) in cells and (x,y)!=me]
        rg={15:4,16:7}.get(s.ty(u,k),2);b=None
        if u.m[k][2]<=5:return None
        for c in L:
            for dy in range(1-rg,rg):
                for dx in range(1-rg+abs(dy),rg-abs(dy)):
                    z=o.get((c[0]+dx,c[1]+dy))
                    if not z:continue
                    e,j=z
                    if e.side&u.side or s.captor(e) is u:continue
                    if s.captor(e) and s.captor(e).side&u.side:continue
                    if fl&4 and e.ai&16:continue
                    a,d=s.prep(u,k,c),s.prep(e,j,tuple(e.m[j][3:5]))
                    mine=s.dmg(a,d);D=abs(dx)+abs(dy)
                    can=D==1 or(j and d['ty']==15 and D<=3)or(j and d['ty']==16 and D<=6)
                    if d['cl']==0xbe or e.m[j][1]&8:can=False
                    his=s.dmg(d,a) if can else 0
                    left,el=a['hp']-his,d['hp']-mine;first=False
                    if fl&8 and(j or not e.troops())and want in(e.i,-1):
                        first=True
                    elif k==0:
                        if left<=6:continue
                    elif fl&8:
                        if left<=4:continue
                    elif u.charm or u.typ==1:
                        if left<=0:continue
                        if el>0 and left<=6:continue
                    if not first and a['hp']<=7 and can:continue
                    key=(his&255,-(mine&255),-a['t'])
                    if first and(k or u.troops()):key=(-1,)+key
                    else:key=(0,)+key
                    if b is None or key<=b[0]:b=(key,c,e,j,mine,his)
        return b
    def toward(s,u,k,goal,near,start=0,cells=False):
        """0x06019D0C and 0x0602ADCC: as far as possible along a shortest way"""
        v=s.reach(u,k,255,True);gx,gy=goal
        TT=COST[s.ty(u,k)];ring=lambda r:[(gx+d*(r-abs(y)),gy+y) for y in range(-r,r+1) for d in((-1,1) if abs(y)<r else (1,))]
        ok=lambda c:0<c[0]<s.W and 0<c[1]<s.H and TT[s.t[c[1]*s.W+c[0]]]>=0
        r=start
        while not any(ok(c) for c in ring(r)):r+=1
        for q in range(r,-1,-1):
            L=[c for c in ring(q) if c in v]
            if L:goal=L[0];break
        T=COST[s.ty(u,k)];P={goal};q=[goal]
        while q:
            x,y=q.pop(0);w=v[x,y]+T[s.t[y*s.W+x]]
            for a,b in((x+1,y),(x-1,y),(x,y-1),(x,y+1)):
                if (a,b) not in P and v.get((a,b))==w:P.add((a,b));q.append((a,b))
        f=s.reach(u,k,s.points(u,k));S=s.stops(u,k,f);o=s.occ()
        me=tuple(u.m[k][3:5])
        if goal in S and goal not in o and not cells:return goal
        S={c for c in S if c in P or near and any((c[0]+a,c[1]+b) in P for a,b in((1,0),(-1,0),(0,1),(0,-1)))}|{me}
        if cells:return S
        b=None
        for y in range(1,s.H-1):
            for x in range(1,s.W-1):
                if (x,y) not in S:continue
                k2=(f[x,y],(x,y) not in P,-s.terr(u,k,(x,y)))
                if b is None or k2<=b[0]:b=(k2,(x,y))
        return b[1]
    def nearest(s,u):
        """0x06019728: first enemy met when spreading out from the commander"""
        o=s.occ();T=COST[s.ty(u,0)];st=tuple(u.m[0][3:5]);v={st:255};q=[st];side=15 if s.captor(u) else u.side
        while q:
            c=q.pop(0);z=o.get(c)
            for a,b in((c[0]+1,c[1]),(c[0]-1,c[1]),(c[0],c[1]-1),(c[0],c[1]+1)):
                if 0<a<s.W-1 and 0<b<s.H-1 and T[s.t[b*s.W+a]]>=0:
                    r=v[c]-T[s.t[b*s.W+a]]
                    if r>0 and r>v.get((a,b),0):v[a,b]=r;q.append((a,b))
            if z and not z[0].side&side and s.captor(z[0]) is not u and not(u.ai&128 and z[0].ai&16):return c
    def place(s,u,k,c):
        if tuple(u.m[k][3:5])!=c:
            u.m[k][3:5]=list(c)
            if k:u.m[k][1]|=1
            s.log.append(('move',u.i,k,c))
    def fight(s,u,k,b):s.log.append(('attack',u.i,k,(b[2].i,b[3]),b[4],b[5]));s.hit(b[2],b[3],b[4]);s.hit(u,k,b[5]);u.m[k][1]|=1
    real=None;rest=False;late={}
    def hit(s,u,k,d):
        m=u.m[k];m[2]=s.real.get((u.i,k),m[2]) if s.real is not None else max(0,m[2]-d)
        if m[2]==0:
            for j in(range(8) if k==0 else [k]):u.m[j][1]|=128
    def commander(s,u):
        ME=u.m[0]
        if ME[1]&9:return
        if ME[2]<=7:s.log.append(('rest',u.i));return
        fl1=False;noatt=bool(u.ai&16 or u.typ==2);hit=False
        def go(goal,start=0):
            nonlocal fl1,hit
            if fl1:return
            s.place(u,0,s.toward(u,0,goal,True,start))
            if not noatt:
                b=s.best(u,0,-1,False,())
                if b:s.fight(u,0,b);hit=True;return
            hit=True
        if u.ai&1:
            if tuple(ME[3:5])!=(u.tx,u.ty):go((u.tx,u.ty))
            fl1=True
            if hit:return
        if u.ai&2:
            t=s.find(u.tu)
            if t:
                b=s.best(u,0,t.i,not fl1,s.toward(u,0,tuple(t.m[0][3:5]),True,0,True))
                if b:
                    s.place(u,0,b[1]);s.fight(u,0,b);return
                go(tuple(t.m[0][3:5]))
                if hit:return
        for bit in(4,8):
            if u.ai&bit:
                t=s.find(u.ru)
                if t:
                    if abs(t.m[0][3]-ME[3])+abs(t.m[0][4]-ME[4])!=u.dist:go(tuple(t.m[0][3:5]),u.dist)
                    fl1=True
                    if hit:return
        if s.rest:return
        if not fl1:
            f=s.reach(u,0,s.points(u,0));b=s.best(u,0,-1,True,s.stops(u,0,f))
            if b:s.place(u,0,b[1]);s.fight(u,0,b)
            else:
                c=s.nearest(u)
                if c:s.place(u,0,s.toward(u,0,c,True,1))
        elif not noatt:
            b=s.best(u,0,-1,False,())
            if b:s.fight(u,0,b)
    def soldiers(s,u):
        if not u.charm and u.typ==3:return
        order=1 if u.charm else u.typ;done={k:0 for k in range(1,8)}
        want=-1
        if u.ai&2 and s.find(u.tu):want=s.find(u.tu).i
        noatt=bool(u.ai&16 or(not u.charm and u.typ==2))
        def attack(k):
            if u.ai&16 or(not u.charm and u.typ==2 and True and noatt):return False
            if u.m[k][1]&1:return False
            f=s.reach(u,k);S=s.stops(u,k,f)&s.inrange(u)
            if not S:return False
            b=s.best(u,k,want,True,S)
            if not b:return False
            s.place(u,k,b[1]);s.fight(u,k,b);u.m[k][1]|=1;return True
        def after(k):
            if not noatt and order!=2:
                b=s.best(u,k,want,False,())
                if b:s.fight(u,k,b)
            u.m[k][1]|=1
        def goodland(k):
            f=s.reach(u,k);S=s.stops(u,k,f)&s.inrange(u);me=tuple(u.m[k][3:5])
            if order==2 or not S-{me}:return regroup(k)
            x,y=u.m[0][3:5];S-={(x+1,y),(x-1,y),(x,y+1),(x,y-1)}
            if not S:return
            R=s.inrange(u);b=None
            for y in range(1,s.H-1):
                for x in range(1,s.W-1):
                    if (x,y) in S:
                        key=(-s.terr(u,k,(x,y)),f[x,y])
                        if b is None or key<=b[0]:b=(key,(x,y))
            s.place(u,k,b[1])
        def regroup(k):
            s.place(u,k,s.toward(u,k,tuple(u.m[0][3:5]),False));after(k)
        def beside(k):
            f=s.reach(u,k);S=s.stops(u,k,f);x,y=u.m[0][3:5];me=tuple(u.m[k][3:5]);b=None
            for c in((x+1,y),(x-1,y),(x,y-1),(x,y+1)):
                if c in S:
                    d=abs(c[0]-me[0])+abs(c[1]-me[1])
                    if b is None or d>=b[0]:b=(d,c)
            if not b:return goodland(k)
            if b[1]==me:return
            s.place(u,k,b[1]);after(k)
        for mask in(255,65280):
            while 1:
                L=[k for k in range(1,8) if u.m[k][0]!=0xffff and not done[k]&mask and not u.m[k][1]&137 and u.m[k][2]>0]
                if not L:break
                k=max(L,key=lambda k:(u.m[k][2],-k))
                if u.m[k][2]<=7:beside(k)
                elif order==1 and attack(k):pass
                else:
                    o=s.occ();x,y=u.m[0][3:5];adj=lambda j:abs(u.m[j][3]-x)+abs(u.m[j][4]-y)==1
                    r7=sum(c not in o for c in((x+1,y),(x-1,y),(x,y+1),(x,y-1)))+adj(k);r6=0
                    for j in range(1,8):
                        if u.m[j][0]!=0xffff and not done[j]&mask and not u.m[j][1]&129:
                            r7+=0
                            if adj(j):r7+=1
                            r6+=1
                    if r7==0 or r6>r7:
                        if order==2 and attack(k):pass
                        elif mask==255:goodland(k)
                        else:beside(k)
                    else:
                        if order==2 and attack(k):pass
                        else:beside(k)
                done[k]|=mask
    def act(s,u):
        s.commander(u)
        F=[v for v in s.u if v.ai&8 and v.ru==u.id and v.ok()]
        for v in F:s.commander(v)
        for i,a in s.late.items():s.u[i].ai=a
        s.soldiers(u)
        for v in F:s.soldiers(v)
