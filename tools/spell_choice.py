"""The computer's choice of spell and place (0x060294C8), written from the code."""
import spell_model as S
from ai_model import C,eff,g
SP=g.exe_bytes(0x06070ED8,32*4)
def score(G,u,sp,v,k,cell,acc):
    """what spell sp of commander u would do to member k of v; acc = [sum, last chance]"""
    m=v.m[k];cl=m[0];ty=C[cl][2];L=u.lv;rs=S.resist(v.eq,v.mag_res,k,cl,v.st);hp=m[2]
    captive=G.captor(v)is not None
    if sp in(0,1,2,3,4,5,6,8):
        if captive or sp==8 and ty==5:return
        P,c=S.power(sp,L,C[u.m[0][0]][3],ty,cell[1],cell[0]);acc[0]+=S.dmg(P,rs,c,eff(v.eq,7) if k==0 else 0,hp)
    elif sp==7:
        if k and ty in(13,14):acc[0]+=hp
    elif sp in(9,11):acc[0]+=min(3,10-hp)
    elif sp in(10,12):acc[0]+=10-hp
    elif sp in(13,14,19,22):
        if captive:return
        if sp in(13,22) and ty==14:return
        if sp==13 and m[1]&8 or sp==14 and(k not in(0,7) or m[1]&16) or sp==19 and v.st&8:return
        acc[0]+=1;acc[1]=(rs-4*(L-v.lv))&255
    elif sp in(15,16):acc[0]+=not v.st&0x402
    elif sp in(17,18):acc[0]+=not v.st&0x201
    elif sp==21:acc[0]+=not v.st&4
    elif sp==23:acc[0]+=not v.st&0x800
    elif sp==24:acc[0]+=m[1]&1
    elif sp==25:acc[0]+=not v.st&0x1000
def choose(G,u,cellof):
    ign=bool(u.ai&128);ux,uy=u.m[0][3:5];dist=lambda x,y:abs(x-ux)+abs(y-uy);best=None;o=G.occ()
    targets=[(v,k) for v in G.u if v.ok() and not(ign and v.ai&16 and not v.side&u.side) for k in range(8) if v.live(k)]
    def take(sp,acc,x,y):
        nonlocal best
        if acc[1]>69 or not acc[0]:return
        if best is None or acc[0]&255>best[1]:best=(sp,acc[0]&255,x,y)
    for sp in range(27):
        rg,area,mp,kind=SP[4*sp:4*sp+4]
        if not u.spells>>sp&1 or sp==20 or u.mp<mp:continue
        if rg:rg+=eff(u.eq,6)
        if area<0x80:
            rad=area+u.lv//4+C[u.m[0][0]][3];cells=[(x,y) for y in range(1,G.H-1) for x in range(1,G.W-1) if dist(x,y)<=rg]
            first=[c for c in cells if c in o and bool(G.mark(o[c][0])&u.side)==(kind==0)]
            for x,y in first+cells:
                acc=[0,0]
                for v,k in targets:
                    if bool(v.side&u.side)==(kind!=1) and abs(v.m[k][3]-x)+abs(v.m[k][4]-y)<=rad:score(G,u,sp,v,k,cellof,acc)
                take(sp,acc,x,y)
        else:
            for v in G.u:
                if not v.ok():continue
                x,y=v.m[0][3:5]
                if dist(x,y)>rg:continue
                if kind==1 and v.ai&16:break
                friend=bool(v.side&u.side);acc=[0,0]
                if area in(0x80,0x82):
                    if not friend:continue
                elif friend or(ign and v.ai&16):continue
                if area in(0x80,0x81,0x84):score(G,u,sp,v,0,cellof,acc)
                else:
                    for k in range(8):
                        if v.live(k) and not(sp in(15,16,17,21,23,25) and v.m[k][1]&1):score(G,u,sp,v,k,cellof,acc)
                lim=5 if sp in(15,16,17,18) else 8 if sp==21 else None
                if lim and near(G,v,lim):continue
                take(sp,acc,x,y)
    return best
def near(G,v,lim):
    """0x06028284: is an enemy commander within lim cells? If so the computer does NOT cast 15-18 (5 cells) and 21 (8 cells)"""
    if G.captor(v)is not None:return False
    x,y=v.m[0][3:5]
    return any(w.ok() and not w.ai&16 and not w.side&v.side and G.captor(w)is None and abs(w.m[0][3]-x)+abs(w.m[0][4]-y)<=lim for w in G.u)
def heal(G,u):
    """0x06028E58: what a commander with 7 HP or less does. (spell, x, y), or None for a rest.
    Heal 1 is tested by its bit 9. For 10, 11 and 12 the original forgets to shift and tests "spells & number" (0x06028D8C):
    10 needs Blast or Fireball (bits 1, 3), 11 Magic Arrow, Blast or Fireball (0, 1, 3), 12 Thunder or Fireball (2, 3),
    and whether the healing spell itself was learned is not looked at. One of 9-12 must be learned to get here."""
    if u.m[0][1]&16 or not u.spells&0x1e00:return None
    x,y=u.m[0][3:5];rad=1+u.lv//4+C[u.m[0][0]][3];best=(0,)
    for sp in(9,10,11,12):
        if not u.spells&(0x200 if sp==9 else sp) or SP[4*sp+2]>u.mp:continue
        most=3 if sp in(9,11) else 10;gain=lambda v,q:sum(min(most,10-v.m[k][2]) for k in range(8) if v.live(k) and q(v.m[k]))
        if sp>10:R=[(gain(u,lambda m:True)&255,x,y)]
        else:R=[(sum(gain(v,lambda m:abs(m[3]-a)+abs(m[4]-b)<=rad) for v in G.u if v.ok() and v.side&u.side)&255,a,b) for a,b in((x,y),(x+1,y),(x-1,y),(x,y-1),(x,y+1))]
        for s,a,b in R:
            if s>best[0]:best=(s,sp,a,b)
    return best[1:] if best[0]>3 else None
