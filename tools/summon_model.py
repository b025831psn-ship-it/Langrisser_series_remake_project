"""Placement (0x0601BDB4), summoning (0x06022354), teleport (0x0601BEF4) and experience from spells, as models."""
from ai_model import C,COST,g,eff
SUMMON=[(int.from_bytes(b[:2],'big'),b[2]) for b in(g.exe_bytes(0x06070F44+4*i,4) for i in range(10))]
NEAR=[(0,0)]+[tuple(int.from_bytes(g.exe_bytes(0x06071DAC+4*i+2*j,2),'big',signed=True) for j in(0,1)) for i in range(8)]
def cells(x,y):
    for dx,dy in NEAR:yield x+dx,y+dy
    r=2
    while r<320:
        for a in range(r,0,-1):
            b=r-a
            for dx,dy in((-a,-b),(a,b),(a,-b),(-a,b)):yield x+dx,y+dy
        r+=1
def place(ty,x,y,t,W,H,taken):
    """first free cell the troop type can stand on; marks it taken.
    The original always tests with the COMMANDER's troop type, also for soldiers and summoned monsters."""
    for a,b in cells(x,y):
        if 0<a<W and 0<b<H and COST[ty][t[b*W+a]]!=-1 and (a,b) not in taken:taken.add((a,b));return a,b
def summon(u,n,t,W,H,taken):
    """the caster's 8th member becomes monster n. The caster pays SUMMON[n][1] MP"""
    c=SUMMON[n][0];u[56],u[57]=c>>8,c&255;u[58]=u[58]&0;u[59]=10;u[95]=C[c][10]
    u[60],u[61]=place(C[u[0]<<8|u[1]][2],u[4],u[5],t,W,H,taken)
def choices(u):
    """monsters the caster can call: six learned (bits 26-31 of +64), four from equipment effect 9"""
    m=int.from_bytes(u[64:68],'big');L=[i for i in range(6) if m>>(26+i)&1]
    for e in u[72:74]:
        n=item(e)
        if n is not None:L.append(n)
    return L
def item(e):
    if not e:return None
    r=g.exe_bytes(0x06070FDC+16*(e-1),16)
    for j in range(4):
        if int.from_bytes(r[4*j:4*j+2],'big')==9:return int.from_bytes(r[4*j+2:4*j+4],'big')
def teleport(u,x,y,t,W,H,taken):
    """the whole troop is set down again around (x, y), in member order"""
    for k in range(8):
        if u[8*k]!=255 and not u[8*k+2]&128:u[8*k+4],u[8*k+5]=place(C[u[0]<<8|u[1]][2],x,y,t,W,H,taken)
