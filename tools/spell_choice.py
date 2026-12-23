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
            first=[c for c in cells if c in o and bool(o[c][0].side&u.side)==(kind==0)]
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
    if G.captor(v)is not None:return True
    x,y=v.m[0][3:5]
    return any(w.ok() and not w.ai&16 and not w.side&v.side and G.captor(w)is None and abs(w.m[0][3]-x)+abs(w.m[0][4]-y)<=lim for w in G.u)
