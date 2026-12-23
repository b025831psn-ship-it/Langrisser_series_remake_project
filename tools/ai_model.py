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
        s.eq=b[72:74];s.rng=(b[91]+1 if b[91] else 0)+eff(s.eq,3)   # soldiers nearer than this are commanded
        s.A,s.D=b[92]+eff(s.eq,4),b[93]+eff(s.eq,5);s.st=struct.unpack_from('>H',b,68)[0];s.at+=eff(s.eq,0);s.df+=eff(s.eq,1);s.mv+=eff(s.eq,2);s.mp=b[86];s.maxmp=b[87];s.mag=b[88];s.mag_res=b[74];s.charm=b[94];s.spells=struct.unpack_from('>I',b,64)[0]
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
        """0x0602815C: the unit with this number, if it is on the map"""
        for u in s.u:
            if u.id==n:return u if u.ok() else None
    def ty(s,u,k):return C[u.m[k][0]][2]
    def mark(s,v):
        """0x06028368: before each commander's turn every unit with AI bit 0x08 counts as a friend of all sides, partner or not"""
        return 15 if v.ai&8 else v.side
    def reach(s,u,k,n=0,ghost=False,goal=None):
        if not n:
            n=(u.mv if k==0 else C[u.m[k][0]][6]+2*(u.eq[1]==32))+1+(3 if u.st&0x800 else 0)
        n&=255   # kept in a byte: movement pushed below 0 by equipment becomes 255
        o=s.occ();T=COST[s.ty(u,k)];x,y=u.m[k][3:5];v={(x,y):n};q=[(x,y)]
        side=u.side
        if s.captor(u):side=15
        while q:
            x,y=q.pop(0);here=v.get((x,y),0)
            for dx,dy in((1,0),(-1,0),(0,-1),(0,1)):
                a,b=x+dx,y+dy
                if not(0<a<s.W-1 and 0<b<s.H-1):continue
                z=o.get((a,b))
                if z and not ghost and not s.mark(z[0])&side:continue
                c=T[s.t[b*s.W+a]]
                if c<0:continue
                r=here-c
                if r>0 and r>v.get((a,b),0):v[a,b]=r;q.append((a,b))
            if goal and abs(x-goal[0])+abs(y-goal[1])==goal[2] and v.get((x,y),0)>1:
                d=v[x,y]-1;v={c:w-d for c,w in v.items() if w>d}
        return v
    def mate(s,u):
        """the original reads +81 with a sign, so partners from 128 on are never found"""
        return s.find(u.ru) if u.ru<128 else None
    def captor(s,u):
        t=s.mate(u) if u.ai&8 else None
        return None if t is u else t
    def points(s,u,k):
        if k:return 0
        n=u.mv+1+(3 if u.st&0x800 else 0)
        if u.ai&0x40:return n>>1 if n>1 else n
        return n-1 if u.troops() and n>1 else n
    def stops(s,u,k,v):
        o=s.occ();me=tuple(u.m[k][3:5]);return {c for c in v if c==me or c not in o}
    def inrange(s,u):
        x,y=u.m[0][3:5];r=0 if u.st&8 else u.rng
        return {(a,b) for a in range(x-r,x+r+1) for b in range(y-r,y+r+1) if r and abs(a-x)+abs(b-y)<r and 0<a<s.W-1 and 0<b<s.H-1}
    def terr(s,u,k,c):return DEF[s.ty(u,k)][s.t[c[1]*s.W+c[0]]]
    def prep(s,u,k,c):
        cl=u.m[k][0];ty=C[cl][2];d=dict(ty=ty,lv=u.lv,hp=u.m[k][2],t=s.terr(u,k,c),k=k,cl=cl)
        if k==0:d.update(at=u.at,df=u.df,A=0,D=0)
        else:
            i=abs(c[0]-u.m[0][3])+abs(c[1]-u.m[0][4])<u.rng and not u.st&8
            d.update(at=C[cl][4],df=C[cl][5],A=u.A*i,D=u.D*i)
        p,q=5 if u.st&0x200 else 3*(u.st&1),5 if u.st&0x400 else 3*(u.st>>1&1)
        if k==0:d['at']+=p;d['df']+=q
        elif i:d['A']+=p;d['D']+=q
        d['A']&=255;d['D']&=255   # stored as unsigned bytes: a negative correction turns into a huge one
        return d
    def dmg(s,x,y):
        p=max(1,(x['at']+(x['at']+x['A'])*MT[36*x['ty']+2*y['ty']]//100+x['A'])-(y['df']+(y['df']+y['D'])*MT[36*y['ty']+2*x['ty']+1]//100+y['D']))
        h=p*(100-y['t'])//10;d=100-2*(x['lv']-y['lv']);n=x['hp'] if x['k'] else x['hp']//2+5
        return n if h>=d else h*n//d
    def best(s,u,k,want,move,cells):
        """0x0602B3B0: (stand cell, enemy unit, member) or None"""
        o=s.occ();me=tuple(u.m[k][3:5]);R=s.inrange(u);fl=(2 if u.ai&16 or(not u.charm and u.typ==2) else 0)|(4 if u.ai&128 else 0)|(8 if u.ai&32 else 0)
        L=[me] if k==0 or me in s.marks else []
        if move:L+=[(x,y) for y in range(1,s.H-1) for x in range(1,s.W-1) if (x,y) in cells and (x,y)!=me]
        rg={15:4,16:7}.get(s.ty(u,k),2);B=[None,None]
        if u.m[k][2]<=5:return None
        for c in L:
            for dy in range(1-rg,rg):
                for dx in range(1-rg+abs(dy),rg-abs(dy)):
                    z=o.get((c[0]+dx,c[1]+dy))
                    if not z:continue
                    e,j=z
                    if s.mark(e)&u.side:continue
                    if fl&4 and e.ai&16:continue
                    a,d=s.prep(u,k,c),s.prep(e,j,tuple(e.m[j][3:5]))
                    mine=s.dmg(a,d);D=abs(dx)+abs(dy)
                    can=D==1 or not j and(e.eq[0]==16 and D<=3 or e.eq[0]==17 and D<=6)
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
                    if B[first] is None or key<=B[first][0]:B[first]=(key,c,e,j,mine,his)
        p,q=B
        return q if q and(p is None or k or u.troops() or q[0]<=p[0]) else p
    def toward(s,u,k,goal,near,start=0,cells=False,trim=True,free=False):
        """0x06019D0C and 0x0602ADCC: as far as possible along a shortest way"""
        gx,gy=goal
        TT=COST[s.ty(u,k)];ring=lambda r:[(gx+d*(r-abs(y)),gy+y) for y in range(-r,r+1) for d in((-1,1) if abs(y)<r else (1,))]
        ok=lambda c:0<c[0]<s.W and 0<c[1]<s.H and TT[s.t[c[1]*s.W+c[0]]]>=0
        r=start
        while not any(ok(c) for c in ring(r)):r+=1
        v=s.reach(u,k,255,True,(gx,gy,r) if trim else None)
        def pick(v):
            for q in range(r,-1,-1):
                for c in ring(q):
                    if c in v and 0<c[0]<s.W-1 and 0<c[1]<s.H-1:return c
            return gx,gy
        if free:z=s.occ();goal=pick({c for c in v if c not in z or c==tuple(u.m[k][3:5])})
        else:goal=pick(v)
        T=COST[s.ty(u,k)];P={goal};q=[goal]
        while q:
            x,y=q.pop(0);w=v.get((x,y),0)+T[s.t[y*s.W+x]]
            for a,b in((x+1,y),(x-1,y),(x,y-1),(x,y+1)):
                if (a,b) not in P and v.get((a,b))==w:P.add((a,b));q.append((a,b))
        s.marks=P;f=s.reach(u,k,s.points(u,k));S=s.stops(u,k,f);o=s.occ()
        me=tuple(u.m[k][3:5])
        c=pick(f)
        if c in f and c not in o:return {c} if cells else c
        S={c for c in S if c in P or near and any((c[0]+a,c[1]+b) in P for a,b in((1,0),(-1,0),(0,1),(0,-1)))}|{me}
        if cells:return S
        b=None;lit=s.inrange(s.captor(u) or u) if s.light else ()
        for y in range(1,s.H-1):
            for x in range(1,s.W-1):
                if (x,y) not in S:continue
                k2=(f[x,y],(x,y) not in P,-s.terr(u,k,(x,y)))
                if b is None or b[0][1] and b[1]!=me and b[1] not in lit or k2<=b[0]:b=(k2,(x,y))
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
            if z and not s.mark(z[0])&side:return c
    def place(s,u,k,c):
        if tuple(u.m[k][3:5])!=c:
            u.m[k][3:5]=list(c)
            if k:u.m[k][1]|=1
            s.log.append(('move',u.i,k,c))
    def fight(s,u,k,b):s.log.append(('attack',u.i,k,(b[2].i,b[3]),b[4],b[5]));s.hit(b[2],b[3],b[4]);s.hit(u,k,b[5]);u.m[k][1]|=1
    light=False;marks=();real=None;rest=False;late={}
    def hit(s,u,k,d):
        m=u.m[k];m[2]=s.real.get((u.i,k),m[2]) if s.real is not None else max(0,m[2]-d)
        if m[2]==0:
            for j in(range(8) if k==0 else [k]):u.m[j][1]|=128
    def commander(s,u):
        """0x0602992C"""
        ME=u.m[0]
        if ME[1]&9:return
        if ME[2]<=7:s.dorest(u);return
        flag1=False;flag2=bool(u.ai&16 or(not u.charm and u.typ==2));at=lambda:tuple(ME[3:5])
        def fight(b):s.place(u,0,b[1]);s.fight(u,0,b)
        def go(goal,start=0):
            c=s.toward(u,0,goal,True,start)   # worked out even when he may not move: the marks of the way stay for his soldiers
            if flag1:return
            if c==at():return
            s.place(u,0,c);b=None if flag2 else s.best(u,0,-1,False,())
            if b:s.fight(u,0,b)
            ME[1]|=1
        if u.ai&1:
            if at()!=(u.tx,u.ty):go((u.tx,u.ty))
            flag1=True
            if ME[1]&1:return
        if u.ai&2:
            t=s.find(u.tu)
            if t:
                goal=tuple(t.m[0][3:5]);S=s.toward(u,0,goal,True,0,True);b=s.best(u,0,t.i,not flag1,S)
                if b:
                    if b[1]==(at()[0],)*2:s.fight(u,0,b)   # the original forgets to walk there (0x0602ABDC compares y with x)
                    else:fight(b)
                else:go(goal)
            if ME[1]&1:return
        for bit in(4,8):
            if u.ai&bit:
                t=s.mate(u)
                if t:
                    if bit==8:flag2=True
                    if abs(t.m[0][3]-ME[3])+abs(t.m[0][4]-ME[4])!=u.dist:go(tuple(t.m[0][3:5]),u.dist)
                    flag1=True
                if ME[1]&1:return
        if s.rest:return
        if not flag1:
            b=s.best(u,0,-1,True,s.stops(u,0,s.reach(u,0,s.points(u,0))))
            if b:fight(b);return
            c=s.nearest(u)
            if c:
                c=s.toward(u,0,c,True,0 if s.captor(u) or u.ai&0x90==0x90 else 1,trim=False)
                if c!=at():s.place(u,0,c);ME[1]|=1
            else:ME[1]|=1   # no enemy can be reached: the turn ends without a rest
        elif not flag2:
            b=s.best(u,0,-1,False,())
            if b:s.fight(u,0,b)
    def dorest(s,u):s.log.append(('rest',u.i));u.m[0][1]|=1
    def idle(s,u):
        """0x06029CF2"""
        if not u.m[0][1]&0x89 and(u.m[0][2]!=10 or u.mp!=u.maxmp):s.dorest(u)
    def soldiers(s,u):
        if not u.charm and u.typ==3:return
        order=1 if u.charm else u.typ;done={k:65535*bool(u.m[k][1]&137) for k in range(1,8)}
        want=-1
        if u.ai&2 and s.find(u.tu):want=s.find(u.tu).i
        noatt=bool(u.ai&16 or(not u.charm and u.typ==2))
        def attack(k):
            if noatt:return False   # so type 2 never attacks: its own "attack first" branch (0x06029F5C) is dead code
            if u.m[k][1]&1:return False
            f=s.reach(u,k);s.marks=s.inrange(u);S=s.stops(u,k,f)&s.marks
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
            f=s.reach(u,k);s.marks=s.inrange(u);S=s.stops(u,k,f)&s.marks;me=tuple(u.m[k][3:5])
            if order==2 or not S:return regroup(k)
            x,y=u.m[0][3:5];S-={(x+1,y),(x-1,y),(x,y+1),(x,y-1)}
            if not S:return
            R=s.inrange(u);b=None
            for y in range(1,s.H-1):
                for x in range(1,s.W-1):
                    if (x,y) in S:
                        key=(-s.terr(u,k,(x,y)),f[x,y])
                        if b is None or key<=b[0]:b=(key,(x,y))
            if b[1]!=me:s.place(u,k,b[1]);after(k)
        def regroup(k):
            c=s.toward(u,k,tuple(u.m[0][3:5]),False,free=True)
            if c!=tuple(u.m[k][3:5]):s.place(u,k,c);after(k)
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
                        if mask==255:goodland(k)
                        else:beside(k)
                    else:
                        beside(k)
                done[k]|=mask
    def act(s,u,own=False):
        """0x06029BD4, 0x06029CCC. Of the units led by u (bit 0x08) only the first one moves.
        own: the pass for side 1 after the player's turn, where commanders stay and only soldiers move"""
        out=lambda v:v.m[0][1]&128
        def lead(v):
            if not own:s.commander(v);s.idle(v)
        lead(u);v=None
        if out(u):return
        if u.charm or u.typ!=3:
            v=next((v for v in s.u if v.ai&8 and v.ru==u.id and u.id<128 and v.ok()),None)
            if v and v is not u:
                lead(v)
                if out(v) or out(u):return   # then nobody's soldiers move (a led unit may attack its leader)
        for i,a in s.late.items():s.u[i].ai=a
        s.soldiers(u)
        if v and v is not u:s.soldiers(v)
