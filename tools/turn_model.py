"""Start of a side's turn (0x06022C24), resting (0x060229BC) and experience (0x06021338, 0x06021B74), as models on raw bytes."""
from ai_model import eff,C
def heal(h):h=(h+3)&255;return 10 if (h-256 if h&128 else h)>9 else h
def turn_start(units,sides,roll):
    """units: list of 20 bytearrays. sides: bits of the sides that begin. roll() gives 0-99."""
    pos={tuple(u[8*k+4:8*k+6]):(i,k) for i,u in enumerate(units) for k in range(8) if u[8*k]!=255 and not u[8*k+2]&128}
    for i,u in enumerate(units):
        if not (u[94] or u[77])&sides or u[2]&128 or u[0]==255 or u[69]&128:continue
        for dx,dy in((-1,0),(1,0),(0,-1),(0,1)):
            z=pos.get((u[4]+dx,u[5]+dy))
            if z and z[0]==i and u[8*z[1]+3]!=10:u[8*z[1]+3]=heal(u[8*z[1]+3])
        st=u[68]<<8|u[69];r=eff(u[72:74],8)+(50 if st&4 else 0)+u[74]
        if r>99:r=100
        if u[94] and not st&32 and not u[2]&32 and roll()<=r:u[77]=u[94];u[94]=0
        if st&8 and roll()<=r:st&=~8
        st&=0xe1f8;u[68],u[69]=st>>8,st&255
        for k in range(8):
            if u[8*k]==255:continue
            q=r+(C[u[8*k]<<8|u[8*k+1]][11] if k else 0)
            for bit in(8,16):
                if u[8*k+2]&bit and roll()<=q:u[8*k+2]&=~bit
def rest(u,k=0):
    u[8*k+3]=heal(u[8*k+3]);m=u[86]+2;u[86]=min(m,u[87]);u[2]|=1
def gain(u,exp):u[90]=min(255,u[90]+(min(255,2*exp) if u[72]==11 else exp))
def gain_spell(u,exp):u[90]=min(255,u[90]+exp*(2 if u[72]==11 else 1))
